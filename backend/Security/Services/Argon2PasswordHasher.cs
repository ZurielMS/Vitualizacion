using System.Security.Cryptography;
using System.Text;
using InfrastructureControlCenter.Application.Interfaces;
using Konscious.Security.Cryptography;

namespace InfrastructureControlCenter.Security.Services;

public sealed class Argon2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 3;
    private const int MemorySizeKb = 65536; // 64 MB
    private const int DegreeOfParallelism = 2;

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = ComputeHash(password, salt, Iterations, MemorySizeKb, DegreeOfParallelism);
        return $"$argon2id$v=19$m={MemorySizeKb},t={Iterations},p={DegreeOfParallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
            return false;

        var parts = storedHash.Split('$', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5 || parts[0] != "argon2id")
            return false;

        var paramParts = parts[2].Split(',');
        if (paramParts.Length != 3)
            return false;

        if (!int.TryParse(paramParts[0].Replace("m=", ""), out var mem) ||
            !int.TryParse(paramParts[1].Replace("t=", ""), out var iter) ||
            !int.TryParse(paramParts[2].Replace("p=", ""), out var para))
            return false;

        var salt = Convert.FromBase64String(parts[3]);
        var expected = Convert.FromBase64String(parts[4]);
        var actual = ComputeHash(password, salt, iter, mem, para);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static byte[] ComputeHash(string password, byte[] salt, int iterations, int memoryKb, int parallelism)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            DegreeOfParallelism = parallelism,
            Iterations = iterations,
            MemorySize = memoryKb
        };
        return argon2.GetBytes(HashSize);
    }
}
