using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;

namespace Jobbliggaren.Infrastructure.Resumes.Review.Rules;

// Fas 4 STEG 9 (F4-9) — Language-category (C) criterion rules. C1 (genuine
// spelling/grammar, the CRITICAL slot) is pinned NotAssessedV1 (ADR 0071 OQ3) — no rule
// here; Hunspell is not a grammar checker. C7 (Fas 4b PR-6) is the SEPARATE machine
// spelling criterion (WARN-posture, ADR 0093 §D4) — its allowlist is versioned KB DATA, its
// dictionary is the SHA-pinned DSSO asset. The pronoun / passive / acronym signals are
// linguistic function-word patterns (not knowledge-bank data); the overselling-tone signal
// is purely structural (exclamation/shouting), so §5's "no hardcoded cliché/verb/rubric
// lists" holds.

/// <summary>C2 Ton (High) — neutral, non-overselling tone (no shouting/exclamation).</summary>
internal sealed partial class C2ToneRule : ICriterionRule
{
    public string CriterionId => "C2";

    // A "shouting" word: 5+ consecutive uppercase letters (åäö included) → not an acronym.
    [GeneratedRegex(@"\p{Lu}{5,}", RegexOptions.CultureInvariant)]
    private static partial Regex ShoutingRegex();

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var prose = ReviewText.AllProse(context);

        // CV-pivot 2026-07-16: no prose, no tone to affirm (see ReviewText.NoProseReason).
        if (string.IsNullOrWhiteSpace(prose))
        {
            return ReviewText.NoProse(context, "tonen");
        }

        var exclamations = prose.Count(c => c == '!');
        var shouting = ShoutingRegex().Match(prose);

        if (shouting.Success)
        {
            return CvCriterionVerdict.Assessed("C2", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Span(prose, shouting.Value, "versalt 'skrik': håll en saklig, neutral ton")));
        }

        // The exclamation Warn floor is rubric v1.2 DATA (thresholds.warnFromExclamationCount),
        // read fail-loud; the 5+-uppercase shout-run regex above is detection SHAPE and stays
        // code (CTO-bind D1: "algorithms are code", ADR 0093 §D3).
        if (exclamations >= context.Criterion.RequiredThreshold(RubricThresholdKeys.WarnFromExclamationCount))
        {
            return CvCriterionVerdict.Assessed("C2", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural($"{exclamations} utropstecken: håll en saklig, neutral ton.")));
        }

        return CvCriterionVerdict.Assessed("C2", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural("Saklig, neutral ton (inga 'skrik' eller överdrivna utropstecken).")));
    }
}

/// <summary>C3 Aktivt språk (High) — few passive constructions (language-aware).</summary>
internal sealed partial class C3ActiveVoiceRule : ICriterionRule
{
    public string CriterionId => "C3";

    // Swedish s-passive: a word ending in -ades / -des (e.g. "ansvarades", "utfördes").
    [GeneratedRegex(@"\b\w+(ades|des)\b", RegexOptions.CultureInvariant)]
    private static partial Regex SwedishPassiveRegex();

