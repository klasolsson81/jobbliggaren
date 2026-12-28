using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Whether something around a phone number says that it is another's: an employer's, a referee's or a relative's (#2556).
/// It is asked about a number above the first job, education or reference, where the first one is otherwise taken for the
/// user's. The words are data (<see cref="ProfileLinkVocabulary"/>).
/// </summary>
internal sealed class AnothersNumber(
    string[] lines, IReadOnlyList<DetectedHeading> headings, string? name, CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    /// <summary>Whether a number on the line may be another's.</summary>
    internal bool MayStandOn(int line)
    {
        DetectedHeading? heading = headings.TakeWhile(heading => heading.Line <= line).Select(heading => (DetectedHeading?)heading).LastOrDefault();
        var isUnderContact = heading?.Kind == ParsedSectionKind.Contact;
        var start = isUnderContact ? heading!.Value.Line : 0;
        for (var i = start; i <= line; i++)
        {
            var text = isUnderContact && i == start ? heading!.Value.InlineContent ?? string.Empty : lines[i];
            if (HoldsAWordForAnother(text, isProse: i != line && EntryBoundaries.IsProseLine(Plain(text).TrimEnd(':'))))
                return true;
        }

        // The name on the CV's first line is the user's, also when it was not recognised.
        return (Array.FindIndex(lines, text => !string.IsNullOrWhiteSpace(text)) != line && IsBesideAnothersName(lines[line]))
            || BelongsToTheLinesAround(line)
            || (heading is not null && line > heading.Value.Line && IsAnothersName(LineAbove(line)))
            || (heading is not null && !isUnderContact && PhoneNumberReader.EndsTheContactPart(lines[line]));
    }

    /// <summary>Whether the line is only a word for another ("Referens", "Kontaktperson:").</summary>
    internal static bool IsALabelForAnother(string line) =>
        ProfileLinkVocabulary.Shipped.WordsForAnother.Contains(Plain(line).TrimEnd(':').TrimEnd().ToLowerInvariant());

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
        var words = Plain(text).Split([' ', '\t', '\u00a0', '/', '|', ':', ',', ';', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim('.', '-', '\u2013', '\u2022', '\u00b7')).Where(word => word.Length > 0).ToArray();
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
    internal bool IsBesideAnothersName(string line)
    {
        if (name is not null && line.Contains(name, StringComparison.OrdinalIgnoreCase))
            return false;

        // Each number is asked with the text up to the ones beside it, so a line of many numbers is read once.
        var runs = ContactPatterns.PhoneOverLines().Matches(line).Where(run => ContactPatterns.IsPhoneShaped(run.Value)).ToList();
        for (var i = 0; i < runs.Count; i++)
        {
            var run = runs[i];
            var start = i == 0 ? 0 : runs[i - 1].Index + runs[i - 1].Length;
            var end = i == runs.Count - 1 ? line.Length : runs[i + 1].Index;
            var before = line[start..run.Index].TrimEnd([.. Marks]);
            // A postal code at the end of the run has its town after it.
            var after = PhoneNumberReader.IsWhole(run.Value) ? line[(run.Index + run.Length)..end].TrimStart([.. Marks]) : string.Empty;
            if (Names(before[(before.LastIndexOfAny([',', ':', '|']) + 1)..]) || Names(before.Split(',', ':')[0]) || Names(after.Split(',', '|')[0].TrimEnd([.. Marks])))
                return true;
        }

        return false;
    }

    // Written like a name, and neither the user's nor a title, a contact word or a place that the import knows.
    private bool Names(string text) => IsAnothersName(text) && !ProfileLinkReader.IsARole(text, lexicon, places)
        && text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is var words
        && !words.Any(ProfileLinkReader.IsAContactWord)
        && !ProfileLinkVocabulary.Shipped.WordsBeforeAPlace.Contains(words[0].ToLowerInvariant())
        && !new EmployerFirstHeader(lexicon, places).IsPlace(text);

    // "Chef Chefsson, Platschef", "Platschef: Chef Chefsson", or the name on the line above the title.
    private bool IsBelowAnothersTitle(int line)
    {
        var above = LineAbove(line);

        // After a title and a comma it may be a town or a company that the import does not know ("Säljare, Västra Frölunda").
        if (above.Split(':') is [var title, var after] && IsARole(title) && NamesAPerson(after))
            return true;

        var parts = ProfileLinkReader.PartsOf(above, lexicon);
        return parts is [var only]
            ? IsARole(only) && line > 1 && NamesAPerson(lines[line - 2])
            : parts.Count > 1 && NamesAPerson(parts[0]) && parts.Skip(1).Any(IsARole);

        bool IsARole(string text) => ProfileLinkReader.IsARole(text, lexicon, places);
        bool NamesAPerson(string text) => Names(text) && !lexicon.IsOrganisation(text.Trim());
    }

    // What can stand between a number and a name beside it.
    private const string Marks = " \t\u00a0()-\u2013\u2014:,|.";

    // The number stands below a company's name or a title that names somebody else. Or it stands apart from the lines at the
    // top, with a name first or a job's period further down.
    private bool BelongsToTheLinesAround(int line)
    {
        var above = LineAbove(line);
        if (ProfileLinkReader.IsOnlyACompany(above, lexicon, places) || ProfileLinkReader.NamesAnotherBesideARole(above, lexicon, places)
            || IsBelowAnothersTitle(line))
            return true;

        var (first, last) = (line, line);
        while (first > 0 && !string.IsNullOrWhiteSpace(lines[first - 1]))
            first--;
        while (last + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[last + 1]))
            last++;

        return lines.Take(first).Count(text => !string.IsNullOrWhiteSpace(text)) > 1
            && first < line
            && (IsAnothersName(lines[first]) || lines.Skip(line + 1).Take(last - line).Any(text => DatePatterns.DateRange().IsMatch(text)));
    }

    private bool IsAnothersName(string text) =>
        name is not null && ContactPatterns.TryPersonName(text, lexicon.NameParticles, out var other)
        && !string.Equals(other, name, StringComparison.OrdinalIgnoreCase);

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
