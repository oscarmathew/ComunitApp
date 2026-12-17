using System.Globalization;
using System.Text;

namespace ComunitApp.Domain.Banking;

public static class SpanishSepaData
{
    public static string? NormalizeIban(string? value)
    {
        if (value is null or { Length: > 32 }) return null;
        var normalized = value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (normalized.Length != 24 || !normalized.StartsWith("ES", StringComparison.Ordinal) ||
            !normalized[2..].All(char.IsAsciiDigit) || Mod97(normalized[4..] + normalized[..4]) != 1 ||
            normalized[12] != AccountCheckDigit(normalized.AsSpan(4, 8)) ||
            normalized[13] != AccountCheckDigit(normalized.AsSpan(14, 10)))
            return null;
        return normalized;
    }

    private static char AccountCheckDigit(ReadOnlySpan<char> digits)
    {
        ReadOnlySpan<int> weights = [1, 2, 4, 8, 5, 10, 9, 7, 3, 6];
        var offset = weights.Length - digits.Length;
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
            sum += (digits[index] - '0') * weights[index + offset];

        return (11 - sum % 11) switch
        {
            11 => '0',
            10 => '1',
            var digit => (char)('0' + digit),
        };
    }

    public static bool IsPartyIdentifier(string? value) =>
        value is { Length: 16 } && value.StartsWith("ES", StringComparison.Ordinal) &&
        value[2..7].All(char.IsAsciiDigit) &&
        value[7..].All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character)) &&
        Mod97(value[7..] + value[..4]) == 1;

    private static int Mod97(string asciiAlphanumeric)
    {
        var remainder = 0;
        foreach (var character in asciiAlphanumeric)
            remainder = char.IsAsciiDigit(character)
                ? (remainder * 10 + character - '0') % 97
                : (remainder * 100 + character - 'A' + 10) % 97;
        return remainder;
    }

    public static bool IsReference(string? value, int maximumLength = 35) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength && value.All(IsTextCharacter) &&
        !value.StartsWith('/') && !value.EndsWith('/') && !value.Contains("//", StringComparison.Ordinal);

    public static bool IsTextCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || "/-?:().,'+ ".Contains(character);

    public const int PartyNameLength = 70;

    public static string? NormalizeText(string? value, int maximumLength)
    {
        if (value is null) return null;
        var text = string.Concat(Transliterate(value).Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).Trim();
        return text.Length == 0 || text.Length > maximumLength || !text.All(IsTextCharacter) ? null : text;
    }

    // Replacements agreed for the pilot: the Catalan middle dot, typographic apostrophes, '&' and ordinal indicators.
    private static string Transliterate(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(character switch
            {
                '\u00B7' => ".",
                '\u0140' => "l.",
                '\u013F' => "L.",
                '\u2018' or '\u2019' => "'",
                '&' => "i",
                '\u00BA' => "o",
                '\u00AA' => "a",
                _ => character.ToString(),
            });
        return builder.ToString();
    }

    // BBVA's file test rejected creditor accounts on placeholder branches.
    public static bool HasUnsupportedCreditorBranch(string normalizedIban) =>
        normalizedIban[4..8] == "0182" && normalizedIban[8..12] is ("0000" or "9999");
}