    // English be-passive: was/were/been/being + past participle (-ed/-en).
    [GeneratedRegex(@"\b(was|were|been|being)\s+\w+(ed|en)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EnglishPassiveRegex();

    // Swedish DEPONENS preterites: s-form but ACTIVE in meaning (#492). Their shape ends in
    // -ades/-des so the s-passive regex catches them, yet "lyckades öka försäljningen" / "trivdes i
    // en ledande roll" is exactly the achievement language A1 rewards — flagging it as passive makes
    // the engine contradict itself. A small CLOSED linguistic FUNCTION-WORD set (not knowledge-bank
    // data — parity the pronoun/acronym function-word patterns in this file; §5 holds). Only forms
    // that actually end in -ades/-des are listed (others never reach the filter).
    private static readonly HashSet<string> SwedishDeponentPreterites = new(StringComparer.Ordinal)
    {
        "lyckades", "trivdes", "hoppades", "andades", "låtsades", "vistades",
        "skämdes", "mindes", "nöjdes", "envisades", "samsades", "avundades",
    };

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var prose = ReviewText.AllProse(context);

        // CV-pivot 2026-07-16: zero passives in zero text is not active language (NoProseReason).
        if (string.IsNullOrWhiteSpace(prose))
        {
            return ReviewText.NoProse(context, "språket");
        }

        // #489 ratio reconcile: score passives-per-sentence against the rubric's ">30 %", not an
        // absolute count (pre-fix "count >= 2" could never reach the rubric's ratio-based Fail, and
        // deponens/proper-noun false positives inflated that count). Swedish bli-passive detection
        // ("blev utsedd") is a deferred forward-note (needs a rubric-minor bump; out of scope here).
        var passives = RealPassives(context.Language, prose);
        var sentenceCount = Math.Max(1, ReviewText.Sentences(prose).Count);
        var ratio = (double)passives.Count / sentenceCount;

        // The Fail ratio is rubric v1.2 DATA (thresholds.failRatio, atsFailSignal ">30 %
        // passiv form"), read fail-loud; prose↔data agreement pinned by the C3 golden
        // drift-guard (#489).
        if (ratio > context.Criterion.RequiredThreshold(RubricThresholdKeys.FailRatio))
        {
            return CvCriterionVerdict.Assessed("C3", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Span(prose, passives[0], "hög andel passiv form, föredra aktivt språk")));
        }

        if (passives.Count > 0)
        {
            return CvCriterionVerdict.Assessed("C3", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Span(prose, passives[0], "passiv konstruktion, föredra aktivt språk")));
        }

        return CvCriterionVerdict.Assessed("C3", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural("Övervägande aktivt språk (få eller inga passiveringar).")));
    }

    // The GENUINE passive constructions in the prose, in order. Swedish s-passives exclude the
    // deponens list (s-form but active — #492) AND capital-initial tokens (proper nouns like
    // "Mercedes"/"Archimedes", never a verb mid-sentence; a sentence-initial real passive is the
    // rare, documented false-negative of that exclusion). English be-passives need neither filter.
    private static List<string> RealPassives(TextLanguage language, string prose)
    {
        if (language == TextLanguage.English)
        {
            return EnglishPassiveRegex().Matches(prose).Select(m => m.Value).ToList();
        }

        return SwedishPassiveRegex().Matches(prose)
            .Select(m => m.Value)
            .Where(w => w.Length > 0 && !char.IsUpper(w[0]))
            .Where(w => !SwedishDeponentPreterites.Contains(w.ToLowerInvariant()))
            .ToList();
    }
}

/// <summary>C4 Konsekvent perspektiv (Medium) — no third-person narration.</summary>
internal sealed partial class C4PerspectiveRule : ICriterionRule
{
    public string CriterionId => "C4";

    // Third-person PERSONAL pronouns (sv + en) as standalone words. The Swedish demonstratives
    // "denna/denne" are deliberately EXCLUDED (#491): they are not third-person narration —
    // "i denna roll ansvarade jag …", "under denna period" is ordinary first-person CV prose, so
    // flagging them raised a false "tredje person" Warn on the common case. The real fail case
    // (name-as-subject, "Anna är en driven …") carries no pronoun and is out of scope for v1.
    [GeneratedRegex(@"\b(han|hon|hen|he|she)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ThirdPersonRegex();

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var prose = ReviewText.AllProse(context);

        // CV-pivot 2026-07-16: no prose, no perspective to be consistent about (NoProseReason).
        if (string.IsNullOrWhiteSpace(prose))
        {
            return ReviewText.NoProse(context, "perspektivet");
        }

        var match = ThirdPersonRegex().Match(prose);
        if (match.Success)
        {
            return CvCriterionVerdict.Assessed("C4", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Span(prose, match.Value, "tredje person: använd konsekvent perspektiv (CV-standard: utan pronomen)")));
        }

        // Pass is scoped to what C4 actually checks — third-person PRONOUNS. Name-as-subject
        // narration ("Anna är en driven …") carries no pronoun and is out of scope for v1, so the
        // Pass claim is worded "inga tredje-persons-pronomen", never over-claiming that all
        // third-person narration was ruled out (§5 honesty, parity with the #488 C5 ruling).
        return CvCriterionVerdict.Assessed("C4", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural("Konsekvent perspektiv (inga tredje-persons-pronomen).")));
    }
}

