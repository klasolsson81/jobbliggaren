using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Whether something around a phone number says that it is another's: an employer's, a referee's or a relative's (#2556).
/// It is asked about a number above the first job, education or reference, where the first one is otherwise taken for the
/// user's. That it is written with capitals says nothing: a workplace, a town, a title and a driving licence are too. The
/// words are data (<see cref="ProfileLinkVocabulary"/>).
/// </summary>
internal sealed class AnothersNumber(
    string[] lines, IReadOnlyList<DetectedHeading> headings, string? name, string? ownEmail, CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    /// <summary>Whether a number on the line may be another's.</summary>
    internal bool MayStandOn(int line) => MayStandOn(line, 0, isAmongTheUsers: false);

    // Above the first line that is asked nothing says whose the number is. Below the first job (isAmongTheUsers) neither the
    // user's name nor their address takes a sign away.
    private bool MayStandOn(int line, int from, bool isAmongTheUsers)
    {
        DetectedHeading? heading = headings.TakeWhile(heading => heading.Line <= line).Select(heading => (DetectedHeading?)heading).LastOrDefault();
        var isUnderContact = heading?.Kind == ParsedSectionKind.Contact;
        var start = Math.Max(from, isUnderContact ? heading!.Value.Line : 0);
        for (var i = start; i <= line; i++)
        {
            var text = isUnderContact && i == heading!.Value.Line ? heading!.Value.InlineContent ?? string.Empty : lines[i];
            if (HoldsAWordForAnother(text, isProse: i != line && EntryBoundaries.IsProseLine(Plain(text).TrimEnd(':'))))
                return true;
        }

        if (!isAmongTheUsers && IsNextToTheUsersAddress(line))
            return false;

        var above = LineAbove(line);
        if (ProfileLinkReader.IsOnlyACompany(above, lexicon, places) || ProfileLinkReader.NamesAnotherBesideARole(above, lexicon, places)
            || IsBelowAnothersTitle(line, isAmongTheUsers))
        {
            return true;
        }

        if (NamesAPersonAndARole(lines[line]))
            return true;

        // The first line is the user's, also when its name was not recognised.
        var isFirst = Array.FindIndex(lines, text => !string.IsNullOrWhiteSpace(text)) == line;
        var (first, last) = ParagraphAround(line);
        if (!isAmongTheUsers && (isFirst || (name is not null && lines[first..(last + 1)].Any(text => text.Contains(name, StringComparison.OrdinalIgnoreCase)))))
            return false;

        // Apart from the user's name a name alone is enough. Beside the CV's own address it is not, unless the address is made of it.
        var isBesideAnAddress = !isAmongTheUsers && ownEmail is not null && lines[first..(last + 1)].Any(text => text.Contains(ownEmail, StringComparison.Ordinal));
        return Names(above)
            || NamesBeside(lines[line]).Any(other => !isBesideAnAddress || ProfileLinkReader.IsMadeOf(ownEmail!, other))
            || (first < line && lines.Take(first).Where(text => !string.IsNullOrWhiteSpace(text)).Skip(1).Any()
                && (Names(lines[first]) || lines[(line + 1)..(last + 1)].Any(text => DatePatterns.DateRange().IsMatch(text))));
    }

    // On the line with an address that is made of the user's name, or with nothing but contact details and no other number
    // between the two.
    private bool IsNextToTheUsersAddress(int line)
    {
        var address = TheUsersAddress(isAmongOthers: false);
        return address >= 0 && lines[(Math.Min(line, address) + (line == address ? 0 : 1))..Math.Max(line, address)].All(text =>
            !string.IsNullOrWhiteSpace(text) && !PhoneNumberReader.EndsTheContactPart(text) && !Names(text)
            && text.Count(char.IsAsciiDigit) < FewestDigitsOfANumber);
    }

    // Fewer stand in a postal address ("Exempelgatan 5, 412 58 Göteborg").
    private const int FewestDigitsOfANumber = 7;

    /// <summary>Whether the CV's own address holds the user's first name, and not only a surname that others share.</summary>
    internal bool HasTheUsersFirstNameInTheAddress => name is not null && ownEmail is not null && ProfileLinkReader.HoldsTheFirstName(ownEmail, name);

    private int? _address, _addressAmongOthers;

    // The line with the CV's own address when that is made of the user's name, or -1. Every contact section asks.
    private int TheUsersAddress(bool isAmongOthers) =>
        isAmongOthers ? _addressAmongOthers ??= FindTheUsersAddress(true) : _address ??= FindTheUsersAddress(false);

    private int FindTheUsersAddress(bool isAmongOthers)
    {
        if (name is null || ownEmail is null || !ProfileLinkReader.IsMadeOf(ownEmail, name))
            return -1;

        var address = Array.FindIndex(lines, text => text.Contains(ownEmail, StringComparison.Ordinal));
        return address >= 0 && IsSharedAddress(lines, address, ownEmail, name, isAmongOthers, lexicon) ? -1 : address;
    }

    /// <summary>
    /// Whether lines below the first job are the user's own: the CV's own address stands there and is made of the user's name,
    /// or, under a contact heading, the name itself does.
    /// </summary>
    internal bool AreTheUsers(int first, int last, bool isUnderContact) =>
        name is not null && ((TheUsersAddress(isAmongOthers: !isUnderContact) is var address && address >= first && address <= last)
            || (isUnderContact && lines[first..(last + 1)].Any(text => text.Contains(name, StringComparison.OrdinalIgnoreCase))));

    /// <summary>
    /// Whether lines below the first job that neither the user's name nor their address stands in hold only contact details, no word
    /// for another and no other person's address. Under a heading such as "Personuppgifter" they are then taken for the user's.
    /// </summary>
    internal bool HoldNothingOfAnothers(int first, int last) => Enumerable.Range(first, last - first + 1).All(i =>
        IsOfDetails(i) && !HoldsAWordForAnother(lines[i], isProse: false) && !HoldsAnothersAddress(lines[i]));

    /// <summary>
    /// Whether a number on such a line may be another's all the same: something says so, another person's address stands beside
    /// it, or something else than contact details stands on its line, in the lines right above it, or between it and the user's name or address.
    /// </summary>
    internal bool MayStandAmongTheUsers(int line, int first, int last, bool isUnderContact)
    {
        var address = TheUsersAddress(isAmongOthers: !isUnderContact);
        return (AreTheUsers(first, last, isUnderContact) && !(IsJoined(-1) || IsJoined(1))) || IsBelowAnotherWord() || (line < last && Names(lines[line + 1]))
            || MayStandOn(line, first, isAmongTheUsers: true)
            || Enumerable.Range(line - 1, 3).Any(i => i >= first && i <= last && HoldsAnothersAddress(lines[i]));

        // "Kontoret" and a street, right above the number.
        bool IsBelowAnotherWord()
        {
            for (var i = line - 1; i >= first && i != address && !string.IsNullOrWhiteSpace(lines[i]) && !lines[i].Contains(name!, StringComparison.OrdinalIgnoreCase); i--)
            {
                if (!IsOfDetails(i))
                    return true;
            }

            return false;
        }

        bool IsJoined(int step)
        {
            for (var i = line; i >= first && i <= last; i += step)
            {
                if (i != line && (i == address || lines[i].Contains(name!, StringComparison.OrdinalIgnoreCase)))
                    return true;

                if (!IsOfDetails(i))
                    return false;

                if (i == address || lines[i].Contains(name!, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }

    /// <summary>Whether the line is empty or holds nothing but contact details.</summary>
    internal bool IsOfDetails(int line) =>
        name is not null && (string.IsNullOrWhiteSpace(lines[line]) || ProfileLinkReader.HoldsOnlyContactDetails(lines[line], name, lexicon, places));

    private bool HoldsAnothersAddress(string text) =>
        ContactPatterns.Email().Matches(text).Any(email => !ProfileLinkReader.IsMadeOf(email.Value, name!) && (email.Value != ownEmail || HasAnAddressMadeOfTheName));

    private bool? _hasAnAddressMadeOfTheName;

    // Then the CV's first address, not made of it, is another's too.
    private bool HasAnAddressMadeOfTheName => _hasAnAddressMadeOfTheName ??=
        lines.Any(line => ContactPatterns.Email().Matches(line).Any(email => ProfileLinkReader.IsMadeOf(email.Value, name!)));

    private HashSet<int>? _headingLines;

    private HashSet<int> HeadingLines => _headingLines ??= [.. headings.Select(heading => heading.Line)];

    // The lines around it, up to an empty line or a heading that the import knows.
    private (int First, int Last) ParagraphAround(int line)
    {
        var (first, last) = (line, line);
        while (first > 0 && !string.IsNullOrWhiteSpace(lines[first - 1]) && !HeadingLines.Contains(first - 1) && !HeadingLines.Contains(first))
            first--;
        while (last + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[last + 1]) && !HeadingLines.Contains(last + 1))
            last++;

        return (first, last);
    }

    /// <summary>Whether the line is only a word for another ("Referens", "Kontaktperson:").</summary>
    internal static bool IsALabelForAnother(string line) =>
        ProfileLinkVocabulary.Shipped.WordsForAnother.Contains(Plain(line).TrimEnd(':').TrimEnd().ToLowerInvariant());

    /// <summary>
    /// Whether an address made of the user's name may be another's all the same: right above it stands a person whose name it is
    /// made of too ("Anna Testsson"), or, among the jobs, a workplace that shares the name ("Testssons Åkeri").
    /// </summary>
    internal static bool IsSharedAddress(
        string[] lines, int address, string email, string name, bool isAmongOthers, CvParsingLexiconData lexicon) =>
        lines[Math.Max(0, address - LinesAbove)..(address + 1)].Where(line => !line.Contains(name, StringComparison.OrdinalIgnoreCase)).Any(line =>
            ProfileLinkReader.PartsOf(line, lexicon).Exists(part => ContactPatterns.TryPersonName(part, lexicon.NameParticles, out var other)
                && !ProfileLinkReader.IsAFormOf(other, name) && ProfileLinkReader.IsMadeOf(email, other))
            || (isAmongOthers && WordsOf(line).Any(word => name.Split(' ').Any(part =>
                email.Contains(part, StringComparison.OrdinalIgnoreCase) && (word.Equals(part, StringComparison.OrdinalIgnoreCase)
                    || word.Equals(part + "s", StringComparison.OrdinalIgnoreCase))))));

    private const int LinesAbove = 3;

    /// <summary>
    /// Whether the line is a heading over jobs or educations that the import does not read as one, because of a mark in
    /// front of it or a space between its letters ("• Erfarenhet", "E R F A R E N H E T").
    /// </summary>
    internal static bool IsADecoratedHeadingOfOthers(string line, CvParsingLexiconData lexicon) =>
        Plain(line) is var plain && plain.Length < line.Trim().Length
        && CvHeadingDetector.KindOfHeadingLine(plain, lexicon) is ParsedSectionKind.Experience or ParsedSectionKind.Education;

    // "växel 08-465 004 05", "Närmast anhörig: ...", "kontakt Anna Andersson", "ring Anna". A sentence further up may hold the
    // first kind of word ("Goda referenser finns.").
    private bool HoldsAWordForAnother(string text, bool isProse)
    {
        var words = WordsOf(text);
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i].ToLowerInvariant();
            var known = ProfileLinkVocabulary.Shipped;
            if ((!isProse && known.WordsForAnother.Contains(word))
                || (known.WordsBeforeAName.Contains(word) && IsAnothersPart(words, i + 1))
                || ((known.PhoneCaptions.Contains(word) || IsAContactHeading(word)) && IsAnothersPart(words, i + 1) && IsAnothersPart(words, i + 2)))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] WordsOf(string text) =>
        [.. Plain(text).Split([' ', '\t', '\u00a0', '/', '|', ':', ',', ';', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim('.', '-', '\u2013', '\u2022', '\u00b7')).Where(word => word.Length > 0)];

    private bool IsAContactHeading(string word) =>
        lexicon.HeadingMap.TryGetValue(word, out var kind) && kind == ParsedSectionKind.Contact;

    // A word written like a part of a name, and not of the user's. "KONTAKT OM MIG" are two headings beside each other.
    private bool IsAnothersPart(string[] words, int index) =>
        index < words.Length && char.IsUpper(words[index][0]) && !ProfileLinkReader.IsAContactWord(words[index])
        && !lexicon.HeadingMap.ContainsKey(words[index].ToLowerInvariant())
        && !(index + 1 < words.Length && lexicon.HeadingMap.ContainsKey($"{words[index]} {words[index + 1]}".ToLowerInvariant()))
        && !(name ?? string.Empty).Contains(words[index], StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// "Chef Chefsson, 08-465 004 05", "Chef Chefsson 08-465 004 05", "08-465 004 05 (Chef Chefsson)". Beside a line between the
    /// two it may be the user's title.
    /// </summary>
    internal bool IsBesideAnothersName(string line) => NamesBeside(line).Any();

    private IEnumerable<string> NamesBeside(string line) =>
        TextBesideANumber(line).SelectMany(text => (string[])
            [text.Before[(text.Before.LastIndexOfAny([',', ':', '|']) + 1)..], text.Before.Split(',', ':')[0], text.After.Split(',', '|')[0]])
            .Select(text => text.Trim([.. Marks])).Where(Names);

    // "Chef Chefsson, VD, 08-465 004 05", "08-465 004 05 | Chef Chefsson, VD". After a title the name may be a workplace's.
    private bool NamesAPersonAndARole(string line) =>
        TextBesideANumber(line).SelectMany(text => (string[])[text.Before, text.After])
            .Select(text => ProfileLinkReader.PartsOf(text, lexicon)).Any(IsAPersonAndARole);

    // Each number is asked with the text up to the ones beside it, so a line of many numbers is read once.
    private IEnumerable<(string Before, string After)> TextBesideANumber(string line)
    {
        if (name is not null && line.Contains(name, StringComparison.OrdinalIgnoreCase))
            yield break;

        var runs = ContactPatterns.PhoneOverLines().Matches(line).Where(run => ContactPatterns.IsPhoneShaped(run.Value)).ToList();
        for (var i = 0; i < runs.Count; i++)
        {
            var run = runs[i];
            var start = i == 0 ? 0 : runs[i - 1].Index + runs[i - 1].Length;
            var end = i == runs.Count - 1 ? line.Length : runs[i + 1].Index;

            // A postal code at the end of the run has its town after it.
            yield return (line[start..run.Index].TrimEnd([.. Marks]),
                PhoneNumberReader.IsWhole(run.Value) ? line[(run.Index + run.Length)..end].TrimStart([.. Marks]) : string.Empty);
        }
    }

    // Written like a name, and neither the user's nor a title, a contact word or a place that the import knows.
    private bool Names(string text) => IsAnothersName(text) && !ProfileLinkReader.IsARole(text, lexicon, places)
        && text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is var words
        && words[^1].Length > 1 && !words.Any(ProfileLinkReader.IsAContactWord)
        && !ProfileLinkVocabulary.Shipped.WordsBeforeAPlace.Contains(words[0].ToLowerInvariant())
        && new EmployerFirstHeader(lexicon, places) is var header && !header.IsPlace(text) && !header.IsPlace(words[0]);

    // "Chef Chefsson, Platschef", "Platschef: Chef Chefsson", or the name on the line above the title.
    private bool IsBelowAnothersTitle(int line, bool isAmongTheUsers)
    {
        var above = LineAbove(line);

        // After a title and a comma it may be a town or a company that the import does not know ("Säljare, Västra Frölunda").
        if (above.Split(':') is [var title, var after] && IsARole(title) && NamesAPerson(after))
            return true;

        var parts = ProfileLinkReader.PartsOf(above, lexicon);
        return parts is [var only]
            ? IsARole(only) && line > 1 && NamesAPerson(lines[line - 2]) && (isAmongTheUsers || !IsBelowTheUsersName(line - 2))
            : IsAPersonAndARole(parts) && (isAmongTheUsers || !IsBelowTheUsersName(line - 1));
    }

    // Right below the user's name it is the user's own workplace and title ("Volvo Cars, Montör").
    private bool IsBelowTheUsersName(int line) => name is not null && LineAbove(line).Contains(name, StringComparison.OrdinalIgnoreCase);

    private bool IsAPersonAndARole(List<string> parts) => parts.Count > 1 && NamesAPerson(parts[0]) && parts.Skip(1).Any(IsARole);

    private bool IsARole(string text) => ProfileLinkReader.IsARole(text, lexicon, places);

    private bool NamesAPerson(string text) => Names(text) && !lexicon.IsOrganisation(text.Trim());

    // What can stand between a number and a name beside it.
    private const string Marks = " \t\u00a0()-\u2013\u2014:,|.";

    // A longer or shorter form of the user's name is the user's too ("Testa Maria Testsson").
    private bool IsAnothersName(string text) =>
        name is not null && ContactPatterns.TryPersonName(text.Replace('.', ' '), lexicon.NameParticles, out var other) && !ProfileLinkReader.IsAFormOf(other, name);

    private string LineAbove(int line) => line > 0 ? lines[line - 1] : string.Empty;

    // Without marks in front, and with the letters of "E R F A R E N H E T" together.
    private static string Plain(string line)
    {
        var text = line.Trim().TrimStart([.. line.Where(c => !char.IsLetterOrDigit(c) && c is not ('+' or '(')).Distinct()]);
        var letters = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return letters.Length > "cv".Length && Array.TrueForAll(letters, letter => letter.Length == 1 && char.IsLetter(letter[0]))
            ? string.Concat(letters)
            : text;
    }
}
