using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Reads the profile links of a CV's contact part (#2356, ADR 0215): LinkedIn, GitHub, a portfolio.
/// A wrong link cannot be corrected while editing is paused, so only what is unambiguously a link is
/// read, and everything else stays where it stood.
///
/// <para><b>The answer is one.</b> <see cref="Read"/> returns the links and the preamble without them, so
/// what is cut and what is kept cannot disagree. A line that held only links comes back empty: it is
/// not contact text that ends the contact block, so prose above it survives.</para>
///
/// <para><b>What is a link.</b> A person's page at a known service (linkedin.com/in/…). An address after
/// a label ("Portfolio: www.example.se"). On a contact line, or on the line beside one, also an address
/// without a label and a user name after a service's label ("LinkedIn: testa-testsson"). Never anything
/// holding '@', a personnummer in any reading, or a character that cannot be seen.</para>
///
/// <para><b>What is never cut.</b> A sentence. Items set apart by a comma are read only when every one of
/// them is contact text or a link, and no link is read on a line with an item written as prose.</para>
/// </summary>
internal static partial class ProfileLinkReader
{
    /// <summary>The links, each word for word, and the preamble lines without them.</summary>
    internal readonly record struct Reading(IReadOnlyList<string> Links, IReadOnlyList<string> Preamble);

    // A label holds at most this many words ("personlig hemsida").
    private const int MaxLabelWords = 2;

    private const int MinProfileNameLength = 2;

    // No contact line is longer. The bound keeps the work in proportion to the text: some of the
    // patterns below cost the square of the length of a line.
    private const int MaxLineLength = 2_000;

    /// <param name="preamble">The lines above the first heading.</param>
    /// <param name="contactBlock">The lines under a contact heading.</param>
    /// <param name="hasHeadings">
    /// False when the CV has no heading the parser knows. The preamble is then the whole document, so a
    /// link is read only on the line that carries <paramref name="ownEmail"/>.
    /// </param>
    /// <param name="ownEmail">The CV's own e-mail address.</param>
    /// <param name="lexicon">The parsing lexicon.</param>
    /// <param name="places">The place lexicon.</param>
    internal static Reading Read(
        IReadOnlyList<string> preamble,
        IReadOnlyList<string> contactBlock,
        bool hasHeadings,
        string? ownEmail,
        CvParsingLexiconData lexicon,
        CvPlaceLexicon places)
    {
        ArgumentNullException.ThrowIfNull(preamble);
        ArgumentNullException.ThrowIfNull(contactBlock);

        var found = new Found();
        var beside = hasHeadings ? BesideContactText(preamble) : null;
        var rest = new string[preamble.Count];
        for (var i = 0; i < preamble.Count; i++)
        {
            var onContactLine = beside is not null
                ? beside[i]
                : ownEmail is not null && preamble[i].Contains(ownEmail, StringComparison.Ordinal);

            rest[i] = hasHeadings || onContactLine
                ? Cut(preamble, i, onContactLine, found, lexicon, places)
                : preamble[i];
        }

        for (var i = 0; i < contactBlock.Count; i++)
            Cut(contactBlock, i, onContactLine: true, found, lexicon, places);

        return new Reading(found.Links, rest);
    }

    // ── Where a line stands ─────────────────────────────────────────────────────────────────────────

    // A line that carries an e-mail address, a phone number or a postal address, and a line with only
    // blank lines and links between it and such a line.
    private static bool[] BesideContactText(IReadOnlyList<string> lines)
    {
        var beside = new bool[lines.Count];
        var passes = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Length > MaxLineLength)
                continue;

