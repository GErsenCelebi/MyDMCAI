using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services
{
    public class ExcelSchemaResolverService : IExcelSchemaResolverService
    {
        private const string DistributedSchemaCacheKey = "uno:excel:schema:definitions:v1";
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ExcelSchemaResolverService> _logger;
        private readonly IDistributedCache? _distributedCache;
        private readonly SemaphoreSlim _cacheLock = new(1, 1);
        private List<ExcelFieldDefinition>? _cachedDefinitions;
        private DateTime _lastCacheRefresh = DateTime.MinValue;
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

        public ExcelSchemaResolverService(
            IServiceScopeFactory scopeFactory,
            ILogger<ExcelSchemaResolverService> logger,
            IDistributedCache? distributedCache = null)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _distributedCache = distributedCache;
        }

        private static string FoldCharacters(string input)
        {
            var pre = new StringBuilder(input.Length);
            foreach (char ch in input)
            {
                switch (ch)
                {
                    case 'İ': case 'I': case 'ı': case 'i': case 'í': case 'Í': pre.Append('i'); break;
                    case 'Ğ': case 'ğ': pre.Append('g'); break;
                    case 'Ü': case 'ü': case 'ú': case 'Ú': case 'ů': case 'Ů': pre.Append('u'); break;
                    case 'Ş': case 'ş': case 'š': case 'Š': pre.Append('s'); break;
                    case 'Ö': case 'ö': case 'ó': case 'Ó': pre.Append('o'); break;
                    case 'Ç': case 'ç': case 'č': case 'Č': pre.Append('c'); break;
                    case 'é': case 'É': case 'è': case 'È': case 'ě': case 'Ě': pre.Append('e'); break;
                    case 'á': case 'Á': case 'ä': case 'Ä': pre.Append('a'); break;
                    case 'ý': case 'Ý': pre.Append('y'); break;
                    case 'ž': case 'Ž': pre.Append('z'); break;
                    case 'ř': case 'Ř': pre.Append('r'); break;
                    case 'ď': case 'Ď': pre.Append('d'); break;
                    case 'ť': case 'Ť': pre.Append('t'); break;
                    case 'ň': case 'Ň': pre.Append('n'); break;
                    case 'ß': pre.Append("ss"); break;
                    default:
                        pre.Append(char.ToLowerInvariant(ch));
                        break;
                }
            }

            var decomposed = pre.ToString().Normalize(NormalizationForm.FormD);
            var clean = new StringBuilder(decomposed.Length);
            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                {
                    clean.Append(ch);
                }
            }
            return clean.ToString();
        }

        public string NormalizeHeader(string? header)
        {
            if (string.IsNullOrWhiteSpace(header)) return string.Empty;

            var folded = FoldCharacters(header.Trim());
            var sb = new StringBuilder(folded.Length);
            foreach (char ch in folded)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        public string NormalizeValueToken(string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue)) return string.Empty;

            string trimmed = rawValue.Trim();
            // If purely symbolic (e.g. "✓", "☑", "-", "+", "€", "$", "₺", "£"), preserve exact symbol
            if (!trimmed.Any(char.IsLetterOrDigit))
            {
                return trimmed;
            }

            var folded = FoldCharacters(trimmed);
            var sb = new StringBuilder(folded.Length);
            for (int i = 0; i < folded.Length; i++)
            {
                char ch = folded[i];
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                }
                else if (ch == '+' || ch == '€' || ch == '$' || ch == '₺' || ch == '£' || ch == '✓' || ch == '✔' || ch == '☑' || ch == '☐')
                {
                    sb.Append(ch);
                }
                else if (ch == '-')
                {
                    // Preserve hyphen between digits (e.g. "0-2", "2-11"), strip between letters (e.g. "Twin-Bed" -> "twinbed")
                    bool prevDigit = sb.Length > 0 && char.IsDigit(sb[sb.Length - 1]);
                    bool nextDigit = (i + 1 < folded.Length) && char.IsDigit(folded[i + 1]);
                    if (prevDigit && nextDigit)
                    {
                        sb.Append('-');
                    }
                }
            }
            return sb.ToString();
        }

        private List<string> ExtractWordTokens(string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue)) return new List<string>();
            var folded = FoldCharacters(rawValue.Trim());
            var tokens = new List<string>();
            var cur = new StringBuilder();
            foreach (char ch in folded)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    cur.Append(ch);
                }
                else
                {
                    if (cur.Length > 0)
                    {
                        tokens.Add(cur.ToString());
                        cur.Clear();
                    }
                }
            }
            if (cur.Length > 0) tokens.Add(cur.ToString());
            return tokens;
        }

        private async Task<List<ExcelFieldDefinition>> GetCachedDefinitionsAsync(bool forceReload = false)
        {
            if (!forceReload && _cachedDefinitions != null && (DateTime.UtcNow - _lastCacheRefresh) < CacheTtl)
            {
                return _cachedDefinitions;
            }

            await _cacheLock.WaitAsync();
            try
            {
                if (!forceReload && _cachedDefinitions != null && (DateTime.UtcNow - _lastCacheRefresh) < CacheTtl)
                {
                    return _cachedDefinitions;
                }

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

                await EnsureTaxonomySeededInternalAsync(db);

                _cachedDefinitions = await db.ExcelFieldDefinitions
                    .Include(d => d.Tags)
                    .Include(d => d.AllowedValues.OrderBy(av => av.SortOrder))
                        .ThenInclude(av => av.ValueTags)
                    .AsNoTracking()
                    .ToListAsync();

                _lastCacheRefresh = DateTime.UtcNow;

                if (forceReload && _distributedCache != null)
                {
                    try
                    {
                        await _distributedCache.RemoveAsync(DistributedSchemaCacheKey);
                    }
                    catch
                    {
                        // Non-fatal cache invalidation
                    }
                }

                return _cachedDefinitions;
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private List<ExcelFieldDefinition> GetCachedDefinitionsSync()
        {
            if (_cachedDefinitions != null && (DateTime.UtcNow - _lastCacheRefresh) < CacheTtl)
            {
                return _cachedDefinitions;
            }
            return GetCachedDefinitionsAsync().GetAwaiter().GetResult();
        }

        public async Task<Dictionary<string, int>> ResolveColumnMappingsAsync(
            IEnumerable<string> headers,
            string entityScope = "Passenger",
            double minimumConfidence = 0.80)
        {
            var analysis = await AnalyzeHeadersAsync(headers, entityScope);
            var mappings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var match in analysis.Matches.OrderByDescending(m => m.Confidence))
            {
                if (match.Confidence >= minimumConfidence && !mappings.ContainsKey(match.TargetFieldKey))
                {
                    mappings[match.TargetFieldKey] = match.ColumnIndex;
                }
            }

            return mappings;
        }

        public async Task<HeaderAnalysisReport> AnalyzeHeadersAsync(
            IEnumerable<string> headers,
            string entityScope = "Passenger")
        {
            var definitions = await GetCachedDefinitionsAsync();
            var scopeDefs = definitions
                .Where(d => string.Equals(d.EntityScope, entityScope, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var report = new HeaderAnalysisReport();
            var headerList = headers.ToList();

            for (int colIdx = 0; colIdx < headerList.Count; colIdx++)
            {
                string rawHeader = headerList[colIdx];
                int colNumber = colIdx + 1;
                string normHeader = NormalizeHeader(rawHeader);

                if (string.IsNullOrWhiteSpace(normHeader)) continue;

                SchemaMatchResult? bestMatch = null;

                foreach (var def in scopeDefs)
                {
                    if (!string.IsNullOrWhiteSpace(def.ExclusionTokens))
                    {
                        var exclusions = def.ExclusionTokens
                            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Select(NormalizeHeader)
                            .Where(e => !string.IsNullOrEmpty(e));

                        bool isExcluded = false;
                        foreach (var ex in exclusions)
                        {
                            if (ex == "ad")
                            {
                                if ((normHeader == "ad" || normHeader == "adi" || normHeader.StartsWith("ad")) && !normHeader.Contains("soyad"))
                                {
                                    isExcluded = true;
                                    break;
                                }
                            }
                            else if (normHeader.Contains(ex))
                            {
                                isExcluded = true;
                                break;
                            }
                        }
                        if (isExcluded) continue;
                    }

                    // Tier 1: Exact Tag Match
                    var exactTag = def.Tags.FirstOrDefault(t =>
                        string.Equals(t.NormalizedTag, normHeader, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(t.Tag.Trim(), rawHeader.Trim(), StringComparison.OrdinalIgnoreCase));

                    if (exactTag != null)
                    {
                        var match = new SchemaMatchResult
                        {
                            TargetFieldKey = def.FieldKey,
                            DisplayName = def.DisplayName,
                            EntityScope = def.EntityScope,
                            MatchedHeader = rawHeader,
                            ColumnIndex = colNumber,
                            Confidence = 1.0 * (double)exactTag.ConfidenceWeight,
                            MatchTier = "Tier1_Exact"
                        };

                        if (bestMatch == null || match.Confidence > bestMatch.Confidence)
                        {
                            bestMatch = match;
                        }
                        continue;
                    }

                    // Tier 2: Substring & Token Match
                    foreach (var tag in def.Tags)
                    {
                        string nTag = tag.NormalizedTag;
                        if (string.IsNullOrEmpty(nTag) || nTag.Length < 3) continue;

                        if (normHeader.Contains(nTag) || nTag.Contains(normHeader))
                        {
                            double lengthRatio = (double)Math.Min(normHeader.Length, nTag.Length) / Math.Max(normHeader.Length, nTag.Length);
                            double conf = 0.90 + (0.05 * lengthRatio);

                            var match = new SchemaMatchResult
                            {
                                TargetFieldKey = def.FieldKey,
                                DisplayName = def.DisplayName,
                                EntityScope = def.EntityScope,
                                MatchedHeader = rawHeader,
                                ColumnIndex = colNumber,
                                Confidence = Math.Min(conf, 0.95),
                                MatchTier = "Tier2_Normalized"
                            };

                            if (bestMatch == null || match.Confidence > bestMatch.Confidence)
                            {
                                bestMatch = match;
                            }
                        }
                    }

                    // Tier 3: Guarded Levenshtein Distance
                    foreach (var tag in def.Tags)
                    {
                        string nTag = tag.NormalizedTag;
                        if (string.IsNullOrEmpty(nTag) || nTag.Length < 4) continue;
                        if (Math.Abs(normHeader.Length - nTag.Length) > 3) continue;

                        int dist = ComputeLevenshtein(normHeader, nTag);
                        int maxLen = Math.Max(normHeader.Length, nTag.Length);
                        double sim = 1.0 - ((double)dist / maxLen);

                        if (sim >= 0.82)
                        {
                            var match = new SchemaMatchResult
                            {
                                TargetFieldKey = def.FieldKey,
                                DisplayName = def.DisplayName,
                                EntityScope = def.EntityScope,
                                MatchedHeader = rawHeader,
                                ColumnIndex = colNumber,
                                Confidence = Math.Round(sim * 0.94, 2),
                                MatchTier = "Tier3_Fuzzy"
                            };

                            if (bestMatch == null || match.Confidence > bestMatch.Confidence)
                            {
                                bestMatch = match;
                            }
                        }
                    }
                }

                if (bestMatch != null && bestMatch.Confidence >= 0.75)
                {
                    report.Matches.Add(bestMatch);
                }
                else
                {
                    report.UnmappedHeaders.Add(rawHeader);
                }
            }

            foreach (var reqDef in scopeDefs.Where(d => d.IsRequired))
            {
                if (!report.Matches.Any(m => m.TargetFieldKey.Equals(reqDef.FieldKey, StringComparison.OrdinalIgnoreCase)))
                {
                    report.MissingRequiredFields.Add(reqDef.DisplayName);
                }
            }

            return report;
        }

        // =====================================================================
        // FIELD VALUE TAGGING & CANONICAL VALUE RESOLUTION ENGINE
        // =====================================================================

        public async Task<ValueMatchResult> ResolveCellValueAsync(
            string entityScope,
            string fieldKey,
            string? rawValue,
            double minimumConfidence = 0.80)
        {
            var definitions = await GetCachedDefinitionsAsync();
            return ResolveValueFromDefinitions(definitions, entityScope, fieldKey, rawValue, minimumConfidence);
        }

        public string? TryResolveCanonicalValue(
            string entityScope,
            string fieldKey,
            string? rawValue,
            double minimumConfidence = 0.80)
        {
            if (string.IsNullOrWhiteSpace(rawValue)) return null;
            var definitions = GetCachedDefinitionsSync();
            var res = ResolveValueFromDefinitions(definitions, entityScope, fieldKey, rawValue, minimumConfidence);
            return res.IsMatched ? res.CanonicalValue : null;
        }

        public async Task<List<ValueMatchResult>> TestValueMappingsAsync(
            string entityScope,
            string fieldKey,
            IEnumerable<string> rawValues,
            double minimumConfidence = 0.80)
        {
            var definitions = await GetCachedDefinitionsAsync();
            var list = new List<ValueMatchResult>();
            foreach (var rv in rawValues)
            {
                list.Add(ResolveValueFromDefinitions(definitions, entityScope, fieldKey, rv, minimumConfidence));
            }
            return list;
        }

        private ValueMatchResult ResolveValueFromDefinitions(
            List<ExcelFieldDefinition> definitions,
            string entityScope,
            string fieldKey,
            string? rawValue,
            double minimumConfidence)
        {
            var unmapped = new ValueMatchResult
            {
                EntityScope = entityScope,
                FieldKey = fieldKey,
                RawValue = rawValue ?? string.Empty,
                IsMatched = false,
                MatchTier = "Unmapped",
                Confidence = 0
            };

            if (string.IsNullOrWhiteSpace(rawValue)) return unmapped;

            var def = definitions.FirstOrDefault(d =>
                string.Equals(d.EntityScope, entityScope, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.FieldKey, fieldKey, StringComparison.OrdinalIgnoreCase));

            if (def == null || def.AllowedValues.Count == 0) return unmapped;

            string trimmedRaw = rawValue.Trim();
            string normVal = NormalizeValueToken(trimmedRaw);
            if (string.IsNullOrEmpty(normVal)) return unmapped;

            var wordTokens = ExtractWordTokens(trimmedRaw);
            var activeAllowed = def.AllowedValues
                .Where(av => av.IsActive)
                .OrderByDescending(av => av.Priority)
                .ThenBy(av => av.SortOrder)
                .ToList();

            // Helper to check AllowedValue-level exclusion tokens (e.g. Male excludes "female,bayan,kadin,mrs")
            bool IsExcludedForValue(ExcelFieldAllowedValue av)
            {
                if (string.IsNullOrWhiteSpace(av.ExclusionTokens)) return false;
                var exList = av.ExclusionTokens
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(NormalizeValueToken)
                    .Where(x => !string.IsNullOrEmpty(x));

                foreach (var ex in exList)
                {
                    if (wordTokens.Contains(ex) || normVal == ex || (ex.Length >= 4 && normVal.Contains(ex)))
                    {
                        return true;
                    }
                }
                return false;
            }

            // TIER 1: Exact Canonical or Tag Match (supports 1-char codes like "C", "M", "F", "✓", "-", "2+1")
            foreach (var av in activeAllowed)
            {
                string normCanonical = NormalizeValueToken(av.CanonicalValue);
                if (string.Equals(av.CanonicalValue, trimmedRaw, StringComparison.OrdinalIgnoreCase) ||
                    normCanonical == normVal)
                {
                    return new ValueMatchResult
                    {
                        EntityScope = def.EntityScope,
                        FieldKey = def.FieldKey,
                        RawValue = trimmedRaw,
                        CanonicalValue = av.CanonicalValue,
                        DisplayLabel = av.DisplayLabel,
                        MatchedTag = av.CanonicalValue,
                        Confidence = 1.0,
                        MatchTier = "Tier1_Exact",
                        IsMatched = true
                    };
                }

                var exactTag = av.ValueTags.FirstOrDefault(vt =>
                    string.Equals(vt.Tag, trimmedRaw, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(vt.NormalizedTag, normVal, StringComparison.OrdinalIgnoreCase));

                if (exactTag != null)
                {
                    return new ValueMatchResult
                    {
                        EntityScope = def.EntityScope,
                        FieldKey = def.FieldKey,
                        RawValue = trimmedRaw,
                        CanonicalValue = av.CanonicalValue,
                        DisplayLabel = av.DisplayLabel,
                        MatchedTag = exactTag.Tag,
                        Confidence = 1.0 * (double)exactTag.ConfidenceWeight,
                        MatchTier = "Tier1_Exact",
                        IsMatched = true
                    };
                }
            }

            // TIER 2: Word-Boundary Token & Compound Phrase Match (skips ExactOnly / short <= 2 char tags!)
            ValueMatchResult? bestTier2 = null;
            int bestTier2Priority = int.MinValue;

            foreach (var av in activeAllowed)
            {
                if (IsExcludedForValue(av)) continue;

                foreach (var vt in av.ValueTags)
                {
                    if (vt.ExactOnly || string.IsNullOrEmpty(vt.NormalizedTag) || vt.NormalizedTag.Length < 3)
                        continue;

                    string nTag = vt.NormalizedTag;
                    bool tokenHit = wordTokens.Any(wt => wt == nTag);
                    bool phraseHit = !tokenHit && nTag.Length >= 4 && normVal.Length >= 4 && normVal.Contains(nTag);

                    if (tokenHit || phraseHit)
                    {
                        double conf = tokenHit ? 0.94 : 0.91;
                        conf *= (double)vt.ConfidenceWeight;

                        if (bestTier2 == null ||
                            av.Priority > bestTier2Priority ||
                            (av.Priority == bestTier2Priority && conf > bestTier2.Confidence))
                        {
                            bestTier2Priority = av.Priority;
                            bestTier2 = new ValueMatchResult
                            {
                                EntityScope = def.EntityScope,
                                FieldKey = def.FieldKey,
                                RawValue = trimmedRaw,
                                CanonicalValue = av.CanonicalValue,
                                DisplayLabel = av.DisplayLabel,
                                MatchedTag = vt.Tag,
                                Confidence = Math.Round(conf, 2),
                                MatchTier = "Tier2_Token",
                                IsMatched = conf >= minimumConfidence
                            };
                        }
                    }
                }
            }

            if (bestTier2 != null && bestTier2.Confidence >= minimumConfidence)
            {
                return bestTier2;
            }

            // TIER 3: Guarded Levenshtein Distance for Typos (e.g., "Chldren" -> "Children", "Fmale" -> "Female")
            ValueMatchResult? bestTier3 = null;
            foreach (var av in activeAllowed)
            {
                if (IsExcludedForValue(av)) continue;

                foreach (var vt in av.ValueTags)
                {
                    if (vt.ExactOnly || string.IsNullOrEmpty(vt.NormalizedTag) || vt.NormalizedTag.Length < 4 || normVal.Length < 4)
                        continue;

                    string nTag = vt.NormalizedTag;
                    if (Math.Abs(normVal.Length - nTag.Length) > 2) continue;

                    int dist = ComputeLevenshtein(normVal, nTag);
                    int maxLen = Math.Max(normVal.Length, nTag.Length);
                    double sim = 1.0 - ((double)dist / maxLen);

                    if (sim >= 0.80)
                    {
                        double conf = Math.Round(sim * 0.96 * (double)vt.ConfidenceWeight, 2);
                        if (conf >= minimumConfidence && (bestTier3 == null || conf > bestTier3.Confidence))
                        {
                            bestTier3 = new ValueMatchResult
                            {
                                EntityScope = def.EntityScope,
                                FieldKey = def.FieldKey,
                                RawValue = trimmedRaw,
                                CanonicalValue = av.CanonicalValue,
                                DisplayLabel = av.DisplayLabel,
                                MatchedTag = vt.Tag,
                                Confidence = conf,
                                MatchTier = "Tier3_Fuzzy",
                                IsMatched = true
                            };
                        }
                    }
                }
            }

            return bestTier3 ?? unmapped;
        }

        public async Task<List<ExcelFieldAllowedValue>> GetAllowedValuesWithTagsAsync(string entityScope, string fieldKey)
        {
            var defs = await GetCachedDefinitionsAsync();
            var def = defs.FirstOrDefault(d =>
                string.Equals(d.EntityScope, entityScope, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.FieldKey, fieldKey, StringComparison.OrdinalIgnoreCase));

            return def?.AllowedValues ?? new List<ExcelFieldAllowedValue>();
        }

        public async Task<ExcelFieldValueTag?> AddValueTagAsync(
            int allowedValueId,
            string tag,
            bool? exactOnly = null,
            string source = "AdminConfigured")
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var av = await db.ExcelFieldAllowedValues.FindAsync(allowedValueId);
            if (av == null) return null;

            string norm = NormalizeValueToken(tag);
            if (string.IsNullOrEmpty(norm)) return null;

            var existing = await db.ExcelFieldValueTags
                .FirstOrDefaultAsync(vt => vt.AllowedValueId == allowedValueId && vt.NormalizedTag == norm);
            if (existing != null) return existing;

            bool isShortOrSymbol = exactOnly ?? (norm.Length <= 2 || !norm.Any(char.IsLetterOrDigit));

            var entity = new ExcelFieldValueTag
            {
                AllowedValueId = allowedValueId,
                Tag = tag.Trim(),
                NormalizedTag = norm,
                ExactOnly = isShortOrSymbol,
                Source = source,
                HitCount = 0,
                ConfidenceWeight = 1.0m,
                CreatedAt = DateTime.UtcNow
            };

            db.ExcelFieldValueTags.Add(entity);
            await db.SaveChangesAsync();
            await GetCachedDefinitionsAsync(forceReload: true);
            return entity;
        }

        public async Task<bool> LearnValueTagAsync(
            string entityScope,
            string fieldKey,
            string canonicalValue,
            string newTag,
            string source = "AiLearned")
        {
            if (string.IsNullOrWhiteSpace(newTag) || string.IsNullOrWhiteSpace(canonicalValue))
                return false;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var def = await db.ExcelFieldDefinitions
                .Include(d => d.AllowedValues)
                    .ThenInclude(av => av.ValueTags)
                .FirstOrDefaultAsync(d => d.EntityScope == entityScope && d.FieldKey == fieldKey);

            if (def == null) return false;

            var av = def.AllowedValues.FirstOrDefault(v =>
                string.Equals(v.CanonicalValue, canonicalValue, StringComparison.OrdinalIgnoreCase));
            if (av == null) return false;

            string norm = NormalizeValueToken(newTag);
            if (string.IsNullOrEmpty(norm)) return false;

            var existing = av.ValueTags.FirstOrDefault(vt => vt.NormalizedTag == norm);
            if (existing != null)
            {
                existing.HitCount++;
                await db.SaveChangesAsync();
                return true;
            }

            db.ExcelFieldValueTags.Add(new ExcelFieldValueTag
            {
                AllowedValueId = av.Id,
                Tag = newTag.Trim(),
                NormalizedTag = norm,
                ExactOnly = norm.Length <= 2 || !norm.Any(char.IsLetterOrDigit),
                Source = source,
                HitCount = 1,
                ConfidenceWeight = 1.0m,
                CreatedAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync();
            await GetCachedDefinitionsAsync(forceReload: true);
            _logger.LogInformation("[ExcelSchemaResolver] Learned value tag '{Tag}' -> '{Canonical}' for {Scope}.{Field}", newTag, av.CanonicalValue, entityScope, fieldKey);
            return true;
        }

        public async Task<bool> DeleteValueTagAsync(int valueTagId)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var vt = await db.ExcelFieldValueTags.FindAsync(valueTagId);
            if (vt == null) return false;

            db.ExcelFieldValueTags.Remove(vt);
            await db.SaveChangesAsync();
            await GetCachedDefinitionsAsync(forceReload: true);
            return true;
        }

        // =====================================================================
        // HEADER TAG LEARNING & CRUD
        // =====================================================================

        public async Task<bool> LearnTagAsync(
            string targetFieldKey,
            string newTag,
            string entityScope = "Passenger",
            string source = "AiLearned")
        {
            if (string.IsNullOrWhiteSpace(newTag)) return false;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var def = await db.ExcelFieldDefinitions
                .Include(d => d.Tags)
                .FirstOrDefaultAsync(d =>
                    d.EntityScope == entityScope &&
                    d.FieldKey == targetFieldKey);

            if (def == null) return false;

            string normTag = NormalizeHeader(newTag);
            var existing = def.Tags.FirstOrDefault(t => t.NormalizedTag == normTag);
            if (existing != null)
            {
                existing.HitCount++;
                await db.SaveChangesAsync();
                return true;
            }

            db.ExcelFieldTags.Add(new ExcelFieldTag
            {
                FieldDefinitionId = def.Id,
                Tag = newTag.Trim(),
                NormalizedTag = normTag,
                Source = source,
                HitCount = 1,
                ConfidenceWeight = 1.0m,
                CreatedAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync();
            await GetCachedDefinitionsAsync(forceReload: true);
            _logger.LogInformation("[ExcelSchemaResolver] Learned new header tag '{Tag}' for field '{FieldKey}' in scope '{Scope}'", newTag, targetFieldKey, entityScope);
            return true;
        }

        public async Task<List<ExcelFieldDefinition>> GetDefinitionsWithTagsAsync(string? entityScope = null)
        {
            var defs = await GetCachedDefinitionsAsync();
            if (string.IsNullOrWhiteSpace(entityScope)) return defs;

            return defs.Where(d => string.Equals(d.EntityScope, entityScope, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public async Task<ExcelFieldTag?> AddTagAsync(int definitionId, string tag, string source = "AdminConfigured")
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var def = await db.ExcelFieldDefinitions.FindAsync(definitionId);
            if (def == null) return null;

            string norm = NormalizeHeader(tag);
            var existing = await db.ExcelFieldTags
                .FirstOrDefaultAsync(t => t.FieldDefinitionId == definitionId && t.NormalizedTag == norm);

            if (existing != null) return existing;

            var newEntity = new ExcelFieldTag
            {
                FieldDefinitionId = definitionId,
                Tag = tag.Trim(),
                NormalizedTag = norm,
                Source = source,
                HitCount = 0,
                ConfidenceWeight = 1.0m,
                CreatedAt = DateTime.UtcNow
            };

            db.ExcelFieldTags.Add(newEntity);
            await db.SaveChangesAsync();

            await GetCachedDefinitionsAsync(forceReload: true);
            return newEntity;
        }

        public async Task<bool> DeleteTagAsync(int tagId)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();

            var tag = await db.ExcelFieldTags.FindAsync(tagId);
            if (tag == null) return false;

            db.ExcelFieldTags.Remove(tag);
            await db.SaveChangesAsync();

            await GetCachedDefinitionsAsync(forceReload: true);
            return true;
        }

        // =====================================================================
        // IDEMPOTENT TAXONOMY & VALUE TAG SEEDING (GROUPS A, B, AND C)
        // =====================================================================

        public async Task EnsureTaxonomySeededAsync()
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
            await EnsureTaxonomySeededInternalAsync(db);
        }

        private async Task EnsureTaxonomySeededInternalAsync(MyDmcDbContext db)
        {
            var existingDefs = await db.ExcelFieldDefinitions
                .Include(d => d.Tags)
                .Include(d => d.AllowedValues)
                    .ThenInclude(av => av.ValueTags)
                .ToListAsync();

            var seedCatalog = GetInitialTaxonomySeed();
            bool anyChanges = false;

            foreach (var seedDef in seedCatalog)
            {
                var dbDef = existingDefs.FirstOrDefault(d =>
                    string.Equals(d.EntityScope, seedDef.EntityScope, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(d.FieldKey, seedDef.FieldKey, StringComparison.OrdinalIgnoreCase));

                if (dbDef == null)
                {
                    db.ExcelFieldDefinitions.Add(seedDef);
                    anyChanges = true;
                    continue;
                }

                // Incrementally add any missing header tags
                var existingHeaderNorms = dbDef.Tags
                    .Select(t => t.NormalizedTag)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var seedTag in seedDef.Tags)
                {
                    if (!existingHeaderNorms.Contains(seedTag.NormalizedTag))
                    {
                        seedTag.FieldDefinitionId = dbDef.Id;
                        db.ExcelFieldTags.Add(seedTag);
                        existingHeaderNorms.Add(seedTag.NormalizedTag);
                        anyChanges = true;
                    }
                }

                // Incrementally add any missing AllowedValues & ValueTags
                foreach (var seedAv in seedDef.AllowedValues)
                {
                    var dbAv = dbDef.AllowedValues.FirstOrDefault(av =>
                        string.Equals(av.CanonicalValue, seedAv.CanonicalValue, StringComparison.OrdinalIgnoreCase));

                    if (dbAv == null)
                    {
                        seedAv.FieldDefinitionId = dbDef.Id;
                        db.ExcelFieldAllowedValues.Add(seedAv);
                        anyChanges = true;
                    }
                    else
                    {
                        var existingValNorms = dbAv.ValueTags
                            .Select(vt => vt.NormalizedTag)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);

                        foreach (var seedVt in seedAv.ValueTags)
                        {
                            if (!existingValNorms.Contains(seedVt.NormalizedTag))
                            {
                                seedVt.AllowedValueId = dbAv.Id;
                                db.ExcelFieldValueTags.Add(seedVt);
                                existingValNorms.Add(seedVt.NormalizedTag);
                                anyChanges = true;
                            }
                        }
                    }
                }
            }

            if (anyChanges)
            {
                await db.SaveChangesAsync();
                _logger.LogInformation("[ExcelSchemaResolver] Synchronized Excel field & value taxonomy across Groups A, B, and C.");
            }
        }

        private static List<ExcelFieldDefinition> GetInitialTaxonomySeed()
        {
            var resolver = new ExcelSchemaResolverService(null!, null!);
            var list = new List<ExcelFieldDefinition>();

            void AddHeaderTags(ExcelFieldDefinition def, params string[] tags)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in tags)
                {
                    string norm = resolver.NormalizeHeader(t);
                    if (string.IsNullOrEmpty(norm) || !seen.Add(norm)) continue;
                    def.Tags.Add(new ExcelFieldTag
                    {
                        Tag = t,
                        NormalizedTag = norm,
                        Source = "SystemSeed",
                        HitCount = 0,
                        ConfidenceWeight = 1.0m,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            void AddAllowedVal(
                ExcelFieldDefinition def,
                string canonical,
                string label,
                int sortOrder,
                int priority,
                string? exclusions,
                params string[] valueTags)
            {
                var av = new ExcelFieldAllowedValue
                {
                    CanonicalValue = canonical,
                    DisplayLabel = label,
                    SortOrder = sortOrder,
                    Priority = priority,
                    ExclusionTokens = exclusions,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var vt in valueTags)
                {
                    string norm = resolver.NormalizeValueToken(vt);
                    if (string.IsNullOrEmpty(norm) || !seen.Add(norm)) continue;
                    av.ValueTags.Add(new ExcelFieldValueTag
                    {
                        Tag = vt,
                        NormalizedTag = norm,
                        ExactOnly = norm.Length <= 2 || !norm.Any(char.IsLetterOrDigit),
                        Source = "SystemSeed",
                        HitCount = 0,
                        ConfidenceWeight = 1.0m,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                def.AllowedValues.Add(av);
            }

            // =================================================================
            // GROUP A: PASSENGER / ROOMING MANIFEST FIELDS
            // =================================================================

            // A1. DateOfBirth
            var dob = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "DateOfBirth",
                DisplayName = "Date of Birth",
                DataType = "Date",
                IsRequired = false,
                DefaultPriority = 90,
                ExclusionTokens = "issue,expiry,verilis,bitis,gecerlilik,departure,arrival,donus,cikis"
            };
            AddHeaderTags(dob, "DateOfBirth", "BirthDay", "DogunGunu", "DogumGunu", "Dateof Birth", "Date of Birth", "Dogum tarihi", "Dogum", "DoB", "Geburtsdatum", "Datum narození", "D.O.B.", "Doğum Tarihi", "DogumTarihi", "Doğum Günü", "Dogum Tar.", "B-Day", "Birth Date");
            list.Add(dob);

            // A2. FirstName
            var fn = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "FirstName",
                DisplayName = "First Name",
                DataType = "String",
                IsRequired = true,
                DefaultPriority = 95,
                ExclusionTokens = "soyad,surname,family,nachname,prijmeni,room,type,hotel,pax type,otel,cinsiyet,gender,telefon,phone"
            };
            AddHeaderTags(fn, "Ad", "Adı", "First Name", "FirstName", "Given Name", "Vorname", "İsim", "Yolcu Adı", "Pax Name", "Name", "Yolcu Adi", "Firstname");
            list.Add(fn);

            // A3. LastName
            var ln = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "LastName",
                DisplayName = "Last Name",
                DataType = "String",
                IsRequired = true,
                DefaultPriority = 95,
                ExclusionTokens = "first name,firstname,given name,vorname,pax name,yolcu adi,room,hotel,type,cinsiyet"
            };
            AddHeaderTags(ln, "Soyad", "Soyadı", "Surname", "LastName", "Family Name", "Nachname", "Příjmení", "Yolcu Soyadı", "Yolcu Soyadi", "Lastname");
            list.Add(ln);

            // A4. PassportNumber
            var pass = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "PassportNumber",
                DisplayName = "Passport Number",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 85,
                ExclusionTokens = "issue,expiry,verilis,bitis,gecerlilik,type,tipi"
            };
            AddHeaderTags(pass, "PasportNo", "Passport", "Pasaport", "Belge No", "Reisepass", "Číslo pasu", "PassportNo", "Pasaport No", "Pasaport Numarası", "Passport Number", "Pass No", "PasaportNo", "Passport_No");
            list.Add(pass);

            // A5. PassportType (Enum with Value Tags)
            var passType = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "PassportType",
                DisplayName = "Passport Type",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = "no,number,numarasi,pax,room,oda"
            };
            AddHeaderTags(passType, "PassportType", "Passport Type", "Pasaport Tipi", "Pasaport Type", "Pasaport Türü", "Pass Type");
            AddAllowedVal(passType, "Regular", "Regular (Umuma Mahsus)", 1, 70, "hususi,yesil,special,gri,hizmet,service,diplomatik,diplomatic,siyah",
                "Regular", "Ordinary", "Normal", "Standard", "Personal", "Tourist", "P", "U", "Umuma Mahsus", "Umuma", "Bordo", "Bordo Pasaport", "Lacivert", "Reisepass", "Běžný");
            AddAllowedVal(passType, "Special", "Special (Hususi / Yeşil)", 2, 85, null,
                "Special", "Green", "Hususi", "Hususi Pasaport", "Yeşil", "Yesil", "Yeşil Pasaport", "S", "Zelený");
            AddAllowedVal(passType, "Service", "Service (Hizmet / Gri)", 3, 85, null,
                "Service", "Official", "Grey", "Gray", "Hizmet", "Hizmet Pasaportu", "Gri", "Gri Pasaport", "G", "Dienstpass", "Služební");
            AddAllowedVal(passType, "Diplomatic", "Diplomatic (Diplomatik / Siyah)", 4, 90, null,
                "Diplomatic", "Black", "Red", "Diplomatik", "Diplomatik Pasaport", "Siyah", "Siyah Pasaport", "D", "Diplomatenpass", "Diplomatický");
            list.Add(passType);

            // A6. RoomType (Enum with 5 Canonical Values including DBL+EB)
            var rt = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "RoomType",
                DisplayName = "Room Type",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = "pax,pass,pasaport,yolcu,adult,child,infant,bebek,cocuk,booking,ref"
            };
            AddHeaderTags(rt, "RoomType2", "Room Type", "Oda Tipi", "Zimmertyp", "Typ pokoje", "RoomType", "Oda", "Bed Type", "Yatak Tipi", "Room_Type", "OdaTipi");
            AddAllowedVal(rt, "DBL+EB", "DBL+EB (Double + Extra Bed)", 5, 100, "adult,infant",
                "DBL+EB", "DBL + EB", "DBL+EXT", "DBL+CHLD", "DBL + CHLD", "Double + Extra Bed", "Double + Child", "Double with Extra Bed", "2+1", "2+1 Chd", "İlave Yatak", "Ilave Yatak", "İlave Yataklı", "Extra Bed", "Rollaway", "DZ+Z");
            AddAllowedVal(rt, "Triple", "Triple (3 Pax)", 4, 90, "adult,child,children,infant,yetiskin,cocuk,bebek",
                "Triple", "TRP", "TRPL", "TR", "T", "3", "3 Pax", "Triple Room", "Triple Bed", "3 Beds", "Üç Kişilik", "Uc Kisilik", "3 Kişilik", "Dreibettzimmer", "Třílůžkový");
            AddAllowedVal(rt, "Twin", "Twin (2 Separate Beds)", 3, 85, "adult,child,children,infant,yetiskin,cocuk,bebek",
                "Twin", "TWN", "TW", "Twin Room", "Twin Bed", "Twin Beds", "2 Beds", "Two Beds", "Separate Beds", "İki Yatak", "İki Ayrı Yatak", "Ayrı Yatak", "Ayri Yatak", "Zweibettzimmer", "Oddělená lůžka");
            AddAllowedVal(rt, "Single", "Single (1 Pax)", 1, 80, "adult,child,children,infant,yetiskin,cocuk,bebek",
                "Single", "SGL", "SNG", "SNGL", "S", "1", "1 Pax", "Single Room", "Single Bed", "Solo", "Tek", "Tek Kişilik", "Tek Kisilik", "Tek Oda", "Einzelzimmer", "EZ", "Jednolůžkový");
            AddAllowedVal(rt, "Double", "Double (2 Pax)", 2, 70, "adult,child,children,infant,yetiskin,cocuk,bebek,extrabed,ilave",
                "Double", "DBL", "DB", "D", "2", "2 Pax", "Double Room", "Double Bed", "French", "French Bed", "King", "Queen", "Couple", "Çift", "Çift Kişilik", "Cift Kisilik", "Ebeveyn", "Doppelzimmer", "DZ", "Dvoulůžkový");
            list.Add(rt);

            // A7. NationalId
            var natId = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "NationalId",
                DisplayName = "National ID / TCKN",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = "passport,pasaport,tax,vergi"
            };
            AddHeaderTags(natId, "TCKN", "Kimlik No", "National ID", "Rodné číslo", "TC Kimlik", "ID No", "TC No", "KimlikNo", "TcKimlikNo");
            list.Add(natId);

            // A8. Address
            var addr = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "Address",
                DisplayName = "Address",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 70,
                ExclusionTokens = "email,e-mail"
            };
            AddHeaderTags(addr, "Adres", "Address", "Anschrift", "Adresa", "Yolcu Adres", "İkametgah", "Yolcu Adresi");
            list.Add(addr);

            // A9. Phone
            var ph = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "Phone",
                DisplayName = "Phone Number",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 75,
                ExclusionTokens = "fax"
            };
            AddHeaderTags(ph, "Telefon", "Phone", "Tel", "Mobile", "Cep", "Mobil", "GSM", "Handy", "Telefon No", "PhoneNumber", "Cep Telefonu");
            list.Add(ph);

            // A10. Gender (Enum with Value Tags)
            var gen = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "Gender",
                DisplayName = "Gender",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 75,
                ExclusionTokens = ""
            };
            AddHeaderTags(gen, "Cinsiyet", "Gender", "Sex", "Geschlecht", "Pohlaví", "Cinsiyeti");
            AddAllowedVal(gen, "Female", "Female", 2, 90, null,
                "Female", "F", "W", "Woman", "Women", "Girl", "Mrs", "Mrs.", "Ms", "Ms.", "Miss", "Kadın", "Kadin", "K", "Bayan", "Hanım", "Hanim", "Frau", "Fr", "Weiblich", "Žena", "Zena");
            AddAllowedVal(gen, "Male", "Male", 1, 85, "female,woman,women,girl,mrs,ms,miss,kadin,bayan,hanim,frau,weiblich,zena",
                "Male", "M", "Man", "Men", "Boy", "Mr", "Mr.", "Mstr", "Master", "Erkek", "E", "Bay", "Herr", "Hr", "Männlich", "Muž", "Muz");
            AddAllowedVal(gen, "Other", "Other", 3, 70, null,
                "Other", "X", "U", "Unknown", "Unspecified", "Diğer", "Diger", "Belirtilmemiş", "Divers");
            list.Add(gen);

            // A11. VisaNo
            var visa = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "VisaNo",
                DisplayName = "Visa Number",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 70,
                ExclusionTokens = ""
            };
            AddHeaderTags(visa, "Vizeno", "Visa", "Vize", "Visa No", "Vize No", "VisaNumber");
            list.Add(visa);

            // A12. BookingRef
            var bk = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "BookingRef",
                DisplayName = "Booking Reference / Room Allocation",
                DataType = "String",
                IsRequired = false,
                DefaultPriority = 75,
                ExclusionTokens = "room type,oda tipi,zimmertyp,bed type"
            };
            AddHeaderTags(bk, "Booking ref", "BookingRef", "Oda No", "Room No", "Room Number", "Rezervasyon No", "Room Assigned", "Room", "Booking Reference", "Oda Numarası");
            list.Add(bk);

            // A13. PaxType (Enum standardized 100% on Adult / Children / Infant)
            var pt = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "PaxType",
                DisplayName = "Passenger Category (Adult / Children / Infant)",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 70,
                ExclusionTokens = "room,oda,bed,zimmertyp,hotel,passport,pasaport"
            };
            AddHeaderTags(pt, "PaxType", "Pax Type", "Yolcu Tipi", "Adult/Child", "Kategori", "Pax Category");
            AddAllowedVal(pt, "Infant", "Infant (Under 2)", 3, 95, null,
                "Infant", "Infants", "INF", "IN", "I", "Baby", "Babies", "Toddler", "Bebek", "Beb", "B", "Säugling", "Kleinkind", "Kojenec", "Batole", "0-2", "0-1.99", "Free");
            AddAllowedVal(pt, "Children", "Children (2–11)", 2, 90, null,
                "Children", "Child", "Chld", "CHD", "CH", "C", "CNN", "Kid", "Kids", "Minor", "Çocuk", "Cocuk", "Çoc", "Coc", "Ç", "Yarım", "Half", "Kind", "Kinder", "K", "Dítě", "Děti", "2-11", "02-11");
            AddAllowedVal(pt, "Adult", "Adult (12+)", 1, 80, "child,children,chd,cocuk,infant,inf,bebek",
                "Adult", "Adults", "ADT", "AD", "A", "Yetişkin", "Yetiskin", "Yet", "Y", "Tam", "Full", "Erwachsene", "Erwachsener", "ERW", "Dospělý", "12+");
            list.Add(pt);

            // A14. StaffRole (Operational Non-Paying Staff Detection in Rooming Lists)
            var staffRole = new ExcelFieldDefinition
            {
                EntityScope = "Passenger",
                FieldKey = "StaffRole",
                DisplayName = "Operational Staff Role (Guide / Driver)",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 65,
                ExclusionTokens = ""
            };
            AddHeaderTags(staffRole, "StaffRole", "Role", "Görev", "Staff");
            AddAllowedVal(staffRole, "Guide", "Tour Guide", 1, 90, null,
                "Guide", "Tour Guide", "Tour Leader", "TL", "Rehber", "Tur Rehberi", "Kokartlı Rehber", "Reiseleiter", "Průvodce");
            AddAllowedVal(staffRole, "Driver", "Tour Driver / Captain", 2, 90, null,
                "Driver", "Bus Driver", "Captain", "Chauffeur", "2nd Driver", "Şoför", "Şöför", "Sofor", "Soför", "Kaptan", "Sürücü", "Fahrer", "Busfahrer", "Řidič");
            list.Add(staffRole);

            // =================================================================
            // GROUP B: HOTEL, TOUR & PROJECT OPERATIONAL FIELDS
            // =================================================================

            // B1. Hotel.PricingBasis
            var pricingBasis = new ExcelFieldDefinition
            {
                EntityScope = "Hotel",
                FieldKey = "PricingBasis",
                DisplayName = "Hotel Pricing Basis (Pax / Room)",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 85,
                ExclusionTokens = ""
            };
            AddHeaderTags(pricingBasis, "PricingBasis", "Pricing Basis", "Pricing Basis (Pax/Room)", "Basis", "Fiyat Bazı", "Fiyatlandırma");
            AddAllowedVal(pricingBasis, "Pax", "Per Pax / Night", 1, 85, "room,oda,zimmer,unit",
                "Pax", "Per Pax", "PP", "P.P.", "Person", "Per Person", "Pax/Night", "Kişi", "Kişi Başı", "Kisi Basi", "Pro Person");
            AddAllowedVal(pricingBasis, "Room", "Per Room / Night", 2, 85, "pax,person,kisi",
                "Room", "Per Room", "PR", "Unit", "Per Unit", "Room/Night", "Oda", "Oda Başı", "Oda Basi", "Pro Zimmer");
            list.Add(pricingBasis);

            // B2. Tour.TourStatus
            var tourStatus = new ExcelFieldDefinition
            {
                EntityScope = "Tour",
                FieldKey = "TourStatus",
                DisplayName = "Tour Lifecycle Status",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = ""
            };
            AddHeaderTags(tourStatus, "TourStatus", "Status", "Tour Status", "Durum", "Tur Durumu");
            AddAllowedVal(tourStatus, "Draft", "Draft", 1, 75, null,
                "Draft", "New", "Taslak", "Yeni", "Entwurf");
            AddAllowedVal(tourStatus, "Proposal", "Proposal", 2, 80, null,
                "Proposal", "Quote", "Quoted", "Pending", "Option", "Teklif", "Opsiyon", "Opsiyonlu", "Angebot");
            AddAllowedVal(tourStatus, "Confirmed", "Confirmed", 3, 85, "unconfirmed,cancel,iptal",
                "Confirmed", "Conf", "OK", "Definite", "Booked", "Kesin", "Onaylı", "Onaylandi", "Kesinleşti", "Bestätigt");
            AddAllowedVal(tourStatus, "In Progress", "In Progress", 4, 85, null,
                "In Progress", "Active", "Running", "On Tour", "Operasyonda", "Devam Ediyor", "Turda");
            AddAllowedVal(tourStatus, "Completed", "Completed", 5, 85, "incomplete",
                "Completed", "Done", "Finished", "Closed", "Tamamlandı", "Bitti", "Kapandı", "Abgeschlossen");
            AddAllowedVal(tourStatus, "Cancelled", "Cancelled", 6, 95, null,
                "Cancelled", "Canceled", "CNX", "CX", "Void", "İptal", "Iptal", "İptal Edildi", "Storniert");
            list.Add(tourStatus);

            // B3. Project.ProjectStatus
            var projStatus = new ExcelFieldDefinition
            {
                EntityScope = "Project",
                FieldKey = "ProjectStatus",
                DisplayName = "Project Lifecycle Status",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = ""
            };
            AddHeaderTags(projStatus, "ProjectStatus", "Status", "Project Status", "Proje Durumu", "Durum");
            AddAllowedVal(projStatus, "Draft", "Draft", 1, 75, null, "Draft", "New", "Taslak", "Yeni");
            AddAllowedVal(projStatus, "Planning", "Planning", 2, 80, null, "Planning", "Planned", "Prep", "Planlama", "Planlanıyor", "Hazırlık");
            AddAllowedVal(projStatus, "Active", "Active", 3, 85, "inactive", "Active", "Live", "Confirmed", "Aktif", "Devam Ediyor", "Onaylı");
            AddAllowedVal(projStatus, "On Hold", "On Hold", 4, 85, null, "On Hold", "Hold", "Paused", "Suspended", "Beklemede", "Askıda", "Durduruldu");
            AddAllowedVal(projStatus, "Completed", "Completed", 5, 85, "incomplete", "Completed", "Done", "Closed", "Tamamlandı", "Kapandı");
            AddAllowedVal(projStatus, "Cancelled", "Cancelled", 6, 95, null, "Cancelled", "Canceled", "CNX", "İptal", "Iptal");
            list.Add(projStatus);

            // B4. Project.Currency
            var currency = new ExcelFieldDefinition
            {
                EntityScope = "Project",
                FieldKey = "Currency",
                DisplayName = "Currency",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = ""
            };
            AddHeaderTags(currency, "Currency", "BaseCurrency", "Base Currency", "Para Birimi", "Döviz", "Kur");
            AddAllowedVal(currency, "EUR", "Euro (€)", 1, 90, null, "EUR", "€", "EU", "Euro", "Avro");
            AddAllowedVal(currency, "TRL", "Turkish Lira (₺)", 2, 90, null, "TRL", "TRY", "TL", "₺", "Türk Lirası", "Turk Lirasi", "Lira");
            AddAllowedVal(currency, "USD", "US Dollar ($)", 3, 90, null, "USD", "$", "US$", "Dollar", "Dolar", "ABD Doları");
            AddAllowedVal(currency, "CZK", "Czech Koruna (Kč)", 4, 90, null, "CZK", "Kč", "Kc", "Koruna", "Çek Korunası", "Cek Korunasi");
            AddAllowedVal(currency, "GBP", "British Pound (£)", 5, 90, null, "GBP", "£", "Pound", "Sterlin");
            AddAllowedVal(currency, "HUF", "Hungarian Forint (Ft)", 6, 90, null, "HUF", "Ft", "Forint", "Macar Forinti");
            list.Add(currency);

            // =================================================================
            // GROUP C: COMMERCIAL, EXCURSION SALES & BOOKING FIELDS
            // =================================================================

            // C1. Sales.BooleanFlag (Excursion Matrix Buy Cells, Child Checkboxes & BaseServices Flags)
            var boolFlag = new ExcelFieldDefinition
            {
                EntityScope = "Sales",
                FieldKey = "BooleanFlag",
                DisplayName = "Boolean / Checkmark Flag",
                DataType = "Boolean",
                IsRequired = false,
                DefaultPriority = 85,
                ExclusionTokens = ""
            };
            AddHeaderTags(boolFlag, "BooleanFlag", "Bought", "Selected", "Active", "Child", "Revenue", "Expense", "Other", "per/Pax");
            AddAllowedVal(boolFlag, "True", "True / Selected", 1, 90, "false,no,hayir,yok,haric,almadi,nein",
                "TRUE", "1", "Yes", "Y", "X", "✓", "✔", "☑", "Evet", "E", "Var", "Dahil", "Bought", "Aldı", "Aldi", "OK", "+", "Ja", "Ano");
            AddAllowedVal(boolFlag, "False", "False / Unselected", 2, 90, "true,yes,evet,var,dahil,aldi",
                "FALSE", "0", "No", "N", "-", "☐", "✗", "✘", "Hayır", "Hayir", "H", "Yok", "Hariç", "Haric", "Almadı", "Nein", "Ne");
            list.Add(boolFlag);

            // C2. Sales.PaymentMethod (Guide Excursion Sales Portal & Collections)
            var payMethod = new ExcelFieldDefinition
            {
                EntityScope = "Sales",
                FieldKey = "PaymentMethod",
                DisplayName = "Payment Method",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 85,
                ExclusionTokens = ""
            };
            AddHeaderTags(payMethod, "PaymentMethod", "Payment Method", "Payment", "Ödeme", "Ödeme Yöntemi", "Ödeme Tipi", "Tahsilat");
            AddAllowedVal(payMethod, "Cash EUR", "Cash EUR", 1, 85, "card,kart,pos,agency,acenta,office,ofis",
                "Cash EUR", "Cash", "Euro Cash", "EUR Cash", "Nakit", "Nakit EUR", "Nakit Euro", "Elden", "Bar", "Hotovost");
            AddAllowedVal(payMethod, "Credit Card", "Credit Card", 2, 90, null,
                "Credit Card", "Card", "CC", "POS", "Visa", "Mastercard", "Kredi Kartı", "Kredi Karti", "Kart", "Kreditkarte", "Karta");
            AddAllowedVal(payMethod, "Agency Office", "Agency Office", 3, 90, null,
                "Agency Office", "Agency", "Office", "Prepaid", "Invoice", "Bank Transfer", "Wire", "Acenta", "Ofis", "Merkez", "Ön Ödeme", "Fatura", "Havale", "EFT");
            list.Add(payMethod);

            // C3. Booking.BookingStatus
            var bookingStatus = new ExcelFieldDefinition
            {
                EntityScope = "Booking",
                FieldKey = "BookingStatus",
                DisplayName = "Booking Status",
                DataType = "Enum",
                IsRequired = false,
                DefaultPriority = 80,
                ExclusionTokens = ""
            };
            AddHeaderTags(bookingStatus, "BookingStatus", "Status", "Reservation Status", "Rezervasyon Durumu");
            AddAllowedVal(bookingStatus, "Confirmed", "Confirmed", 1, 85, "unconfirmed,cancel,iptal",
                "Confirmed", "Conf", "OK", "Booked", "Onaylı", "Kesin");
            AddAllowedVal(bookingStatus, "Pending", "Pending / On Request", 2, 85, null,
                "Pending", "Requested", "RQ", "On Request", "Option", "Beklemede", "Talep", "Opsiyon");
            AddAllowedVal(bookingStatus, "Cancelled", "Cancelled", 3, 95, null,
                "Cancelled", "Canceled", "CNX", "XX", "İptal", "Iptal");
            list.Add(bookingStatus);

            return list;
        }

        private static int ComputeLevenshtein(string s, string t)
        {
            int n = s.Length;
            int m = t.Length;
            int[,] d = new int[n + 1, m + 1];

            if (n == 0) return m;
            if (m == 0) return n;

            for (int i = 0; i <= n; d[i, 0] = i++) ;
            for (int j = 0; j <= m; d[0, j] = j++) ;

            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    int cost = (t[j - 1] == s[i - 1]) ? 0 : 1;
                    d[i, j] = Math.Min(
                        Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                        d[i - 1, j - 1] + cost);
                }
            }
            return d[n, m];
        }
    }
}
