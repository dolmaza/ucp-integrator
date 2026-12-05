namespace UcpIntegrator.Application.Linking;

/// <summary>Shopper phone numbers as E.164 (the store's market is Georgia first: a bare 9-digit mobile number is +995).</summary>
public static class PhoneNumbers
{
    public const string DefaultCountryCode = "995";

    /// <returns>The number as <c>+</c> and 8 to 15 digits, or null when it cannot be one.</returns>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 32)
        {
            return null;
        }

        var trimmed = input.Trim();
        var international = trimmed.StartsWith('+') || trimmed.StartsWith("00", StringComparison.Ordinal);
        if (trimmed.Any(c => !(char.IsAsciiDigit(c) || c is '+' or ' ' or '-' or '(' or ')' or '.')) || trimmed.LastIndexOf('+') > 0)
        {
            return null;
        }

        var digits = new string([.. trimmed.Where(char.IsAsciiDigit)]);
        if (trimmed.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        if (!international)
        {
            // A Georgian mobile number as people write it: 5XX XX XX XX, sometimes with the 0 trunk prefix or 995 in front.
            if (digits.Length == 10 && digits[0] == '0')
            {
                digits = digits[1..];
            }

            if (digits.Length == 9 && digits[0] == '5')
            {
                digits = DefaultCountryCode + digits;
            }
            else if (!(digits.StartsWith(DefaultCountryCode, StringComparison.Ordinal) && digits.Length == 12))
            {
                return null;
            }
        }

        return digits.Length is >= 8 and <= 15 && digits[0] != '0' ? "+" + digits : null;
    }

    /// <summary>The number with all but the country prefix and the last two digits hidden, e.g. <c>+995 ••• ••• •56</c>.</summary>
    public static string Mask(string e164)
    {
        if (e164.Length < 7)
        {
            return "•••";
        }

        var prefix = e164.StartsWith("+" + DefaultCountryCode, StringComparison.Ordinal) ? e164[..4] : e164[..3];
        var hidden = e164.Length - prefix.Length - 2;
        var dots = new string('•', hidden);
        var grouped = string.Join(' ', Enumerable.Range(0, (dots.Length + 2) / 3).Select(i => dots.Substring(i * 3, Math.Min(3, dots.Length - (i * 3)))));
        return $"{prefix} {grouped}{e164[^2..]}";
    }
}
