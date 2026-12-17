using System.Security.Cryptography;
using System.Text;
using ComunitApp.Infrastructure.Collections;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SepaIbanProtectionTests
{
    private const string TestIban = "ES4421000418499090909022";
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    private static SepaIbanProtection Protection(byte[]? key = null) => new(new ConfigurationManager
    {
        [SepaIbanProtection.KeySetting] = Convert.ToBase64String(key ?? Key),
    });

    [Fact]
    public void RevealsTheIbanOnlyInsideItsOwnContext()
    {
        var community = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var protection = Protection();
        var mandate = protection.Protect(community, owner, TestIban);
        var creditor = protection.ProtectCreditorAccount(community, owner, TestIban);

        Assert.Equal(TestIban, protection.Reveal(community, owner, mandate));
        Assert.Equal(TestIban, protection.RevealCreditorAccount(community, owner, creditor));
        AssertSafeFailure(() => protection.Reveal(Guid.NewGuid(), owner, mandate));
        AssertSafeFailure(() => protection.Reveal(community, Guid.NewGuid(), mandate));
        AssertSafeFailure(() => protection.Reveal(community, owner, creditor));
        AssertSafeFailure(() => protection.RevealCreditorAccount(community, owner, mandate));
    }

    [Fact]
    public void RejectsTamperedEnvelopesAndAnotherKey()
    {
        var community = Guid.NewGuid();
        var mandate = Guid.NewGuid();
        var envelope = Protection().Protect(community, mandate, TestIban);

        // Version byte, nonce, tag and ciphertext.
        foreach (var index in new[] { 0, 1, 13, 29, envelope.Length - 1 })
        {
            var tampered = (byte[])envelope.Clone();
            tampered[index] ^= 0x01;
            AssertSafeFailure(() => Protection().Reveal(community, mandate, tampered));
        }
        AssertSafeFailure(() => Protection().Reveal(community, mandate, envelope[..^1]));
        AssertSafeFailure(() => Protection(RandomNumberGenerator.GetBytes(32)).Reveal(community, mandate, envelope));
        Assert.Throws<SepaKeyUnavailableException>(() =>
            new SepaIbanProtection(new ConfigurationManager()).Reveal(community, mandate, envelope));
    }

    [Fact]
    public void ReadsVersionOneEnvelopesBuiltIndependently()
    {
        var community = Guid.NewGuid();
        var mandate = Guid.NewGuid();
        var envelope = VersionOne($"ComunitApp:SepaMandate:Iban:v1:{community:D}:{mandate:D}", TestIban);
        Assert.Equal(TestIban, Protection().Reveal(community, mandate, envelope));
        Assert.True(Protection().Matches(community, mandate, envelope, TestIban));

        var account = Guid.NewGuid();
        var creditor = VersionOne($"ComunitApp:SepaCreditor:Iban:v1:{community:D}:{account:D}", TestIban);
        Assert.Equal(TestIban, Protection().RevealCreditorAccount(community, account, creditor));
    }

    [Fact]
    public void RefusesAuthenticPlaintextThatIsNotAValidIban()
    {
        var community = Guid.NewGuid();
        var mandate = Guid.NewGuid();
        var envelope = VersionOne($"ComunitApp:SepaMandate:Iban:v1:{community:D}:{mandate:D}", "ES4421000418499090909023");
        AssertSafeFailure(() => Protection().Reveal(community, mandate, envelope));
    }

    private static byte[] VersionOne(string context, string iban)
    {
        var plaintext = Encoding.ASCII.GetBytes(iban);
        var envelope = new byte[1 + 12 + 16 + plaintext.Length];
        envelope[0] = 1;
        RandomNumberGenerator.Fill(envelope.AsSpan(1, 12));
        using var cipher = new AesGcm(Key, 16);
        cipher.Encrypt(envelope.AsSpan(1, 12), plaintext, envelope.AsSpan(29), envelope.AsSpan(13, 16),
            Encoding.ASCII.GetBytes(context));
        return envelope;
    }

    private static void AssertSafeFailure(Func<string> reveal)
    {
        var error = Assert.ThrowsAny<CryptographicException>(() => reveal());
        Assert.DoesNotContain(TestIban[4..], error.ToString());
    }
}
