using UglyToad.PdfPig.Core;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Where a PDF's objects stand and about how large they are, read from the file's bytes (#2556). The library takes an
/// object apart whole, so <see cref="PdfTextBesidePages"/> asks this class first.
/// </summary>
internal sealed class PdfObjectPlaces(ReadOnlyMemory<byte> file)
{
    // No ordinary file has more. Past it the places are not known.
    internal const int MaxPlaces = 200_000;

    // A table that is a few bytes off points at the blanks before an object. Past this many it is not where it says.
    internal const int MaxBlanks = 32;

    private readonly Dictionary<IndirectReference, int> _places = [];
    private readonly HashSet<IndirectReference> _moreThanOnce = [];
    private readonly List<int> _all = [];
    private bool _isRead;

    public enum Found
    {
        Nowhere,
        Once,

        /// <summary>More than once, or it is not known where.</summary>
        Unclear,
    }

    /// <summary>Whether an object that the file's table does not list stands in the file all the same.</summary>
    public Found Find(IndirectReference reference, out int place)
    {
        place = 0;
        if (All() is null || _moreThanOnce.Contains(reference))
            return Found.Unclear;

        return _places.TryGetValue(reference, out place) ? Found.Once : Found.Nowhere;
    }

    /// <summary>Where every object starts. Null when there are more than are read.</summary>
    public IReadOnlyList<int>? All()
    {
        if (!_isRead)
        {
            _isRead = true;
            ReadPlaces(file.Span);
        }

        return _all.Count > MaxPlaces ? null : _all;
    }

    /// <summary>Whether the object itself stands there, as the table says.</summary>
    public bool StandsAt(IndirectReference reference, long place)
    {
        if (place < 0 || place >= file.Length)
            return false;

        var left = file.Span[(int)place..];
        return Number(ref left) == reference.ObjectNumber && Number(ref left) == reference.Generation
            && PastBlanks(left).StartsWith("obj"u8);

        static ReadOnlySpan<byte> PastBlanks(ReadOnlySpan<byte> left)
        {
            var near = left[..Math.Min(left.Length, MaxBlanks)];
            return left[(near.Length - near.TrimStart(" \t\r\n\f\0"u8).Length)..];
        }

        static long Number(ref ReadOnlySpan<byte> left)
        {
            left = PastBlanks(left);
            var number = 0L;
            var digits = 0;
            for (; digits < left.Length && digits < MaxDigits && char.IsAsciiDigit((char)left[digits]); digits++)
                number = number * 10 + left[digits] - '0';

            left = left[digits..];
            return digits == 0 ? -1 : number;
        }
    }

    /// <summary>
    /// The bytes from the place to the end of the object there, the data of a stream left out, or one more than
    /// <paramref name="limit"/>. A word in a string, a name or a list does not end an object.
    /// </summary>
    public int Size(int place, int limit)
    {
        var bytes = file.Span[place..];
        bytes = bytes[..Math.Min(bytes.Length, limit + 1)];
        var (at, lists, dictionaries) = (0, 0, 0);
        while (at < bytes.Length)
        {
            var next = at + 1 < bytes.Length ? bytes[at + 1] : (byte)0;
            switch (bytes[at])
            {
                case (byte)'(':
                    at += StringLength(bytes[at..]);
                    break;
                case (byte)'%':
                    at += LengthTo(bytes[at..], "\r\n"u8);
                    break;
                case (byte)'<' when next != '<':
                    at += LengthTo(bytes[at..], ">"u8);
                    break;
                case (byte)'<':
                    dictionaries++;
                    at += 2;
                    break;
                case (byte)'>' when next == '>':
                    dictionaries = Math.Max(0, dictionaries - 1);
                    at += 2;
                    break;
                case (byte)'[':
                    lists++;
                    at++;
                    break;
                case (byte)']':
                    lists = Math.Max(0, lists - 1);
                    at++;
                    break;
                case var first when EndsWord(first) && first != '/':
                    at++;
                    break;
                default:
                    var length = 1;
                    while (at + length < bytes.Length && !EndsWord(bytes[at + length]))
                        length++;

                    if (lists == 0 && dictionaries == 0
                        && (bytes.Slice(at, length).SequenceEqual("endobj"u8) || bytes.Slice(at, length).SequenceEqual("stream"u8)))
                        return at;

                    at += length;
                    break;
            }
        }

        return bytes.Length;
    }

    private const int MaxDigits = 12;

    private static bool EndsWord(byte value) => value is <= 32 or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>'
        or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    private static int LengthTo(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> end) =>
        bytes.IndexOfAny(end) is >= 0 and var length ? length + 1 : bytes.Length;

    private static int StringLength(ReadOnlySpan<byte> bytes)
    {
        var open = 0;
        for (var at = 0; at < bytes.Length; at++)
        {
            switch (bytes[at])
            {
                case (byte)'\\':
                    at++;
                    break;
                case (byte)'(':
                    open++;
                    break;
                case (byte)')' when --open == 0:
                    return at + 1;
            }
        }

        return bytes.Length;
    }

    // Every "12 0 obj", also where it stands in the data of a stream: the library may look there too.
    private void ReadPlaces(ReadOnlySpan<byte> bytes)
    {
        for (var from = 0; bytes[from..].IndexOf("obj"u8) is >= 0 and var next; from += next + 3)
        {
            var before = bytes[..(from + next)];
            if (NumberAtEnd(ref before) is not { } generation || generation > int.MaxValue
                || !EndsWithBlank(before) || NumberAtEnd(ref before) is not { } number)
                continue;

            _all.Add(before.Length);
            if (_all.Count > MaxPlaces)
                return;

            var reference = new IndirectReference(number, (int)generation);
            if (!_places.TryAdd(reference, before.Length))
                _moreThanOnce.Add(reference);
        }

        static bool EndsWithBlank(ReadOnlySpan<byte> before) => before is [.., <= 32];

        static long? NumberAtEnd(ref ReadOnlySpan<byte> before)
        {
            before = before.TrimEnd(" \t\r\n\f\0"u8);
            var (number, factor, digits) = (0L, 1L, 0);
            for (; before is [.. var rest, >= (byte)'0' and <= (byte)'9' and var digit] && digits < MaxDigits; digits++)
            {
                number += (digit - '0') * factor;
                factor *= 10;
                before = rest;
            }

            return digits == 0 ? null : number;
        }
    }
}
