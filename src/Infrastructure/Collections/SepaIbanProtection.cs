using System.Security.Cryptography;
using System.Text;
using ComunitApp.Domain.Banking;
using Microsoft.Extensions.Configuration;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaIbanProtection(IConfiguration configuration)
{
    public const string KeySetting = "Sepa:IbanEncryptionKey";
    private const byte Version = 1;
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int HeaderLength = 1 + NonceLength + TagLength;

    public byte[] Protect(Guid community, Guid mandate, string iban) => Seal(Context(community, mandate), iban);

    public bool Matches(Guid community, Guid mandate, byte[] envelope, string iban) =>
        Compare(Context(community, mandate), envelope, iban);

    public byte[] ProtectCreditorAccount(Guid community, Guid bankAccount, string iban) =>
        Seal(CreditorContext(community, bankAccount), iban);

    public bool MatchesCreditorAccount(Guid community, Guid bankAccount, byte[] envelope, string iban) =>
        Compare(CreditorContext(community, bankAccount), envelope, iban);

    // Only file generation may read the clear IBAN; callers must keep it out of DTOs, errors and logs.
    public string Reveal(Guid community, Guid mandate, byte[] envelope) => Open(Context(community, mandate), envelope);

    public string RevealCreditorAccount(Guid community, Guid bankAccount, byte[] envelope) =>
        Open(CreditorContext(community, bankAccount), envelope);

    internal byte[] ProtectFile(Guid community, Guid batch, byte[] xml) =>
        Encrypt(FileContext(community, batch), xml);

    internal byte[] OpenFile(Guid community, Guid batch, byte[] envelope)
    {
        if (envelope.Length <= HeaderLength) throw new CryptographicException();
        var xml = new byte[envelope.Length - HeaderLength];
        Decrypt(FileContext(community, batch), envelope, xml);
        return xml;
    }

    private static byte[] FileContext(Guid community, Guid batch) =>
        Encoding.ASCII.GetBytes($"ComunitApp:SepaFile:v{Version}:{community:D}:{batch:D}");

    private byte[] Seal(byte[] context, string iban)
    {
        Span<byte> plaintext = stackalloc byte[24];
        Encoding.ASCII.GetBytes(iban, plaintext);
        try { return Encrypt(context, plaintext); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private byte[] Encrypt(byte[] context, ReadOnlySpan<byte> plaintext)
    {
        var envelope = new byte[HeaderLength + plaintext.Length];
        envelope[0] = Version;
        RandomNumberGenerator.Fill(envelope.AsSpan(1, NonceLength));
        using var cipher = CreateCipher();
        cipher.Encrypt(envelope.AsSpan(1, NonceLength), plaintext, envelope.AsSpan(HeaderLength),
            envelope.AsSpan(1 + NonceLength, TagLength), context);
        return envelope;
    }

    private bool Compare(byte[] context, byte[] envelope, string iban)
    {
        Span<byte> plaintext = stackalloc byte[24];
        Span<byte> expected = stackalloc byte[24];
        try
        {
            Decrypt(context, envelope, plaintext);
            Encoding.ASCII.GetBytes(iban, expected);
            return CryptographicOperations.FixedTimeEquals(plaintext, expected);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(expected);
        }
    }

    private string Open(byte[] context, byte[] envelope)
    {
        Span<byte> plaintext = stackalloc byte[24];
        try
        {
            Decrypt(context, envelope, plaintext);
            var iban = Encoding.ASCII.GetString(plaintext);
            return SpanishSepaData.NormalizeIban(iban) == iban
                ? iban
                : throw new CryptographicException("Invalid SEPA account envelope.");
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private void Decrypt(byte[] context, byte[] envelope, Span<byte> plaintext)
    {
        if (envelope.Length != HeaderLength + plaintext.Length || envelope[0] != Version)
            throw new CryptographicException("Invalid SEPA account envelope.");
        using var cipher = CreateCipher();
        cipher.Decrypt(envelope.AsSpan(1, NonceLength), envelope.AsSpan(HeaderLength),
            envelope.AsSpan(1 + NonceLength, TagLength), plaintext, context);
    }

    private static byte[] Context(Guid community, Guid mandate) =>
        Encoding.ASCII.GetBytes($"ComunitApp:SepaMandate:Iban:v{Version}:{community:D}:{mandate:D}");

    private static byte[] CreditorContext(Guid community, Guid bankAccount) =>
        Encoding.ASCII.GetBytes($"ComunitApp:SepaCreditor:Iban:v{Version}:{community:D}:{bankAccount:D}");

    private AesGcm CreateCipher()
    {
        Span<byte> key = stackalloc byte[32];
        try
        {
            if (!Convert.TryFromBase64String(configuration[KeySetting] ?? "", key, out var length) || length != key.Length)
                throw new SepaKeyUnavailableException();
            return new AesGcm(key, TagLength);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}

/// <summary>
/// The SEPA key is missing or malformed. This is a server configuration problem, unlike a valid key
/// that cannot open an envelope, which surfaces as a <see cref="CryptographicException"/>.
/// </summary>
public sealed class SepaKeyUnavailableException()
    : InvalidOperationException("The SEPA IBAN encryption key is missing or invalid.");
