using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics.Operations;
using UglyToad.PdfPig.Graphics.Operations.InlineImages;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which pages of a PDF show something the reader got no text from (#2556): a scanned page, or a page
/// whose text was turned into drawn shapes. The file's other pages may read well, so the text alone
/// does not tell.
/// <para>A page is unread when either holds:</para>
/// <list type="bullet">
/// <item>it has fewer than <see cref="FewCharacters"/> characters and pictures cover at least
/// <see cref="PictureShare"/> of it, or <see cref="PictureShareOfABarePage"/> when it has no more text than a
/// heading. A scanner's stamp or a page number is not the page's text, and a landscape certificate set at the width
/// of the text covers about 0.3;</item>
/// <item>it has no character at all and at least <see cref="ManyDrawings"/> drawn shapes.</item>
/// </list>
/// A picture that also stands on a page with text is a part of the design and is not counted, and neither are shapes
/// in the same number as on such a page.
/// <para>A page whose pictures cannot be measured is unread when it has fewer than <see cref="FewCharacters"/>
/// characters, unless everything it draws by reference also stands on a page with text.</para>
/// <para>A blank page is read. So is a page with both text and a large picture: a scan with a text layer
/// looks the same as a CV on a picture background, and what the picture shows is not known. A picture is measured
/// whole, also where the page shows only a part of it.</para>
/// </summary>
internal static class PdfUnreadPages
{
    internal const double PictureShare = 0.5;
    internal const double PictureShareOfABarePage = 0.22;
    internal const int FewCharacters = 200;
    internal const int HeadingCharacters = 40;
    internal const int ManyDrawings = 200;

    // The page is measured on a grid, so pictures that lie over each other or in strips are counted once.
    private const int Columns = 60;
    private const int Rows = 84;

    // The largest pictures of a page are compared with those of other pages, so a page of many costs no more than this.
    // One that is drawn many times counts once.
    private const int MaxCompared = 50;
    private const int MaxComparedBytes = 20_000_000;

    /// <summary>What one page holds. <paramref name="Pictures"/> is null when they could not be measured.</summary>
    internal sealed record PageParts(int Number, int Characters, IReadOnlyList<PagePicture>? Pictures, int Drawings)
    {
        /// <summary>The objects the page draws by reference, its pictures among them. Null when one is not known,
        /// and when the page asks to be excused and also holds a picture that is written in its content, or one object
        /// draws whatever the page has under a name.</summary>
        public IReadOnlySet<IndirectReference>? Placed { get; init; }

        /// <summary>With the pictures in the page's notes and stamps. A scan may lie on the page as one, and beside
        /// pictures that cannot be measured nothing excuses it.</summary>
        public PageParts With(IReadOnlyList<PagePicture> stamps) => Pictures is { } pictures
            ? this with { Pictures = [.. pictures, .. stamps] }
            : this with { Placed = stamps.Count > 0 && Characters < FewCharacters ? null : Placed };
    }

    /// <summary>A picture on a page. <paramref name="Id"/> tells the same picture on another page, and is null for
    /// the pictures that are not compared.</summary>
    internal sealed record PagePicture(string? Id, BitArray Cells);

    /// <summary><paramref name="pageText"/> is the page's own text.</summary>
    internal static PageParts Measure(Page page, string? pageText, IPdfTokenScanner objects)
    {
        var characters = pageText?.Count(character => !char.IsWhiteSpace(character)) ?? 0;
        // A frame that only cuts what is shown is no shape.
        var drawings = page.Paths.Count(path => path.IsFilled || path.IsStroked);
        var pictures = OrNull(() => PicturesOn(page));
        return new PageParts(page.Number, characters, pictures, drawings)
        {
            Placed = OrNull(() => PlacedOn(page, objects, asksToBeExcused: pictures is null && characters < FewCharacters)),
        };
    }

    private static T? OrNull<T>(Func<T?> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return null;
        }
    }

    /// <summary>A picture that is not in the page's own content, by its place on the page.</summary>
    internal static PagePicture PictureAt(
        double pageWidth, double pageHeight, double left, double right, double bottom, double top)
    {
        var cells = new BitArray(Columns * Rows);
        Fill(cells, On(pageWidth, pageHeight, left, right, bottom, top));
        return new PagePicture(Id: null, cells);
    }

    /// <summary>The numbers of the unread pages, in the order of <paramref name="pages"/>.</summary>
    internal static IReadOnlyList<int> Of(IReadOnlyList<PageParts> pages)
    {
        var withText = pages.Where(page => page.Characters >= FewCharacters).ToList();
        var designPictures = withText.SelectMany(page => page.Pictures ?? []).Select(picture => picture.Id).OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var designPlaced = withText.SelectMany(page => page.Placed ?? new HashSet<IndirectReference>()).ToHashSet();
        var designDrawings = withText.Select(page => page.Drawings).ToHashSet();

        return [.. pages.Where(IsUnread).Select(page => page.Number)];

        bool IsUnread(PageParts page)
        {
            if (page.Characters >= FewCharacters)
                return false;

            if (page.Characters == 0 && page.Drawings >= ManyDrawings && !designDrawings.Contains(page.Drawings))
                return true;

            if (page.Pictures is null)
                return page.Placed is not { Count: > 0 } placed || !placed.IsSubsetOf(designPlaced);

            return Cover(page.Pictures.Where(picture => picture.Id is null || !designPictures.Contains(picture.Id)))
                >= (page.Characters < HeadingCharacters ? PictureShareOfABarePage : PictureShare);
        }
    }

    /// <summary>Some page is unread and every other page is blank, so the file has no text of its own.</summary>
    internal static bool AreAllThatShowSomething(IReadOnlyList<PageParts> pages)
    {
        var unread = Of(pages);
        return unread.Count > 0
            && pages.All(page => unread.Contains(page.Number)
                || page is { Characters: 0, Pictures.Count: 0, Drawings: < ManyDrawings });
    }

    private static double Cover(IEnumerable<PagePicture> pictures)
    {
        var covered = new BitArray(Columns * Rows);
        foreach (var picture in pictures)
            covered.Or(picture.Cells);

        return covered.Cast<bool>().Count(cell => cell) / (double)covered.Length;
    }

    private static List<PagePicture> PicturesOn(Page page)
    {
        var byId = new Dictionary<string, BitArray>(StringComparer.Ordinal);
        // The library gives the same memory each time a picture is drawn, so a repeated one is not read again.
        var byMemory = new Dictionary<ReadOnlyMemory<byte>, BitArray>();
        BitArray? others = null;
        var comparedBytes = 0L;

        foreach (var (picture, box) in page.GetImages().Select(picture => (picture, Box: On(page, picture)))
            .OrderByDescending(shown => shown.Box.Area))
        {
            if (!byMemory.TryGetValue(picture.RawMemory, out var cells))
                byMemory.Add(picture.RawMemory, cells = CellsOf(picture.RawMemory));
            Fill(cells, box);
        }

        List<PagePicture> pictures = [.. byId.Select(entry => new PagePicture(entry.Key, entry.Value))];
        if (others is not null)
            pictures.Add(new PagePicture(null, others));
        return pictures;

        BitArray CellsOf(ReadOnlyMemory<byte> picture)
        {
            if (comparedBytes + picture.Length > MaxComparedBytes)
                return others ??= new BitArray(Columns * Rows);

            comparedBytes += picture.Length;
            var id = Convert.ToHexString(SHA256.HashData(picture.Span));
            if (byId.TryGetValue(id, out var known))
                return known;

            if (byId.Count == MaxCompared)
                return others ??= new BitArray(Columns * Rows);

            byId.Add(id, known = new BitArray(Columns * Rows));
            return known;
        }
    }

    private static HashSet<IndirectReference>? PlacedOn(Page page, IPdfTokenScanner objects, bool asksToBeExcused)
    {
        if (!TryGet(page.Dictionary, NameToken.Resources, out var resources)
            || !TryGet(resources, NameToken.Xobject, out var named)
            || (asksToBeExcused && page.Operations.OfType<EndInlineImage>().Any()))
            return null;

        var placed = new HashSet<IndirectReference>();
        foreach (var operation in page.Operations.OfType<InvokeNamedXObject>())
        {
            if (!named.TryGet(operation.Name, out var value) || value is not IndirectReferenceToken reference
                || (asksToBeExcused && ShowsWhatThePageHas(reference)))
                return null;

            placed.Add(reference.Data);
        }

        return placed;

        bool ShowsWhatThePageHas(IndirectReferenceToken reference) =>
            objects.Get(reference.Data)?.Data is not StreamToken { StreamDictionary: var drawn }
            || (drawn.TryGet(NameToken.Subtype, out var subtype) && subtype is NameToken { Data: "Form" }
                && !drawn.ContainsKey(NameToken.Resources));

        bool TryGet(DictionaryToken from, NameToken name, [NotNullWhen(true)] out DictionaryToken? found)
        {
            found = from.TryGet(name, out var value)
                ? (value is IndirectReferenceToken reference ? objects.Get(reference.Data)?.Data : value) as DictionaryToken
                : null;
            return found is not null;
        }
    }

    private readonly record struct Share(double Left, double Right, double Bottom, double Top)
    {
        public double Area => (Right - Left) * (Top - Bottom);
    }

    private static Share On(Page page, IPdfImage picture)
    {
        var box = picture.BoundingBox;
        return On(page.Width, page.Height, box.Left, box.Right, box.Bottom, box.Top);
    }

    private static Share On(double pageWidth, double pageHeight, double left, double right, double bottom, double top) =>
        new(
            Math.Clamp(Math.Min(left, right) / pageWidth, 0, 1),
            Math.Clamp(Math.Max(left, right) / pageWidth, 0, 1),
            Math.Clamp(Math.Min(bottom, top) / pageHeight, 0, 1),
            Math.Clamp(Math.Max(bottom, top) / pageHeight, 0, 1));

    // A cell is covered when its middle is.
    private static void Fill(BitArray cells, Share box)
    {
        for (var row = (int)Math.Ceiling(box.Bottom * Rows - 0.5); row < Rows && row + 0.5 <= box.Top * Rows; row++)
        {
            for (var column = (int)Math.Ceiling(box.Left * Columns - 0.5);
                column < Columns && column + 0.5 <= box.Right * Columns; column++)
            {
                cells[row * Columns + column] = true;
            }
        }
    }
}
