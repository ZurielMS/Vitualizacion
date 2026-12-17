using System.Security.Cryptography;
using InfrastructureControlCenter.Infrastructure.Security;
using InfrastructureControlCenter.Security.Services;
using OtpNet;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class SecurityUnitTests
{
    [Fact]
    public void Argon2Hasher_ShouldHashAndVerifyCorrectly()
    {
        var hasher = new Argon2PasswordHasher();
        var hash = hasher.Hash("StrongPassword!2026");

        Assert.StartsWith("$argon2id$", hash);
        Assert.True(hasher.Verify("StrongPassword!2026", hash));
        Assert.False(hasher.Verify("WrongPassword", hash));
    }

    [Fact]
    public void AesGcmProtector_ShouldEncryptDecryptAndRejectTampering()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var protector = new AesGcmSecretProtector(key);

        var secret = "AZURE_CLIENT_SECRET_123456";
        var cipher = protector.Protect(secret);

        Assert.NotEqual(secret, cipher);
        Assert.Equal(secret, protector.Unprotect(cipher));

        var tamperedBytes = Convert.FromBase64String(cipher);
        tamperedBytes[^1] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Convert.ToBase64String(tamperedBytes)));
    }

    [Fact]
    public void TotpService_ShouldVerifyValidCodeAndRejectInvalid()
    {
        var svc = new TotpTwoFactorService();
        var secret = svc.GenerateSecret();
        var totp = new Totp(Base32Encoding.ToBytes(secret));
        var validCode = totp.ComputeTotp();

        Assert.True(svc.VerifyCode(secret, validCode));
        Assert.False(svc.VerifyCode(secret, "000000"));
        Assert.Contains("otpauth://totp/", svc.BuildOtpAuthUri("ICC", "admin@test.local", secret));
    }
}
