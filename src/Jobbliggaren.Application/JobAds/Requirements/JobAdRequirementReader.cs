using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Application.JobAds.Requirements;

/// <summary>
/// #2484 (ADR 0213) — the deterministic reader of an ad's requirements and merits (no model, ADR 0071). It reads the
/// list under a requirement or merit heading, and outside those lists every sentence that carries a cue.
/// </summary>
/// <remarks>
/// <para>
/// <b>A quote is an exact piece of the description.</b> The reader cuts at line and sentence boundaries, drops a list
/// marker and surrounding white space, and changes nothing else. A piece outside the length bounds is left out, never
/// shortened.
/// </para>
/// <para>
/// <b>The work is bounded.</b> The text is third-party input, so a description longer than the rule set allows is not
/// read, and every pattern carries a match timeout. One that runs out throws, and the reading stops there: half a
/// list would present the requirements it dropped as if they did not exist. The caller serves the ad without quotes
/// and logs the fault.
/// </para>
/// <para>
/// <b>A list ends where the contact block begins.</b> A line with a contact word, or with what the import left in
/// place of a contact detail, is never an item, and nothing after it is read as one.
/// </para>
/// <para>
/// <b>A list without bullets ends where the ad's running text goes on.</b> Nothing marks the end of such a list, so
/// a line that opens or ends the way the rule set says running text does (the employer speaking, a welcome, a note on
/// the selection) is not an item, and nothing after it is read as one.
/// </para>
/// </remarks>
public static class JobAdRequirementReader
{
    private static readonly string[] LineBreaks = ["\r\n", "\n"];

    /// <exception cref="RegexMatchTimeoutException">A pattern ran out of time on this text.</exception>
    public static JobAdRequirementQuotes Read(JobAdRequirementRuleSet rules, string description)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(description);

        if (description.Length > rules.MaxDescriptionLength)
            return JobAdRequirementQuotes.None;

