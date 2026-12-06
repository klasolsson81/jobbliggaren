using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// "Which lines of this CV are section headings?" — asked by the SEGMENTER (which splits the
/// document on them) and by <c>SectionOrderAnalyzer</c> (which reads the document ORDER off them),
/// answered in ONE place.
///
/// <para><b>Why it was extracted (8b.4b, both review gates, independently).</b> The order analyzer
/// first re-implemented detection as "normalise the whole line, look it up". That is only HALF of
/// what the segmenter recognises: it also detects the <b>inline</b> form
/// (<c>"Kompetenser: C#, PostgreSQL, Docker"</c> — #421, boundary-gated, typed-only), which real
/// Swedish CVs write and which <see cref="CvParsingLexiconLoader.NormalizeHeading"/> cannot match
/// (it strips only a TRAILING colon). The consequence was not a crash but a <b>silent green light</b>:
/// the segmenter parsed the section, the analyzer did not see it, so a CV whose order genuinely
/// deviated came back "sektionerna står i rekommenderad ordning" and the reorder transform stayed
/// quiet. That is the exact defect 8b.4b exists to remove, reproduced one layer down — a
/// recognition rule with two homes that disagree.</para>
///
/// <para>Sharing the NORMALISER was not enough, and the old comment saying so was the tell: the
/// drift was never in the normaliser, it was in the <b>detection rule</b>. One knowledge piece, one
/// home (ADR 0108 doctrine, applied to the layer that actually carries it).</para>
///
/// <para><b>Whether entries follow (#2345, ADR 0195).</b> Whether dated entries follow a line is
/// asked through <see cref="EntryBoundaries.DocumentAnchors"/>, from the lines and the organisation
/// forms only, so every caller still gets one answer. An entry anchored only by a place is not
/// counted.</para>
///
/// <para><b>List headings (#2365, ADR 0195 D8 and D9).</b> A Skills or Languages heading written with
/// a decoration is a whole-line heading (<see cref="HeadingDecorations"/>). Inside Experience and
/// Education, it and an inline one with no blank line above it are read by what follows them.</para>
/// </summary>
internal static class CvHeadingDetector
{
    // D4(b) (#2345): an inline Experience or Education heading with no blank line above it is read only
    // over at least this many entries.
    private const int ConfirmingAnchors = 2;

    /// <summary>
    /// Every heading line in the document, in order, and the label scopes read inside Experience and
    /// Education (#2345). <see cref="DetectedHeading.Kind"/> is the typed section, or <c>null</c> for
    /// a FREE section (whose canonical id is <see cref="DetectedHeading.FreeId"/>) — the two id-spaces
    /// are distinct and exactly one is set.
    /// </summary>
    internal static HeadingReading Detect(string[] lines, CvParsingLexiconData lexicon) => Detect(lines, lexicon, out _);

    /// <summary>
    /// <see cref="Detect(string[], CvParsingLexiconData)"/>, handing out the anchor reading it asked, or
    /// null when no line needed one, so a test can read how often each line was handed to it.
    /// </summary>
    internal static HeadingReading Detect(
        string[] lines, CvParsingLexiconData lexicon, out EntryBoundaries.DocumentAnchors? anchorReading)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(lexicon);

        anchorReading = null;

        var shapes = new HeadingShape[lines.Length];
        for (var i = 0; i < lines.Length; i++)
            shapes[i] = Classify(lines, i, lexicon);

        var readsEntries = false;
        for (var i = 0; i < lines.Length; i++)
        {
            // D9's list-item guard reads the lines around a decorated heading. It is a rule of the
            // document and not of the line, so it is asked here and KindOfHeadingLine does not ask it.
            if (shapes[i].Decorated && IsListItem(lines, shapes, i, lexicon))
                shapes[i] = HeadingShape.Content;

            readsEntries |= IsListCandidate(shapes[i])
                || IsLabelCandidate(shapes[i], ParsedSectionKind.Experience)
                || IsLabelCandidate(shapes[i], ParsedSectionKind.Education);
        }

