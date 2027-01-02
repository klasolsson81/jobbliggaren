using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The CV's phone number (#2556): the first run of digits written like one, above the first job,
/// education or reference. From there on a number may be an employer's or a referee's, and only the user's own contact lines
/// are read, as after a refused run. A run is refused when it goes on over a line break or holds digits that are part of
/// something else:
/// <list type="bullet">
/// <item>what follows the host in a web address ("linkedin.com/in/testa-0701740605"), and an e-mail address from its
/// first letter on;</item>
/// <item>a user name after a service's label and a colon ("LinkedIn: testa-0701740605");</item>
/// <item>a personnummer, in every form the redactor knows;</item>
/// <item>the dates of a period ("2021-05 - 2024-08", "05-21 - 08-24"), and a full date with the year first or last.</item>
/// </list>
/// <para>After a refusal only the user's own contact lines are read (<see cref="ProfileLinkReader.OwnLines"/>), and
/// there only a number that is whole and stands by itself. Somebody else's number, a date or half a number is worse than
/// none, so when it cannot be told the phone is empty. A number that was broken over two lines is made whole.</para>
/// <para>A refused run with too few or too many digits was no number in the first place. The next run is then taken, as
/// if nothing had been refused, unless the user's own contact lines hold another number. If that one may be cut off, or
/// has other digits beside it, nothing is read: the next number in the CV is likely somebody else's.</para>
/// </summary>
internal static partial class PhoneNumberReader
{
    /// <param name="lines">The whole CV.</param>
    /// <param name="firstOfOthers">The line where the first job, education or reference begins. From there on only the user's
    /// own contact lines are read.</param>
    /// <param name="ownParts">The user's own contact lines. Enumerated only when the first number is not taken.</param>
    /// <param name="mayBeAnothers">Whether something says that a number on the line is another's. It is then read only from the
    /// user's own contact lines.</param>
    /// <param name="isOfDetails">Whether the line holds nothing but contact details. Asked about a number below the user's address.</param>
    internal static string? First(
        string[] lines, int firstOfOthers, IEnumerable<ProfileLinkReader.OwnPart> ownParts, Func<int, bool>? mayBeAnothers = null,
        Func<int, bool>? isOfDetails = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(ownParts);

        var text = string.Join('\n', lines);
        var othersStart = Math.Min(text.Length, lines.Take(firstOfOthers).Sum(line => line.Length + 1));
        string? covered = null;
        var hasPassedOne = false;
        var passedNumberEnd = -1;
        foreach (Match run in ContactPatterns.PhoneOverLines().Matches(text))
        {
            // The run may begin on the line above the heading.
            if (run.Index + run.Length > othersStart)
            {
                hasPassedOne = true;
                break;
            }

            // "070/000 00 00" is not read, and its second half is no number.
            if (IsSecondHalfAfterAMark(text, run))
            {
                (hasPassedOne, passedNumberEnd) = (true, run.Index + run.Length);
                continue;
            }

            var isShaped = ContactPatterns.IsPhoneShaped(run.Value);
            covered ??= string.Join('\n', text.Split('\n').Select(Covered));
            var isRefused = covered.AsSpan(run.Index, run.Length).ContainsAny(Refused);

            // A run of the wrong length is no number in itself, and the search goes on. It may still hold one, with other
            // digits beside or below it.
            if (!isShaped)
            {
                if (HoldsANumber(covered.AsSpan(run.Index, run.Length)) || HoldsANumberLikeAPersonnummer(run.Value, covered.AsSpan(run.Index, run.Length)))
                    passedNumberEnd = run.Index + run.Length;

                hasPassedOne |= isRefused || passedNumberEnd >= 0;
                continue;
            }

            var number = EndsAUserName(text, run.Index) ? null : isRefused ? BrokenNumber(covered, run) : WithoutOtherDigits(run.Value.Trim());
            // A date without marks or half a number is none, and the next one in the CV is likely somebody else's.
            if (number is not null && !IsWhole(number))
                number = null;

            if (number is not null && mayBeAnothers?.Invoke(text.AsSpan(0, run.Index).Count('\n')) == true)
            {
                hasPassedOne = true;
                break;
            }

            if (number is not null && !hasPassedOne)
                return number;

            var parts = Own().ToList();
            var own = parts.SelectMany(NumbersIn).ToList();
            var mayBeOwn = passedNumberEnd < 0
                ? own.Count == 0
                : own.TrueForAll(one => one is null) && IsWholeByItself(number)
                    && StandsInTheSameLines(text[passedNumberEnd..run.Index], parts);
            return number is not null && (mayBeOwn || own.Exists(one => one is not null && Digits(one) == Digits(number)))
                ? number
                : own.Find(one => one is not null);
        }

        if (!hasPassedOne)
            return null;

        var ownLast = Own().ToList();
        return ownLast.SelectMany(NumbersIn).FirstOrDefault(one => one is not null) ?? BelowTheAddress(text, ownLast, isOfDetails);

        // Below a heading that the CV has between the name and the title, the title may be another's.
        IEnumerable<ProfileLinkReader.OwnPart> Own() =>
            ownParts.Where(part => part.Title is null || text.Contains(part.Title, StringComparison.Ordinal));
    }

