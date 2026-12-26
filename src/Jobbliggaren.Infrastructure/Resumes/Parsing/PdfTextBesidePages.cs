using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The text a PDF holds beside the text of its pages (#2556): form fields, notes, bookmarks, the document's
/// properties, the text written for a screen reader, attached text files, and every other string the document leads
/// to. It is for the personnummer scan alone, so only the digits that may be a personnummer are kept, each run of
/// them on a line of its own.
/// <para>A file with text that cannot be read this way is reported as not read in full: a field, a note or a
/// stamp whose text is only drawn, a digital signature, and an attached file that is not text.</para>
/// </summary>
internal sealed partial class PdfTextBesidePages
{
    private const int DigitsInPersonnummer = 10;

    // A CV with a tag on every word has some thousands. A file over it is reported as not read in full.
    internal const int MaxObjects = 100_000;

    internal const int MaxKeptChars = 200_000;

    // All streams together. A small file may unpack to more than the reader has memory for.
    internal const int MaxDecodedBytes = 4_000_000;

    // A stream packed in another way than Flate cannot be measured first, so only a small one is unpacked.
    private const int MaxUnmeasuredBytes = 64_000;

    // How deep a drawn appearance may hold another one. Acrobat's own stamps use three.
    private const int MaxFormDepth = 6;

    private const int MaxReferences = 8;

    // A date is no text. The address of a link is often a phone number, which looks like a personnummer.
    private static readonly string[] NotText = ["CreationDate", "ModDate", "M", "LastModified", "URI"];

    // Where a stream holds text. Any other one is a drawing, a font or a picture.
    private static readonly string[] TextStreams = ["Metadata", "XFA", "JS", "V", "DV", "RV", "RC"];

    // What a reader of the page sees in a field or a note, as its own value. A stamp has none: its Contents are a
    // comment beside the drawing.
    private static readonly NameToken[] ShownKeys = [Key("V"), Key("RV"), Key("Contents"), Key("RC")];

    // Their drawing is an icon or a frame, not text somebody wrote.
    private static readonly string[] DrawnAsAnIcon = ["Text", "Link", "Popup", "FileAttachment", "Sound"];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly IPdfTokenScanner _scanner;
    private readonly ILookupFilterProvider _filters;
    private readonly CancellationToken _cancellationToken;
    private readonly HashSet<IndirectReference> _seen = [];
    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private int _objects;
    private int _keptChars;
    private int _decodedBytes;

    private PdfTextBesidePages(PdfDocument document, CancellationToken cancellationToken)
    {
        _scanner = document.Structure.TokenScanner;
        _filters = document.Structure.FilterProvider;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The file holds text this class could not read.</summary>
    public bool HasOtherPart { get; private set; }

    /// <summary>The numbers <paramref name="pageText"/> does not hold, so a number shown twice is counted once.
    /// A number that is only a part of a longer one there is not held by it: the scan does not find it there.</summary>
    public string TextNotIn(string pageText)
    {
        var onThePages = Digits().Matches(pageText).Select(match => match.Value.TrimEnd()).ToHashSet(StringComparer.Ordinal);
        return string.Join('\n', _numbers.Where(number => !onThePages.Contains(number)));
    }

    /// <summary>What the document holds outside its pages. <see cref="Read"/> adds each page's own.</summary>
    public static PdfTextBesidePages Of(PdfDocument document, CancellationToken cancellationToken)
    {
        var beside = new PdfTextBesidePages(document, cancellationToken);
        beside.Try(() => beside.Walk(document.Structure.Catalog.CatalogDictionary));
        beside.Try(() =>
        {
            if (document.Information.DocumentInformationDictionary is { } properties)
                beside.Walk(properties);
        });
        return beside;
    }

    /// <summary>Adds what <paramref name="page"/> holds beside its own text.</summary>
    /// <returns>The share of the page under the largest picture in a note or a stamp on it.</returns>
    public double Read(Page page)
    {
        var covered = 0d;
        Try(() => ReadMarkedContent(page));
        Try(() => covered = ReadAnnotations(page));
        return covered;
    }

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

    private void Walk(IToken root)
    {
        // A stack of its own: the file decides how deep its trees are.
        var left = new Stack<(IToken Token, string Key)>();
        left.Push((root, string.Empty));
        while (left.TryPop(out var next))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (Resolve(next.Token) is not { } token)
                continue;

            if (++_objects > MaxObjects)
            {
                HasOtherPart = true;
                return;
            }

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
                Keep(Text(token));
        }
    }

    // Null for an object already walked and for a reference to nothing.
    private IToken? Resolve(IToken token)
    {
        if (token is not IndirectReferenceToken reference)
            return token;

        return _seen.Add(reference.Data) && TryGet<IToken>(reference, out var found)
            ? found
            : null;
    }

    // A reference may lead to another one, and in a broken file back to itself.
    private bool TryGet<T>(IToken token, [NotNullWhen(true)] out T? found)
        where T : class, IToken
    {
        IToken? next = token;
        for (var step = 0; step < MaxReferences && next is IndirectReferenceToken reference; step++)
            next = _scanner.Get(reference.Data)?.Data;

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
                if (!TryGet<IToken>(item, out var option))
                    continue;

                foreach (var part in option is ArrayToken pair ? pair.Data : [option])
                {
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

    private string? Text(IToken token) => token switch
    {
        // The library has decoded it, UTF-8 left aside.
        StringToken text when !text.Data.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal) => text.Data,
        StringToken text => Text(text.GetBytes()),
        HexToken hex => Text(hex.Bytes),
        StreamToken stream => Decoded(stream),
        _ => null,
    };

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

    private string Decoded(StreamToken stream, bool onlyUnicode = false)
    {
        _decodedBytes += DecodedSize(stream, MaxDecodedBytes - _decodedBytes);
        if (_decodedBytes > MaxDecodedBytes)
        {
            _decodedBytes = MaxDecodedBytes;
            throw new InvalidDataException("The file holds more text beside its pages than is read.");
        }

        return Text(stream.Decode(_filters, _scanner).Span, onlyUnicode);
    }

    // The library unpacks a stream whole, so its size is counted first, up to one byte over the limit.
    private int DecodedSize(StreamToken stream, int limit)
    {
        var filter = stream.StreamDictionary.TryGet(NameToken.Filter, out var value) && TryGet<IToken>(value, out var found)
            ? found
            : null;
        if (filter is ArrayToken list)
            filter = list.Data switch { [] => null, [var only] when TryGet<NameToken>(only, out var name) => name, _ => list };

        if (filter is null)
            return stream.Data.Length;

        if (filter is not NameToken { Data: "FlateDecode" or "Fl" })
            return stream.Data.Length <= MaxUnmeasuredBytes ? stream.Data.Length : limit + 1;

        var size = 0;
        try
        {
            // The two bytes before the packed data are a header.
            using var unpacked = new DeflateStream(
                new MemoryStream(stream.Data.Length > 2 ? stream.Data[2..].ToArray() : []), CompressionMode.Decompress);
            var buffer = new byte[81_920];
            for (var read = 1; read > 0 && size <= limit; size += read)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                read = unpacked.Read(buffer);
            }
        }
        catch (InvalidDataException)
        {
            // Broken data ends here for the library too.
        }

        return size;
    }

    private void ReadMarkedContent(Page page)
    {
        var left = new Stack<MarkedContentElement>(page.GetMarkedContents());
        while (left.TryPop(out var element))
        {
            Keep(element.ActualText);
            Keep(element.AlternateDescription);
            Keep(element.ExpandedForm);
            foreach (var child in element.Children)
                left.Push(child);
        }
    }

    private double ReadAnnotations(Page page)
    {
        if (!page.Dictionary.TryGet(NameToken.Annots, out var value)
            || !TryGet<ArrayToken>(value, out var annotations))
            return 0;

        var covered = 0d;
        foreach (var item in annotations.Data)
        {
            if (!TryGet<DictionaryToken>(item, out var annotation))
                continue;

            var (text, picture) = Drawn(annotation);
            if (text && !IsDrawnAsAnIcon(annotation) && !ShowsItsOwnText(annotation))
                HasOtherPart = true;
            if (picture)
                covered = Math.Max(covered, ShareOf(page, annotation));
        }

        return covered;
    }

    private double ShareOf(Page page, DictionaryToken annotation) =>
        annotation.TryGet(NameToken.Rect, out var value)
        && TryGet<ArrayToken>(value, out var rectangle)
        && rectangle.Data is [NumericToken left, NumericToken bottom, NumericToken right, NumericToken top]
            ? Math.Abs((right.Double - left.Double) * (top.Double - bottom.Double)) / (page.Width * page.Height)
            : 1;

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

    private (bool Text, bool Picture) Drawn(DictionaryToken annotation) =>
        annotation.TryGet(Key("AP"), out var value)
        && TryGet<DictionaryToken>(value, out var appearances)
        && appearances.TryGet(Key("N"), out var normal)
        && TryGet<StreamToken>(normal, out var drawing)
            ? Drawn(drawing, depth: 0)
            : (false, false);

    private (bool Text, bool Picture) Drawn(StreamToken drawing, int depth)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (depth > MaxFormDepth || ++_objects > MaxObjects)
            return (true, true);

        var text = ShowText().IsMatch(EmptyText().Replace(Decoded(drawing), string.Empty));
        var picture = false;
        if (!drawing.StreamDictionary.TryGet(Key("Resources"), out var value)
            || !TryGet<DictionaryToken>(value, out var resources)
            || !resources.TryGet(Key("XObject"), out var held)
            || !TryGet<DictionaryToken>(held, out var objects))
            return (text, picture);

        foreach (var item in objects.Data.Values)
        {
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
        Keep(WebUtility.HtmlDecode(Tag().Replace(FontTag().Replace(markup, string.Empty), "\n")));
        foreach (Match tag in Tag().Matches(markup))
            Keep(WebUtility.HtmlDecode(tag.Value));
    }

    private void Keep(string? value)
    {
        foreach (Match match in Digits().Matches(value ?? string.Empty))
        {
            var number = match.Value.TrimEnd();
            if (number.Count(IsDigit) < DigitsInPersonnummer || !_numbers.Add(number))
                continue;

            _keptChars += number.Length;
            if (_keptChars <= MaxKeptChars)
                continue;

            HasOtherPart = true;
            _numbers.Remove(number);
            return;
        }
    }

    private static bool IsDigit(char character) =>
        char.GetUnicodeCategory(character) == UnicodeCategory.DecimalDigitNumber;

    private static NameToken Key(string name) => NameToken.Create(name);

    // Every character the scan reads as part of a personnummer or bridges inside one
    // (PersonnummerTextNormalizer), from the first digit on. What stands beside the run is no digit.
    [GeneratedRegex(@"\d[\d\p{Zs}\t\p{Cf}+\p{Pd}\u2212]*", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();

    [GeneratedRegex("<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"</?(?:b|i|u|em|strong|span|font|sub|sup)\b[^<>]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FontTag();

    // The operators that show text: Tj, TJ, ' and ".
    [GeneratedRegex(@"(?:[)>]|[^\[\s]\s*\])\s*(?:T[jJ]\b|'|"")", RegexOptions.CultureInvariant)]
    private static partial Regex ShowText();

    // An empty field may be drawn as an empty text.
    [GeneratedRegex(@"\(\s*\)|<\s*>", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyText();
}
