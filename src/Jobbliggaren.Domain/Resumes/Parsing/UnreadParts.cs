namespace Jobbliggaren.Domain.Resumes.Parsing;

/// <summary>
/// The parts of a file that the reader knows it did not read, although it read the rest: the
/// numbers of a PDF's pages, counted from 1, and whether some part without a page number was
/// skipped (a Word file has no pages to count, and a PDF holds more than its pages). Carries no text and no personal data.
/// </summary>
public sealed record UnreadParts(IReadOnlyList<int> Pages, bool HasOtherPart)
{
    public static UnreadParts None { get; } = new([], HasOtherPart: false);

    public IReadOnlyList<int> Pages { get; } = Pages ?? [];

    public bool Any => Pages.Count > 0 || HasOtherPart;
}