    /// <summary>The number in contact lines that stand alone, when it is both the first there and one in the user's own part of them.</summary>
    internal static string? FirstAndOwn(
        string[] lines, IEnumerable<ProfileLinkReader.OwnPart> ownParts, Func<int, bool> mayBeAnothers, Func<int, bool> isOfDetails) =>
        First(lines, 0, ownParts, isOfDetails: isOfDetails) is { } number && First(lines, lines.Length, [], mayBeAnothers) == number && IsWholeByItself(number) ? number : null;

    /// <summary>The first number in some of the CV's lines, when it is whole and nothing says that it is another's.</summary>
    internal static string? FirstIn(string[] lines, int first, int last, Func<int, bool> mayBeAnothers)
    {
        // A user name may stand below its label ("2019 - 2023 | LinkedIn", "testa-012345678").
        var label = first > 0 && EndsInAServiceLabel(lines[first - 1].AsSpan().TrimEnd()) ? ProfileLinkVocabulary.Shipped.ServiceLabels.First() : string.Empty;
        var number = First([label, .. lines[first..(last + 1)]], last - first + 2, [], line => mayBeAnothers(first + line - 1));
        return number is not null && lines[first..(last + 1)].Where((line, i) => i > 0 && Opens(line, number)
                && GoesOnFromAPersonnummer(string.Join('\n', lines[Math.Max(first, first + i - LinesOfAPersonnummer)..(first + i)]), number)).Any()
            ? null : number;
    }

    private static bool Opens(string line, string number) =>
        (Digits(number), Digits(line)) is var (digits, opening) && opening.Length > 0
        && (opening.StartsWith(digits, StringComparison.Ordinal) || digits.StartsWith(opening, StringComparison.Ordinal));

    // Whether the digits of the number are a personnummer together with the last ones above it.
    private static bool GoesOnFromAPersonnummer(string above, string number)
    {
        var digits = Digits(number);
        var tail = Digits(DigitsAtTheEnd().Match(above).Value);
        var together = tail[Math.Max(0, tail.Length - MaxDigitsOfAPersonnummer)..] + digits;
        return Enumerable.Range(0, together.Length - digits.Length).Any(start => ((int[])[10, MaxDigitsOfAPersonnummer])
            .Any(length => start + length <= together.Length && PersonnummerScanner.ScanWithGaps(together.Substring(start, length)).Count > 0));
    }

    private const int MaxDigitsOfAPersonnummer = 12;

    // With a blank line between each two digits.
    private const int LinesOfAPersonnummer = 2 * MaxDigitsOfAPersonnummer;

    [GeneratedRegex(@"[\d\s().\-\u2010-\u2015]+$", RegexOptions.CultureInvariant | RegexOptions.RightToLeft)]
    private static partial Regex DigitsAtTheEnd();