// C5 Språkkonsistens (sv/en) has NO rule (#488): it is NotAssessedV1 in the rubric. The
// engine cannot honestly assess sentence-level sv/en mixing — the F4-8 detector only picks a
// DOMINANT document language, so a 50/50 CV still resolves to one language. The old rule
// returned an UNCONDITIONAL Pass with a fabricated citation, mis-reporting a property never
// checked (CLAUDE.md §5/§12 honesty contract). Removed; CvReviewEngine.Evaluate now reports
// NotAssessed with the asset-authored civic reason (parity A5/C1). Restoring a genuine
// assessment needs function-word sentence-level detection + a rubric minor bump (forward-note).

/// <summary>
/// C6 Förkortningar förklarade (Low): few acronyms that are not written out. An acronym is written
/// out when a parenthesis beside it pairs it with its own long form, in either order:
/// "Key Performance Indicator (KPI)" or "KPI (Key Performance Indicator)" (#2089). The acronyms
/// every reader knows are rubric data (<c>exemptTerms</c>) and are not counted (#2466).
/// </summary>
internal sealed partial class C6AbbreviationsRule : ICriterionRule
{
    public string CriterionId => "C6";

    // 2–5 consecutive uppercase letters = a candidate acronym (AB, KTH, API). Not the parts of a
    // name written with a full stop inside it: ".NET", "ASP.NET" and "Node.JS" are names.
    [GeneratedRegex(@"(?<!\.)\b\p{Lu}{2,5}\b(?!\.\p{L})", RegexOptions.CultureInvariant)]
    private static partial Regex AcronymRegex();

    // "KPI (…)", "KPI:er (…)", "CI/CD (…)": the acronym first, then a parenthesis. At most five
    // joined parts: an unbounded chain is scanned again from each of its parts.
    [GeneratedRegex(
        @"\b(?<short>\p{Lu}{2,5}(?:[/&-]\p{Lu}{2,5}){0,4})(?::\p{Ll}+)?\s*\((?<long>[^()]*)\)",
        RegexOptions.CultureInvariant)]
    private static partial Regex AcronymThenParenthesisRegex();

