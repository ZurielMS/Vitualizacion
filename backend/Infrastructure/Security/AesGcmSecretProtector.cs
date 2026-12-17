using System.Security.Cryptography;
using System.Text;
using InfrastructureControlCenter.Application.Interfaces;

namespace InfrastructureControlCenter.Infrastructure.Security;

public sealed class AesGcmSecretProtector : ISecretProtector
{
    private readonly byte[] _key;

    public AesGcmSecretProtector(string base64OrRawKey)
    {
        if (string.IsNullOrWhiteSpace(base64OrRawKey))
            throw new InvalidOperationException("Security:EncryptionKey no puede estar vacía.");

        try
        {
            var decoded = Convert.FromBase64String(base64OrRawKey);
            if (decoded.Length == 32)
            {
                _key = decoded;
                return;
            }
        }
        catch (FormatException)
        {
            // Derive a deterministic 32-byte key from raw string if not 32-byte Base64
        }

        _key = SHA256.HashData(Encoding.UTF8.GetBytes(base64OrRawKey));
    }

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            return string.Empty;

        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, combined, nonce.Length + tag.Length, cipherBytes.Length);
        return Convert.ToBase64String(combined);
    }

    public string Unprotect(string ciphertext)
    {
        if (string.IsNullOrEmpty(ciphertext))
            return string.Empty;

        var combined = Convert.FromBase64String(ciphertext);
        if (combined.Length < 28)
            throw new CryptographicException("Formato de secreto cifrado inválido.");

        var nonce = combined.AsSpan(0, 12);
        var tag = combined.AsSpan(12, 16);
        var cipherBytes = combined.AsSpan(28);
        var plainBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
