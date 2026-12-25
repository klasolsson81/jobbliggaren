namespace Jobbliggaren.Infrastructure.Resumes.Review;

/// <summary>
/// How much one review reads (#2535). These bound the work of a review. They are not rubric
/// thresholds: no CV of a real length reaches them, and a criterion that meets one says "Ej bedömt"
/// instead of judging a part of the text as if it were the whole.
/// </summary>
internal static class CvReviewLimits
{
    /// <summary>The longest text a review reads, about ten dense pages.</summary>
    public const int MaxTextLength = 50_000;

    /// <summary>
    /// The most words C7 lets the dictionary take apart in one review
    /// (<c>SpellCheckOutcome.TakenApart</c>). Swedish prose has about 25 of them in 10 000
    /// characters, and about 90 in a text of <see cref="MaxTextLength"/>, where they repeat.
    /// </summary>
    public const int MaxWordsTakenApart = 150;

    /// <summary>The reason a criterion that reads the text carries when the text is too long.</summary>
    public static readonly string TextTooLongReason =
        $"CV:t är längre än {MaxTextLength / 1000}\u00a0000 tecken, som är det mesta vi granskar. Korta ner det och ladda upp det igen.";

    /// <summary>C7's reason when the words to take apart are too many.</summary>
    public const string TooManyWordsReason =
        "CV:t har fler ovanliga och sammansatta ord än vi kan kontrollera, så stavningen bedöms inte.";
}