    // "… (KPI)", "… (KPI:er)", "… (CI/CD)": a parenthesis that holds only the acronym.
    [GeneratedRegex(
        @"\(\s*(?<short>\p{Lu}{2,5}(?:[/&-]\p{Lu}{2,5}){0,4})(?::\p{Ll}+)?\s*\)",
        RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesizedAcronymRegex();

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var prose = ReviewText.AllProse(context);

        // CV-pivot 2026-07-16: an empty corpus has no acronym usage to judge (NoProseReason).
        if (string.IsNullOrWhiteSpace(prose))
        {
            return ReviewText.NoProse(context, "förkortningarna");
        }

        // The first occurrence of each distinct acronym, in reading order.
        var candidates = AcronymRegex().Matches(prose)
            .DistinctBy(m => m.Value, StringComparer.Ordinal)
            .Select(m => new TextSpan(m.Index, m.Length, m.Value))
            .ToList();

        if (candidates.Count == 0)
        {
            return Pass(ReviewText.Cite(ReviewText.Structural(
                "Inga förkortningar med 2 till 5 versaler hittades i texten.")));
        }

        // The acronyms every reader knows (VD, EU) are rubric DATA, read fail-loud, and are not
        // counted. A Pass that counts says so when the CV holds one, and names it. A Warn does
        // not: its row shows the rubric's pass criterion, which says the same.
        var exempt = context.Criterion.RequiredExemptTerms().ToHashSet(StringComparer.Ordinal);
        var known = candidates.Where(a => exempt.Contains(a.Quote)).Select(a => a.Quote).ToList();
        var acronyms = candidates.Where(a => !exempt.Contains(a.Quote)).ToList();
        var notCounted = known.Count switch
        {
            0 => null,
            1 => $"Allmänt kända förkortningar, som {known[0]}, räknas inte.",
            _ => $"Allmänt kända förkortningar, som {known[0]} och {known[1]}, räknas inte.",
        };

        if (acronyms.Count == 0)
        {
            return Pass(ReviewText.Cite(ReviewText.Structural(known.Count == 1
                ? $"Bara en allmänt känd förkortning hittades, {known[0]}. Den behöver inte skrivas ut."
                : $"Bara allmänt kända förkortningar hittades, som {known[0]} och {known[1]}. De behöver inte skrivas ut.")));
        }

        var writtenOut = WrittenOutAcronyms(prose);
        var unexplained = acronyms.Where(a => !writtenOut.Contains(a.Quote)).ToList();

        if (unexplained.Count == 0)
        {
            var all = acronyms.Count == 1
                ? "1 förkortning hittades, och den är utskriven intill."
                : $"{acronyms.Count} förkortningar hittades, och alla är utskrivna intill.";
            return Pass(ReviewText.Cite(ReviewText.Structural(
                notCounted is null ? all : $"{all} {notCounted}")));
        }

        // A couple of acronyms a reader of the trade knows without help, so the rule warns only
        // above a count that is rubric DATA (thresholds.maxUnexplainedAcronyms), read fail-loud.
        // The candidate regexes are detection SHAPE and stay code (ADR 0093 §D3).
        var max = context.Criterion.RequiredThreshold(RubricThresholdKeys.MaxUnexplainedAcronyms);
        var found = unexplained.Count == 1
            ? "1 förkortning är inte utskriven"
            : $"{unexplained.Count} förkortningar är inte utskrivna";

        return unexplained.Count > max
            ? CvCriterionVerdict.Assessed("C6", category, CriterionVerdict.Warn,
                ReviewText.CiteWords(unexplained, found, "Skriv ut dem första gången."))
            : Pass(ReviewText.CiteWords(unexplained, $"{found}, gränsen är {max:0}", notCounted));

        CvCriterionVerdict Pass(IReadOnlyList<CitedEvidence> evidence) =>
            CvCriterionVerdict.Assessed("C6", category, CriterionVerdict.Pass, evidence);
    }

    private static HashSet<string> WrittenOutAcronyms(string prose)
    {
        var writtenOut = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match match in AcronymThenParenthesisRegex().Matches(prose))
        {
            var shortForm = match.Groups["short"].Value;
            AddIfLongForm(shortForm, Words(match.Groups["long"].Value).Take(MaxWords(shortForm)));
        }

        foreach (Match match in ParenthesizedAcronymRegex().Matches(prose))
        {
            // The long form stands before the parenthesis, in the same sentence.
            var shortForm = match.Groups["short"].Value;
            var start = prose.AsSpan(0, match.Index).LastIndexOfAny(".!?()") + 1;
            var sentence = prose[start..match.Index];
            AddIfLongForm(shortForm, Words(sentence).TakeLast(MaxWords(shortForm)));
        }

        return writtenOut;

        static string[] Words(string text) =>
            text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        // A longer stretch of text could supply the acronym's letters by chance. The bound is the
        // one Schwartz and Hearst give: min(letters + 5, letters * 2) words.
        static int MaxWords(string shortForm)
        {
            var letters = shortForm.Count(char.IsLetter);
            return Math.Min(letters + 5, letters * 2);
        }

        void AddIfLongForm(string shortForm, IEnumerable<string> words)
        {
            if (HoldsLongForm(shortForm, string.Join(' ', words)))
            {
                writtenOut.UnionWith(AcronymRegex().Matches(shortForm).Select(m => m.Value));
            }
        }
    }