        CandidateReading[]? underExperience = null;
        CandidateReading[]? underEducation = null;
        if (readsEntries)
        {
            var anchors = new EntryBoundaries.DocumentAnchors(lines, lexicon);
            var lists = new ListCounts(lines, shapes);
            underExperience = Sweep(shapes, ParsedSectionKind.Experience, anchors, lists);
            underEducation = Sweep(shapes, ParsedSectionKind.Education, anchors, lists);
            anchorReading = anchors;
        }

        var headings = new List<DetectedHeading>();
        var labels = new List<DetectedLabel>();
        ParsedSectionKind? section = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var shape = shapes[i];
            if (!shape.IsHeading)
                continue;

            // The section-boundary gate (senior-cto-advisor 2026-07-01): an inline heading registers
            // only on the document's first line or after a blank line, so a prose line that opens
            // with a heading word ("Erfarenhet: över 10 år inom IT.") stays in the section it sits
            // in. Two exceptions read whether entries follow (ADR 0195): outside Experience and
            // Education, an inline Experience or Education heading registers over at least two
            // entries (D4(b)); inside them, a heading of a kind other than Experience and Education
            // written with a colon, an inline heading of the other entry kind and an inline heading of
            // their own kind with no blank line above it register when their first line starts an
            // entry, and are a label of the entry they sit in when one starts further down (R1, R4,
            // senior-cto-advisor 2026-11-30). Inside them a list candidate is read by D8 (#2365).
            bool registers;
            if (section is { } kind && IsEntryKind(kind) && (IsListCandidate(shape) || IsLabelCandidate(shape, kind)))
            {
                var reading = ReadingUnder(kind, i, underExperience, underEducation);
                if (reading.Kind == ReadingKind.Label)
                    AddLabel(labels, i, reading.LabelEnd);
                registers = Registers(shape, reading);
            }
            else if (section is not { } current || !IsEntryKind(current))
            {
                registers = shape.Kind is { } own && IsEntryKind(own) && IsConfirmable(shape, own)
                    ? ReadingUnder(own, i, underExperience, underEducation).Confirmed
                    : shape.Whole || shape.AtBoundary;
            }
            else
            {
                registers = shape.Whole || shape.AtBoundary;
            }

            if (!registers)
                continue;

