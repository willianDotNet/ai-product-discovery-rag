using System.Text.RegularExpressions;

namespace Discovery.Domain.Security;

public sealed record PiiRedactionResult(
    string RedactedText,
    bool Applied,
    IReadOnlyList<string> RedactedCategories);

public sealed partial class PiiRedactor
{
    public PiiRedactionResult Redact(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return new PiiRedactionResult(string.Empty, false, []);
        }

        var categories = new HashSet<string>(StringComparer.Ordinal);
        var current = input;

        current = EmailRegex().Replace(current, _ =>
        {
            categories.Add("EMAIL");
            return "[REDACTED_EMAIL]";
        });

        current = FormattedCpfRegex().Replace(current, _ =>
        {
            categories.Add("CPF");
            return "[REDACTED_CPF]";
        });

        current = ContextualUnformattedCpfRegex().Replace(current, match =>
        {
            var digits = match.Groups["digits"].Value;
            if (!IsValidCpf(digits) && !match.Groups["prefix"].Success)
            {
                return match.Value;
            }

            categories.Add("CPF");
            return $"{match.Groups["prefix"].Value}[REDACTED_CPF]";
        });

        current = BareElevenDigitRegex().Replace(current, match =>
        {
            var digits = match.Value;
            if (!IsValidCpf(digits))
            {
                return match.Value;
            }

            categories.Add("CPF");
            return "[REDACTED_CPF]";
        });

        current = CardSequenceRegex().Replace(current, match =>
        {
            var digitsOnly = NonDigitRegex().Replace(match.Value, string.Empty);
            if (digitsOnly.Length < 13 || digitsOnly.Length > 19)
            {
                return match.Value;
            }

            // Treat as payment card if it passes Luhn or has 15-16 digits grouped like a card.
            if (!PassesLuhn(digitsOnly) && digitsOnly.Length is not (15 or 16))
            {
                return match.Value;
            }

            categories.Add("PAYMENT_CARD");
            return "[REDACTED_CARD]";
        });

        current = PhoneRegex().Replace(current, match =>
        {
            var digitsOnly = NonDigitRegex().Replace(match.Value, string.Empty);
            if (digitsOnly.Length is < 10 or > 13)
            {
                return match.Value;
            }

            categories.Add("PHONE");
            return "[REDACTED_PHONE]";
        });

        return new PiiRedactionResult(
            current,
            categories.Count > 0,
            categories.OrderBy(static c => c, StringComparer.Ordinal).ToArray());
    }

    public static bool IsValidCpf(string digits)
    {
        if (digits.Length != 11 || digits.Any(static c => !char.IsAsciiDigit(c)))
        {
            return false;
        }

        if (digits.Distinct().Count() == 1)
        {
            return false;
        }

        var sum1 = 0;
        for (var i = 0; i < 9; i++)
        {
            sum1 += (digits[i] - '0') * (10 - i);
        }

        var rem1 = (sum1 * 10) % 11;
        if (rem1 == 10) rem1 = 0;
        if (rem1 != digits[9] - '0')
        {
            return false;
        }

        var sum2 = 0;
        for (var i = 0; i < 10; i++)
        {
            sum2 += (digits[i] - '0') * (11 - i);
        }

        var rem2 = (sum2 * 10) % 11;
        if (rem2 == 10) rem2 = 0;
        return rem2 == digits[10] - '0';
    }

    public static bool PassesLuhn(string digits)
    {
        if (digits.Length < 13 || digits.Any(static c => !char.IsAsciiDigit(c)))
        {
            return false;
        }

        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var n = digits[i] - '0';
            if (alternate)
            {
                n *= 2;
                if (n > 9) n -= 9;
            }

            sum += n;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex FormattedCpfRegex();

    [GeneratedRegex(@"(?<prefix>\b(?:cpf)\s*[:#\-]?\s*)(?<digits>\d{11})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContextualUnformattedCpfRegex();

    [GeneratedRegex(@"(?<!\d)\d{11}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex BareElevenDigitRegex();

    [GeneratedRegex(@"(?<!\d)(?:\d[ \-]?){13,19}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex CardSequenceRegex();

    [GeneratedRegex(@"(?:\+?\d{1,3}[\s\-]?)?(?:\(\d{2,3}\)|\b\d{2}\b)[\s\-]?\d{4,5}[\s\-]?\d{4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"\D", RegexOptions.CultureInvariant)]
    private static partial Regex NonDigitRegex();
}