    // Schwartz and Hearst (2003): the acronym's letters are found from right to left in the words
    // beside it, and the first letter must begin a word. That separates a long form from any other
    // parenthesis, such as "AB (heltid)" or "CRM (Salesforce)".
    private static bool HoldsLongForm(string shortForm, string candidate)
    {
        // The acronym repeated is not its long form: "SQL (Microsoft SQL)".
        if (AcronymRegex().Matches(candidate).Any(m => shortForm.Contains(m.Value, StringComparison.Ordinal)))
        {
            return false;
        }

        var letters = shortForm.Where(char.IsLetter).ToArray();
        var at = candidate.Length;
        for (var i = letters.Length - 1; i >= 0; i--)
        {
            do
            {
                at--;
            }
            while (at >= 0 && !(IsLetterAt(letters[i], at) && (i > 0 || BeginsWord(at))));

            if (at < 0)
            {
                return false;
            }
        }

        return true;

        bool IsLetterAt(char letter, int index) =>
            char.ToUpperInvariant(candidate[index]) == letter;

        // "Extensible" begins with the X of XML.
        bool BeginsWord(int index) =>
            IsWordStart(index)
            || (letters[0] == 'X' && index > 0 && IsLetterAt('E', index - 1) && IsWordStart(index - 1));

        bool IsWordStart(int index) => index == 0 || !char.IsLetterOrDigit(candidate[index - 1]);
    }
}

/// <summary>
/// C7 Stavning (maskinell kontroll) (Medium) — WARN-posture machine spell check via the
/// Hunspell checker (sv_SE DSSO / en_US) + the versioned proper-noun/tech-term allowlist
/// (Fas 4b PR-6, ADR 0093 §D4). Only LOWERCASE-initial word tokens are checked: a
/// capitalised token is a proper noun / place / company name / sentence opener the
/// determinism cannot verify without a name corpus, and flagging a surname as a
/// "misspelling" is both wrong and PII-adjacent — so the honest ceiling checks the prose
/// where typos actually live and leaves names to the allowlist. Acronyms, digit-bearing and
/// internal-caps tech tokens, and 1-char tokens are structural skips (code, ADR 0093 §D3).
/// C1 (spelling+grammar, Critical) stays NotAssessedV1 — Hunspell is not a grammar checker,
/// so C7 never claims the grammar half nor takes the critical slot (misspelling -> Warn,
/// never Fail; CTO-bind PR-6 D-C).
/// </summary>
internal sealed partial class C7SpellingRule : ICriterionRule
{
    public string CriterionId => "C7";

    // A word token: a run of Unicode letters, allowing an internal hyphen/apostrophe so
    // "e-post" / "don't" tokenise as one word (detection SHAPE — code, ADR 0093 §D3).
    [GeneratedRegex(@"\p{L}+(?:['’-]\p{L}+)*", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    // A lowercase-initial token carrying an INTERNAL uppercase letter = a camelCase/tech
    // token ("iOS", "iPhone"), not a dictionary word — skipped.
    [GeneratedRegex(@"^\p{Ll}\p{Ll}*\p{Lu}", RegexOptions.CultureInvariant)]
    private static partial Regex InternalCapsRegex();

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var prose = ReviewText.AllProse(context);

        // CV-pivot 2026-07-16: "no misspellings" in no text is not a spelling check (NoProseReason).
        if (string.IsNullOrWhiteSpace(prose))
        {
            return ReviewText.NoProse(context, "stavningen");
        }

        var (misspelled, readAll) = FindMisspelled(context, prose);
        var found = misspelled.Count == 1 ? "1 möjligt stavfel" : $"{misspelled.Count} möjliga stavfel";

        // WARN-posture (CTO-bind PR-6 D-C / D4): the suspected-misspelling count FROM which
        // to warn is rubric v2 DATA (thresholds.warnFromMisspellingCount), read fail-loud;
        // never a Fail (C7 is a soft "check the spelling" nudge — C1 keeps the critical slot).
        var warnFrom = context.Criterion.RequiredThreshold(RubricThresholdKeys.WarnFromMisspellingCount);
        if (misspelled.Count >= warnFrom)
        {
            // The words that were not read can only add to the count, so the Warn stands.
            return CvCriterionVerdict.Assessed("C7", category, CriterionVerdict.Warn,
                ReviewText.CiteWords(misspelled, readAll ? found : $"Minst {found}",
                    "Kontrollera stavningen mot ordlistan."));
        }

        // Below the threshold the unread words could still change the verdict (#2535).
        if (!readAll)
        {
            return CvCriterionVerdict.NotAssessed("C7", category,
                NotAssessedKind.BeyondLimit, CvReviewLimits.TooManyWordsReason);
        }

        // Under the threshold is not none: cite what was found, so the Pass never states that
        // there was no suspected misspelling (A7's below-threshold Pass form).
        if (misspelled.Count > 0)
        {
            return CvCriterionVerdict.Assessed("C7", category, CriterionVerdict.Pass,
                ReviewText.CiteWords(misspelled, $"{found}, gränsen är {warnFrom:0}"));
        }

        return CvCriterionVerdict.Assessed("C7", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural("Inga misstänkta stavfel mot ordlistan.")));
    }

