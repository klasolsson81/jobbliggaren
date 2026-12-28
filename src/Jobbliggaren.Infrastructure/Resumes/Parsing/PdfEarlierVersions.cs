using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The versions of a PDF before its last one (#2556). A program may save a change by adding to the file, and then what
/// it replaced is still there. No page shows it, so it is for the personnummer scan alone, and only the digits that may
/// be a personnummer are kept.
/// <para>A version that the reader notices it has not read in full, or that is past the limits below, makes the file one
/// that is not read in full. No older version is read then, for such a file is not kept.</para>
/// </summary>
internal static partial class PdfEarlierVersions
{
    // Newest first, so what is left out is the oldest.
    internal const int MaxVersions = 10;

    // All versions together. One takes in every version before it, and the library reads them one at a time.
    internal const long MaxBytes = 40_000_000;
    internal const int MaxPages = 100;

    // On the pages and beside them.
    internal const int MaxChars = 2_000_000;

    // Every operator in the content of the pages. What an object that a page draws holds is not counted.
    internal const int MaxOperations = 300_000;

    // From when the reader begins on the file, and nothing is begun when the last version took more than half of it. The
    // layout and the sections are read after this, and a page that runs over takes time from them. The process is stopped
    // after 20 seconds, and then the CV is not read at all.
    internal static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(8);

    // As the reader's first thread has. The library follows a file's own nesting.
    private const int StackBytes = 8 * 1024 * 1024;

    // A file made to be read page by page over the web says so at its start, and has a table for its first page
    // near the start, with an end mark of its own.
    private const int StartBytes = 1024;

    // A trailer has some hundred bytes.
    private const int MaxTrailerBytes = 2048;

    private static readonly SearchValues<byte> StartOfMark = SearchValues.Create("%s"u8);

    // What the format has between two words.
    private static ReadOnlySpan<byte> Blank => " \t\r\n\f\0"u8;

    // Null on every other thread than the one that reads the versions.
    [ThreadStatic]
    private static bool? _ranOutOfMemory;

    /// <param name="Numbers">The numbers that may be a personnummer, each on a line of its own.</param>
    /// <param name="HasUnreadPart">Some of it could not be read.</param>
    public sealed record Reading(string Numbers, bool HasUnreadPart);

    /// <param name="Ends">Where each version before the last one ends, the oldest first.</param>
    /// <param name="HasLooseObjects">Something was added that no table lists, so no version shows it.</param>
    internal readonly record struct Versions(IReadOnlyList<int> Ends, bool HasLooseObjects);

    // Table is what follows the word startxref. Null when the mark has none.
    private readonly record struct Mark(int End, long? Table);

    /// <summary>For the process, when memory ran out on the current thread. The versions have a thread of their own, and
    /// memory that runs out there does not by itself refuse the CV. Asked once before it is needed, so that nothing
    /// is set up when there is no memory left.</summary>
    /// <returns>True when the thread was the one that reads the versions.</returns>
    public static bool NoteOutOfMemory()
    {
        if (_ranOutOfMemory is null)
            return false;

        _ranOutOfMemory = true;
        return true;
    }

    /// <param name="file">The whole file.</param>
    /// <param name="current">The pages of its last version. A picture that also stands there on a page with text says
    /// nothing new.</param>
    /// <param name="started">When the reading of the file started, as <see cref="Stopwatch.GetTimestamp"/> gives it. The
    /// last version has been read.</param>
    public static Reading Read(
        ReadOnlyMemory<byte> file, IReadOnlyList<PdfUnreadPages.PageParts> current, long started,
        CancellationToken cancellationToken)
    {
        var (ends, hasLooseObjects) = Find(file.Span);
        if (ends.Count == 0 && !hasLooseObjects)
            return new Reading(string.Empty, HasUnreadPart: false);

        var reading = new Reading(string.Empty, HasUnreadPart: true);
        var taken = Stopwatch.GetElapsedTime(started);
        if (hasLooseObjects || taken > MaxTime / 2)
            return reading;

        using var late = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = late.Token;
        // The library cannot be stopped inside a page, so it is left there when the time is out, and stops after it. Until
        // then it takes time and memory from what the process does next.
        var reader = new Thread(
            () =>
            {
                _ranOutOfMemory = false;
                ReadAll(file, ends, current, soFar => reading = soFar, token);
            },
            StackBytes)
        { IsBackground = true };
        reader.Start();
        if (!reader.Join(MaxTime - taken))
            late.Cancel();

        cancellationToken.ThrowIfCancellationRequested();
        return reading;
    }

    // Tells what it has after every version. Until the last of them that is something with an unread part.
    private static void ReadAll(
        ReadOnlyMemory<byte> file, IReadOnlyList<int> ends, IReadOnlyList<PdfUnreadPages.PageParts> current,
        Action<Reading> tell, CancellationToken cancellationToken)
    {
        var numbers = new PersonnummerCandidates();
        var versions = 0;
        var bytes = 0L;
        var pages = 0;
        var chars = 0;
        var operations = 0;
        try
        {
            foreach (var end in ends.Reverse())
            {
                bytes += end;
                if (++versions > MaxVersions || bytes > MaxBytes)
                    return;

                var isRead = IsReadInFull(file[..end]);
                tell(new Reading(numbers.Text, HasUnreadPart: !isRead || versions < ends.Count));
                if (!isRead)
                    return;
            }
        }
        catch (Exception)
        {
            // Damaged, late or too large. The last version was read, so its text is kept.
            tell(new Reading(numbers.Text, HasUnreadPart: true));
        }

        bool IsReadInFull(ReadOnlyMemory<byte> version)
        {
            using var document = PdfDocument.Open(version.ToArray());
            pages += document.NumberOfPages;
            if (pages > MaxPages)
                return false;

            var parts = new List<PdfUnreadPages.PageParts>();
            var annotated = new List<PdfTextBesidePages.AnnotatedPage>();
            var beside = new PdfTextBesidePages(document, version, cancellationToken);
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ReadPage(document.GetPage(number)) is not { } read)
                    return false;

                numbers.Keep(read.Text);
                // A number may go on on the next line, in either order that the last version is read in.
                if (read.Lines is { } lines)
                {
                    KeepJoined(read.Text, lines);
                    var reordered = PdfReadingOrder.Read(read.Text, lines, read.Upright);
                    if (reordered is { Reordered: true, Lines: { } inOrder })
                        KeepJoined(reordered.Text, inOrder);
                }
            }

            for (var i = 0; i < annotated.Count; i++)
                parts[i] = parts[i].With(beside.ReadAnnotations(annotated[i]));
            beside.ReadDocument();

            numbers.Keep(beside.Numbers);
            numbers.Keep(beside.ShownNumbers);
            chars += beside.ReadChars;
            return chars <= MaxChars && !beside.HasOtherPart && !numbers.IsFull && _ranOutOfMemory is not true && AreRead(parts);

            // By itself, so that the page is not held while its lines are joined. Null past a limit.
            PdfPigOpenXmlCvTextExtractor.StreamPage? ReadPage(Page page)
            {
                var text = ContentOrderTextExtractor.GetText(page);
                chars += text.Length;
                operations += page.Operations.Count;
                if (chars > MaxChars || operations > MaxOperations)
                    return null;

                parts.Add(PdfUnreadPages.Measure(page, text, document.Structure.TokenScanner));
                beside.ReadMarkedContent(page);
                annotated.Add(new PdfTextBesidePages.AnnotatedPage(page.Dictionary, page.Width, page.Height));
                var lines = PdfPigOpenXmlCvTextExtractor.TryMeasure(page, text);
                return new PdfPigOpenXmlCvTextExtractor.StreamPage(
                    text, lines, Upright: lines is not null && PdfReadingOrder.IsUpright(page));
            }
        }

        void KeepJoined(string text, IReadOnlyList<PdfPageLines.PhysicalLine> lines) =>
            numbers.Keep(PdfPigOpenXmlCvTextExtractor.TryJoinWraps(PdfPigOpenXmlCvTextExtractor.Normalize(text), [.. lines])?.Text);

        // The version's other pages may excuse a page, and so may the current ones. The number of an object may stand for
        // another one there, so a picture is known again by what it holds and never by its number.
        bool AreRead(List<PdfUnreadPages.PageParts> parts)
        {
            // Nothing says whether it was blank or could not be read.
            if (parts.All(part => part is { Characters: 0, Pictures.Count: 0, Drawings: 0 }))
                return false;

            var unread = PdfUnreadPages.Of(parts).ToHashSet();
            return unread.Count == 0
                || !PdfUnreadPages.Of([.. parts.Select(part => part with { Number = -part.Number, Placed = null }), .. current])
                    .Any(number => unread.Contains(-number));
        }
    }

    /// <summary>The versions before the last one. A version ends at an end mark, and at a later one the file says
    /// something else.</summary>
    internal static Versions Find(ReadOnlySpan<byte> file)
    {
        var marks = Marks(file);
        if (marks.Count > 0 && IsMadeForTheWeb(file, marks))
            marks.RemoveAt(0);

        var ends = new List<int>();
        var hasLooseObjects = false;
        // The last table before the mark: where it stands, and what its trailer says.
        var (table, trailer) = marks.Count > 0 ? (marks[0].Table, Trailer(file[..marks[0].End])) : (null, null);
        for (var i = 0; i < marks.Count; i++)
        {
            var (end, next) = i + 1 < marks.Count ? marks[i + 1] : new Mark(file.Length, null);
            var added = file[marks[i].End..end];
            if (HoldsAnObject(added))
            {
                ends.Add(marks[i].End);
                hasLooseObjects |= table > 0 && next is not > 0;
            }
            else if (next is not null && !RepeatsTheTable(added, table, trailer))
            {
                ends.Add(marks[i].End);
            }

            if (next is not null)
                (table, trailer) = (next, Trailer(added));
        }

        return new Versions(ends, hasLooseObjects);
    }

    // The end mark itself, or the line before it where a program left the mark out.
    private static List<Mark> Marks(ReadOnlySpan<byte> file)
    {
        var marks = new List<Mark>();
        for (var from = 0; file[from..].IndexOfAny(StartOfMark) is >= 0 and var at;)
        {
            from += at;
            long? table = null;
            var length = file[from..].StartsWith("%%EOF"u8) ? "%%EOF"u8.Length
                : file[from..].StartsWith("startxref"u8) ? LengthOfTableLine(file[from..], out table)
                : 0;
            if (length > 0)
                marks.Add(new Mark(from + length, table));
            from += Math.Max(1, length);
        }

        return marks;
    }

    // Zero when no place of a table follows the word. With the end mark, if one comes next.
    private static int LengthOfTableLine(ReadOnlySpan<byte> line, out long? table)
    {
        table = null;
        var after = line["startxref"u8.Length..].TrimStart(Blank);
        var digits = after.IndexOfAnyExceptInRange((byte)'0', (byte)'9');
        if (digits == 0 || after.IsEmpty)
            return 0;

        if (long.TryParse(digits < 0 ? after : after[..digits], NumberStyles.None, CultureInfo.InvariantCulture, out var place))
            table = place;
        after = digits < 0 ? [] : after[digits..];
        var mark = after.TrimStart(Blank);
        return line.Length - (mark.StartsWith("%%EOF"u8) ? mark.Length - "%%EOF"u8.Length : after.Length);
    }

    // A table that is written as a stream is an object too.
    private static bool HoldsAnObject(ReadOnlySpan<byte> added)
    {
        for (var from = 0; added[from..].IndexOf("obj"u8) is >= 0 and var at; from += at + 1)
        {
            var before = added[..(from + at)];
            if (before is [.., <= 32] && before.TrimEnd(Blank) is [.., >= (byte)'0' and <= (byte)'9'])
                return true;
        }

        return false;
    }

    // A word processor ends a file with a second, empty table. That form is no version of its own.
    private static bool RepeatsTheTable(ReadOnlySpan<byte> added, long? table, string? trailer) =>
        trailer is not null
        && Trailer(added) is { } said
        && Words(added[..added.LastIndexOf("trailer"u8)]) == " xref 0 0 "
        && TableBefore().Match(said) is { Success: true } before
        && before.Groups[1].Value == table?.ToString(CultureInfo.InvariantCulture)
        && said[..before.Index].TrimEnd() == trailer;

    // Without what closes it. Null when there is none, or none that a program writes.
    private static string? Trailer(ReadOnlySpan<byte> section)
    {
        var from = section.LastIndexOf("trailer"u8);
        if (from < 0)
            return null;

        var trailer = section[from..];
        var length = trailer.LastIndexOf("startxref"u8);
        return length is >= 0 and <= MaxTrailerBytes && Words(trailer[..length]).TrimEnd() is { } said && said.EndsWith(">>", StringComparison.Ordinal)
            ? said[..^2].TrimEnd()
            : null;
    }

    private static string Words(ReadOnlySpan<byte> text) =>
        text.Length > MaxTrailerBytes ? string.Empty : Blanks().Replace(Encoding.Latin1.GetString(text), " ");

    private static bool IsMadeForTheWeb(ReadOnlySpan<byte> file, List<Mark> marks)
    {
        var start = file[..Math.Min(file.Length, StartBytes)];
        if (start.IndexOf("/Linearized"u8) < 0)
            return false;

        // The table for the first page states no place, and no table stands where the file begins.
        if (marks[0].Table == 0)
            return true;

        // The length it states is that of the file when it was made, so a later mark than the first stands there. A
        // program that wrote the file anew may have left the statement as it was.
        var length = StatedLength().Match(Encoding.Latin1.GetString(start));
        if (!length.Success
            || !int.TryParse(length.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var stated)
            || stated > file.Length)
            return false;

        var end = file[..stated].TrimEnd(Blank).Length;
        return marks.FindIndex(mark => mark.End == end) > 0;
    }

    [GeneratedRegex(@"/L\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex StatedLength();

    [GeneratedRegex(@"/Prev (\d+) ?(?:/XRefStm \d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex TableBefore();

    [GeneratedRegex(@"[ \t\r\n\f\0]+", RegexOptions.CultureInvariant)]
    private static partial Regex Blanks();
}
