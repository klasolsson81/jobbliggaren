using System.Globalization;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// The personnummer in a CV file's text (ADR 0074 Invariant 1), found in everything the scan reads. The user is
/// told how many there are, and the further readings of a file repeat lines the page already shows. So a number they
/// repeat is not one more (#2465): each number on the page counts as often as it stands there, and one that only a
/// further reading holds, or that stands beside the text (#2556), counts once. The first number found is always kept,
/// so no file loses its flag.
/// </summary>
internal static class CvPersonnummerScan
{
    /// <param name="Matches">The numbers, each as often as it counts.</param>
    /// <param name="AnyOutsideText">One of them was found outside the text of the CV's own pages: in a header, a note, a
    /// property, or what a tracked change took away. It says where one was found, never that the text holds none. What a
    /// Word file's SmartArt, chart or old WordArt says counts as outside, for the review does not show it either.</param>
    public readonly record struct Findings(IReadOnlyList<PersonnummerMatch> Matches, bool AnyOutsideText);

    public static Findings Find(CvExtractionResult extraction, CvFileKind kind)
    {
        var scanText = extraction.ScanText;
        var scanCopy = Normalize(scanText);
        var matches = PersonnummerScanner.Scan(scanCopy);
        if (matches.Count == 0)
            return new Findings(matches, AnyOutsideText: false);

        // Each part starts on a line of its own, and nothing is bridged across a line end.
        int Scanned(int end) => Normalize(scanText[..end]).Length;
        var furtherReadings = Scanned(extraction.FurtherReadingsStart);
        // All a PDF gives as text stands on its pages, a scan's stamp too.
        var ownText = Scanned(kind == CvFileKind.Pdf ? extraction.NumbersBesideTextStart : extraction.RawText.Length);
        var reread = Scanned(extraction.RereadEnd);
        var anyOutsideText = false;
        var found = new HashSet<string>(StringComparer.Ordinal);
        var counted = new List<PersonnummerMatch>(matches.Count);
        foreach (var match in matches)
        {
            var isNew = found.Add(Number(scanCopy.AsSpan(match.StartOffset, match.Length)));
            if (!isNew && match.StartOffset >= furtherReadings)
                continue;

            counted.Add(match);
            anyOutsideText |= match.StartOffset >= ownText
                && (match.StartOffset < furtherReadings || match.StartOffset >= reread);
        }

        return new Findings(counted, anyOutsideText);
    }

    private static string Normalize(string text) =>
        PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText);

    // The ten digits a number has with and without its century.
    private static string Number(ReadOnlySpan<char> token)
    {
        const int Digits = 10;
        Span<char> number = stackalloc char[Digits];
        var left = Digits;
        for (var i = token.Length - 1; i >= 0 && left > 0; i--)
        {
            if (CharUnicodeInfo.GetDecimalDigitValue(token[i]) is >= 0 and var digit)
                number[--left] = (char)('0' + digit);
        }

        return new string(number[left..]);
    }
}
