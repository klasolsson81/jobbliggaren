using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The CV's phone number (#2556): the first run of digits written like one, inside one line. Digits that are
/// part of something else are covered first, so they are never taken for a phone number and a phone number
/// beside them on the line is still found:
/// <list type="bullet">
/// <item>what follows the host in a web address ("linkedin.com/in/testa-0701740605") and an e-mail address;</item>
/// <item>a personnummer, in every form the redactor knows;</item>
/// <item>the dates of a period ("2021-05 - 2024-08") and a full date.</item>
/// </list>
/// </summary>
internal static partial class PhoneNumberReader
{
    internal static string? First(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (var line in text.Split('\n'))
        {
            // Most lines hold nothing like it, and are not read further.
            if (!ContactPatterns.Phone().IsMatch(line))
                continue;

            foreach (Match candidate in ContactPatterns.Phone().Matches(Covered(line)))
            {
                if (ContactPatterns.IsPhoneShaped(candidate.Value))
                    return candidate.Value.Trim();
            }
        }

        return null;
    }

    /// <summary>Whether the digits at this place in the line belong to a period or a full date.</summary>
    internal static bool AreDates(string line, int start, int length) =>
        Dates().Matches(line).Any(dates => dates.Index < start + length && start < dates.Index + dates.Length);

    private static string Covered(string line)
    {
        var covered = new StringBuilder(line);

        foreach (Match address in WebAddress().Matches(line))
        {
            // "www.example.se/070-0000000" is an address and a phone number with a slash between them.
            foreach (var part in address.Groups["part"].Captures.Where(part => part.Value.Any(char.IsLetter)))
                Cover(covered, part.Index, part.Length);
        }

        foreach (Match email in ContactPatterns.Email().Matches(line))
        {
            // A phone number can stand right in front of the address, without a space.
            var start = email.Value.TakeWhile(c => !char.IsLetter(c)).Count();
            Cover(covered, email.Index + start, email.Length - start);
        }

        foreach (var number in PersonnummerScanner.ScanWithGaps(line))
            Cover(covered, number.StartOffset, number.Length);

        foreach (Match dates in Dates().Matches(line))
            Cover(covered, dates.Index, dates.Length);

        return covered.ToString();
    }

    private static void Cover(StringBuilder line, int start, int length)
    {
        for (var i = start; i < start + length; i++)
            line[i] = '|';
    }

    private const string YearMonth = @"(?:19|20)\d{2}[\-/.](?:0[1-9]|1[0-2])";
    private const string MonthYear = @"(?:0[1-9]|1[0-2])[\-/. ](?:19|20)\d{2}";
    private const string Day = @"[\-/.](?:0[1-9]|[12]\d|3[01])";
    private const string Point = "(?:" + YearMonth + "(?:" + Day + ")?|" + MonthYear + ")";

    // Two points in time after each other, or a full date.
    [GeneratedRegex(
        @"(?<!\d)(?:" + Point + @"(?:\s*[\-\u2010-\u2015]\s*|\s+)" + Point + "|" + YearMonth + Day + @")(?!\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Dates();

    // A host, and what follows it up to a space, a colon ("example.se/Tel:070-0000000") or a separator, one
    // part between each two slashes.
    [GeneratedRegex(
        @"(?<!\p{L})(?:\p{L}[\p{L}\d\-]{0,62}\.){1,8}\p{L}{2,}(?:[/?#](?<part>[^\s/:,;|\u2022\u00B7]*))+", RegexOptions.CultureInvariant)]
    private static partial Regex WebAddress();
}
