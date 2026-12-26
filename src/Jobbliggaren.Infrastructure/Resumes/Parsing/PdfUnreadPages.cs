using System.Security.Cryptography;
using UglyToad.PdfPig.Content;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which pages of a PDF show something the reader got no text from (#2556): a scanned page, or a page
/// whose text was turned into drawn shapes. The file's other pages may read well, so the text alone
/// does not tell.
/// <para>A page is unread when either holds:</para>
/// <list type="bullet">
/// <item>pictures cover at least <see cref="PictureShare"/> of it and it has fewer than
/// <see cref="FewCharacters"/> characters: a scanner's stamp or a page number is not the page's text. A page
/// whose largest picture also lies under a page with text is a background, and is read;</item>
/// <item>it has no character at all and at least <see cref="ManyDrawings"/> drawn shapes.</item>
/// </list>
/// A blank page is read. So is a page with both text and a large picture: a scan with a text layer
/// looks the same as a CV on a picture background, and what the picture shows is not known.
/// </summary>
internal static class PdfUnreadPages
{
    internal const double PictureShare = 0.5;
    internal const int FewCharacters = 200;
    internal const int ManyDrawings = 200;

    // The page is measured on a grid, so pictures that lie over each other or in strips are counted once.
    private const int Columns = 60;
    private const int Rows = 84;

    /// <summary>What one page holds. <paramref name="PictureCover"/> is the share of the page under
    /// pictures, and <paramref name="LargestPicture"/> tells the same picture on two pages.</summary>
    internal sealed record PageParts(
        int Number, int Characters, double PictureCover, string? LargestPicture, int Drawings);

    /// <summary>
    /// <paramref name="pageText"/> is the page's own text. A page whose pictures cannot be measured counts as
    /// covered, so with little text it is unread.
    /// </summary>
    internal static PageParts Measure(Page page, string? pageText)
    {
        var characters = pageText?.Count(character => !char.IsWhiteSpace(character)) ?? 0;
        try
        {
            var (cover, largest) = Pictures(page);
            return new PageParts(page.Number, characters, cover, largest, page.Paths.Count);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return new PageParts(page.Number, characters, PictureCover: 1, LargestPicture: null, Drawings: 0);
        }
    }

    /// <summary>The numbers of the unread pages, in the order of <paramref name="pages"/>.</summary>
    internal static IReadOnlyList<int> Of(IReadOnlyList<PageParts> pages)
    {
        var backgrounds = pages
            .Where(page => page.Characters >= FewCharacters && page.LargestPicture is not null)
            .Select(page => page.LargestPicture)
            .ToHashSet(StringComparer.Ordinal);

        return [.. pages.Where(page => IsUnread(page, backgrounds)).Select(page => page.Number)];
    }

    /// <summary>Some page is unread and every other page is blank, so the file has no text of its own.</summary>
    internal static bool AreAllThatShowSomething(IReadOnlyList<PageParts> pages)
    {
        var unread = Of(pages);
        return unread.Count > 0
            && pages.All(page => unread.Contains(page.Number)
                || page is { Characters: 0, PictureCover: 0, Drawings: 0 });
    }

    private static bool IsUnread(PageParts page, HashSet<string?> backgrounds) =>
        page.PictureCover >= PictureShare
            ? page.Characters < FewCharacters
                && (page.LargestPicture is null || !backgrounds.Contains(page.LargestPicture))
            : page.Characters == 0 && page.Drawings >= ManyDrawings;

    private static (double Cover, string? Largest) Pictures(Page page)
    {
        var covered = new bool[Columns * Rows];
        IPdfImage? largest = null;
        var largestArea = 0d;

        foreach (var picture in page.GetImages())
        {
            var box = picture.BoundingBox;
            var left = Math.Clamp(Math.Min(box.Left, box.Right) / page.Width, 0, 1);
            var right = Math.Clamp(Math.Max(box.Left, box.Right) / page.Width, 0, 1);
            var bottom = Math.Clamp(Math.Min(box.Bottom, box.Top) / page.Height, 0, 1);
            var top = Math.Clamp(Math.Max(box.Bottom, box.Top) / page.Height, 0, 1);

            var area = (right - left) * (top - bottom);
            if (area > largestArea)
                (largest, largestArea) = (picture, area);

            // A cell is covered when its middle is.
            for (var row = (int)Math.Ceiling(bottom * Rows - 0.5); row < Rows && row + 0.5 <= top * Rows; row++)
            {
                for (var column = (int)Math.Ceiling(left * Columns - 0.5);
                    column < Columns && column + 0.5 <= right * Columns; column++)
                {
                    covered[row * Columns + column] = true;
                }
            }
        }

        // One picture a page, so a page that draws one picture many times costs one hash.
        return (
            covered.Count(cell => cell) / (double)covered.Length,
            largest is null ? null : Convert.ToHexString(SHA256.HashData(largest.RawBytes)));
    }
}