    // Whether digits and a slash, a full stop or a comma stand in front of the run, on its line, and it is too short or too
    // long to be a number of its own: "070/000 00 00", "(070) / 000 00 00". "1990/070-000 00 00" holds a whole one.
    private static bool IsSecondHalfAfterAMark(string text, Match run)
    {
        var mark = LastBeforeTheGap(text, run.Index);
        return mark > 0 && text[mark] is '/' or '.' or ',' && LastBeforeTheGap(text, mark) is >= 0 and var digit
            && char.IsAsciiDigit(text[digit]) && !IsWhole(run.Value.Split('\n')[0]);

        static int LastBeforeTheGap(string text, int at)
        {
            do
                at--;
            while (at >= 0 && text[at] is ' ' or '\t' or '\u00a0' or '(' or ')');

            return at;
        }
    }

    // "testa-012345678" below "LinkedIn".
    private static bool EndsAUserName(string text, int start)
    {
        if (start < 2 || text[start - 1] is not ('-' or '_' or '.') || !char.IsLetter(text[start - 2]))
            return false;

        var line = text.LastIndexOf('\n', start - 1);
        return line > 0 && EndsInAServiceLabel(text.AsSpan(text.LastIndexOf('\n', line - 1) + 1, line - text.LastIndexOf('\n', line - 1) - 1).TrimEnd());
    }

    // "070-000 00 00 412 58" is a whole number and a postal code. Null when it cannot be told where the number ends.
    private static string? WithoutOtherDigits(string run)
    {
        var whole = WhiteSpace().Matches(run).Select(space => run[..space.Index].TrimEnd(' ', '-', '\u2010', '\u2011', '\u2012', '\u2013', '\u2014', '\u2015'))
            .Where(IsWhole).DistinctBy(Digits).ToList();
        return IsWhole(run) || whole.Count == 0 ? run : whole is [var number] ? number : null;
    }

    // Whether the number has a length that one can have, and its digits are no personnummer.
    private static bool IsWholeByItself(string? number) =>
        number is not null && IsWhole(number) && PersonnummerScanner.ScanWithGaps(Digits(number)).Count == 0;

    // The first number below the user's own address, with nothing but contact details between the two.
    private static string? BelowTheAddress(string text, IEnumerable<ProfileLinkReader.OwnPart> parts, Func<int, bool>? isOfDetails)
    {
        if (AddressIn(parts) is not { } address || text.IndexOf(address, StringComparison.Ordinal) is not (>= 0 and var at))
            return null;

        var rest = text[(at + address.Length)..];
        var covered = string.Join('\n', rest.Split('\n').Select(Covered));
        if (ContactPatterns.PhoneOverLines().Matches(rest).FirstOrDefault(run => ContactPatterns.IsPhoneShaped(run.Value)) is not { } first
            || IsSecondHalfAfterAMark(rest, first) || rest.AsSpan(0, first.Index).Contains('@') || !StandsInTheSameLines(rest[..first.Index], [])
            || rest[..first.Index].Split('\n').Any(EndsTheContactPart) || !EndsItsItem(covered, first))
        {
            return null;
        }

        if (isOfDetails?.Invoke(text.AsSpan(0, at + address.Length + first.Index).Count('\n')) == false)
            return null;

        var number = covered.AsSpan(first.Index, first.Length).ContainsAny(Refused) ? BrokenNumber(covered, first)
            : IsWhole(first.Value) ? first.Value.Trim() : null;
        // Without the word in front of it on its line ("Telefon:").
        var line = rest.LastIndexOf('\n', first.Index) + 1;
        var above = rest[..(rest.AsSpan(line, first.Index - line).ContainsAnyInRange('0', '9') ? first.Index : line)];
        return number is null || GoesOnFromAPersonnummer(above, number) ? null : number;
    }

    // "08-465 004 05 Chef Chefsson" names whose it is. Only contact details and words for them may stand after it.
    private static bool EndsItsItem(string covered, Match run)
    {
        var after = FirstItem(covered[(run.Index + run.Length)..].Split('\n')[0]);
        return ProfileLinkReader.IsPhoneCaption(Bare(after))
            || after.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(ProfileLinkReader.IsAContactWord);
    }

    private static string? AddressIn(IEnumerable<ProfileLinkReader.OwnPart> parts) =>
        parts.SelectMany(part => part.Lines.Take(part.Last + 1).Skip(part.First))
            .Select(line => ContactPatterns.Email().Match(line)).FirstOrDefault(email => email.Success)?.Value;

