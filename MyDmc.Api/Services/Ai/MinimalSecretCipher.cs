using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace MyDmc.Api.Services.Ai
{
    /// <summary>
    /// Minimal AES-256-GCM encryption/masking primitive for tenant BYOK keys (Sprint M7 #23).
    /// </summary>
    public interface IMinimalSecretCipher
    {
        string Encrypt(string plaintext, int tenantId);
        string Decrypt(string ciphertextBase64, int tenantId);
        string Mask(string plaintext);
    }

    public class MinimalSecretCipher : IMinimalSecretCipher
    {
        private readonly byte[] _masterKey;

        public MinimalSecretCipher(IConfiguration? config = null)
        {
            var seed = config?["MultiTenancy:SecretKey"]
                ?? Environment.GetEnvironmentVariable("MYDMC_SECRET_KEY")
                ?? "MyDmc-Default-Dev-Master-Key-2027-ChangeInProd!";
            _masterKey = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        }

        private byte[] DeriveTenantKey(int tenantId)
        {
            using var hmac = new HMACSHA256(_masterKey);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes($"tenant:{tenantId}:byok"));
        }

        public string Encrypt(string plaintext, int tenantId)
        {
            if (string.IsNullOrEmpty(plaintext)) return string.Empty;
            var key = DeriveTenantKey(tenantId);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ptBytes = Encoding.UTF8.GetBytes(plaintext);
            var ctBytes = new byte[ptBytes.Length];
            var tag = new byte[16];

            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, ptBytes, ctBytes, tag);

            var payload = new byte[12 + 16 + ctBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, 12);
            Buffer.BlockCopy(tag, 0, payload, 12, 16);
            Buffer.BlockCopy(ctBytes, 0, payload, 28, ctBytes.Length);
            return Convert.ToBase64String(payload);
        }

        public string Decrypt(string ciphertextBase64, int tenantId)
        {
            if (string.IsNullOrEmpty(ciphertextBase64)) return string.Empty;
            var payload = Convert.FromBase64String(ciphertextBase64);
            if (payload.Length < 28) throw new CryptographicException("Invalid ciphertext payload.");

            var key = DeriveTenantKey(tenantId);
            var nonce = payload.AsSpan(0, 12);
            var tag = payload.AsSpan(12, 16);
            var ct = payload.AsSpan(28);
            var pt = new byte[ct.Length];

            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ct, tag, pt);
            return Encoding.UTF8.GetString(pt);
        }

        public string Mask(string plaintext)
        {
            if (string.IsNullOrWhiteSpace(plaintext)) return string.Empty;
            var trimmed = plaintext.Trim();
            if (trimmed.Length <= 8) return "****";
            return $"{trimmed[..4]}****{trimmed[^4..]}";
        }
    }
}
