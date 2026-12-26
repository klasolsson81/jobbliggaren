using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The CV's phone number (#2556): the first run of digits written like one. A run is refused when it goes on over
/// a line break or holds digits that are part of something else:
/// <list type="bullet">
/// <item>what follows the host in a web address ("linkedin.com/in/testa-0701740605"), and an e-mail address from its
/// first letter on;</item>
/// <item>a user name after a service's label ("LinkedIn: testa-0701740605");</item>
/// <item>a personnummer, in every form the redactor knows;</item>
/// <item>the dates of a period ("2021-05 - 2024-08", "05-21 - 08-24"), and a full date with the year first or last.</item>
/// </list>
/// After a refusal the next number counts only in the contact part. Further down it is a job's or a referee's, and
/// somebody else's number is worse than none. A mobile number that was cut off at the end of its line is made whole with
/// the line below, or not read.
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

    /// <summary>Whether a run of digits is one that could be a phone number, whole or cut off.</summary>
    internal static bool IsNumber(string run) =>
        ContactPatterns.Phone().Matches(Covered(run)).Any(number => ContactPatterns.IsPhoneShaped(number.Value));

    /// <summary>The periods and the full dates in the line, in order.</summary>
    internal static MatchCollection DatesIn(string line) => Dates().Matches(line);

    // The first phone number on one of the lines.
    private static string? FirstOnALine(IEnumerable<string> contactPart)
    {
        string[] lines = [.. contactPart];
        for (var i = 0; i < lines.Length; i++)
        {
            var line = Covered(lines[i]);
            foreach (Match run in ContactPatterns.Phone().Matches(line))
            {
                var missing = MissingDigits(run.Value);
                if (missing <= 0 && ContactPatterns.IsPhoneShaped(run.Value))
                    return run.Value.Trim();

                if (missing > 0 && i + 1 < lines.Length && line.AsSpan(run.Index + run.Length).IsWhiteSpace()
                    && MadeWhole(run.Value, FirstItem(lines[i + 1]), missing) is { } number)
                {
                    return number;
                }
            }
        }

        return null;
    }

    // How many digits a mobile number lacks: 07 takes ten, +46 7 eleven and 0046 7 thirteen. Any other number can have
    // several lengths, so nothing is said to be missing.
    private static int MissingDigits(string run)
    {
        var digits = Digits(run);
        var isInternational = run.StartsWith('+');
        return (isInternational, digits) switch
        {
            (false, ['0', '7', ..]) => 10 - digits.Length,
            (true, ['4', '6', '7', ..]) => 11 - digits.Length,
            (false, ['0', '0', '4', '6', '7', ..]) => 13 - digits.Length,
            _ => 0,
        };
    }

    private static string? MadeWhole(string run, string below, int missing) =>
        below.Length > 0 && below.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c))
        && Digits(below) is var rest && rest.Length == missing
        && PersonnummerScanner.ScanWithGaps(Digits(run) + rest).Count == 0
            ? $"{run.Trim()} {below}"
            : null;

    private static string FirstItem(string line) =>
        (InlineSeparators.Pattern().Match(line) is { Success: true } separator ? line[..separator.Index] : line).Trim();

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));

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

    private const string Year = @"(?:19|20)\d{2}";
    private const string Month = "(?:0[1-9]|1[0-2])";
    private const string Day = @"(?:0[1-9]|[12]\d|3[01])";
    private const string Mark = @"[\-\u2010-\u2015/.]";
    private const string Dash = @"\s*[\-\u2010-\u2015]{1,2}\s*";
    private const string YearFirst = Year + Mark + Month + Mark + Day;
    private const string Point =
        "(?:" + YearFirst + "|" + Year + "(?:" + Mark + "| )" + Month + "|" + Month + "(?:" + Mark + "| )" + Year + ")";

    // "05-21", "21-05-03": a point in time only beside another, with a dash and spaces between them.
    private const string ShortPoint = @"(?:\d{2}" + Mark + Month + Mark + Day + "|" + Month + Mark + @"\d{2})";

    // Not two digits and a space after other digits: "070-000 11 11 2019 - 2023" is a number and a period.
    private const string NoTail = @"(?!(?<=\d[\s\-\u2010-\u2015])\d\d\s)";

    // Two points in time after each other, the second perhaps only a year, or a full date. With the day first both
    // marks are the same, so that "08-12 2019 30" stays a number.
    [GeneratedRegex(
        @"(?<!\d)(?:" + Point + "(?:" + Dash + @"|\s+)" + Point + "|" + NoTail + Point + Dash + Year + "|"
        + ShortPoint + @"\s+[\-\u2010-\u2015]{1,2}\s+" + ShortPoint + "|"
        + YearFirst + "|" + NoTail + Day + "(?<mark>" + Mark + "| )" + Month + @"\k<mark>" + Year + @")(?!\d)",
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
