using System.Runtime.InteropServices;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// How the reader process hands its reading over. Text travels as its own UTF-16 units and numbers as
/// their own bits, so what comes out is what went in, a lone surrogate included.
/// </summary>
internal static class PdfReaderAnswer
{
    public static void Write(Stream output, CvFileReading reading)
    {
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        var extraction = reading.Extraction;
        writer.Write((int)extraction.Status);
        WriteText(writer, extraction.RawText);
        WriteText(writer, extraction.AuxiliaryText);
        WriteText(writer, extraction.RevisionText);
        writer.Write(extraction.RereadLength);
        WriteText(writer, extraction.NumbersBesideText);
        writer.Write(extraction.Provenance.LineCount);
        for (var line = 0; line < extraction.Provenance.LineCount; line++)
        {
            var provenance = extraction.Provenance[line];
            WriteOptional(writer, provenance.FirstSegmentLength, writer.Write);
            WriteOptional(writer, provenance.Left, writer.Write);
            WriteOptional(writer, provenance.SpaceWidth, writer.Write);
            writer.Write(provenance.IsListItem);
        }

        var layout = reading.Layout;
        writer.Write(extraction.Unread.Pages.Count);
        foreach (var page in extraction.Unread.Pages)
            writer.Write(page);
        writer.Write(extraction.Unread.HasOtherPart);
        writer.Write((int)layout.GeometryStatus);
        writer.Write(layout.FileSizeBytes);
        WriteOptional(writer, layout.PageCount, writer.Write);
        WriteOptional(writer, layout.MinMarginPoints, writer.Write);
        writer.Write(layout.FontRuns is not null);
        if (layout.FontRuns is null)
            return;

        writer.Write(layout.FontRuns.Count);
        foreach (var run in layout.FontRuns)
        {
            WriteText(writer, run.FontName);
            writer.Write(run.PointSize);
            writer.Write(run.LetterCount);
        }
    }

    /// <summary>
    /// The reading, or null when the bytes are not one. The reader has parsed a file somebody uploaded, so
    /// its answer is checked like any other input: no count is believed before the bytes for it are there.
    /// </summary>
    public static CvFileReading? TryRead(ReadOnlyMemory<byte> answer)
    {
        try
        {
            using var stream = new MemoryStream(answer.ToArray(), writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8);

            var status = (CvExtractionStatus)reader.ReadInt32();
            var rawText = ReadText(reader);
            var auxiliaryText = ReadText(reader);
            var revisionText = ReadText(reader);
            var rereadLength = reader.ReadInt32();
            var numbersBesideText = ReadText(reader);
            var lines = new CvLineProvenance[ReadCount(reader, smallestItem: 4)];
            for (var line = 0; line < lines.Length; line++)
            {
                lines[line] = new CvLineProvenance(
                    ReadOptional(reader, reader.ReadInt32),
                    ReadOptional(reader, reader.ReadDouble),
                    ReadOptional(reader, reader.ReadDouble),
                    reader.ReadBoolean());
            }

            var unreadPages = new int[ReadCount(reader, smallestItem: sizeof(int))];
            for (var page = 0; page < unreadPages.Length; page++)
                unreadPages[page] = reader.ReadInt32();
            var hasOtherUnreadPart = reader.ReadBoolean();
            var geometry = (LayoutGeometryStatus)reader.ReadInt32();
            var fileSizeBytes = reader.ReadInt64();
            var pageCount = ReadOptional(reader, reader.ReadInt32);
            var minMargin = ReadOptional(reader, reader.ReadDouble);
            List<CvFontRun>? fontRuns = null;
            if (reader.ReadBoolean())
            {
                var count = ReadCount(reader, smallestItem: 16);
                fontRuns = new List<CvFontRun>(count);
                for (var run = 0; run < count; run++)
                    fontRuns.Add(new CvFontRun(ReadText(reader), reader.ReadInt32(), reader.ReadInt64()));
            }

            if (stream.Position != stream.Length || !Enum.IsDefined(status) || !Enum.IsDefined(geometry)
                || unreadPages.Any(page => page < 1) || rereadLength < 0 || rereadLength > revisionText.Length)
                return null;

            return new CvFileReading(
                new CvExtractionResult(rawText, status, auxiliaryText, revisionText)
                {
                    RereadLength = rereadLength,
                    NumbersBesideText = numbersBesideText,
                    Unread = new UnreadParts(unreadPages, hasOtherUnreadPart),
                    Provenance = lines.Length == 0 ? CvTextProvenance.None : CvTextProvenance.For(rawText, lines),
                },
                new CvLayoutMetrics(geometry, fileSizeBytes, pageCount, minMargin, fontRuns));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static void WriteText(BinaryWriter writer, string text)
    {
        writer.Write(text.Length);
        writer.Write(MemoryMarshal.AsBytes(text.AsSpan()));
    }

    private static string ReadText(BinaryReader reader)
    {
        var length = ReadCount(reader, smallestItem: sizeof(char));
        return new string(MemoryMarshal.Cast<byte, char>(reader.ReadBytes(length * sizeof(char))));
    }

    private static int ReadCount(BinaryReader reader, int smallestItem)
    {
        var count = reader.ReadInt32();
        var left = reader.BaseStream.Length - reader.BaseStream.Position;
        return count >= 0 && count <= left / smallestItem
            ? count
            : throw new InvalidDataException("A count is larger than what is left of the answer.");
    }

    private static void WriteOptional<T>(BinaryWriter writer, T? value, Action<T> write)
        where T : struct
    {
        writer.Write(value.HasValue);
        if (value.HasValue)
            write(value.Value);
    }

    private static T? ReadOptional<T>(BinaryReader reader, Func<T> read)
        where T : struct => reader.ReadBoolean() ? read() : null;
}
