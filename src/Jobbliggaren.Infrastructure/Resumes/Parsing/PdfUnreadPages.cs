using System.Collections;
using System.Security.Cryptography;
using UglyToad.PdfPig.Content;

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
    private const int MaxCompared = 50;
    private const int MaxComparedBytes = 20_000_000;

    /// <summary>What one page holds. <paramref name="Pictures"/> is null when they could not be measured.</summary>
    internal sealed record PageParts(int Number, int Characters, IReadOnlyList<PagePicture>? Pictures, int Drawings);

    /// <summary>A picture on a page. <paramref name="Id"/> tells the same picture on another page, and is null for
    /// the pictures that are not compared.</summary>
    internal sealed record PagePicture(string? Id, BitArray Cells);

    /// <summary><paramref name="pageText"/> is the page's own text.</summary>
    internal static PageParts Measure(Page page, string? pageText)
    {
        var characters = pageText?.Count(character => !char.IsWhiteSpace(character)) ?? 0;
        // A frame that only cuts what is shown is no shape.
        var drawings = page.Paths.Count(path => !path.IsClipping && (path.IsFilled || path.IsStroked));
        try
        {
            return new PageParts(page.Number, characters, PicturesOn(page), drawings);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return new PageParts(page.Number, characters, Pictures: null, drawings);
        }
    }

    /// <summary>A picture that is not in the page's own content, by its place on <paramref name="page"/>.</summary>
    internal static PagePicture PictureAt(Page page, double left, double right, double bottom, double top)
    {
        var cells = new BitArray(Columns * Rows);
        Fill(cells, On(page, left, right, bottom, top));
        return new PagePicture(Id: null, cells);
    }

    /// <summary>The numbers of the unread pages, in the order of <paramref name="pages"/>.</summary>
    internal static IReadOnlyList<int> Of(IReadOnlyList<PageParts> pages)
    {
        var withText = pages.Where(page => page.Characters >= FewCharacters).ToList();
        var designPictures = withText.SelectMany(page => page.Pictures ?? []).Select(picture => picture.Id).OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var designDrawings = withText.Select(page => page.Drawings).ToHashSet();

        return [.. pages.Where(IsUnread).Select(page => page.Number)];

        bool IsUnread(PageParts page)
        {
            if (page.Characters >= FewCharacters)
                return false;

            if (page.Characters == 0 && page.Drawings >= ManyDrawings && !designDrawings.Contains(page.Drawings))
                return true;

            var hasLittleMoreThanAHeading = page.Characters < HeadingCharacters;
            return page.Pictures is null
                ? hasLittleMoreThanAHeading
                : Cover(page.Pictures.Where(picture => picture.Id is null || !designPictures.Contains(picture.Id)))
                    >= (hasLittleMoreThanAHeading ? PictureShareOfABarePage : PictureShare);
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
        var others = new BitArray(Columns * Rows);
        var hasOthers = false;
        var compared = 0;
        var comparedBytes = 0;

        foreach (var (picture, box) in page.GetImages().Select(picture => (picture, Box: On(page, picture)))
            .OrderByDescending(shown => shown.Box.Area))
        {
            if (++compared > MaxCompared || (comparedBytes += picture.RawBytes.Length) > MaxComparedBytes)
            {
                // No later picture is compared either.
                compared = MaxCompared;
                hasOthers = true;
                Fill(others, box);
                continue;
            }

            var id = Convert.ToHexString(SHA256.HashData(picture.RawBytes));
            if (!byId.TryGetValue(id, out var cells))
                byId.Add(id, cells = new BitArray(Columns * Rows));
            Fill(cells, box);
        }

        List<PagePicture> pictures = [.. byId.Select(entry => new PagePicture(entry.Key, entry.Value))];
        if (hasOthers)
            pictures.Add(new PagePicture(null, others));
        return pictures;
    }

    private readonly record struct Share(double Left, double Right, double Bottom, double Top)
    {
        public double Area => (Right - Left) * (Top - Bottom);
    }

    private static Share On(Page page, IPdfImage picture)
    {
        var box = picture.BoundingBox;
        return On(page, box.Left, box.Right, box.Bottom, box.Top);
    }

    private static Share On(Page page, double left, double right, double bottom, double top) =>
        new(
            Math.Clamp(Math.Min(left, right) / page.Width, 0, 1),
            Math.Clamp(Math.Max(left, right) / page.Width, 0, 1),
            Math.Clamp(Math.Min(bottom, top) / page.Height, 0, 1),
            Math.Clamp(Math.Max(bottom, top) / page.Height, 0, 1));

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