    // Whether nothing but contact details and words for them stand between a number that was passed and the next one, or
    // between the user's own address and it. Below a blank line or any other word the next number may be another's.
    private static bool StandsInTheSameLines(string between, IEnumerable<ProfileLinkReader.OwnPart> parts)
    {
        if (AddressIn(parts) is { } address && between.LastIndexOf(address, StringComparison.Ordinal) is >= 0 and var at)
            between = between[(at + address.Length)..];

        return !BlankLine().IsMatch(between)
            && between.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(ProfileLinkReader.IsAContactWord);
    }

    // Whether enough digits for a phone number stand after each other, over line breaks too.
    private static bool HoldsANumber(ReadOnlySpan<char> run)
    {
        foreach (var part in run.SplitAny(Cover, PersonnummerCover))
        {
            var text = run[part].ToString();
            if (NumberStart().Match(text) is { Success: true } start && Digits(text[start.Index..]) is var digits
                && (digits.Length > MaxDigits || ContactPatterns.IsPhoneShaped(digits)))
                return true;
        }

        return false;
    }

    // Whether digits that are taken for a personnummer are written as a whole phone number. They are not read, but the
    // number may be the user's own.
    private static bool HoldsANumberLikeAPersonnummer(string run, ReadOnlySpan<char> covered)
    {
        for (var start = covered.IndexOf(PersonnummerCover); start >= 0;)
        {
            var end = start;
            while (end < run.Length && (covered[end] == PersonnummerCover || char.IsAsciiDigit(run[end])))
                end++;
            while (start > 0 && (char.IsAsciiDigit(run[start - 1]) || run[start - 1] == '+'))
                start--;

            var number = run[start..end].Trim();
            if (NumberStart().Match(number) is { Success: true, Index: 0 } && LengthOf(number, readsPersonnummer: false) is var length
                && Digits(number).Length is var digits && digits >= length.Min && digits <= length.Max)
                return true;

            var next = covered[end..].IndexOf(PersonnummerCover);
            start = next < 0 ? -1 : end + next;
        }

        return false;
    }

    /// <summary>Whether a run of digits is one that could be a phone number, whole or cut off.</summary>
    internal static bool IsNumber(string run) =>
        ContactPatterns.Phone().Matches(Covered(run)).Any(number => ContactPatterns.IsPhoneShaped(number.Value));

    /// <summary>The periods and the full dates in the line, in order.</summary>
    internal static MatchCollection DatesIn(string line) => Dates().Matches(line);

    /// <summary>
    /// Whether the contact lines end at this one: it holds a period, or a number with a word before it that does not name a
    /// phone number ("Referens: 08-465 004 05").
    /// </summary>
    internal static bool EndsTheContactPart(string line) =>
        DatesIn(line).Any(dates => !dates.Groups["day"].Success) || ItemsWithANumber(line).Any(item => !item.StandsAlone);

    /// <summary>The line without its full date, or null when it holds none.</summary>
    internal static string? WithoutAFullDate(string line) =>
        DatesIn(line) is [var date] && date.Groups["day"].Success ? line.Remove(date.Index, date.Length).Trim() : null;

    // ── The user's own contact lines ────────────────────────────────────────────────────────────────

    /// <param name="Run">The digits as they are written.</param>
    /// <param name="StandsAlone">Nothing stands beside them but a word for a phone number ("Tel:", "(mobil)").</param>
    /// <param name="Opens">They open the line.</param>
    /// <param name="Ends">They end it.</param>
    private readonly record struct ItemWithANumber(string Run, bool StandsAlone, bool Opens, bool Ends);

    // The phone numbers on the lines, in order, with null for one that is not surely whole.
    private static IEnumerable<string?> NumbersIn(ProfileLinkReader.OwnPart part)
    {
        for (var i = part.First; i <= part.Last; i++)
        {
            foreach (var item in ItemsWithANumber(part.Lines[i]).Where(item => item.StandsAlone && part.MayHoldTheNumber(i)))
            {
                var above = item.Opens ? NextLine(part.Lines, i, -1) : string.Empty;
                var below = item.Ends ? Covered(NextLine(part.Lines, i, 1)).Trim() : string.Empty;
                yield return IsSecondHalf(item.Run, above) ? null : WholeNumber(item.Run, below);
            }
        }
    }

