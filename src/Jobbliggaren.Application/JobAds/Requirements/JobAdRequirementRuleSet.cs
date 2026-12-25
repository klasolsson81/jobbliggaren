using System.Text.RegularExpressions;

namespace Jobbliggaren.Application.JobAds.Requirements;

/// <summary>
/// #2484 (ADR 0213) — the rules that read an ad's own requirements and merits, as loaded from their versioned data
/// file. Every word list, pattern and threshold lives in the file (AGENTS.md §5); this type only carries them, compiled.
/// </summary>
/// <param name="Version">The file's declared version.</param>
/// <param name="MinQuoteLength">A shorter quote is left out.</param>
/// <param name="MaxQuoteLength">A longer quote is left out, never shortened.</param>
/// <param name="MaxQuotesPerKind">The first quotes of each kind that are kept.</param>
/// <param name="MaxBlockItems">The most lines read as items under one heading.</param>
/// <param name="MinSpacedItems">The fewest items that make a list whose heading is followed by a blank line.</param>
/// <param name="MaxHeadingLength">A longer line never opens a block.</param>
/// <param name="MaxSectionLength">The longest line <paramref name="SectionPrefix"/> is asked about.</param>
/// <param name="ProseLength">A longer line is a paragraph, not an item.</param>
/// <param name="MinCapitalLetters">The fewest letters that make a line in capitals a heading.</param>
/// <param name="MaxDescriptionLength">A longer description is not read at all.</param>
/// <param name="Required">What the employer requires.</param>
/// <param name="Merit">What the employer calls a merit.</param>
/// <param name="SectionHeadings">Headings of the ad's other sections, matched against the heading key.</param>
/// <param name="SectionPrefix">How a short heading of another section begins.</param>
/// <param name="KeyValueLine">A fact line, such as a start date after its label.</param>
/// <param name="ContactLine">A line that points at a person to contact, matched against the heading key.</param>
/// <param name="RunningTextLine">How a line of the ad's own running text opens or ends: it is never an item of a list without bullets.</param>
/// <param name="OpenTail">The last word of a short line whose sentence goes on in the list below it.</param>
/// <param name="BlockEnd">The punctuation that introduces something else.</param>
/// <param name="ClosedLine">The punctuation that makes a short line a sentence instead of a heading.</param>
/// <param name="Bullet">A list marker with the space around it.</param>
/// <param name="SentenceBoundary">Where a sentence may end; its <c>end</c> group is the closing punctuation.</param>
/// <param name="LineOpeners">The non-letters an ordinary line may begin with.</param>
/// <param name="HeadingTrimStart">Characters dropped before a heading, beside white space.</param>
/// <param name="HeadingTrimEnd">Characters dropped after a heading, beside white space.</param>
/// <param name="TokenTrimStart">Characters dropped before a word is looked up as an abbreviation.</param>
/// <param name="Abbreviations">Words whose full stop does not end a sentence, in lower case.</param>
public sealed record JobAdRequirementRuleSet(
    string Version,
    int MinQuoteLength,
    int MaxQuoteLength,
    int MaxQuotesPerKind,
    int MaxBlockItems,
    int MinSpacedItems,
    int MaxHeadingLength,
    int MaxSectionLength,
    int ProseLength,
    int MinCapitalLetters,
    int MaxDescriptionLength,
    JobAdRequirementKindRules Required,
    JobAdRequirementKindRules Merit,
    IReadOnlyList<Regex> SectionHeadings,
    Regex SectionPrefix,
    Regex KeyValueLine,
    Regex ContactLine,
    Regex RunningTextLine,
    Regex OpenTail,
    Regex BlockEnd,
    Regex ClosedLine,
    Regex Bullet,
    Regex SentenceBoundary,
    string LineOpeners,
    string HeadingTrimStart,
    string HeadingTrimEnd,
    string TokenTrimStart,
    IReadOnlySet<string> Abbreviations)
{
    /// <summary>The group of <see cref="SentenceBoundary"/> that holds the closing punctuation.</summary>
    public const string SentenceEndGroup = "end";
}

/// <summary>How one kind of quote is recognised.</summary>
/// <param name="Cues">The text is of the kind when one of these matches.</param>
/// <param name="Negations">The text is not of the kind when one of these matches.</param>
/// <param name="Headings">Heading keys that open a list of the kind.</param>
public sealed record JobAdRequirementKindRules(
    IReadOnlyList<Regex> Cues,
    IReadOnlyList<Regex> Negations,
    IReadOnlyList<Regex> Headings);
