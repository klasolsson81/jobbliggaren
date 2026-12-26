using System.Buffers;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The ONE owner of the shapes a CV line is read by (#2353, finding 3): the glyphs that lead a list
/// item, the separators an entry header splits on, and the reader that splits it. The segmenter, the
/// entry-boundary reader, B5 and the PDF wrap join read these members instead of keeping copies.
/// FORM, so it lives in C# and not in the lexicon (ADR 0108 §2).
/// </summary>
internal static class CvLineShapes
{
    // A new code point is added only when an exporter is measured emitting it. Google Docs emits
    // ● and Word emits • in a PDF's text layer (measured 2026-11-27); both were already here.
    private static readonly char[] MarkerGlyphs =
        ['•', '◦', '‣', '·', '●', '○', '▪', '▫', '■', '–', '—', '-', '*'];

    private static readonly SearchValues<char> Markers = SearchValues.Create(MarkerGlyphs);

    private readonly record struct HeaderSeparator(
        string Token, bool JoinsProse, bool NamesWorkplace = false, bool NeedsEvidence = false);

    // Read in this order, not by position in the line, so "Role — Employer, City" splits on the dash.
    // A separator that also joins two prose clauses reads a header only when it starts upper-case.
    // A middle dot also glues the items of a list ("Excel · SAP"), so a line is split on it only where
    // DottedHeader finds evidence of a header (#2574). Every other reader passes it over.
    private const string CommaSeparator = ", ";
    private const char MiddleDot = '·';
    private const string DotSeparator = " · ";

    private static readonly HeaderSeparator[] TitleOrgSeparators =
    [
        new(" — ", JoinsProse: false),
        new(" – ", JoinsProse: false),
        new(" - ", JoinsProse: false),
        new(DotSeparator, JoinsProse: false, NeedsEvidence: true),
        new(CommaSeparator, JoinsProse: true),
        new(" | ", JoinsProse: false),
        new(" @ ", JoinsProse: false, NamesWorkplace: true),
        new(" at ", JoinsProse: true, NamesWorkplace: true),
        new(" på ", JoinsProse: true, NamesWorkplace: true),
        new(" hos ", JoinsProse: true, NamesWorkplace: true),
    ];

    // The marks that end a sentence or a clause (#2347). The entry-boundary reader's header and prose
    // predicates and the field reader read them here (senior-cto-advisor 2026-11-30).
    private static readonly SearchValues<char> SentenceEnds = SearchValues.Create(['.', '!', '?', ':', ';', ',']);

    // The sentence marks among SentenceEnds. On a single word they are a stray mark on a title (#2347).
    private static readonly SearchValues<char> SentenceMarks = SearchValues.Create(['.', '!', '?']);

    /// <summary>The list-item glyphs, for a caller that composes them with another set.</summary>
    internal static IReadOnlyList<char> MarkerGlyphList => MarkerGlyphs;

    /// <summary>The text ends in '.', '!', '?', ':', ';' or ',', a mark that ends a sentence or a clause.</summary>
    internal static bool EndsInClauseMark(string text) => text.Length > 0 && SentenceEnds.Contains(text[^1]);

    /// <summary>The text ends in '.', '!' or '?'.</summary>
    internal static bool EndsInSentenceMark(string text) => text.Length > 0 && SentenceMarks.Contains(text[^1]);

    /// <summary>The text without the list-item glyph and the white space that lead it, when it has them.</summary>
    internal static string WithoutLeadMarker(string text) =>
        TryLeadMarker(text, out _) ? text.TrimStart()[1..].TrimStart() : text;

    /// <summary>The line's first non-space character is a list-item glyph.</summary>
    internal static bool IsMarkerLed(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.Length > 0 && Markers.Contains(trimmed[0]);
    }

    /// <summary>The line opens with a list-item glyph followed by whitespace.</summary>
    internal static bool TryLeadMarker(string line, out char marker)
    {
        var trimmed = line.TrimStart();
        if (trimmed.Length >= 2 && Markers.Contains(trimmed[0]) && char.IsWhiteSpace(trimmed[1]))
        {
            marker = trimmed[0];
            return true;
        }

        marker = default;
        return false;
    }

    /// <summary>
    /// The line opens with a list number, one or two digits and a '.' or a ')', followed by whitespace
    /// and text (#2365). <paramref name="rest"/> is that text.
    /// </summary>
    internal static bool TryLeadEnumerator(string line, out string rest)
    {
        var trimmed = line.TrimStart();
        var digits = 0;
        while (digits < 2 && digits < trimmed.Length && char.IsAsciiDigit(trimmed[digits]))
            digits++;

        if (digits > 0
            && digits + 1 < trimmed.Length
            && (trimmed[digits] is '.' or ')')
            && char.IsWhiteSpace(trimmed[digits + 1]))
        {
            rest = trimmed[(digits + 1)..].TrimStart();
            return rest.Length > 0;
        }

        rest = string.Empty;
        return false;
    }

    /// <summary>A header that starts in lower case is read only on a separator that never joins prose.</summary>
    internal static bool ReadsLowercaseHeader(string separator) =>
        TitleOrgSeparators.Any(s => !s.JoinsProse && s.Token == separator);

    /// <summary>The separator says that the workplace stands after it, so the role stands before it (#2420).</summary>
    internal static bool NamesWorkplace(string separator) =>
        TitleOrgSeparators.Any(s => s.NamesWorkplace && s.Token == separator);

    internal static bool IsCommaSeparator(string separator) => separator == CommaSeparator;

    /// <summary>The trimmed line holds no white space: one word, whatever its punctuation (#2347).</summary>
    internal static bool IsSingleWord(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && !trimmed.Any(char.IsWhiteSpace);
    }

    /// <summary>
    /// How the text's letters are cased, read over its letters only (#2347). Every letter a capital is
    /// <see cref="LetterCase.Capitals"/>, a lone capital included; every letter lower case is
    /// <see cref="LetterCase.Lower"/>; each hyphen-joined part a capital followed only by lower-case
    /// letters ("Åsa", "Anna-Karin") is <see cref="LetterCase.Capitalised"/> (senior-cto-advisor
    /// 2026-11-29, addendum 5).
    /// </summary>
    internal static LetterCase CaseOf(string text)
    {
        var letters = 0;
        var allUpper = true;
        var allLower = true;
        var capitalised = true;
        var partStart = true;
        foreach (var c in text)
        {
            if (c is '-' or '‐' or '‑')
            {
                partStart = true;
                continue;
            }

            if (!char.IsLetter(c))
                continue;

            var upper = char.IsUpper(c);
            var lower = char.IsLower(c);
            capitalised &= partStart ? upper : lower;
            partStart = false;
            letters++;
            allUpper &= upper;
            allLower &= lower;
        }

        if (letters == 0)
            return LetterCase.None;

        if (allUpper)
            return LetterCase.Capitals;

        if (allLower)
            return LetterCase.Lower;

        return capitalised ? LetterCase.Capitalised : LetterCase.Mixed;
    }

    /// <summary>
    /// Splits an entry header into its two fields on the first separator in table order. A trailing
    /// date is stripped first (<see cref="DatePatterns.StripTrailingDate"/>).
    /// </summary>
    internal static bool TryReadHeaderFields(
        string line, out string title, out string organization, out string separator) =>
        TrySplit(DatePatterns.StripTrailingDate(line.Trim()), readsProseJoins: true, out title, out organization, out separator);

    /// <summary>
    /// The field reader's split of an entry's header line (#2347, senior-cto-advisor 2026-11-30):
    /// <see cref="TryReadHeaderFields"/>, except that text ending in a sentence or clause mark once its
    /// trailing date is removed is split only on a separator that never joins prose.
    /// </summary>
    internal static bool TryReadEntryFields(
        string line, out string title, out string organization, out string separator)
    {
        var text = DatePatterns.StripTrailingDate(line.Trim());
        return TrySplit(text, readsProseJoins: !EndsInClauseMark(text), out title, out organization, out separator);
    }

    /// <summary>
    /// The two sides of a line that holds one middle dot and no dash that splits it first (#2574). The
    /// form alone does not say that the line is a header: <see cref="DottedHeader"/> asks for the evidence.
    /// </summary>
    internal static bool TryReadDottedFields(string line, out string first, out string second)
    {
        var text = DatePatterns.StripTrailingDate(line.Trim());
        if (text.Count(c => c == MiddleDot) == 1
            && TrySplit(text, readsProseJoins: false, out first, out second, out var separator, readsDot: true)
            && separator == DotSeparator)
        {
            return true;
        }

        first = second = string.Empty;
        return false;
    }

    private static bool TrySplit(
        string text, bool readsProseJoins, out string title, out string organization, out string separator,
        bool readsDot = false)
    {
        foreach (var candidate in TitleOrgSeparators)
        {
            if ((candidate.JoinsProse && !readsProseJoins) || (candidate.NeedsEvidence && !readsDot))
                continue;

            var index = text.IndexOf(candidate.Token, StringComparison.OrdinalIgnoreCase);
            if (index > 0 && index + candidate.Token.Length < text.Length)
            {
                title = text[..index].Trim();
                organization = text[(index + candidate.Token.Length)..].Trim();
                separator = candidate.Token;
                return true;
            }
        }

        title = organization = separator = string.Empty;
        return false;
    }
}

/// <summary>The casing <see cref="CvLineShapes.CaseOf"/> reads off a text's letters.</summary>
internal enum LetterCase
{
    None,
    Capitals,
    Lower,
    Capitalised,
    Mixed,
}
