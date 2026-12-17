using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaIbanProtection(IConfiguration configuration)
{
    public const string KeySetting = "Sepa:IbanEncryptionKey";
    private const byte Version = 1;
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int HeaderLength = 1 + NonceLength + TagLength;

    public byte[] Protect(Guid community, Guid mandate, string iban)
    {
        Span<byte> plaintext = stackalloc byte[24];
        Encoding.ASCII.GetBytes(iban, plaintext);
        var envelope = new byte[HeaderLength + plaintext.Length];
        envelope[0] = Version;
        RandomNumberGenerator.Fill(envelope.AsSpan(1, NonceLength));
        try
        {
            using var cipher = CreateCipher();
            cipher.Encrypt(envelope.AsSpan(1, NonceLength), plaintext, envelope.AsSpan(HeaderLength),
                envelope.AsSpan(1 + NonceLength, TagLength), Context(community, mandate));
            return envelope;
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    public bool Matches(Guid community, Guid mandate, byte[] envelope, string iban)
    {
        if (envelope.Length != HeaderLength + 24 || envelope[0] != Version)
            throw new CryptographicException("Invalid SEPA account envelope.");
        Span<byte> plaintext = stackalloc byte[24];
        Span<byte> expected = stackalloc byte[24];
        Encoding.ASCII.GetBytes(iban, expected);
        try
        {
            using var cipher = CreateCipher();
            cipher.Decrypt(envelope.AsSpan(1, NonceLength), envelope.AsSpan(HeaderLength),
                envelope.AsSpan(1 + NonceLength, TagLength), plaintext, Context(community, mandate));
            return CryptographicOperations.FixedTimeEquals(plaintext, expected);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(expected);
        }
    }

    private static byte[] Context(Guid community, Guid mandate) =>
        Encoding.ASCII.GetBytes($"ComunitApp:SepaMandate:Iban:v{Version}:{community:D}:{mandate:D}");

    private AesGcm CreateCipher()
    {
        Span<byte> key = stackalloc byte[32];
        try
        {
            if (!Convert.TryFromBase64String(configuration[KeySetting] ?? "", key, out var length) || length != key.Length)
                throw new InvalidOperationException("The SEPA IBAN encryption key is missing or invalid.");
            return new AesGcm(key, TagLength);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
