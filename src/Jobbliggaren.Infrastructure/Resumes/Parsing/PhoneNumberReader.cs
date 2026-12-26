using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The CV's phone number (#2556): the first run of digits written like one. A run is refused when it goes on over
/// a line break or holds digits that are part of something else:
/// <list type="bullet">
/// <item>what follows the host in a web address ("linkedin.com/in/testa-0701740605") and an e-mail address;</item>
/// <item>a user name after a service's label ("LinkedIn: testa-0701740605");</item>
/// <item>a personnummer, in every form the redactor knows;</item>
/// <item>the dates of a period ("2021-05 - 2024-08") and a full date.</item>
/// </list>
/// After a refusal the next number counts only in the contact part. Further down it is a job's or a referee's, and
/// somebody else's number is worse than none.
/// </summary>
internal static partial class PhoneNumberReader
{
    /// <param name="text">The whole CV, with "\n" between its lines.</param>
    /// <param name="contactPart">The lines above the first heading and under a contact heading.</param>
    internal static string? First(string text, IEnumerable<string> contactPart)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(contactPart);

        string? covered = null;
        var contactPartIsRead = false;
        foreach (Match run in ContactPatterns.PhoneOverLines().Matches(text))
        {
            var isShaped = ContactPatterns.IsPhoneShaped(run.Value);
            covered ??= string.Join('\n', text.Split('\n').Select(Covered));
            if (!covered.AsSpan(run.Index, run.Length).ContainsAny(Refused))
            {
                if (isShaped)
                    return run.Value.Trim();

                continue;
            }

            if (!contactPartIsRead && FirstOnALine(contactPart) is { } phone)
                return phone;

            // A run of the wrong length is no number in itself: the search goes on when the contact part has none.
            contactPartIsRead = true;
            if (isShaped)
                return null;
        }

        return null;
    }

    /// <summary>The first phone number that stands whole on one of the lines.</summary>
    internal static string? FirstOnALine(params IEnumerable<string> lines) =>
        lines.SelectMany(line => ContactPatterns.Phone().Matches(Covered(line)))
            .FirstOrDefault(run => ContactPatterns.IsPhoneShaped(run.Value))?.Value.Trim();

    /// <summary>Whether the digits at this place in the line belong to a period or a full date.</summary>
    internal static bool AreDates(string line, int start, int length) =>
        Dates().Matches(line).Any(dates => dates.Index < start + length && start < dates.Index + dates.Length);

    // No phone number holds it, so a covered run is never read as one.
    private const char Cover = '|';

    // A covered digit, or a line break of any kind.
    private static readonly SearchValues<char> Refused = SearchValues.Create("|\n\v\f\r\u0085\u2028\u2029");

    // The line, as long as it was, with the digits that are part of something else covered.
    private static string Covered(string line)
    {
        // Every phone number begins with one of these, and most lines hold neither.
        if (line.AsSpan().IndexOfAny('0', '+') < 0)
            return line;

        var covered = new StringBuilder(line);

        foreach (Match address in WebAddress().Matches(line))
        {
            // "www.example.se/070-0000000" is an address and a phone number with a slash between them.
            foreach (var part in address.Groups["part"].Captures.Where(part => part.Value.Any(char.IsLetter)))
                Hide(covered, part.Index, part.Length);
        }

        foreach (Match name in UserName().Matches(line))
        {
            if (EndsInAServiceLabel(line.AsSpan(0, name.Index).TrimEnd()))
                Hide(covered, name.Groups["name"].Index, name.Groups["name"].Length);
        }

        foreach (Match email in ContactPatterns.Email().Matches(line))
        {
            // A phone number can stand right in front of the address, without a space.
            var start = email.Value.TakeWhile(c => !char.IsLetter(c)).Count();
            Hide(covered, email.Index + start, email.Length - start);
        }

        foreach (var number in PersonnummerScanner.ScanWithGaps(line))
            Hide(covered, number.StartOffset, number.Length);

        foreach (Match dates in Dates().Matches(line))
            Hide(covered, dates.Index, dates.Length);

        return covered.ToString();
    }

    private static bool EndsInAServiceLabel(ReadOnlySpan<char> text)
    {
        foreach (var label in ProfileLinkVocabulary.Shipped.ServiceLabels)
        {
            if (text.EndsWith(label, StringComparison.OrdinalIgnoreCase)
                && (text.Length == label.Length || !char.IsLetterOrDigit(text[^(label.Length + 1)])))
            {
                return true;
            }
        }

        return false;
    }

    private static void Hide(StringBuilder line, int start, int length)
    {
        for (var i = start; i < start + length; i++)
            line[i] = Cover;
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

    [GeneratedRegex(
        @":\s{0,3}(?<name>[A-Za-z][A-Za-z\d\-_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex UserName();
}