            headings.Add(shape.At(i));
            section = shape.Kind;
        }

        return new HeadingReading(headings, labels);
    }

    /// <summary>
    /// The heading line as the USER wrote it — trimmed, trailing colon/period removed, nothing else
    /// touched. Free sections show this back to the user, and the order analyzer quotes it as
    /// evidence, so "PROJEKT" must not come back as "projekt" (that is the normalised form, which is
    /// structural evidence only).
    /// </summary>
    internal static string HeadingTextOf(string line) => line.Trim().TrimEnd(':', '.', ' ', '\t');

    /// <summary>
    /// The typed kind of a line already known to be a section heading, or null for a free heading or
    /// a line that is no heading (#2357). <see cref="Detect"/>'s own per-line classification, the
    /// whole-line, the decorated and the typed inline form alike, so a reader of a saved CV's
    /// free-section headings cannot read a heading differently from the segmenter that wrote it; the
    /// block rules and D9's list-item guard are not asked, because the line is a heading by construction.
    /// </summary>
    internal static ParsedSectionKind? KindOfHeadingLine(string line, CvParsingLexiconData lexicon) =>
        Classify([line], 0, lexicon).Kind;

    private static HeadingShape Classify(string[] lines, int i, CvParsingLexiconData lexicon)
    {
        var line = lines[i];
        if (line.Trim().Length == 0)
            return HeadingShape.BlankLine;

        // Whole-line heading ("Kompetenser" / "Kompetenser:" — NormalizeHeading strips a
        // trailing colon). Position-independent: a bare heading token is a heading anywhere.
        if (TryMatch(line, lexicon, out var kind, out var freeId, out var matched))
            return HeadingShape.WholeLine(kind, freeId, matched, HeadingTextOf(line), line.TrimEnd().EndsWith(':'));

        // #421 (#252-class): a heading may carry its content inline on the same line after a
        // colon ("Kompetenser: C#, PostgreSQL, Docker"). NormalizeHeading strips only a
        // TRAILING colon, so the inline form would otherwise register no heading and silently
        // drop the whole section (CLAUDE.md §5). Split on the FIRST colon only; when the left
        // part is a known heading and real content follows, the heading carries that remainder
        // as its first content line. Every other colon line (URLs, times, "Ansvarig för: …"
        // prose) is left untouched.
        var colon = line.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0)
            return Decorated(line, lexicon);

        var inlineContent = line[(colon + 1)..].Trim();

        // #815: the inline split is restricted to TYPED headings. A free heading may only be
        // recognised as a whole line.
        //
        // Why: on an entry's first line after a blank line, a label-shaped free token would
        // hijack the entry — "Kurs: Databaser 7,5 hp" inside an education entry would TERMINATE
        // Utbildning and degrade the remaining entries into free-section text. That is the
        // engine inventing structure the user did not write, which is the one thing it must
        // never do (ADR 0071). The typed vocabulary is small, curated and already lives with
        // this gate (2026-07-01 bind); the free vocabulary is open and label-shaped, so it does
        // not get the same privilege.
        //
        // Cost, accepted: "Projekt: A, B" written inline is not recognised as a section. Its
        // content stays in the section above — visible, editable, lossless. That is the honest
        // failure mode, and it is strictly better than a fabricated section boundary.
        if (inlineContent.Length > 0
            && TryMatch(line[..colon], lexicon, out var inlineKind, out _, out var inlineMatched)
            && inlineKind is { } typed)
        {
            var atBoundary = i == 0 || lines[i - 1].Trim().Length == 0;
            return HeadingShape.InlineHeading(typed, inlineMatched, HeadingTextOf(line[..colon]), inlineContent, atBoundary);
        }

        return Decorated(line, lexicon);
    }

    // D9 (#2365): a Skills or Languages heading written with a decoration. Asked after the plain forms
    // and of the two list kinds only: a decorated Experience or Education heading is not read, and a
    // free heading is read as a plain whole line only (#815). Matched is the lexicon key of the heading
    // (the first one of two joined by a slash), never the line.
    private static HeadingShape Decorated(string line, CvParsingLexiconData lexicon)
    {
        if (!HeadingDecorations.TryRead(HeadingTextOf(line), out var decoration)
            || (decoration.Qualifier is { } qualifier && !lexicon.IsHeadingQualifier(qualifier))
            || !TryMatch(decoration.First, lexicon, out var firstKind, out _, out var matched)
            || firstKind is not { } kind
            || !IsListKind(kind))
        {
            return HeadingShape.Content;
        }

        if (decoration.Second is { } second
            && (!TryMatch(second, lexicon, out var secondKind, out _, out _) || secondKind != kind))
        {
            return HeadingShape.Content;
        }

        return HeadingShape.DecoratedLine(kind, matched, HeadingTextOf(line));
    }

    // D9's list-item guard: the nearest line with text above or below the decorated line is written
    // the same way, so the line is one item of a list and no heading.
    private static bool IsListItem(string[] lines, HeadingShape[] shapes, int line, CvParsingLexiconData lexicon)
    {
        if (!HeadingDecorations.TryRead(HeadingTextOf(lines[line]), out var decoration))
            return false;

        var above = line - 1;
        while (above >= 0 && shapes[above].Blank)
            above--;

        var below = line + 1;
        while (below < lines.Length && shapes[below].Blank)
            below++;

        return (above >= 0 && SharesDecoration(decoration, lines[above], lexicon))
            || (below < lines.Length && SharesDecoration(decoration, lines[below], lexicon));
    }

    // The same mark, a number, or a qualifier in a parenthesis. Letter spacing and a slash are not
    // how a list writes its items.
    private static bool SharesDecoration(
        HeadingDecorations.Reading decoration, string neighbour, CvParsingLexiconData lexicon) =>
        (decoration.Marker is { } mark && CvLineShapes.TryLeadMarker(neighbour, out var other) && other == mark)
        || (decoration.Numbered && CvLineShapes.TryLeadEnumerator(neighbour, out _))
        || (decoration.Qualifier is not null
            && HeadingDecorations.TryTrailingWord(HeadingTextOf(neighbour), out _, out var word)
            && lexicon.IsHeadingQualifier(word));

    /// <summary>
    /// True when the line normalises to a known section heading, out-ing the typed kind OR the free
    /// section id (exactly one is non-null) plus the matched normalised form. THE single lookup for
    /// both the whole-line and the inline path.
    /// </summary>
    private static bool TryMatch(
        string line,
        CvParsingLexiconData lexicon,
        out ParsedSectionKind? kind,
        out string? freeId,
        out string matched)
    {
        kind = null;
        freeId = null;
        matched = CvParsingLexiconLoader.NormalizeHeading(line);

        if (matched.Length == 0)
        {
            return false;
        }

        if (lexicon.HeadingMap.TryGetValue(matched, out var typed))
        {
            kind = typed;
            return true;
        }

        // #815: a FREE heading ("Projekt", "Referenser") is still a heading. It terminates the
        // preceding section — which is the whole fix, since before this a section ran until the next
        // TYPED heading and swallowed everything in between.
        //
        // 8b.4a: the lexicon returns the canonical sectionId rather than a bare bool. The SEGMENTER
        // deliberately discards it — a free section's identity is CONTENT there, and
        // ParsedSection.Heading must stay the user's own line. The order analyzer (8b.4b) DOES need
        // it: it ranks sections by identity, and two synonyms of one section must rank alike.
        return lexicon.FreeSectionIdByHeading.TryGetValue(matched, out freeId);
    }

    // ── Whether entries follow (#2345, ADR 0195) ──────────────────────────────────────────────────

    private static bool IsEntryKind(ParsedSectionKind kind) =>
        kind is ParsedSectionKind.Experience or ParsedSectionKind.Education;

    private static ParsedSectionKind OtherEntryKind(ParsedSectionKind kind) =>
        kind == ParsedSectionKind.Experience ? ParsedSectionKind.Education : ParsedSectionKind.Experience;

    private static bool IsListKind(ParsedSectionKind? kind) =>
        kind is ParsedSectionKind.Skills or ParsedSectionKind.Languages;

    // D8 (#2365): inside Experience and Education, the lines read as a list heading by what follows
    // them. They are a decorated Skills or Languages heading, and an inline one with no blank line
    // above it.
    private static bool IsListCandidate(HeadingShape shape) =>
        shape.Decorated || (shape.Inline && !shape.AtBoundary && IsListKind(shape.Kind));

    // R1, R4 and senior-cto-advisor 2026-11-30 (Decisions 1 and 5): inside `kind`, the lines whose
    // reading depends on what follows them. They are a whole-line heading of a kind other than
    // Experience and Education written with a colon, an inline heading of the other entry kind, and an
    // inline heading of `kind` with no blank line above it. The other entry kind's whole-line heading
    // is none of them.
    private static bool IsLabelCandidate(HeadingShape shape, ParsedSectionKind kind) =>
        (shape.Whole && shape.Colon && shape.Kind != kind && shape.Kind != OtherEntryKind(kind))
        || (shape.Inline && shape.Kind == OtherEntryKind(kind))
        || IsConfirmable(shape, kind);

    // D4(b): an inline heading of `kind` with no blank line above it, read outside Experience and Education.
    private static bool IsConfirmable(HeadingShape shape, ParsedSectionKind kind) =>
        shape.Inline && shape.Kind == kind && !shape.AtBoundary;

    // A line that is no candidate under the sweep's kind registers as before: a whole-line heading, or
    // an inline heading at a boundary.
    private static bool EndsBlock(HeadingShape shape) => shape.Whole || (shape.Inline && shape.AtBoundary);

    private static bool Registers(HeadingShape shape, CandidateReading reading) => reading.Kind switch
    {
        ReadingKind.Heading => true,
        ReadingKind.AsToday => shape.Whole || shape.AtBoundary,
        _ => false,
    };

    // The line's reading under `kind`, or none when the document holds no candidate and no sweep ran.
    private static CandidateReading ReadingUnder(
        ParsedSectionKind kind, int line, CandidateReading[]? underExperience, CandidateReading[]? underEducation) =>
        (kind == ParsedSectionKind.Experience ? underExperience : underEducation) is { } readings
            ? readings[line]
            : default;

    // Every candidate's reading under `kind`, right to left (senior-cto-advisor 2026-11-29, C-1). A
    // candidate's block runs from its first content line to the nearest later line that registers a
    // heading under `kind`. That line is decided by the lines after it and, for a list candidate, by
    // counts made before the sweep, so each reading is final when it is made, and the sweep reads the
    // document once.
    private static CandidateReading[] Sweep(
        HeadingShape[] shapes, ParsedSectionKind kind, EntryBoundaries.DocumentAnchors anchors, ListCounts lists)
    {
        var readings = new CandidateReading[shapes.Length];
        var blockEnd = shapes.Length;
        var nextContent = shapes.Length;
        for (var i = shapes.Length - 1; i >= 0; i--)
        {
            var shape = shapes[i];
            if (IsListCandidate(shape))
            {
                readings[i] = ReadListCandidate(shape, kind, i, nextContent, blockEnd, anchors, lists);
                if (Registers(shape, readings[i]))
                    blockEnd = i;
            }
            else if (IsLabelCandidate(shape, kind))
            {
                readings[i] = ReadLabelCandidate(shape, i, nextContent, blockEnd, anchors);

                // The same line outside Experience and Education is read by D4(b)'s count instead.
                if (IsConfirmable(shape, kind))
                {
                    readings[i] = readings[i] with
                    {
                        Confirmed = anchors.AnchorCountUpTo(new(i, blockEnd, shape.InlineContent), ConfirmingAnchors)
                            >= ConfirmingAnchors,
                    };
                }

                if (Registers(shape, readings[i]))
                    blockEnd = i;
            }
            else if (EndsBlock(shape))
            {
                blockEnd = i;
            }

            if (!shape.Blank)
                nextContent = i;
        }

        return readings;
    }

    // A heading when its first content line starts the first entry in its block, a label up to that
    // entry when the entry starts further down, and as before when no entry is read in the block. The
    // first content line is the remainder of an inline heading, or the first non-blank line below a
    // whole-line one.
    private static CandidateReading ReadLabelCandidate(
        HeadingShape shape, int line, int nextContent, int blockEnd, EntryBoundaries.DocumentAnchors anchors)
    {
        var block = shape.Inline
            ? new EntryBoundaries.AnchorBlock(line, blockEnd, shape.InlineContent)
            : new EntryBoundaries.AnchorBlock(nextContent, blockEnd, Head: null);
        if (anchors.FirstEntryStart(block) is not { } start)
            return new CandidateReading(ReadingKind.AsToday);

        return start == block.Start
            ? new CandidateReading(ReadingKind.Heading)
            : new CandidateReading(ReadingKind.Label, start);
    }

    // D8 (#2365, senior-cto-advisor 2026-12-06). The first row that matches decides:
    //   1. no dated line stands between the nearest heading form above the candidate and it: content;
    //   2. the candidate's own line is dated: content;
    //   3. its block holds no dated line and no line ending in a sentence mark, and no list candidate
    //      and no whole-line heading of its kind written with a colon stands between it and the
    //      nearest line above it that registers whatever follows it: a heading;
    //   4. an entry is read in the block: a label up to that entry;
    //   5. otherwise content.
    // A list is not a dated entry, so the heading reading is D3's turned around. Rows 1, 2 and 5 and
    // the two conditions row 3 adds leave the line where it is today.
    private static CandidateReading ReadListCandidate(
        HeadingShape shape, ParsedSectionKind kind, int line, int nextContent, int blockEnd,
        EntryBoundaries.DocumentAnchors anchors, ListCounts lists)
    {
        if (!anchors.HoldsDatedLine(lists.HeadingAbove(line), line) || anchors.HoldsDatedLine(line, line + 1))
            return default;

        if (!anchors.HoldsDatedLine(line, blockEnd)
            && !lists.HoldsSentenceEnd(line, blockEnd)
            && !lists.HoldsListFormOf(shape.Kind, lists.RegisteringLineAbove(kind, line), line))
        {
            return new CandidateReading(ReadingKind.Heading);
        }

        // The remainder of an inline candidate is list text and never an entry's header, so the block
        // is read from the line below it.
        return anchors.FirstEntryStart(new EntryBoundaries.AnchorBlock(nextContent, blockEnd, Head: null)) is { } start
            ? new CandidateReading(ReadingKind.Label, start)
            : default;
    }

    // What D8 counts around a list candidate, once per document and before the sweeps: the nearest
    // whole-line or at-boundary heading form above each line (the document's first line when there is
    // none), the nearest such form that is no candidate under each entry kind and so registers
    // whatever follows it, and how many lines above each line end in a sentence mark, or are a list
    // candidate or a whole-line heading written with a colon of each list kind.
    private sealed class ListCounts
    {
        private readonly int[] _headingAbove;
        private readonly int[] _registeringAboveInExperience;
        private readonly int[] _registeringAboveInEducation;
        private readonly int[] _sentenceEndsAbove;
        private readonly int[] _skillsAbove;
        private readonly int[] _languagesAbove;

        internal ListCounts(string[] lines, HeadingShape[] shapes)
        {
            _headingAbove = new int[lines.Length];
            _registeringAboveInExperience = new int[lines.Length];
            _registeringAboveInEducation = new int[lines.Length];
            _sentenceEndsAbove = new int[lines.Length + 1];
            _skillsAbove = new int[lines.Length + 1];
            _languagesAbove = new int[lines.Length + 1];

            var heading = 0;
            var inExperience = 0;
            var inEducation = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                _headingAbove[i] = heading;
                _registeringAboveInExperience[i] = inExperience;
                _registeringAboveInEducation[i] = inEducation;

                var candidate = IsListCandidate(shapes[i]);
                if (EndsBlock(shapes[i]))
                {
                    heading = i;
                    if (!candidate && !IsLabelCandidate(shapes[i], ParsedSectionKind.Experience))
                        inExperience = i;

                    if (!candidate && !IsLabelCandidate(shapes[i], ParsedSectionKind.Education))
                        inEducation = i;
                }

                _sentenceEndsAbove[i + 1] = _sentenceEndsAbove[i] + (CvLineShapes.EndsInSentenceMark(lines[i].TrimEnd()) ? 1 : 0);
                var listForm = candidate || (shapes[i].Whole && shapes[i].Colon);
                _skillsAbove[i + 1] = _skillsAbove[i] + (listForm && shapes[i].Kind == ParsedSectionKind.Skills ? 1 : 0);
                _languagesAbove[i + 1] = _languagesAbove[i] + (listForm && shapes[i].Kind == ParsedSectionKind.Languages ? 1 : 0);
            }
        }

        internal int HeadingAbove(int line) => _headingAbove[line];

        internal int RegisteringLineAbove(ParsedSectionKind kind, int line) =>
            (kind == ParsedSectionKind.Experience ? _registeringAboveInExperience : _registeringAboveInEducation)[line];

        internal bool HoldsSentenceEnd(int from, int to) => _sentenceEndsAbove[to] > _sentenceEndsAbove[from];

        internal bool HoldsListFormOf(ParsedSectionKind? kind, int from, int to)
        {
            var above = kind == ParsedSectionKind.Skills ? _skillsAbove : _languagesAbove;
            return above[to] > above[from];
        }
    }

    // Stacked labels share the entry below them, so their scopes are one.
    private static void AddLabel(List<DetectedLabel> labels, int line, int end)
    {
        if (labels.Count > 0 && labels[^1].EndLine > line)
            labels[^1] = labels[^1] with { EndLine = Math.Max(labels[^1].EndLine, end) };
        else
            labels.Add(new DetectedLabel(line, end));
    }

    private enum ReadingKind
    {
        None,
        AsToday,
        Heading,
        Label,
    }

    // Confirmed is D4(b)'s count, read when the line stands outside Experience and Education.
    private readonly record struct CandidateReading(ReadingKind Kind, int LabelEnd = 0, bool Confirmed = false);

    // What one line could be: blank, a whole-line heading, a typed heading with its first content line
    // after a colon, or content. A whole-line list heading written with a decoration is Decorated, and
    // carries no Colon: it is read by D8 and never as a colon heading. Kind, FreeId, Matched and Heading
    // are DetectedHeading's.
    private readonly record struct HeadingShape(
        bool Blank,
        bool Whole,
        bool Colon,
        ParsedSectionKind? Kind,
        string? FreeId,
        string Matched,
        string Heading,
        string? InlineContent,
        bool AtBoundary,
        bool Decorated)
    {
        public static HeadingShape BlankLine => new(true, false, false, null, null, string.Empty, string.Empty, null, false, false);

        public static HeadingShape Content => new(false, false, false, null, null, string.Empty, string.Empty, null, false, false);

        public bool Inline => InlineContent is not null;

        public bool IsHeading => Whole || Inline;

        public static HeadingShape WholeLine(
            ParsedSectionKind? kind, string? freeId, string matched, string heading, bool colon) =>
            new(false, true, colon, kind, freeId, matched, heading, null, false, false);

        public static HeadingShape DecoratedLine(ParsedSectionKind kind, string matched, string heading) =>
            new(false, true, false, kind, null, matched, heading, null, false, true);

        public static HeadingShape InlineHeading(
            ParsedSectionKind kind, string matched, string heading, string inlineContent, bool atBoundary) =>
            new(false, false, false, kind, null, matched, heading, inlineContent, atBoundary, false);

        public DetectedHeading At(int line) => new(line, Kind, FreeId, Matched, Heading, InlineContent);
    }
}