    // The first occurrence of each distinct misspelled token, in first-seen order. A token is
    // NFC-folded before the allowlist + dictionary lookup so a combining-diacritic drift never
    // mis-classifies it; the RAW form is quoted, at the offset where it stands in the
    // un-normalized prose. ReadAll is false when the reading stopped at
    // CvReviewLimits.MaxWordsTakenApart.
    private static (List<TextSpan> Misspelled, bool ReadAll) FindMisspelled(
        CriterionEvaluationContext context, string prose)
    {
        var language = context.Language;
        var allowlist = context.Allowlist;
        var checker = context.SpellChecker;

        var misspelled = new List<TextSpan>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var takenApart = 0;

        foreach (Match match in WordRegex().Matches(prose))
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var raw = match.Value;
            var token = raw.Normalize(NormalizationForm.FormC);

            if (!IsCheckable(token) || allowlist.Contains(token) || !seen.Add(token))
            {
                continue;
            }

            var isCorrect = IsInDictionary(token) || IsBuiltOnAnAllowlistedWord(token);
            if (takenApart > CvReviewLimits.MaxWordsTakenApart)
            {
                return (misspelled, ReadAll: false);
            }

            if (!isCorrect)
            {
                misspelled.Add(new TextSpan(match.Index, match.Length, raw));
            }
        }

        return (misspelled, ReadAll: true);

        // Every look-up goes through here, so every one is counted. Over the limit the dictionary is
        // not asked, and the caller discards the answer.
        bool IsInDictionary(string word)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (takenApart > CvReviewLimits.MaxWordsTakenApart)
            {
                return false;
            }

            var outcome = checker.Examine(word, language);
            if (outcome.TakenApart)
            {
                takenApart++;
            }

            return outcome.IsCorrect;
        }

        // A word the dictionary rejects only because it does not hold an allowlisted loanword
        // (#2100), or because it answers for the parts alone (ISpellChecker.Examine): every part of a hyphenated word is known on its own ("backend-utvecklare"), or
        // an allowlisted word stands directly before a known one ("backendutvecklare", "scrumteam").
        bool IsBuiltOnAnAllowlistedWord(string word) =>
            word.Contains('-')
                ? word.Split('-').All(part => IsKnown(part) || BeginsWithAnAllowlistedWord(part))
                : BeginsWithAnAllowlistedWord(word);

        bool IsKnown(string word) => allowlist.Contains(word) || IsInDictionary(word);

        bool BeginsWithAnAllowlistedWord(string word)
        {
            // A longer run of letters is not a word, and every split of it copies a prefix.
            if (word.Length > MaxCompoundLength)
            {
                return false;
            }

            for (var split = 1; split <= word.Length - MinCompoundTailLength; split++)
            {
                if (allowlist.Contains(word[..split]) && IsKnown(word[split..]))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The shortest word accepted after an allowlisted one. A shorter tail would pass a slip of the
    // allowlisted word itself ("javaa") and two words run together ("backendoch").
    private const int MinCompoundTailLength = 4;

    // The longest word the rule tries to split, the same bound as the Swedish compound fallback.
    private const int MaxCompoundLength = 30;

    private static bool IsCheckable(string token) =>
        token.Length >= 2
        // Proper nouns / sentence openers are capitalised — skipped (honest ceiling: never
        // flag a name as a misspelling; the allowlist covers legitimate lowercase tech terms).
        && char.IsLower(token[0])
        && !InternalCapsRegex().IsMatch(token);
}