    // The number, made whole with the line below if it was cut off. Null when it is no phone number, or may be half of one.
    private static string? WholeNumber(string run, string below)
    {
        var (digits, length) = (Digits(run), LengthOf(run));
        if (digits.Length < length.Min)
        {
            var rest = FirstItem(below);
            return rest.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c)) ? Joined(run, rest) : null;
        }

        // "08-000 00 00" above "5": nothing says which of them the last digit belongs to. How long a number from another
        // country is, is never known.
        var next = below.TakeWhile(char.IsAsciiDigit).Count();
        var ends = next == 0 || IsWhole(below) || (length.Max < MaxDigits && digits.Length + next > length.Max);
        return digits.Length <= length.Max && ends ? run : null;
    }

    // Whether the run may go on from the line above ("+46 70" above "000 00 00"), or is a user name below its label.
    private static bool IsSecondHalf(string run, string above) =>
        ProfileLinkReader.IsServiceCaption(above)
        || (!IsMobileNumber(run) && Tail(Covered(above).TrimEnd()) is { Length: > 0 } tail && !IsWhole(tail));

    // The digits at the end of a line, from the first that a phone number can begin with.
    private static string Tail(string line)
    {
        var start = line.Length;
        while (start > 0 && (char.IsWhiteSpace(line[start - 1])
            || line[start - 1] is (>= '0' and <= '9') or '+' or '(' or ')' or '-' or (>= '\u2010' and <= '\u2015')))
            start--;

        return NumberStart().Match(line, start) is { Success: true } first ? line[first.Index..] : string.Empty;
    }

    private static string NextLine(IReadOnlyList<string> lines, int index, int step)
    {
        do
        {
            index += step;
        }
        while (index >= 0 && index < lines.Count && string.IsNullOrWhiteSpace(lines[index]));

        return index >= 0 && index < lines.Count ? lines[index].Trim() : string.Empty;
    }

    private static IEnumerable<ItemWithANumber> ItemsWithANumber(string line)
    {
        var covered = Covered(line);

        // A mark at either end is no text of its own: "08-" goes on in the next line.
        var (opens, ends) = (covered.TakeWhile(c => !IsText(c)).Count(), covered.Length - covered.Reverse().TakeWhile(c => !IsText(c)).Count());
        var start = 0;
        foreach (var end in InlineSeparators.Pattern().Matches(line).Select(separator => separator.Index).Append(line.Length))
        {
            var item = covered[start..end];
            var runs = ContactPatterns.Phone().Matches(item).Where(run => ContactPatterns.IsPhoneShaped(run.Value)).ToList();
            if (runs is [var run, ..])
            {
                var (before, after) = (Bare(item[..run.Index]), Bare(item[(run.Index + run.Length)..]));
                yield return new ItemWithANumber(
                    run.Value.Trim(),
                    runs.Count == 1 && (before.Length == 0 || ProfileLinkReader.IsPhoneCaption(before))
                        && (after.Length == 0 || ProfileLinkReader.IsPhoneCaption(after)),
                    start + run.Index <= opens,
                    start + run.Index + run.Length >= ends);
            }

            start = Math.Min(end + 1, line.Length);
        }

        static bool IsText(char c) => char.IsLetterOrDigit(c) || c is Cover or PersonnummerCover;
    }

    // Without what is covered, and without icons, brackets and marks at the ends.
    private static string Bare(string text) =>
        string.Concat(text.Where(c => c is not (Cover or PersonnummerCover))).Trim().Trim(text.Where(c => !char.IsLetterOrDigit(c) && c != ':').Distinct().ToArray());

    // ── What a whole number looks like ──────────────────────────────────────────────────────────────

    internal static bool IsWhole(string run) =>
        LengthOf(run) is var length && Digits(run).Length is var digits && digits >= length.Min && digits <= length.Max;

    private static bool IsMobileNumber(string run) =>
        LengthOf(run) is var (min, max) && min == max && Digits(run).Length == min;

    // A number that was broken over two lines, when the run holds nothing else.
    private static string? BrokenNumber(string covered, Match run)
    {
        var lines = covered.Substring(run.Index, run.Length)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines is not [var first, var second] || $"{first}{second}".AsSpan().ContainsAny(Refused))
            return null;

        var end = run.Index + run.Length;
        while (end < covered.Length && covered[end] != '\n' && char.IsWhiteSpace(covered[end]))
            end++;

        var endsItsLine = end == covered.Length || covered[end] == '\n' || InlineSeparators.Pattern().IsMatch(covered[end].ToString());
        return Joined(first, second) is { } number && (endsItsLine || IsMobileNumber(number)) ? number : null;
    }

    // The two halves as one number. A mobile number has one length. Any other has several, so its first half must be too
    // short to be one, with more than the area code in it ("Lgh 0903"), and the second no postal code.
    private static string? Joined(string first, string second)
    {
        // "070-" above "000 00 00" is "070-000 00 00".
        var number = first[^1] is '-' or (>= '\u2010' and <= '\u2015') ? first + second : $"{first} {second}";
        return IsMobileNumber(number)
            || (IsWhole(number) && Digits(first).Length < LengthOf(number).Min && DigitGroups().Count(first) > 1 && Digits(second).Length != 5)
                ? number
                : null;
    }

    // As many as a number with its country code can have.
    private const int MaxDigits = 15;

    // How many digits a number that begins like this one may have. No number has the length (int.MaxValue, 0), so a run
    // that is not written as a phone number is never whole.
    private static (int Min, int Max) LengthOf(string run, bool readsPersonnummer = true)
    {
        var none = (int.MaxValue, 0);
        var digits = Digits(run);
        var groups = DigitGroups().Matches(run).Select(group => group.Value).ToArray();

        // A year, unless three digits stand in front of it: "070-555 2012". A day and a month have two.
        if (groups.Length == 0 || groups.Where((group, i) => i > 0 && group.Length == 4 && group[..2] is "19" or "20" && groups[i - 1].Length != 3).Any())
            return none;

        var isInternational = run.StartsWith('+');
        var isWithZeros = !isInternational && digits.StartsWith("00", StringComparison.Ordinal);

        // A run written as a phone number is asked as one.
        var isWrittenAsOne = groups[0].Length == 3 && !isInternational && !isWithZeros;
        if (readsPersonnummer && !isWrittenAsOne && PersonnummerScanner.ScanWithGaps(digits).Count > 0)
            return none;

        if (isInternational || isWithZeros)
        {
            var prefix = isWithZeros ? 2 : 0;
            if (!digits.AsSpan(prefix).StartsWith("46"))
                return isWithZeros && digits is [_, _, '0', ..] ? none : (prefix + 8, MaxDigits);

            // "+46 (0)70": the zero is written, and is no part of the number.
            prefix += 2;
            if (digits.Length > prefix && digits[prefix] == '0')
                prefix++;

            return digits.Length > prefix && digits[prefix] == '7' ? (prefix + 9, prefix + 9) : (prefix + 7, prefix + 9);
        }

        var isMobile = digits.StartsWith("07", StringComparison.Ordinal);
        return groups[0].Length switch
        {
            2 when groups[0] == "08" && !IsWrittenAsADate(groups) => (8, 10),
            3 when !isMobile => (8, 10),
            4 when !isMobile => (9, 10),
            3 or 4 => (10, 10),
            // "07012 34567", "07 01 23 45 67".
            _ when groups.Length == 1 || (isMobile && digits.Length == 10) => (isMobile ? 10 : 9, 10),
            _ => none,
        };
    }

    // Groups of two digits, as in "08-21-10-24".
    private static bool IsWrittenAsADate(string[] groups) =>
        groups is [_, { Length: 2 }, { Length: 2 }, ..] && (groups.Length != 4 || groups[3].Length != 2);

    private static string FirstItem(string line) =>
        (InlineSeparators.Pattern().Match(line) is { Success: true } separator ? line[..separator.Index] : line).Trim();

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));

    // No phone number holds it, so a covered run is never read as one.
    private const char Cover = '|';

    // The same, for the digits of what is taken for a personnummer.
    private const char PersonnummerCover = '\u0001';

    // A covered digit, or a line break of any kind.
    private static readonly SearchValues<char> Refused = SearchValues.Create("|\u0001\n\v\f\r\u0085\u2028\u2029");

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
        {
            for (var i = number.StartOffset; i < number.StartOffset + number.Length; i++)
                covered[i] = covered[i] == Cover ? Cover : PersonnummerCover;
        }

        // The digits next to the number are asked together.
        foreach (var ten in TenDigits().Matches(line).Select(match => match.Groups["ten"])
            .Where(ten => PersonnummerScanner.ScanWithGaps(Digits(ten.Value)).Count > 0))
        {
            for (var i = ten.Index; i < ten.Index + ten.Length; i++)
                covered[i] = covered[i] == Cover ? Cover : PersonnummerCover;
        }

        foreach (Match flat in FlatNumber().Matches(line))
            Hide(covered, flat.Index, flat.Length);

        // A foreign number has no known length, so the postal code would pass as its last digits.
        foreach (var code in PostalCodeAfterAForeignNumber().Matches(line).Select(match => match.Groups["code"]))
            Hide(covered, code.Index, code.Length);

        foreach (Match dates in Dates().Matches(line))
            Hide(covered, dates.Index, dates.Length);

        return covered.ToString();
    }

    private const int MaxLabelText = 40;

    private static bool EndsInAServiceLabel(ReadOnlySpan<char> text)
    {
        // "LinkedIn  profil" is the label "linkedin profil". No label is longer than the end that is looked at.
        var end = WhiteSpace().Replace(text[^Math.Min(text.Length, MaxLabelText)..].ToString(), " ");
        foreach (var label in ProfileLinkVocabulary.Shipped.ServiceLabels)
        {
            if (end.EndsWith(label, StringComparison.OrdinalIgnoreCase)
                && (end.Length == label.Length || !char.IsLetterOrDigit(end[^(label.Length + 1)])))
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
        + "(?<day>" + YearFirst + ")|" + NoTail + "(?<day>" + Day + "(?<mark>" + Mark + "| )" + Month + @"\k<mark>" + Year + @"))(?!\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Dates();

    // A host, and what follows it up to a space, a colon ("example.se/Tel:070-0000000") or a separator, one
    // part between each two slashes.
    [GeneratedRegex(
        @"(?<!\p{L})(?:\p{L}[\p{L}\d\-]{0,62}\.){1,8}\p{L}{2,}(?:[/?#](?<part>[^\s/:,;|\u2022\u00B7]*))+", RegexOptions.CultureInvariant)]
    private static partial Regex WebAddress();

    [GeneratedRegex(
        @":\s*(?:/?in/)?(?<name>[A-Za-z][A-Za-z\d\-_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex UserName();

    // "Lgh 0903" in a postal address.
    [GeneratedRegex(@"\b(?:lgh|lägenhet)\.?\s*(?:nr\.?\s*)?\d{4}(?!\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FlatNumber();

    [GeneratedRegex(@"(?<![\d+])(?:\d{2})?(?=(?<ten>\d{2}[ \t\u00a0./\-\u2010-\u2015]{1,3}\d(?:[ \t\u00a0./\-\u2010-\u2015]{0,3}\d){7})(?!\d))", RegexOptions.CultureInvariant)]
    private static partial Regex TenDigits();

    // "+47 40 11 11 11 412 58 Göteborg", "+47 40 11 11 11 0150 Oslo". "+358 40 123 4567 Testa" ends with the number's own digits.
    [GeneratedRegex(
        @"(?:\+|(?<!\d[ \t\u00a0()\-]{0,3})00)(?!46)(?:[\d \t\u00a0()\-]{8,24}?[ \t\u00a0](?<code>\d{3} \d{2})"
        + @"|(?:[ \t\u00a0()\-]{0,2}\d){10,12}[ \t\u00a0]+(?<code>\d{4,5}))(?=[ \t\u00a0]+\p{Lu}\p{Ll})",
        RegexOptions.CultureInvariant)]
    private static partial Regex PostalCodeAfterAForeignNumber();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant)]
    private static partial Regex BlankLine();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitGroups();

    [GeneratedRegex(@"\+|\b0", RegexOptions.CultureInvariant)]
    private static partial Regex NumberStart();
}