            beside[i] = PreambleResidue.CarriesContactSpan(lines[i]);
            passes[i] = !beside[i] && HoldsOnlyLinks(lines[i]);
        }

        // Down and then up, through the lines that pass it on.
        for (var i = 1; i < lines.Count; i++)
            beside[i] |= passes[i] && beside[i - 1];

        for (var i = lines.Count - 2; i >= 0; i--)
            beside[i] |= passes[i] && beside[i + 1];

        return beside;
    }

    private static bool HoldsOnlyLinks(string line) =>
        InlineSeparators.Split(line).All(fragment => ReadFragment(fragment, onContactLine: true).Rest.Length == 0);

    // ── One line ────────────────────────────────────────────────────────────────────────────────────

    private static string Cut(
        IReadOnlyList<string> lines, int index, bool onContactLine, Found found,
        CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        var line = lines[index];
        if (line.Length > MaxLineLength)
            return line;

        var fragments = Fragments(line);
        var readings = fragments.ConvertAll(f => ReadFragment(line[f.Start..f.End], onContactLine));
        if (readings.TrueForAll(r => r.Links.Count == 0) || GoesOnBelow(lines, index, fragments, readings))
            return line;

        var lineCase = CvLineShapes.CaseOf(line);
        var recognised = new bool[fragments.Count];
        for (var i = 0; i < fragments.Count; i++)
        {
            recognised[i] = IsRecognised(readings[i], lineCase, lexicon, places);
            if (!recognised[i] && EntryBoundaries.IsProseLine(readings[i].Rest))
                return line;
        }

        var mayBeCut = WhereEveryCommaSiblingIs(recognised, fragments);
        var kept = new string?[fragments.Count];
        var cut = false;
        for (var i = 0; i < fragments.Count; i++)
        {
            var text = line[fragments[i].Start..fragments[i].End];
            kept[i] = text;
            if (!mayBeCut[i])
                continue;

            var remaining = new StringBuilder(text);
            foreach (var link in readings[i].Links.Where(link => found.Take(link)).Reverse())
            {
                remaining.Remove(link.Start, link.Text.Length);
                cut = true;
            }

            if (remaining.Length < text.Length)
                kept[i] = HoldsText(remaining.ToString()) ? remaining.ToString().TrimEnd() : null;
        }

        return cut ? Rebuild(line, fragments, kept) : line;
    }

    // Whether the last link of the line may go on at the start of the line below. Half an address must
    // not be saved as a whole one.
    private static bool GoesOnBelow(
        IReadOnlyList<string> lines, int index, List<Fragment> fragments, List<FragmentReading> readings)
    {
        if (index + 1 >= lines.Count || readings[^1].Links.Count == 0)
            return false;

        var link = readings[^1].Links[^1];
        var after = lines[index][(fragments[^1].Start + link.Start + link.Text.Length)..];
        var below = lines[index + 1].Trim();
        return !HoldsText(after)
            && below.Length is > 0 and <= MaxLineLength
            && !below.Any(char.IsWhiteSpace)
            && !char.IsUpper(below[0])
            && !InlineSeparators.GlueGlyphs.Contains(below[0])
            && !PreambleResidue.CarriesContactSpan(below)
            && ReadFragment(below, onContactLine: true).Links.Count == 0;
    }

    private static bool IsRecognised(
        FragmentReading reading, LetterCase lineCase, CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        if (reading.Rest.Length == 0)
            return true;

        var (remainder, consumed) = PreambleResidue.StripContactSpans(reading.Rest);
        remainder = InlineSeparators.TrimGlue(remainder);
        if (consumed && (remainder.Length == 0 || remainder[^1] == ':'))
            return true;

        // A name or a place is an item of its own, never what stands before a link in the same item.
        return reading.Links.Count == 0
            && (ContactPatterns.TryLabelledValue(reading.Rest, lexicon.LocationLabels, out _)
                || ContactPatterns.IsBarePlace(reading.Rest, lineCase, places)
                || ContactPatterns.TryPersonName(reading.Rest, lexicon.NameParticles, out _));
    }

    // ── Fragments ───────────────────────────────────────────────────────────────────────────────────

    private readonly record struct Fragment(int Start, int End, string GlueBefore)
    {
        // A comma or a semicolon also stands inside a sentence. The other separators do not.
        internal bool FollowsComma => GlueBefore is "," or ";";
    }

    private static List<Fragment> Fragments(string line)
    {
        var fragments = new List<Fragment>();
        var start = 0;
        var glue = string.Empty;
        foreach (Match separator in InlineSeparators.Pattern().Matches(line))
        {
            fragments.Add(new Fragment(start, separator.Index, glue));
            glue = separator.Value;
            start = separator.Index + separator.Length;
        }

        fragments.Add(new Fragment(start, line.Length, glue));
        return fragments;
    }

    // One answer for all the fragments that commas hold together: true when every one is recognised.
    private static bool[] WhereEveryCommaSiblingIs(bool[] recognised, List<Fragment> fragments)
    {
        var answer = new bool[recognised.Length];
        for (var start = 0; start < answer.Length;)
        {
            var end = start + 1;
            while (end < answer.Length && fragments[end].FollowsComma)
                end++;

            Array.Fill(answer, !recognised.AsSpan(start, end - start).Contains(false), start, end - start);
            start = end;
        }

        return answer;
    }

    // The surviving fragments with the separators that stood between them. Where a fragment went, the
    // separator that keeps two items apart wins over a comma.
    private static string Rebuild(string source, List<Fragment> fragments, string?[] kept)
    {
        var line = new StringBuilder();
        var glue = string.Empty;
        var spaceBefore = false;
        for (var i = 0; i < fragments.Count; i++)
        {
            if (glue.Length == 0 || !fragments[i].FollowsComma)
                glue = fragments[i].GlueBefore;

            if (kept[i] is not { } text)
            {
                // "A, link | B" becomes "A | B": the space stood before the separator that is kept.
                spaceBefore = fragments[i].End > 0 && char.IsWhiteSpace(source[fragments[i].End - 1]);
                continue;
            }

            if (line.Length > 0)
            {
                if (spaceBefore && !char.IsWhiteSpace(line[^1]))
                    line.Append(' ');

                line.Append(glue);
            }

            spaceBefore = false;

            line.Append(text);
            glue = string.Empty;
        }

        return line.ToString().Trim();
    }

    // ── One fragment ────────────────────────────────────────────────────────────────────────────────

    /// <param name="Text">The link word for word, its label included.</param>
    /// <param name="Address">What it points at, for the comparison with the links already read.</param>
    /// <param name="Start">Where it starts in the fragment.</param>
    private readonly record struct Link(string Text, string Address, int Start);

    /// <param name="Links">The links, in order.</param>
    /// <param name="Rest">The other text, trimmed. Empty when there is no letter or digit in it.</param>
    private readonly record struct FragmentReading(IReadOnlyList<Link> Links, string Rest);

    private static FragmentReading ReadFragment(string fragment, bool onContactLine)
    {
        var words = Words().Matches(fragment);
        var links = new List<Link>();
        var rest = new StringBuilder();
        for (var i = 0; i < words.Count; i++)
        {
            if (TryLink(fragment, words, ref i, onContactLine, out var link))
                links.Add(link);
            else
                rest.Append(words[i].Value).Append(' ');
        }

        var other = InlineSeparators.TrimGlue(rest.ToString());
        return new FragmentReading(links, HoldsText(other) ? other : string.Empty);
    }

    // On success `word` is the last word of the link.
    private static bool TryLink(
        string fragment, MatchCollection words, ref int word, bool onContactLine, out Link link)
    {
        link = default;
        var start = words[word].Index;

        var label = string.Empty;
        for (var last = word; last < words.Count && last < word + MaxLabelWords; last++)
        {
            var value = words[last].Value;
            var colon = value.IndexOf(':', StringComparison.Ordinal);
            label += (last > word ? " " : string.Empty) + (colon < 0 ? value : value[..colon]).ToLowerInvariant();

            var isService = ProfileLinkVocabulary.Shipped.ServiceLabels.Contains(label);
            if (isService || ProfileLinkVocabulary.Shipped.SiteLabels.Contains(label))
            {
                var glued = colon >= 0 && colon + 1 < value.Length;
                if (!glued && last + 1 >= words.Count)
                    return false;

                var target = glued ? value[(colon + 1)..] : words[last + 1].Value;
                var isAddress = IsAddress(target, isLabelled: true, onContactLine);
                var isLink = isAddress
                    || (isService && colon >= 0 && onContactLine && UserName().IsMatch(target));
                var end = glued ? words[last] : words[last + 1];

                // A user name says where it leads only together with its service.
                var address = isAddress ? target : $"{label}:{target}";
                if (!isLink || !TryMake(fragment[start..(end.Index + end.Length)], address, start, out link))
                    return false;

                word = glued ? last : last + 1;
                return true;
            }

            if (colon >= 0)
                break;
        }

        var bare = words[word].Value;
        return IsAddress(bare, isLabelled: false, onContactLine) && TryMake(bare, bare, start, out link);
    }

    private static bool TryMake(string text, string address, int start, out Link link)
    {
        link = new Link(text, Normalised(address), start);
        return text.Length <= PersonalInfo.MaxLinkLength
            && !text.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate)
            && ApplicationUrl.Readings(text).SelectMany(ApplicationUrl.Readings).All(reading =>
                !reading.Contains('@', StringComparison.Ordinal)
                && PersonnummerScanner.ScanWithGaps(reading).Count == 0
                && PersonnummerScanner.ScanWithGaps(HyphenBetweenDigits().Replace(reading, string.Empty)).Count == 0);
    }

    private static bool IsAddress(string word, bool isLabelled, bool onContactLine)
    {
        if (word.Length > PersonalInfo.MaxLinkLength || Address().Match(word) is not { Success: true } address)
            return false;

        var host = address.Groups["host"].Value.ToLowerInvariant();
        var path = address.Groups["path"].Value;
        var isServiceHost = false;
        foreach (var known in ProfileLinkVocabulary.Shipped.Addresses)
        {
            if (host != known.Host && !host.EndsWith("." + known.Host, StringComparison.Ordinal))
                continue;

            isServiceHost = true;
            if (path.StartsWith(known.Path, StringComparison.OrdinalIgnoreCase)
                && path[known.Path.Length..].Trim('/').Length >= MinProfileNameLength)
            {
                return true;
            }
        }

        // Another page of a service, or an address cut off before the name.
        if (isServiceHost || !(isLabelled || onContactLine))
            return false;

        return address.Groups["written"].Success
            || ProfileLinkVocabulary.Shipped.TopDomains.Contains(address.Groups["top"].Value);
    }

    private static bool HoldsText(string text) => text.Any(char.IsLetterOrDigit);

    // Upper and lower case are the same in a host, and not always in what follows it.
    private static string Normalised(string address)
    {
        var bare = Written().Replace(address, string.Empty).TrimEnd('/');
        var end = bare.IndexOfAny(['/', '?', '#']);
        return end < 0 ? bare.ToLowerInvariant() : bare[..end].ToLowerInvariant() + bare[end..];
    }

    // An address writes a date with hyphens (1981-12-18), so a number is also looked for without them.
    [GeneratedRegex(@"(?<=\d)-(?=\d)", RegexOptions.CultureInvariant)]
    private static partial Regex HyphenBetweenDigits();

    // An icon in front of an address is no part of it.
    [GeneratedRegex(@"[^\s\p{Co}\p{So}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    // http:// or www. in front, or nothing; a host; and a path, a query or nothing. It ends in a letter,
    // a digit or a slash, so a full stop or a bracket after it, or a hyphen where it was cut, refuses it.
    [GeneratedRegex(
        @"^(?<written>https?://(?:www\.)?|www\.)?(?<host>(?:[\p{L}\p{Nd}][\p{L}\p{Nd}\-]*\.)+(?<top>\p{L}{2,}))(?::\d{1,5})?(?<path>/[^\s?#]*)?(?:[?#]\S*)?(?<=[\p{L}\p{Nd}/])$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Written();

    // A user name that cannot be a word: it holds a digit or an inner hyphen or underscore, and a letter.
    [GeneratedRegex(
        @"^(?:/?in/)?(?=[\p{L}\p{Nd}_\-]{3,100}$)(?=.*\p{L})(?=.*[\p{Nd}_\-])[\p{L}\p{Nd}][\p{L}\p{Nd}_\-]*[\p{L}\p{Nd}]$",
        RegexOptions.CultureInvariant)]
    private static partial Regex UserName();

    // The links read so far, the first five, each address once.
    private sealed class Found
    {
        private readonly HashSet<string> _addresses = new(StringComparer.Ordinal);

        internal List<string> Links { get; } = [];

        // True when the link is on the list, so it leaves the text: read now, or written twice.
        internal bool Take(Link link)
        {
            if (_addresses.Contains(link.Address))
                return true;

            if (Links.Count == PersonalInfo.MaxLinks)
                return false;

            _addresses.Add(link.Address);
            Links.Add(link.Text);
            return true;
        }
    }
}