        return new Reading(rules, description.Split(LineBreaks, StringSplitOptions.None)).Run();
    }

    private enum Kind
    {
        Required,
        Merit,
    }

    /// <summary>One pass over one ad's lines.</summary>
    private sealed class Reading(JobAdRequirementRuleSet rules, string[] lines)
    {
        private readonly List<string> _required = [];
        private readonly List<string> _merits = [];
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public JobAdRequirementQuotes Run()
        {
            var index = 0;
            while (index < lines.Length)
            {
                if (IsBlank(index))
                {
                    index++;
                }
                else if (HeadingKind(lines[index].Trim()) is { } kind)
                {
                    index = ReadBlock(index, kind);
                }
                else
                {
                    ReadSentences(lines[index]);
                    index++;
                }
            }

            return new JobAdRequirementQuotes(_required, _merits);
        }

        /// <summary>Reads the list under a heading and returns the line to go on from.</summary>
        private int ReadBlock(int heading, Kind kind)
        {
            var next = heading + 1;
            var first = SkipBlank(next);
            var spaced = first > next;
            var (items, end) = CollectItems(first, spaced);

            // One line after a blank run is as likely the next section's text as an item, so it takes two to be a list.
            if (spaced && items.Count < rules.MinSpacedItems)
                return next;

            var kindRules = RulesOf(kind);
            foreach (var item in items.Select(index => StripBullet(lines[index])))
            {
                if (!Matches(kindRules.Negations, item))
                    Add(Classify(item) ?? kind, item);
            }

            return end;
        }

        /// <param name="spaced">The heading was followed by a blank run, and so may every item be.</param>
        private (List<int> Items, int End) CollectItems(int first, bool spaced)
        {
            var items = new List<int>();
            var bulleted = first < lines.Length && rules.Bullet.IsMatch(lines[first]);
            var index = first;
            while (index < lines.Length && items.Count < rules.MaxBlockItems)
            {
                if (IsBlank(index))
                {
                    if (!spaced)
                        break;
                    index = SkipBlank(index);
                    continue;
                }

                var line = lines[index].Trim();
                if (HeadingKind(line) is not null || IsSection(lines[index]) || IsContactLine(line))
                    break;
                if (bulleted && !rules.Bullet.IsMatch(lines[index]))
                    break;

                if (rules.BlockEnd.IsMatch(line))
                {
                    if (items.Count > 0)
                        break;
                    index++; // The heading's own introduction.
                    continue;
                }

                if (IsProse(line))
                {
                    // A short line directly before a paragraph is that paragraph's heading, not the last item.
                    if (!bulleted && items.Count > 0)
                    {
                        index = items[^1];
                        items.RemoveAt(items.Count - 1);
                    }

                    break;
                }

                if (!bulleted && rules.RunningTextLine.IsMatch(line))
                    break;

                items.Add(index);
                index++;
            }

            return (items, index);
        }

        private void ReadSentences(string line)
        {
            foreach (var sentence in SplitSentences(StripBullet(line)))
            {
                // A sentence that introduces something else, or the rest of a line the ad wrapped.
                if (rules.BlockEnd.IsMatch(sentence) || char.GetUnicodeCategory(sentence[0]) == UnicodeCategory.LowercaseLetter)
                    continue;

                if (Classify(sentence) is { } kind)
                    Add(kind, sentence);
            }
        }

        private void Add(Kind kind, string quote)
        {
            if (quote.Length < rules.MinQuoteLength || quote.Length > rules.MaxQuoteLength || !_seen.Add(quote))
                return;

            var quotes = kind == Kind.Required ? _required : _merits;
            if (quotes.Count < rules.MaxQuotesPerKind)
                quotes.Add(quote);
        }

        private Kind? Classify(string text)
        {
            if (Says(rules.Required, text))
                return Kind.Required;
            return Says(rules.Merit, text) ? Kind.Merit : null;
        }

        /// <summary>The kind of list a trimmed line opens, or null.</summary>
        private Kind? HeadingKind(string line)
        {
            if (line.Length > rules.MaxHeadingLength)
                return null;

            var key = HeadingKey(line);
            if (Matches(rules.Required.Headings, key))
                return Kind.Required;
            if (Matches(rules.Merit.Headings, key))
                return Kind.Merit;

            // A short cue line whose sentence goes on in the list below it.
            var open = rules.BlockEnd.IsMatch(line) || (rules.OpenTail.IsMatch(key) && !rules.ClosedLine.IsMatch(line));
            if (!open)
                return null;

            return (Says(rules.Required, key), Says(rules.Merit, key)) switch
            {
                (true, false) => Kind.Required,
                (false, true) => Kind.Merit,
                _ => null,
            };
        }

        /// <summary>Whether a line belongs to another section of the ad.</summary>
        private bool IsSection(string rawLine)
        {
            var line = rawLine.Trim();
            var key = HeadingKey(line);
            return Matches(rules.SectionHeadings, key)
                || rules.KeyValueLine.IsMatch(line)
                || (line.Length <= rules.MaxSectionLength
                    && !rules.ClosedLine.IsMatch(line)
                    && rules.SectionPrefix.IsMatch(key)
                    && Classify(line) is null)
                || IsInCapitals(line)
                || (IsLedByASymbol(line) && !rules.Bullet.IsMatch(rawLine));
        }

        /// <summary>Whether a line points at a person to contact, or holds what the import left in place of a contact detail.</summary>
        private bool IsContactLine(string line) => rules.ContactLine.IsMatch(HeadingKey(line));

        private bool IsInCapitals(string line)
        {
            var letters = 0;
            var cased = false;
            foreach (var c in line)
            {
                if (!char.IsLetter(c))
                    continue;
                if (char.ToUpperInvariant(c) != c)
                    return false;
                letters++;
                cased |= char.ToLowerInvariant(c) != c;
            }

            return cased && letters >= rules.MinCapitalLetters;
        }

        private bool IsLedByASymbol(string line)
        {
            // A rune, not a char: an emoji and a letter from the styled alphabets both start with a surrogate.
            Rune.DecodeFromUtf16(line, out var first, out _);
            return !Rune.IsLetter(first) && !Rune.IsNumber(first) && !rules.LineOpeners.Contains(line[0], StringComparison.Ordinal);
        }

        private bool IsProse(string line) =>
            line.Length > rules.ProseLength || SplitSentences(StripBullet(line)).Count > 1;

        private List<string> SplitSentences(string line)
        {
            var sentences = new List<string>();
            var start = 0;
            for (var match = rules.SentenceBoundary.Match(line); match.Success;)
            {
                var punctuation = match.Groups[JobAdRequirementRuleSet.SentenceEndGroup];
                var end = punctuation.Index + punctuation.Length;
                if (!IsAbbreviation(line, start, end))
                {
                    AddTrimmed(sentences, line[start..end]);
                    start = end;
                    while (start < line.Length && line[start] == ' ')
                        start++;
                }

                match = rules.SentenceBoundary.Match(line, end);
            }

            AddTrimmed(sentences, line[start..]);
            return sentences;
        }

        private static void AddTrimmed(List<string> sentences, string text)
        {
            var trimmed = text.Trim();
            if (trimmed.Length > 0)
                sentences.Add(trimmed);
        }

        /// <summary>Whether the punctuation that ends at <paramref name="end"/> belongs to a word and not to a sentence.</summary>
        private bool IsAbbreviation(string line, int start, int end)
        {
            var sentence = line.AsSpan(start, end - start);
            // Back to any white space, as the boundary pattern counts it: a tab or a no-break space ends a word too.
            var tokenStart = sentence.Length;
            while (tokenStart > 0 && !char.IsWhiteSpace(sentence[tokenStart - 1]))
                tokenStart--;

            var token = sentence[tokenStart..].TrimStart(rules.TokenTrimStart);
            if (rules.Abbreviations.Contains(token.ToString().ToLowerInvariant()))
                return true;

            if (sentence.Length < 2 || sentence[^1] != '.')
                return false;

            // An initial, or a number that goes on after the space ("1. 2").
            if (char.IsLetter(sentence[^2]))
                return sentence.Length == 2 || char.IsWhiteSpace(sentence[^3]) || sentence[^3] == '(';
            return char.IsDigit(sentence[^2]) && char.IsDigit(line.AsSpan(end).TrimStart()[0]);
        }

        /// <summary>The line in lower case, without its list marker and the punctuation around it.</summary>
        private string HeadingKey(string line)
        {
            var text = StripBullet(line).ToLowerInvariant();
            var end = text.Length;
            while (end > 0 && (char.IsWhiteSpace(text[end - 1]) || rules.HeadingTrimEnd.Contains(text[end - 1], StringComparison.Ordinal)))
                end--;

            var start = 0;
            while (start < end && (char.IsWhiteSpace(text[start]) || rules.HeadingTrimStart.Contains(text[start], StringComparison.Ordinal)))
                start++;

            return text[start..end];
        }

        private string StripBullet(string line)
        {
            var bullet = rules.Bullet.Match(line);
            return (bullet.Success ? line[bullet.Length..] : line).Trim();
        }

        private JobAdRequirementKindRules RulesOf(Kind kind) => kind == Kind.Required ? rules.Required : rules.Merit;

        private bool IsBlank(int index) => string.IsNullOrWhiteSpace(lines[index]);

        private int SkipBlank(int index)
        {
            while (index < lines.Length && IsBlank(index))
                index++;
            return index;
        }

        private static bool Says(JobAdRequirementKindRules kind, string text) =>
            Matches(kind.Cues, text) && !Matches(kind.Negations, text);

        private static bool Matches(IReadOnlyList<Regex> patterns, string text)
        {
            foreach (var pattern in patterns)
            {
                if (pattern.IsMatch(text))
                    return true;
            }

            return false;
        }
    }
}