/// <summary>
/// What <see cref="CvHeadingDetector.Detect"/> read: the headings, and the label scopes inside
/// Experience and Education (#2345), lines that stay in the entry they sit in.
/// </summary>
internal sealed record HeadingReading(IReadOnlyList<DetectedHeading> Headings, IReadOnlyList<DetectedLabel> Labels);

/// <summary>
/// One heading line the detector found. Exactly one of <paramref name="Kind"/> (a typed section)
/// and <paramref name="FreeId"/> (a free section's canonical id) is non-null.
/// </summary>
/// <param name="Line">0-based line index in the document — the position the ORDER is read from.</param>
/// <param name="Matched">The normalised form (structural evidence only — never shown to the user).</param>
/// <param name="Heading">The heading AS THE USER WROTE IT (shown back to her; quoted as evidence).</param>
/// <param name="InlineContent">The content that followed a colon on the same line (#421), if any.</param>
internal readonly record struct DetectedHeading(
    int Line,
    ParsedSectionKind? Kind,
    string? FreeId,
    string Matched,
    string Heading,
    string? InlineContent = null);

/// <summary>
/// A label inside Experience or Education and the lines below it up to the entry it introduces
/// (#2345): document lines [<paramref name="Line"/>, <paramref name="EndLine"/>). Stacked labels are
/// one scope.
/// </summary>
internal readonly record struct DetectedLabel(int Line, int EndLine);
