using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Graphics.Operations.MarkedContent;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The text a PDF holds beside the text of its pages (#2556): form fields, notes, bookmarks, the document's
/// properties, the text written for a screen reader, attached text files, and other strings the document leads
/// to. It is for the personnummer scan alone, so only the digits that may be a personnummer are kept.
/// <para>A file with text that cannot be read this way is reported as not read in full: a field, a note or a
/// stamp whose text is only drawn, a digital signature, an attached file that is not text, a damaged object, and
/// more than the limits below. They are there for a large or a damaged file, so that it is reported here and not
/// refused as a whole. What any file may cost is bounded by the process it is read in (PdfReaderLimits).</para>
/// </summary>
internal sealed partial class PdfTextBesidePages
{
    // A CV with a tag on every word has some thousands. A file over it is reported as not read in full.
    internal const int MaxObjects = 100_000;

    // All streams together. A small file may unpack to more than the reader has memory for.
    internal const int MaxDecodedBytes = 4_000_000;

    // A stream packed in another way than Flate cannot be measured first, so only a small one is unpacked. LZW packs
    // some thousand times, the others at most 64.
    private const int MaxUnmeasuredBytes = 64_000;
    private const int MaxUnmeasuredLzwBytes = 4_000;

    // A row of a stream that is packed as the differences between rows. The library takes the memory for one at once.
    private const int MaxRowBytes = 64_000;

    // The objects themselves, the text of a stream left out. They become many times as large in memory.
    internal const int MaxObjectBytes = 4_000_000;

    // The library copies a stream each time it is asked for, and reads the whole file for an object that is not where
    // the file says. Each stream of a file is asked for once or twice, and a file is at most 10 MB.
    internal const long MaxFetchedBytes = 64_000_000;

    // Every string that is looked at. A small file may lead to the same long one many times.
    internal const int MaxReadChars = 16_000_000;

    // How deep a drawn appearance may hold another one. Acrobat's own stamps use three.
    private const int MaxFormDepth = 6;

    private const int MaxReferences = 8;

    // Not kept: they often look like a personnummer.
    private static readonly string[] NotText = ["CreationDate", "ModDate", "M", "LastModified", "URI"];

    // Where a stream holds text. Any other one is a drawing, a font or a picture.
    private static readonly string[] TextStreams = ["Metadata", "XFA", "JS", "V", "DV", "RV", "RC"];

    // How a stream is packed.
    private static readonly NameToken[] FilterKeys = [NameToken.Filter, NameToken.F, NameToken.DecodeParms, NameToken.Dp];

    // What a reader of the page sees in a field or a note, as its own value. A stamp has none: its Contents are a
    // comment beside the drawing.
    private static readonly NameToken[] ShownKeys = [Key("V"), Key("RV"), Key("Contents"), Key("RC")];

    // Their drawing is an icon or a frame, not text somebody wrote.
    private static readonly string[] DrawnAsAnIcon = ["Text", "Link", "Popup", "FileAttachment", "Sound"];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly IPdfTokenScanner _scanner;
    private readonly ILookupFilterProvider _filters;
    private readonly IReadOnlyDictionary<IndirectReference, XrefLocation> _places;
    private readonly PdfDocument _document;
    private readonly ReadOnlyMemory<byte> _file;
    private readonly CancellationToken _cancellationToken;
    private readonly HashSet<IndirectReference> _seen = [];
    private readonly PdfObjectPlaces _objectPlaces;
    private readonly Dictionary<IndirectReference, bool> _mayRead = [];
    private readonly HashSet<(IndirectReference Reference, string Key)> _notInTable = [];
    private readonly HashSet<IndirectReference> _passedBy = [];
    private readonly Dictionary<long, bool> _packedObjects = [];
    private readonly byte[] _buffer = new byte[81_920];
    private readonly PersonnummerCandidates _numbers = new();
    private readonly PersonnummerCandidates _shownNumbers = new();
    private bool _mayAskForAny;
    private bool _isUnpackingObjects;
    private bool? _mayReadWholeFile;
    private int _objects;
    private int _readChars;
    private int _decodedBytes;
    private int _objectBytes;
    private long _fetchedBytes;

    public PdfTextBesidePages(PdfDocument document, ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        _document = document;
        _file = file;
        _objectPlaces = new PdfObjectPlaces(file);
        _scanner = document.Structure.TokenScanner;
        _filters = document.Structure.FilterProvider;
        _places = document.Structure.CrossReferenceTable.ObjectOffsets;
        _mayAskForAny = !_places.ContainsKey(document.Structure.Trailer.Root);
        _cancellationToken = cancellationToken;
    }

    /// <summary>What is left of a page when its text has been read.</summary>
    public readonly record struct AnnotatedPage(DictionaryToken Dictionary, double Width, double Height);

    /// <summary>The file holds text this class could not read.</summary>
    public bool HasOtherPart { get => field || _numbers.IsFull || _shownNumbers.IsFull; private set; }

    /// <summary>The numbers that may be a personnummer, each on a line of its own.</summary>
    public string Numbers => _numbers.Text;

    /// <summary>Those among the text that the pages' own content or a tag of the document gives for what the page shows
    /// (/ActualText). They stand on the page, so the user is not told to look beside it.</summary>
    public string ShownNumbers => _shownNumbers.Text;

    /// <summary>How much text was looked through for them, packed streams included.</summary>
    public int ReadChars => _readChars + _decodedBytes;

    /// <summary>What the document leads to. Not before its pages have been read, see <see cref="Fetch"/>.</summary>
    public void ReadDocument()
    {
        Try(() => Walk(_document.Structure.Catalog.CatalogDictionary));
        Try(() =>
        {
            if (_document.Information.DocumentInformationDictionary is { } properties)
                Walk(properties);
        });
        _mayAskForAny = true;
        Try(() =>
        {
            foreach (var (reference, key) in _notInTable)
                Walk(new IndirectReferenceToken(reference), key);
        });

        // An attached file, a field or a note was looked for there, and it is too late to read it.
        Try(() => HasOtherPart |= _passedBy.Any(
            reference => _objectPlaces.Find(reference, out _) != PdfObjectPlaces.Found.Nowhere));
    }

    /// <summary>The fields, notes and stamps on a page. Not before every page has been read, see <see cref="Fetch"/>.</summary>
    /// <returns>The pictures in them.</returns>
    public IReadOnlyList<PdfUnreadPages.PagePicture> ReadAnnotations(AnnotatedPage page)
    {
        var pictures = new List<PdfUnreadPages.PagePicture>();
        Try(() => ReadAnnotations(page, pictures));
        return pictures;
    }

    /// <summary>The text for a screen reader that is written in the page's own content.</summary>
    public void ReadMarkedContent(Page page) => Try(() =>
    {
        var left = new Stack<MarkedContentElement>(page.GetMarkedContents());
        while (left.TryPop(out var element))
        {
            // Its own properties: the library looks for the alternate description under another name than the format has.
            KeepStrings(element.Properties);
            foreach (var child in element.Children)
                left.Push(child);
        }

        // The library's elements leave out one that never ends, and a point.
        foreach (var operation in page.Operations)
        {
            KeepStrings(operation switch
            {
                BeginMarkedContentWithProperties begin => begin.Properties,
                DesignateMarkedContentPointWithProperties point => point.Properties,
                _ => null,
            });
        }
    });

    private void KeepStrings(DictionaryToken? properties)
    {
        foreach (var (key, value) in properties?.Data ?? new Dictionary<string, IToken>())
        {
            if (value is StringToken or HexToken)
                Keep(value, key);
        }
    }

    // The page shows what a replacement text stands for, also when a tag of the document holds it.
    private void Keep(IToken value, string key) =>
        (key == "ActualText" ? _shownNumbers : _numbers).Keep(Text(value));

    // A broken field or note never makes the file unreadable: the pages' own text was read.
    private void Try(Action read)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        try
        {
            read();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            HasOtherPart = true;
        }
    }

    private void Walk(IToken root, string rootKey = "")
    {
        // A stack of its own: the file decides how deep its trees are. Each object by itself: a damaged one costs its own
        // text only.
        var left = new Stack<(IToken Token, string Key)>();
        left.Push((root, rootKey));
        while (left.TryPop(out var next))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (Resolve(next.Token, next.Key) is not { } token)
                continue;

            if (!MayGoOn())
                return;

            switch (token)
            {
                case ArrayToken array:
                    foreach (var item in array.Data)
                        KeepOrPush(item, next.Key);
                    break;
                case StreamToken stream:
                    // Its dictionary leads on: a picture has metadata of its own.
                    left.Push((stream.StreamDictionary, next.Key));
                    if (TextStreams.Contains(next.Key))
                        Try(() => KeepMarkup(Decoded(stream)));
                    break;
                case DictionaryToken dictionary when dictionary.ContainsKey(Key("ByteRange")):
                    // A digital signature holds a certificate, which may name the signer by a personnummer.
                    HasOtherPart = true;
                    break;
                case DictionaryToken dictionary:
                    foreach (var (key, value) in dictionary.Data)
                    {
                        if (key == "EF")
                            Try(() => ReadAttached(value));
                        else if (!NotText.Contains(key))
                            KeepOrPush(value, key);
                    }

                    break;
                default:
                    KeepOrPush(token, next.Key);
                    break;
            }
        }

        void KeepOrPush(IToken token, string key)
        {
            if (token is ArrayToken or DictionaryToken or IndirectReferenceToken or StreamToken)
                left.Push((token, key));
            else if (key is "RC" or "RV")
                KeepMarkup(Text(token) ?? string.Empty);
            else
                Keep(token, key);
        }
    }

    // Null for an object already walked and for a reference to nothing.
    private IToken? Resolve(IToken token, string key)
    {
        if (token is not IndirectReferenceToken reference)
            return token;

        if (!_mayAskForAny && !_places.ContainsKey(reference.Data))
        {
            // It keeps what kind of text it is until it is looked for.
            _notInTable.Add((reference.Data, key));
            return null;
        }

        return _seen.Add(reference.Data) && TryGet<IToken>(reference, out var found)
            ? found
            : null;
    }

    private bool MayGoOn()
    {
        if (++_objects <= MaxObjects)
            return true;

        HasOtherPart = true;
        return false;
    }

    // Null for an object that is missing, damaged or past a limit. The last two are reported. Asking for one that the
    // file's table does not list makes the library search the file, and it may then answer with another object than the
    // one the table lists. So that is done last, unless the table is broken: then the library has searched already.
    private IToken? Fetch(IndirectReference reference)
    {
        if (_mayAskForAny || _places.ContainsKey(reference))
            return Get(reference);

        _passedBy.Add(reference);
        return null;
    }

    private IToken? Get(IndirectReference reference)
    {
        var isListed = _places.TryGetValue(reference, out var place);
        if (!isListed && _objectPlaces.Find(reference, out _) == PdfObjectPlaces.Found.Nowhere)
            return null;

        if (_fetchedBytes > MaxFetchedBytes || !MayRead(reference))
        {
            HasOtherPart = true;
            return null;
        }

        try
        {
            var found = _scanner.Get(reference);
            if (found is null or { Data: OperatorToken }
                || (isListed && place.Type == XrefEntryType.ObjectStream && found.Position.Type == XrefEntryType.File))
            {
                // Damaged, or not the one the table lists: a page asked for an object it does not list.
                HasOtherPart = true;
                _fetchedBytes += _file.Length;
            }

            _fetchedBytes += found?.Data is StreamToken stream ? stream.Data.Length : 0;
            return found?.Data;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            _fetchedBytes += _file.Length;
            HasOtherPart = true;
            return null;
        }
    }

    // The library takes an object apart whole, and keeps it.
    private bool MayRead(IndirectReference reference)
    {
        if (_mayRead.TryGetValue(reference, out var may))
            return may;

        if (!_places.TryGetValue(reference, out var place))
            may = _objectPlaces.Find(reference, out var found) == PdfObjectPlaces.Found.Once && Measure(found);
        else if (place.Type == XrefEntryType.ObjectStream)
            may = MayUnpack(place.Value1);
        else
            may = _objectPlaces.StandsAt(reference, place.Value1) ? Measure((int)place.Value1) : MayReadWholeFile();

        return _mayRead[reference] = may;
    }

    private bool Measure(int place) => Measure(place, ref _objectBytes);

    private bool Measure(int place, ref int used)
    {
        used += _objectPlaces.Size(place, Math.Max(0, MaxObjectBytes - used));
        return used <= MaxObjectBytes;
    }

    // For an object that is not where the table says, the library takes every object of the file apart. Counted by
    // itself: most of them are counted one by one too.
    private bool MayReadWholeFile()
    {
        var used = 0;
        return _mayReadWholeFile ??= _objectPlaces.All()?.All(place => Measure(place, ref used)) ?? false;
    }

    // The library unpacks an object that holds others whole, the first time one of them is asked for. It stands in the
    // file itself, and how it is packed does not stand in another such object.
    private bool MayUnpack(long number)
    {
        if (_packedObjects.TryGetValue(number, out var may))
            return may;

        if (_isUnpackingObjects)
            return false;

        _packedObjects[number] = false;
        var reference = new IndirectReference(number, 0);
        if (!_places.TryGetValue(reference, out var place) || place.Type != XrefEntryType.File
            || Get(reference) is not StreamToken holder)
            return false;

        _isUnpackingObjects = true;
        try
        {
            Unpacked(holder, ref _objectBytes, MaxObjectBytes);
            return _packedObjects[number] = true;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return false;
        }
        finally
        {
            _isUnpackingObjects = false;
        }
    }

    // A reference may lead to another one, and in a broken file back to itself.
    private bool TryGet<T>(IToken token, [NotNullWhen(true)] out T? found)
        where T : class, IToken
    {
        IToken? next = token;
        for (var step = 0; step < MaxReferences && next is IndirectReferenceToken reference; step++)
            next = Fetch(reference.Data);

        // Longer than is followed, or a circle.
        HasOtherPart |= next is IndirectReferenceToken;
        found = next as T;
        return found is not null && next is not IndirectReferenceToken;
    }

    // An attached copy of the CV as XML, or a file of any other kind.
    private void ReadAttached(IToken files)
    {
        if (!TryGet<DictionaryToken>(files, out var forms))
            return;

        foreach (var form in forms.Data.Values.Distinct())
        {
            if (!MayGoOn())
                return;

            if (!TryGet<StreamToken>(form, out var file))
                continue;

            // Throws on bytes that are not text, which is reported.
            var text = Decoded(file, onlyUnicode: true);
            if (text.StartsWith("%PDF", StringComparison.Ordinal))
                HasOtherPart = true;
            else
                KeepMarkup(text);
        }
    }

    // A string, a list of them (a choice's options, each a string or a pair), or a stream of text.
    private IEnumerable<string> Texts(DictionaryToken dictionary, NameToken key)
    {
        if (!dictionary.TryGet(key, out var value) || !TryGet<IToken>(value, out var token))
            yield break;

        if (token is ArrayToken list)
        {
            foreach (var item in list.Data)
            {
                if (!MayGoOn())
                    yield break;

                if (!TryGet<IToken>(item, out var option))
                    continue;

                foreach (var part in option is ArrayToken pair ? pair.Data : [option])
                {
                    if (!MayGoOn())
                        yield break;

                    if (Text(part) is { } text)
                        yield return text;
                }
            }
        }
        else if (Text(token) is { } text)
        {
            yield return text;
        }
    }

    private string? Text(IToken token)
    {
        _readChars += token switch
        {
            StringToken text => text.Data.Length,
            HexToken hex => hex.Bytes.Length,
            _ => 0,
        };
        if (_readChars > MaxReadChars)
            throw new InvalidDataException("The file leads to more text beside its pages than is read.");

        return token switch
        {
            // The library has decoded it, UTF-8 left aside.
            StringToken text when !text.Data.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal) => text.Data,
            StringToken text => Text(text.GetBytes()),
            HexToken hex => Text(hex.Bytes),
            StreamToken stream => Decoded(stream),
            _ => null,
        };
    }

    // In the encoding the first bytes tell, or else UTF-8, or else the one a PDF has for its strings.
    private static string Text(ReadOnlySpan<byte> bytes, bool onlyUnicode = false)
    {
        switch (bytes)
        {
            case [0xFE, 0xFF, .. var rest]:
                return Encoding.BigEndianUnicode.GetString(rest);
            case [0xFF, 0xFE, .. var rest]:
                return Encoding.Unicode.GetString(rest);
            case [0xEF, 0xBB, 0xBF, .. var rest]:
                return Encoding.UTF8.GetString(rest);
        }

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException) when (!onlyUnicode)
        {
            // Of the characters a PDF encodes in its own way, only the dashes stand in a personnummer.
            return Encoding.Latin1.GetString(bytes).Replace('\u0084', '-').Replace('\u0085', '-').Replace('\u008A', '-');
        }
    }

    private string Decoded(StreamToken stream, bool onlyUnicode = false) =>
        Text(Unpacked(stream, ref _decodedBytes, MaxDecodedBytes).Span, onlyUnicode);

    // Step by step, as the library does it, but no step is taken before its size is known. Throws past the limit, and
    // on data that is broken: there the library hands over the packed bytes as they are. What was unpacked in vain
    // counts too.
    private ReadOnlyMemory<byte> Unpacked(StreamToken stream, ref int used, int limit)
    {
        MeasureFilters(stream.StreamDictionary);
        var filters = _filters.GetFilters(stream.StreamDictionary, _scanner);
        var unmeasured = IsLzw(stream.StreamDictionary) ? MaxUnmeasuredLzwBytes : MaxUnmeasuredBytes;
        var bytes = stream.Data;
        for (var i = 0; i < filters.Count; i++)
        {
            if (!MayGoOn())
                throw new InvalidDataException("The texts are packed in more steps than are taken.");

            // No program packs text as a picture, and what one unpacks to is not known.
            if (filters[i] is not (FlateFilter or LzwFilter or AsciiHexDecodeFilter or Ascii85Filter or RunLengthFilter))
                throw new InvalidDataException("The text is packed as a picture.");

            if (used > limit)
                throw new InvalidDataException("The file holds more text beside its pages than is read.");

            if (RowBytes(stream.StreamDictionary, i) > MaxRowBytes)
                throw new InvalidDataException("A row of the packed text is longer than is unpacked.");

            var before = used;
            if (filters[i] is FlateFilter)
                Measure(bytes, ref used, limit);
            else if (bytes.Length > unmeasured)
                throw new InvalidDataException("The packed text is larger than is unpacked unmeasured.");

            var unpacked = filters[i].Decode(bytes, stream.StreamDictionary, _filters, i);
            if (filters[i] is FlateFilter && !bytes.IsEmpty && unpacked.Span.SequenceEqual(bytes.Span))
                throw new InvalidDataException("The packed text is broken.");

            bytes = unpacked;
            used = Math.Max(used, before + bytes.Length);
        }

        if (filters.Count == 0)
            used += bytes.Length;

        return used <= limit
            ? bytes
            : throw new InvalidDataException("The file holds more text beside its pages than is read.");
    }

    // The library looks up what they refer to by itself.
    private void MeasureFilters(DictionaryToken stream)
    {
        foreach (var key in FilterKeys)
        {
            if (!stream.TryGet(key, out var value))
                continue;

            if (!TryGet<IToken>(value, out var found)
                || (found is ArrayToken list && !list.Data.All(item => MayGoOn() && TryGet<IToken>(item, out _))))
                throw new InvalidDataException("How the text is packed cannot be read.");
        }
    }

    // As the library counts it.
    private static double RowBytes(DictionaryToken stream, int filter)
    {
        var parameters = DecodeParameterResolver.GetFilterParameters(stream, filter);
        return Number("Columns", 1) * Math.Min(Number("Colors", 1), 32) * Number("BitsPerComponent", 8) / 8;

        double Number(string key, double other) =>
            parameters.TryGet(Key(key), out var value) && value is NumericToken number ? number.Double : other;
    }

    private bool IsLzw(DictionaryToken stream)
    {
        if (!stream.TryGet(NameToken.Filter, out var value) && !stream.TryGet(NameToken.F, out value))
            return false;

        return TryGet<IToken>(value, out var filter)
            && (filter is ArrayToken list ? list.Data : [filter]).Any(item =>
                TryGet<NameToken>(item, out var name) && name.Data.StartsWith("LZW", StringComparison.Ordinal));
    }

    private void Measure(ReadOnlyMemory<byte> packed, ref int used, int limit)
    {
        // The two bytes before the packed data are a header.
        using var unpacked = new DeflateStream(
            new MemoryStream(packed.Length > 2 ? packed[2..].ToArray() : []), CompressionMode.Decompress);
        for (var read = 1; read > 0; used += read)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (used > limit)
                throw new InvalidDataException("The file holds more text beside its pages than is read.");

            read = unpacked.Read(_buffer);
        }
    }

    private void ReadAnnotations(AnnotatedPage page, List<PdfUnreadPages.PagePicture> pictures)
    {
        if (!page.Dictionary.TryGet(NameToken.Annots, out var value)
            || !TryGet<ArrayToken>(value, out var annotations))
            return;

        foreach (var item in annotations.Data)
        {
            if (!MayGoOn())
                return;

            if (!TryGet<DictionaryToken>(item, out var annotation))
                continue;

            var (text, picture) = Drawn(annotation);
            if (text && !IsDrawnAsAnIcon(annotation) && !ShowsItsOwnText(annotation))
                HasOtherPart = true;
            if (picture)
                pictures.Add(PlaceOf(page, annotation));
        }
    }

    // One that does not say where it is counts as the whole page.
    private PdfUnreadPages.PagePicture PlaceOf(AnnotatedPage page, DictionaryToken annotation) =>
        annotation.TryGet(NameToken.Rect, out var value)
        && TryGet<ArrayToken>(value, out var rectangle)
        && rectangle.Data is [NumericToken left, NumericToken bottom, NumericToken right, NumericToken top]
            ? PdfUnreadPages.PictureAt(page.Width, page.Height, left.Double, right.Double, bottom.Double, top.Double)
            : PdfUnreadPages.PictureAt(page.Width, page.Height, 0, page.Width, 0, page.Height);

    // The value of a field may stand on the field its widget belongs to.
    private bool ShowsItsOwnText(DictionaryToken annotation)
    {
        if (Name(annotation, "Subtype") == "Stamp")
            return false;

        var field = annotation;
        for (var level = 0; level < MaxFormDepth; level++)
        {
            if (ShownKeys.Any(key => Texts(field, key).Any(text => !string.IsNullOrWhiteSpace(text))))
                return true;

            if (!field.TryGet(Key("Parent"), out var parent)
                || !TryGet<DictionaryToken>(parent, out var above))
                return false;

            field = above;
        }

        return false;
    }

    // A button's mark is a letter in a font of symbols.
    private bool IsDrawnAsAnIcon(DictionaryToken annotation) =>
        Name(annotation, "Subtype") is not { } subtype
        || DrawnAsAnIcon.Contains(subtype)
        || Name(annotation, "FT") == "Btn"
        || (annotation.TryGet(Key("Parent"), out var parent)
            && TryGet<DictionaryToken>(parent, out var field)
            && Name(field, "FT") == "Btn");

    // One drawing, or one for each state it can be in. Which of them shows is not asked.
    private (bool Text, bool Picture) Drawn(DictionaryToken annotation)
    {
        if (!annotation.TryGet(Key("AP"), out var value)
            || !TryGet<DictionaryToken>(value, out var appearances)
            || !appearances.TryGet(Key("N"), out var normal))
            return (false, false);

        if (TryGet<StreamToken>(normal, out var drawing))
            return Drawn(drawing, depth: 0);

        var (text, picture) = (false, false);
        if (TryGet<DictionaryToken>(normal, out var states))
        {
            foreach (var item in states.Data.Values)
            {
                if (!MayGoOn())
                    return (true, true);

                if (!TryGet<StreamToken>(item, out var state))
                    continue;

                var drawn = Drawn(state, depth: 0);
                (text, picture) = (text || drawn.Text, picture || drawn.Picture);
            }
        }

        return (text, picture);
    }

    private (bool Text, bool Picture) Drawn(StreamToken drawing, int depth)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (depth > MaxFormDepth || !MayGoOn())
            return (true, true);

        var content = Decoded(drawing);
        var text = ShowText().IsMatch(Replaced(EmptyText(), content, string.Empty));
        var picture = InlinePicture().IsMatch(content);
        if (!drawing.StreamDictionary.TryGet(Key("Resources"), out var value)
            || !TryGet<DictionaryToken>(value, out var resources)
            || !resources.TryGet(Key("XObject"), out var held)
            || !TryGet<DictionaryToken>(held, out var objects))
            return (text, picture);

        foreach (var item in objects.Data.Values)
        {
            if (!MayGoOn())
                return (true, true);

            if (!TryGet<StreamToken>(item, out var inner))
                continue;

            if (Name(inner.StreamDictionary, "Subtype") == "Image")
            {
                picture = true;
            }
            else if (Name(inner.StreamDictionary, "Subtype") == "Form")
            {
                var below = Drawn(inner, depth + 1);
                (text, picture) = (text || below.Text, picture || below.Picture);
            }
        }

        return (text, picture);
    }

    private string? Name(DictionaryToken dictionary, string key) =>
        dictionary.TryGet(Key(key), out var value) && TryGet<NameToken>(value, out var name)
            ? name.Data
            : null;

    // Rich text or XML. The tags are read too: an attribute may hold the number.
    private void KeepMarkup(string markup)
    {
        // Text in an encoding that its first bytes do not tell. Zeros after the text are filling.
        if (markup.AsSpan().TrimEnd('\0').Contains('\0'))
            HasOtherPart = true;

        // A number may go on through a change of font, but not into the next paragraph or element.
        Keep(WebUtility.HtmlDecode(Replaced(Tag(), Replaced(FontTag(), markup, string.Empty), "\n")));
        foreach (var tag in Tag().EnumerateMatches(markup))
            Keep(WebUtility.HtmlDecode(markup.Substring(tag.Index, tag.Length)));
    }

    // Regex.Replace keeps every match until it is done, and a text may hold a million.
    private static string Replaced(Regex pattern, string text, string with)
    {
        var replaced = new StringBuilder(text.Length);
        var start = 0;
        foreach (var match in pattern.EnumerateMatches(text))
        {
            replaced.Append(text, start, match.Index - start).Append(with);
            start = match.Index + match.Length;
        }

        return start == 0 ? text : replaced.Append(text, start, text.Length - start).ToString();
    }

    private void Keep(string? value) => _numbers.Keep(value);

    private static NameToken Key(string name) => NameToken.Create(name);

    [GeneratedRegex("<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"</?(?:b|i|u|em|strong|span|font|sub|sup)\b[^<>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FontTag();

    // The operators that show text: Tj, TJ, ' and ".
    [GeneratedRegex(@"(?:[)>]|[^\[\s]\s*\])\s*(?:T[jJ]\b|'|"")", RegexOptions.CultureInvariant)]
    private static partial Regex ShowText();

    // A picture that is written in the drawing itself: BI and the first of its keys.
    [GeneratedRegex(@"(?:\A|\s)BI\s*/", RegexOptions.CultureInvariant)]
    private static partial Regex InlinePicture();

    // An empty field may be drawn as an empty text.
    [GeneratedRegex(@"\(\s*\)|<\s*>", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyText();
}
