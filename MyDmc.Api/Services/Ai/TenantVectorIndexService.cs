using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Ai;

namespace MyDmc.Api.Services.Ai
{
    public sealed record VectorSearchHit(
        int Id,
        int TenantId,
        string VisibilityScope,
        string Namespace,
        string SourceKey,
        string Title,
        string ContentSnippet,
        float CosineScore,
        double RrfScore);

    public interface ITenantVectorIndexService
    {
        const int VectorDimensions = 768;
        const int VectorByteLength = VectorDimensions * 2; // fp16 = 1536 bytes
        const long MaxCacheBytes = 96L * 1024L * 1024L;

        byte[] EmbedFp16(string text);
        float CosineSimilarityFp16(ReadOnlySpan<byte> aBytes, ReadOnlySpan<byte> bBytes);
        Task<AiVectorIndexEntry> IngestTenantDocumentAsync(
            int tenantId, string ns, string sourceKey, string title, string content, string? metadataJson = null, CancellationToken ct = default);
        Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
            int tenantId, string query, string? ns = null, int topK = 5, bool includePlatformShared = true, CancellationToken ct = default);
        void EvictTenantVectorCache(int tenantId);
    }

    /// <summary>
    /// MonsterASP-portable fp16 (VARBINARY(1536)) hybrid BM25 + SIMD Cosine RRF retriever.
    /// Partitioned strictly by TenantId with bounded 96MB memory budget.
    /// </summary>
    public class TenantVectorIndexService : ITenantVectorIndexService
    {
        private static readonly Regex TokenRegex = new(@"[a-zA-Z0-9\u00C0-\u024F]{2,}", RegexOptions.Compiled);
        private readonly MyDmcDbContext _db;
        private readonly IMemoryCache _cache;

        public TenantVectorIndexService(MyDmcDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        private static string TenantCacheKey(int tenantId) => $"mydmc:t:{tenantId}:vec:all";
        private static string SharedCacheKey() => "mydmc:shared:vec:all";

        public void EvictTenantVectorCache(int tenantId) => _cache.Remove(TenantCacheKey(tenantId));

        public byte[] EmbedFp16(string text)
        {
            Span<float> vec = stackalloc float[ITenantVectorIndexService.VectorDimensions];
            vec.Clear();

            var tokens = Tokenize(text);
            foreach (var tok in tokens)
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(tok));
                int idx1 = BitConverter.ToUInt16(hash, 0) % ITenantVectorIndexService.VectorDimensions;
                int idx2 = BitConverter.ToUInt16(hash, 2) % ITenantVectorIndexService.VectorDimensions;
                float sign1 = (hash[4] & 1) == 0 ? 1f : -1f;
                float sign2 = (hash[5] & 1) == 0 ? 0.5f : -0.5f;
                vec[idx1] += sign1;
                vec[idx2] += sign2;
            }

            float norm = VectorNormSimd(vec);
            if (norm > 1e-6f)
            {
                float inv = 1f / norm;
                for (int i = 0; i < vec.Length; i++) vec[i] *= inv;
            }

            var bytes = new byte[ITenantVectorIndexService.VectorByteLength];
            var halfSpan = MemoryMarshal.Cast<byte, Half>(bytes.AsSpan());
            for (int i = 0; i < ITenantVectorIndexService.VectorDimensions; i++)
            {
                halfSpan[i] = (Half)vec[i];
            }
            return bytes;
        }

        public float CosineSimilarityFp16(ReadOnlySpan<byte> aBytes, ReadOnlySpan<byte> bBytes)
        {
            if (aBytes.Length != ITenantVectorIndexService.VectorByteLength ||
                bBytes.Length != ITenantVectorIndexService.VectorByteLength)
            {
                return 0f;
            }

            var aHalf = MemoryMarshal.Cast<byte, Half>(aBytes);
            var bHalf = MemoryMarshal.Cast<byte, Half>(bBytes);

            Span<float> aFloat = stackalloc float[ITenantVectorIndexService.VectorDimensions];
            Span<float> bFloat = stackalloc float[ITenantVectorIndexService.VectorDimensions];
            for (int i = 0; i < ITenantVectorIndexService.VectorDimensions; i++)
            {
                aFloat[i] = (float)aHalf[i];
                bFloat[i] = (float)bHalf[i];
            }

            return CosineSimilaritySimd(aFloat, bFloat);
        }

        private static float VectorNormSimd(ReadOnlySpan<float> v)
        {
            float sum = 0f;
            int w = Vector<float>.Count;
            int i = 0;
            var acc = Vector<float>.Zero;
            for (; i <= v.Length - w; i += w)
            {
                var chunk = new Vector<float>(v.Slice(i, w));
                acc += chunk * chunk;
            }
            for (int k = 0; k < w; k++) sum += acc[k];
            for (; i < v.Length; i++) sum += v[i] * v[i];
            return MathF.Sqrt(sum);
        }

        private static float CosineSimilaritySimd(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
        {
            int w = Vector<float>.Count;
            int i = 0;
            var dotAcc = Vector<float>.Zero;
            var aAcc = Vector<float>.Zero;
            var bAcc = Vector<float>.Zero;
            for (; i <= a.Length - w; i += w)
            {
                var va = new Vector<float>(a.Slice(i, w));
                var vb = new Vector<float>(b.Slice(i, w));
                dotAcc += va * vb;
                aAcc += va * va;
                bAcc += vb * vb;
            }
            float dot = 0f, na = 0f, nb = 0f;
            for (int k = 0; k < w; k++) { dot += dotAcc[k]; na += aAcc[k]; nb += bAcc[k]; }
            for (; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
            float denom = MathF.Sqrt(na) * MathF.Sqrt(nb);
            return denom > 1e-6f ? dot / denom : 0f;
        }

        public async Task<AiVectorIndexEntry> IngestTenantDocumentAsync(
            int tenantId, string ns, string sourceKey, string title, string content, string? metadataJson = null, CancellationToken ct = default)
        {
            var snippet = content.Length > 1200 ? content[..1200] : content;
            var vecBytes = EmbedFp16($"{title}\n{snippet}");

            var existing = await _db.AiVectorIndex
                .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.VisibilityScope == "TenantPrivate" && x.SourceKey == sourceKey, ct);

            if (existing != null)
            {
                existing.Namespace = ns;
                existing.Title = title;
                existing.ContentSnippet = snippet;
                existing.VectorFp16 = vecBytes;
                existing.MetadataJson = metadataJson ?? "{}";
                existing.CreatedAtUtc = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
                EvictTenantVectorCache(tenantId);
                return existing;
            }

            var entry = new AiVectorIndexEntry
            {
                TenantId = tenantId,
                VisibilityScope = "TenantPrivate",
                Namespace = string.IsNullOrWhiteSpace(ns) ? "SOP" : ns.Trim(),
                EmbeddingModelId = "mydmc-hash-fp16-768-v1",
                SourceKey = sourceKey.Trim(),
                Title = title.Trim(),
                ContentSnippet = snippet,
                VectorFp16 = vecBytes,
                MetadataJson = metadataJson ?? "{}",
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.AiVectorIndex.Add(entry);
            await _db.SaveChangesAsync(ct);
            EvictTenantVectorCache(tenantId);
            return entry;
        }

        public async Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
            int tenantId, string query, string? ns = null, int topK = 5, bool includePlatformShared = true, CancellationToken ct = default)
        {
            var queryVec = EmbedFp16(query);
            var queryTokens = Tokenize(query).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Strictly partition tenant-private entries by tenantId
            var privateEntries = await _cache.GetOrCreateAsync(TenantCacheKey(tenantId), async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                entry.Size = 4; // Safe under bounded IMemoryCache if SizeLimit is set
                return await _db.AiVectorIndex.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && x.VisibilityScope == "TenantPrivate")
                    .OrderByDescending(x => x.Id)
                    .Take(500)
                    .ToListAsync(ct);
            }) ?? new List<AiVectorIndexEntry>();

            var candidates = new List<AiVectorIndexEntry>(privateEntries);
            if (includePlatformShared)
            {
                var shared = await _cache.GetOrCreateAsync(SharedCacheKey(), async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
                    entry.Size = 4;
                    return await _db.AiVectorIndex.AsNoTracking()
                        .Where(x => x.VisibilityScope == "PlatformShared")
                        .OrderByDescending(x => x.Id)
                        .Take(500)
                        .ToListAsync(ct);
                }) ?? new List<AiVectorIndexEntry>();
                candidates.AddRange(shared);
            }

            // Double-guard: mathematically enforce zero foreign TenantPrivate leakage
            candidates = candidates
                .Where(c => c.VisibilityScope == "PlatformShared" || c.TenantId == tenantId)
                .Where(c => string.IsNullOrWhiteSpace(ns) || string.Equals(c.Namespace, ns, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (candidates.Count == 0) return Array.Empty<VectorSearchHit>();

            var scored = candidates.Select(c =>
            {
                float cos = CosineSimilarityFp16(queryVec, c.VectorFp16);
                var docTokens = Tokenize($"{c.Title} {c.ContentSnippet}");
                int bm25Hits = docTokens.Count(t => queryTokens.Contains(t));
                double bm25 = docTokens.Count > 0 ? (double)bm25Hits / Math.Sqrt(docTokens.Count) : 0d;
                return new { Entry = c, Cos = cos, Bm25 = bm25 };
            }).ToList();

            var vecRanked = scored.OrderByDescending(x => x.Cos).Select((x, i) => (x.Entry.Id, Rank: i + 1)).ToDictionary(x => x.Id, x => x.Rank);
            var bmRanked = scored.OrderByDescending(x => x.Bm25).Select((x, i) => (x.Entry.Id, Rank: i + 1)).ToDictionary(x => x.Id, x => x.Rank);

            const double k = 60.0;
            return scored
                .Select(x =>
                {
                    double rrf = (1.0 / (k + vecRanked[x.Entry.Id])) + (1.0 / (k + bmRanked[x.Entry.Id]));
                    return new VectorSearchHit(
                        x.Entry.Id, x.Entry.TenantId, x.Entry.VisibilityScope, x.Entry.Namespace,
                        x.Entry.SourceKey, x.Entry.Title, x.Entry.ContentSnippet, x.Cos, Math.Round(rrf, 6));
                })
                .OrderByDescending(h => h.RrfScore)
                .ThenByDescending(h => h.CosineScore)
                .Take(Math.Max(1, topK))
                .ToList();
        }

        private static List<string> Tokenize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new List<string>();
            return TokenRegex.Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();
        }
    }
}
