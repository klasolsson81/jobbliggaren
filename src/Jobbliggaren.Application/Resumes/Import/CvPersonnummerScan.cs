using System.Globalization;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;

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
    /// property, an earlier version of a PDF, or what a tracked change took away. It says where one was found, never that
    /// the text holds none. What a Word file's SmartArt, chart or old WordArt says counts as outside, for the review does
    /// not show it either.</param>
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

    /// <summary>
    /// The personnummer in the sections themselves. One that stands in several strings counts once, and once more for
    /// each link that holds it. The reader returns them beside the text, and nothing but
    /// the reader ties the two together, so what is stored and shown is scanned and not only the text it should come
    /// from (#2556). It reads every string there is, a new field's too, and a link the way
    /// <see cref="Common.ResumeContentPersonnummerGuard"/> reads one.
    /// </summary>
    public static IReadOnlyList<PersonnummerMatch> FindInSections(ResumeSegmentationResult segmentation)
    {
        var content = segmentation.Content;
        var text = new StringBuilder();
        AppendStrings(
            JsonSerializer.SerializeToElement(content with { Contact = content.Contact with { Links = [] } }), text);
        AppendStrings(JsonSerializer.SerializeToElement(segmentation.Confidence), text);

        var scanCopy = Normalize(text.ToString());
        var found = new HashSet<string>(StringComparer.Ordinal);
        return
        [
            .. PersonnummerScanner.Scan(scanCopy)
                .Where(match => found.Add(Number(scanCopy.AsSpan(match.StartOffset, match.Length)))),
            .. content.Contact.Links.SelectMany(ProfileLinkScan.FindPersonnummer),
        ];
    }

    // Each on a line of its own, and nothing is bridged across a line end.
    private static void AppendStrings(JsonElement value, StringBuilder text)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                text.Append(value.GetString()).Append('\n');
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                    AppendStrings(item, text);
                break;
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                    AppendStrings(property.Value, text);
                break;
        }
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
