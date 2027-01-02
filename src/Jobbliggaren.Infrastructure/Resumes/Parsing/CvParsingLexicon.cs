using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The loaded CV-parsing lexicon (F4-8, ADR 0071/0074 — NO AI/LLM): immutable reference data, built
/// once by <see cref="CvParsingLexiconLoader"/> and injected into every consumer. A host
/// has one instance (a DI singleton registered from an already-loaded value), and the reader process, where the segmenter
/// runs, loads its own from the same embedded file, so RECOGNITION and the port's section-id RESOLUTION read the same data.
/// </summary>
internal sealed record CvParsingLexiconData(
    int Version,
    FrozenDictionary<string, ParsedSectionKind> HeadingMap,
    FrozenDictionary<string, string> FreeSectionIdByHeading,
    FrozenDictionary<string, string> DisplayFormByHeading,
    FrozenSet<string> FreeSectionIds,
    FrozenSet<string> HeadingQualifiers,
    FrozenSet<string> SwedishHints,
    FrozenSet<string> EnglishHints,
    FrozenSet<string> NameBanners,
    FrozenSet<string> NameParticles,
    FrozenSet<string> LocationLabels,
    FrozenSet<string> OrganisationSuffixes,
    FrozenSet<string> OrganisationPrefixes,
    FrozenSet<string> OrganisationNames,
    int LongestOrganisationSuffix,
    int LongestOrganisationName,
    FrozenSet<string> WorkplacePrepositions,
    FrozenSet<string> RegionCodeForms,
    FrozenSet<string> UnitEndings,
    FrozenSet<string> EmploymentForms,
    FrozenSet<string> SchoolSuffixes,
    FrozenSet<string> SchoolEndings,
    FrozenSet<string> StudyEndings,
    FrozenSet<string> SubjectPrepositions)
{
    /// <summary>
    /// Is this line a CV-title BANNER ("Curriculum Vitae", "Meritförteckning", "- CV")? (#428, #898.)
    ///
    /// <para><b>One question, one normalisation.</b> This predicate had two spellings: the preamble
    /// residue asked <c>NormalizeHeading(TrimGlue(candidate))</c> and the segmenter asked
    /// <c>NormalizeHeading(line)</c> with no glue trim — and <c>NormalizeHeading</c> trims no glue at
    /// either end. So "- Curriculum Vitae" (an ASCII hyphen is exactly what a PDF extractor emits for a
    /// sidebar bullet) was a banner to one side and content to the other. A rule with two normalisers
    /// is two rules — the same defect class <see cref="ContactPatterns.TryLabelledValue"/> and
    /// <see cref="ContactPatterns.TryBarePlaceLine"/> were written to end for the location
    /// question. It is now asked in ONE place, of the data that owns the vocabulary.</para>
    ///
    /// <para><b>Deliberately NOT generalised.</b> The glue trim belongs to the BANNER question only.
    /// Giving <c>CvHeadingDetector</c> the same treatment would change how every CV is segmented — a
    /// different change with a different risk profile, and not this one.</para>
    /// </summary>
    internal bool IsNameBanner(string line) =>
        NameBanners.Contains(CvParsingLexiconLoader.NormalizeBanner(line));

    /// <summary>
    /// Is this the word a list heading may carry in a trailing parenthesis ("Kompetenser (urval)")?
    /// (#2365, ADR 0195 D9.) The store side and this ask side read the word through the same function.
    /// </summary>
    internal bool IsHeadingQualifier(string word) =>
        HeadingQualifiers.Contains(CvParsingLexiconLoader.NormalizeQualifier(word));

    /// <summary>
    /// Does this entry-header field name an organisation (#2353, senior-cto-advisor D8)? It does when
    /// one of its items ends in a legal-form or public-body word ("Exempel AB", "Exempel AB, Göteborg",
    /// "Lerums kommun"), opens with a prefix form and goes on ("AB Volvo"), or is one of the regions by
    /// name or begins with one ("Region Skåne", "Västra Götalandsregionen").
    ///
    /// <para>A form matches whole words, case-sensitively, and never alone. "Karlstad" does not end in
    /// the word "stad", "as" is not "AS", and a lone "SE" names no company.</para>
    /// </summary>
    internal bool IsOrganisation(string field)
    {
        foreach (var item in InlineSeparators.Split(field))
        {
            var words = CvParsingLexiconLoader.OrganisationWords(item);
            for (var count = 1; count <= words.Length && count <= LongestOrganisationName; count++)
            {
                if (OrganisationNames.Contains(string.Join(' ', words[..count])))
                    return true;
            }

            if (words.Length < 2)
                continue;

            if (OrganisationPrefixes.Contains(words[0]))
                return true;

            for (var count = 1; count < words.Length && count <= LongestOrganisationSuffix; count++)
            {
                if (OrganisationSuffixes.Contains(string.Join(' ', words[^count..])))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Does a preposition inside this field join a role to its workplace ("Montör vid Exempel AB",
    /// #2420)? Asked in any casing, of the words with a word on both sides.
    /// </summary>
    internal bool JoinsARoleToAWorkplace(string field)
    {
        var words = CvParsingLexiconLoader.OrganisationWords(field);
        return words.Length > 2 && words[1..^1].Any(word => WorkplacePrepositions.Contains(word.ToLowerInvariant()));
    }

    /// <summary>Is this word, in any casing, one that joins a role to its workplace ("via", #2574)?</summary>
    internal bool IsWorkplacePreposition(string word) => WorkplacePrepositions.Contains(word.ToLowerInvariant());

    /// <summary>
    /// Does this field open with a word, in any casing, for how a person was employed or at what level ("Praktikant",
    /// "Sommarjobb 2019", "Vikarie/timanställd", #2556)? Such a field names no employer.
    /// </summary>
    internal bool OpensWithAnEmploymentForm(string field) =>
        CvParsingLexiconLoader.OrganisationWords(field) is [var first, ..]
        && EmploymentForms.Contains(first.Split('/')[0].TrimEnd(':', '.', ',').ToLowerInvariant());

    /// <summary>Is this field, whole, one of the organisations listed by name, the regions (#2574)?</summary>
    internal bool IsRegionName(string field) =>
        OrganisationNames.Contains(string.Join(' ', CvParsingLexiconLoader.OrganisationWords(field)));

    /// <summary>
    /// Does an organisation's name stand anywhere in this text (#2574)? <see cref="IsOrganisation"/> asks for one
    /// that ends or opens the field, and "Exempel AB i Kista" holds one all the same.
    /// </summary>
    internal bool HoldsAnOrganisation(string text)
    {
        string[] words = [.. CvParsingLexiconLoader.OrganisationWords(text).Select(word => word.TrimEnd(':', '.', '!', '?'))];
        return Enumerable.Range(0, words.Length).Any(at =>
            (at + 1 < words.Length && OrganisationPrefixes.Contains(words[at]))
            || AnyFrom(at, LongestOrganisationName, OrganisationNames.Contains)
            || (at > 0 && AnyFrom(at, LongestOrganisationSuffix, form => OrganisationSuffixes.Contains(form) && !RegionCodeForms.Contains(form))));

        bool AnyFrom(int at, int longest, Func<string, bool> isListed) =>
            Enumerable.Range(1, Math.Min(longest, words.Length - at)).Any(count => isListed(string.Join(' ', words[at..(at + count)])));
    }

    /// <summary>Does this field end in an organisation form that is also a region's code ("Area Manager
    /// SE", #2420)? Such an ending does not prove that the field is an organisation's name.</summary>
    internal bool EndsInARegionCode(string field) =>
        CvParsingLexiconLoader.OrganisationWords(field) is [.., var last] && RegionCodeForms.Contains(last);

    /// <summary>
    /// Does this field name a part of an organisation ("Socialförvaltningen", "Avdelning Nord", #2420)? It
    /// does when its first word ends in a listed ending, in any casing, or its last word does and no
    /// preposition stands inside the field: "Chef för ekonomiavdelningen" is a role.
    /// </summary>
    internal bool IsOrganisationUnit(string field)
    {
        var words = CvParsingLexiconLoader.OrganisationWords(field);
        return words.Length > 0
            && (EndsInAny(words[0], UnitEndings)
                || (EndsInAny(words[^1], UnitEndings) && !JoinsARoleToAWorkplace(field)));
    }

    /// <summary>
    /// Does this item name a university or a högskola, and nothing else (#2420)? It does when its first word
    /// ends in a listed ending ("Exempeluniversitetet", "Högskolan i Exempelstad"), or when it ends in a
    /// listed word after a name ("Exempels universitet"), in any casing. An item that also names studies
    /// ("Kandidatexamen Exempels universitet") or joins them with a preposition names no school alone.
    /// </summary>
    internal bool IsSchool(string item)
    {
        var words = CvParsingLexiconLoader.OrganisationWords(item);
        if (words.Length == 0 || words.Any(word => EndsInAny(word, StudyEndings)))
            return false;

        return EndsInAny(words[0], SchoolEndings)
            || (words.Length > 1
                && SchoolSuffixes.Contains(words[^1].ToLowerInvariant())
                && !JoinsARoleToAWorkplace(item));
    }

    /// <summary>
    /// Is this field, whole, an organisation's name (#2574)? <see cref="IsOrganisation"/> also answers for a
    /// field that goes on after a region's name or a prefix form ("Region Skåne sommaren").
    /// </summary>
    internal bool IsOrganisationName(string field)
    {
        var words = CvParsingLexiconLoader.OrganisationWords(field);
        return OrganisationNames.Contains(string.Join(' ', words))
            || (words.Length == 2 && OrganisationPrefixes.Contains(words[0]))
            || Enumerable.Range(1, Math.Max(0, Math.Min(words.Length - 1, LongestOrganisationSuffix)))
                .Any(count => OrganisationSuffixes.Contains(string.Join(' ', words[^count..])));
    }

    /// <summary>
    /// Is this field, whole, a school's name (#2574)? <see cref="IsSchool"/> also answers for a field that goes
    /// on after the school ("Exempeluniversitetet juni"). Here only a place may follow ("Högskolan i Borås").
    /// </summary>
    internal bool IsSchoolName(string field, Func<string, bool> isPlace)
    {
        if (!IsSchool(field) || field.Any(char.IsDigit))
            return false;

        var words = CvParsingLexiconLoader.OrganisationWords(field);
        return words.Length == 1
            || SchoolSuffixes.Contains(words[^1].ToLowerInvariant())
            || isPlace(string.Join(' ', words[(SubjectPrepositions.Contains(words[1]) ? 2 : 1)..]));
    }

    /// <summary>
    /// Is this field, whole, the name of a degree or a programme (#2574)? It is when its last word names
    /// studies ("Filosofie kandidatexamen"), or that word is followed by a subject of one word ("Kandidatexamen
    /// i historia"). A subject beside a bare year may be a part of the date ("Examen i höst 2018") and does not count.
    /// </summary>
    internal bool IsDegreeName(string field, Func<string, bool> isPlace, bool besideAYear)
    {
        var words = field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || field.Any(char.IsDigit))
            return false;

        return EndsInAny(words[^1], StudyEndings)
            || (!besideAYear
                && words.Length >= 3
                && EndsInAny(words[^3], StudyEndings)
                && SubjectPrepositions.Contains(words[^2])
                && words[^1].All(c => char.IsLetter(c) || c == '-')
                && !CvMonthNames.TryGetOrdinal(words[^1], out _)
                && !isPlace(words[^1]));
    }

    private static bool EndsInAny(string word, FrozenSet<string> endings) =>
        endings.Any(ending => word.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Loads the versioned embedded lexicon (CLAUDE.md §5 — vocabulary is data, never inline C# strings).
/// Fails LOUD: a missing resource, a null deserialise, an absent section block or a synonym claimed
/// by two ids all throw here, at <c>AddCvParsing()</c> — i.e. at host build, never mid-request.
///
/// <para><b>Why a loader and not a static class with a static ctor.</b> The first draft of 8b.4a put
/// the frozen structures in <c>static readonly</c> fields. That loads on FIRST USE, which for a
/// segmenter is inside a user's CV import: a broken asset would have surfaced as a
/// <c>TypeInitializationException</c> → HTTP 500, cached for the life of the process, instead of a
/// failed boot. It also made the segmenter untestable against anything but the shipped asset. This
/// is the form <c>RubricProvider</c> already uses, and its reason is the same one.</para>
/// </summary>
internal static partial class CvParsingLexiconLoader
{
    private const string ResourceName =
        "Jobbliggaren.Infrastructure.Resumes.Parsing.cv-parsing-lexicon.v1.json";

    private static readonly JsonSerializerOptions JsonOptions =
        new() { PropertyNameCaseInsensitive = true };

    internal static CvParsingLexiconData Load()
    {
        var assembly = typeof(CvParsingLexiconLoader).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded CV-parsing lexicon missing: {ResourceName}. " +
                "Verify <EmbeddedResource> in Jobbliggaren.Infrastructure.csproj.");

        return LoadFrom(stream);
    }

    /// <summary>The test seam (parity <c>RubricLoader.LoadFrom</c>): the same build over a synthetic
    /// lexicon, so the loader's fail-loud rules can be exercised without shipping a broken asset.</summary>
    internal static CvParsingLexiconData LoadFrom(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var file = JsonSerializer.Deserialize<LexiconFile>(reader.ReadToEnd(), JsonOptions)
            ?? throw new InvalidOperationException(
                $"CV-parsing lexicon {ResourceName} deserialized to null.");

        if (file.Version <= 0)
            throw new InvalidOperationException("CV-parsing lexicon carries no usable \"version\".");

        // Non-nullable in the record, but System.Text.Json leaves a missing key null — so a typo'd
        // or dropped block would surface as a NullReferenceException deep inside the build below,
        // with no message. Same fail-loud treatment as the rest (minor, dotnet-architect).
        if (file.Headings is null or { Count: 0 })
            throw new InvalidOperationException("CV-parsing lexicon has no \"headings\" block.");

        if (file.LanguageHints is null or { Count: 0 })
            throw new InvalidOperationException("CV-parsing lexicon has no \"languageHints\" block.");

        if (file.FreeSections is null or { Count: 0 })
            throw new InvalidOperationException("CV-parsing lexicon has no \"freeSections\" block.");

        var headingMap = new Dictionary<string, ParsedSectionKind>(StringComparer.Ordinal);
        foreach (var (sectionKey, variants) in file.Headings)
        {
            // An unknown key used to be skipped SILENTLY — so a typo ("experiance") would have made
            // every "Erfarenhet" heading quietly stop being recognised, in the one class whose whole
            // thesis is fail-loud single ownership (minor, dotnet-architect).
            var kind = MapSection(sectionKey);

            foreach (var variant in variants)
                headingMap[NormalizeHeading(variant)] = kind;
        }

        var freeById = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (sectionId, synonyms) in file.FreeSections)
        {
            foreach (var synonym in synonyms)
            {
                var normalized = NormalizeHeading(synonym);
                if (normalized.Length == 0)
                    continue;

                // Not a last-one-wins: which section a heading denotes would depend on JSON key
                // order, and the recommendation side would suppress a suggestion for one id while
                // the CV was recognised as the other.
                if (freeById.TryGetValue(normalized, out var claimed) && claimed != sectionId)
                {
                    throw new InvalidOperationException(
                        $"CV-parsing lexicon v{file.Version}: the free-section synonym '{normalized}' " +
                        $"is claimed by BOTH '{claimed}' and '{sectionId}'. One heading cannot denote " +
                        "two sections.");
                }

                freeById[normalized] = sectionId;
            }
        }

        // A free synonym that is ALSO a typed heading would make a typed section (Erfarenhet) resolve
        // as a free one — it changes how every CV is segmented. Pinned by the integrity suite against
        // the SHIPPED data; enforced here so a synthetic or future lexicon cannot smuggle it in.
        var collisions = freeById.Keys.Where(headingMap.ContainsKey).ToList();
        if (collisions.Count > 0)
        {
            throw new InvalidOperationException(
                $"CV-parsing lexicon v{file.Version}: these headings are BOTH typed and free: " +
                $"{string.Join(", ", collisions)}. The collision silently changes segmentation.");
        }

        // v6 (#893): displayForms carry a canonical CASING for a synonym that a pure NormalizeCase
        // cannot recover ("it-kompetenser" → "IT-kompetenser"). The D6 heading-normalization proposal
        // reads this; segmentation never does. THREE fail-loud invariants reconstruct the no-synthesis
        // guarantee D6 gives up by leaving FromStructuralOp (a KB value has no After==pureTransform(Before)
        // check — ADR 0074 / ADR 0108 §5 / CLAUDE.md §5):
        //   INV-1 a display form must key on a KNOWN synonym (typed or free) — a dangling form can never
        //         be proposed, so it is a silent mistake; fail loud, parity the unknown-typed-key throw.
        //   INV-2 a display form must be a pure RE-CASING of the synonym: it may differ from the (already
        //         normalized) key ONLY by letter case — string.Equals(form, key, OrdinalIgnoreCase). So
        //         "IT-kompetenser" passes while "Kompetenser" (a remap), "IT-kompetenser:" (a trailing
        //         separator) and "Tekniska  kompetenser" (collapsed whitespace) all throw: proposing any
        //         of them would rewrite the user's word or add characters they did not write. A weaker
        //         NormalizeHeading(form)==key check would ALSO strip a trailing ':'/'.' and collapse
        //         whitespace, so the promise "re-casing" would drift from what it enforces.
        //   INV-3 one key, one canonical form — parity the freeById "claimed by BOTH" throw above: two
        //         raw keys normalizing to the same key with DIFFERENT forms are an order-dependent silent
        //         last-one-wins, so fail loud (an identical duplicate is idempotent, allowed).
        var displayForms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (rawSynonym, form) in file.DisplayForms ?? [])
        {
            var key = NormalizeHeading(rawSynonym);
            if (key.Length == 0 || (!headingMap.ContainsKey(key) && !freeById.ContainsKey(key)))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: displayForm key '{rawSynonym}' is not a known " +
                    "heading synonym (neither typed nor free). A dangling display form can never be " +
                    "proposed — fail loud, not silent.");
            }

            if (!string.Equals(form, key, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: displayForm '{form}' for synonym '{key}' is not a " +
                    "pure re-casing — it differs by more than letter case (a remap, a trailing separator, or " +
                    "collapsed whitespace). Proposing it would rewrite the user's word or add characters they " +
                    "did not write — synthesis (ADR 0074 / ADR 0108 §5 / CLAUDE.md §5). A display form re-cases " +
                    "the synonym; it changes nothing else.");
            }

            if (displayForms.TryGetValue(key, out var existing)
                && !string.Equals(existing, form, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the display-form key '{key}' is claimed by BOTH " +
                    $"'{existing}' and '{form}'. One heading cannot have two canonical forms.");
            }

            displayForms[key] = form;
        }

        var suffixes = LoadOrganisationForms(file, file.OrganisationForms?.Suffixes, OrganisationFormKind.Suffix);
        var names = LoadOrganisationForms(file, file.OrganisationForms?.Names, OrganisationFormKind.Name);
        return new CvParsingLexiconData(
            file.Version,
            headingMap.ToFrozenDictionary(StringComparer.Ordinal),
            freeById.ToFrozenDictionary(StringComparer.Ordinal),
            displayForms.ToFrozenDictionary(StringComparer.Ordinal),
            file.FreeSections.Keys.ToFrozenSet(StringComparer.Ordinal),
            LoadHeadingQualifiers(file),
            ToHintSet(file.LanguageHints, "sv"),
            ToHintSet(file.LanguageHints, "en"),
            // The STORE side calls the SAME function the ASK side does (#898) — not a second spelling
            // of it. See NormalizeBanner.
            LoadNameBanners(file),
            LoadNameParticles(file),
            (file.ContactLabels?.Location ?? []).Select(l => l.Trim().ToLowerInvariant())
                .Where(l => l.Length > 0).ToFrozenSet(StringComparer.Ordinal),
            suffixes,
            LoadOrganisationForms(file, file.OrganisationForms?.Prefixes, OrganisationFormKind.Prefix),
            names,
            LongestForm(suffixes),
            LongestForm(names),
            LoadFieldWords(file, "workplacePrepositions", file.HeaderOrder?.WorkplacePrepositions, IsLowerCase),
            LoadFieldWords(file, "regionCodeForms", file.HeaderOrder?.RegionCodeForms, suffixes.Contains),
            LoadFieldWords(file, "unitEndings", file.HeaderOrder?.UnitEndings, IsLowerCase),
            LoadFieldWords(file, "employmentForms", file.HeaderOrder?.EmploymentForms, IsLowerCase),
            LoadFieldWords(file, "schoolForms.suffixes", file.SchoolForms?.Suffixes, IsLowerCase),
            LoadFieldWords(file, "schoolForms.endings", file.SchoolForms?.Endings, IsLowerCase),
            LoadFieldWords(file, "schoolForms.studyEndings", file.SchoolForms?.StudyEndings, IsLowerCase),
            LoadFieldWords(file, "schoolForms.subjectPrepositions", file.SchoolForms?.SubjectPrepositions, IsLowerCase));
    }

    /// <summary>
    /// v10 and v11 (#2420): the words that decide whether an entry header writes the employer or the school first. Each is
    /// compared with one word of a field, so an entry of several words, or one the block's own rule
    /// refuses, could never match and fails loud, as does one listed twice. An absent block is not an error.
    /// </summary>
    private static FrozenSet<string> LoadFieldWords(
        LexiconFile file, string block, string[]? words, Func<string, bool> canMatch)
    {
        var stored = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in words ?? [])
        {
            if (raw.Trim().Length == 0)
                continue;

            if (OrganisationWords(raw) is not [var word] || InlineSeparators.Split(raw).Length > 1 || !canMatch(word))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the {block} entry '{raw}' can never match a field's word. " +
                    "Fail loud, not silently dead.");
            }

            if (!stored.Add(word))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the {block} entry '{raw}' is listed twice.");
            }
        }

        return stored.ToFrozenSet(StringComparer.Ordinal);
    }

    private static bool IsLowerCase(string word) => !word.Any(char.IsUpper);

    /// <summary>
    /// v8 (#2353): the organisation forms, stored through <see cref="OrganisationWords"/>, the same
    /// function <see cref="CvParsingLexiconData.IsOrganisation"/> reads a field through (#898).
    ///
    /// <para>The dead-entry rule of <see cref="LoadNameBanners"/> applies: a visibly empty entry is
    /// skipped and an entry that can never match fails loud. Three shapes can never match. A form that
    /// normalises to nothing; a form holding a glyph the field is split on before it is read
    /// (<see cref="InlineSeparators.Split"/>); and a prefix of more than one word, because a prefix is
    /// compared with a field's first word. A form listed twice also fails loud, since the set would
    /// swallow it. An absent block is not an error: it only narrows what is recognised.</para>
    /// </summary>
    private static FrozenSet<string> LoadOrganisationForms(LexiconFile file, string[]? forms, OrganisationFormKind kind)
    {
        var noun = kind.ToString().ToLowerInvariant();
        var stored = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in forms ?? [])
        {
            if (raw.Trim().Length == 0)
                continue;

            var words = OrganisationWords(raw);
            if (words.Length == 0 || InlineSeparators.Split(raw).Length > 1 || (kind == OrganisationFormKind.Prefix && words.Length > 1))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the organisation {noun} '{raw}' can never match a " +
                    "field. A form must keep at least one word after the glue is trimmed, hold none of the " +
                    "glyphs a field is split on, and a prefix must be one word. Fail loud, not silently dead.");
            }

            if (!stored.Add(string.Join(' ', words)))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the organisation {noun} '{raw}' is listed twice.");
            }
        }

        return stored.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// v9 (#2365, ADR 0195 D9): the words a list heading may carry in a trailing parenthesis, stored
    /// through <see cref="NormalizeQualifier"/>, the function
    /// <see cref="CvParsingLexiconData.IsHeadingQualifier"/> reads a word through.
    ///
    /// <para>The dead-entry rule of <see cref="LoadNameBanners"/> applies. The detector hands over the
    /// text between the parentheses only when it holds no white space and no parenthesis, so a word
    /// holding either can never match and fails loud, as does a word listed twice. An absent block is
    /// not an error: no parenthesis is then read as decoration.</para>
    /// </summary>
    private static FrozenSet<string> LoadHeadingQualifiers(LexiconFile file)
    {
        var stored = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in file.HeadingQualifiers ?? [])
        {
            var qualifier = NormalizeQualifier(raw);
            if (qualifier.Length == 0)
                continue;

            if (qualifier.Any(c => char.IsWhiteSpace(c) || c is '(' or ')'))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the heading qualifier '{raw}' can never match. " +
                    "A qualifier is one word with no white space and no parenthesis. Fail loud, not " +
                    "silently dead.");
            }

            if (!stored.Add(qualifier))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the heading qualifier '{raw}' is listed twice.");
            }
        }

        return stored.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>THE qualifier normaliser (#2365): trimmed and lower-invariant, for the store side and the ask side.</summary>
    internal static string NormalizeQualifier(string word) => word.Trim().ToLowerInvariant();

    private enum OrganisationFormKind
    {
        Suffix,
        Prefix,
        Name,
    }

    private static int LongestForm(FrozenSet<string> forms) =>
        forms.Count == 0 ? 0 : forms.Max(form => form.Split(' ').Length);

    /// <summary>
    /// THE organisation-form normaliser (#2353): the glue trimmed, then the whitespace-separated words.
    /// The loader stores every form through it and <see cref="CvParsingLexiconData.IsOrganisation"/>
    /// reads every field through it, so the two sides cannot disagree (#898).
    /// </summary>
    internal static string[] OrganisationWords(string text) =>
        InlineSeparators.TrimGlue(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// The CV-title banners, stored through <see cref="NormalizeBanner"/> — the same function the ASK
    /// side calls (#428, #898).
    ///
    /// <para><b>The loader's rule for dead entries, stated once and applied the same way here and in
    /// <see cref="LoadNameParticles"/>: an entry the AUTHOR can see is empty is skipped; an entry that
    /// LOOKS like content but cannot ever match FAILS LOUD.</b> A bare <c>""</c> is a formatting
    /// artifact, visible at a glance and harmless. <c>"- "</c> or <c>":"</c> is the dangerous kind:
    /// it reads as a banner, survives review, and normalises away to nothing. The distinction is not
    /// "which rule was written first" — it is whether the mistake HIDES.</para>
    /// </summary>
    private static FrozenSet<string> LoadNameBanners(LexiconFile file)
    {
        var banners = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in file.NameBanners ?? [])
        {
            // Visibly empty: skipped, same as an empty particle. Nothing is hidden from the author.
            if (raw.Trim().Length == 0)
                continue;

            var banner = NormalizeBanner(raw);
            if (banner.Length == 0)
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the name banner '{raw}' looks like content " +
                    "but normalises to an empty string, so no line can ever match it. Fail loud, not " +
                    "silently dead.");
            }

            banners.Add(banner);
        }

        return banners.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// v7 (#898): the name PARTICLES — the lowercase words a person's name may carry between its
    /// capitalised tokens ("von", "van der", "de", "af", "bin"). Vocabulary, so it is data (§5); the
    /// token band and length cap that read it are FORM and stay in <c>ContactPatterns</c>.
    ///
    /// <para><b>Fail-loud on a particle that could never match</b> — the same rule
    /// <see cref="LoadNameBanners"/> applies, in the same words: a visibly empty entry is skipped, an
    /// entry that looks like content but can never match throws. Three character classes make one
    /// unmatchable, and the invariant covers all three rather than the first one that came to mind —
    /// a partial fail-loud rule is weaker than none, because it teaches the reader that the block is
    /// guarded:
    /// <see cref="ContactPatterns.TryPersonName"/> compares WHITESPACE-SEPARATED tokens (so "van der"
    /// can never equal one — author "van" and "der"), and it refuses the whole candidate on a DIGIT or
    /// a COLON before it ever tokenises (so "de3" or "de:" can never be reached either). Any of them
    /// would be dead data that looks alive, and the name it was authored for would silently keep being
    /// refused. An absent block is NOT an error (parity <c>nameBanners</c>): it only narrows what is
    /// recognised, and narrowing yields an honest gap rather than a wrong answer.</para>
    /// </summary>
    private static FrozenSet<string> LoadNameParticles(LexiconFile file)
    {
        var particles = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in file.NameParticles ?? [])
        {
            var particle = raw.Trim().ToLowerInvariant();
            if (particle.Length == 0)
                continue;

            if (particle.Any(c => char.IsWhiteSpace(c) || char.IsAsciiDigit(c) || c == ':'))
            {
                throw new InvalidOperationException(
                    $"CV-parsing lexicon v{file.Version}: the name particle '{raw}' can never match a " +
                    "token. Particles are compared against whitespace-separated tokens of a candidate " +
                    "the recogniser has already refused on any digit or colon — so whitespace, a digit " +
                    "or a colon makes the entry unreachable. Author its parts separately. Fail loud, " +
                    "not silently dead.");
            }

            particles.Add(particle);
        }

        return particles.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// THE normalizer — lower-invariant, trim, strip a trailing ':'/'.', collapse internal whitespace.
    ///
    /// <para>Every heading the lexicon STORES and every heading line a CV PRESENTS passes through
    /// this one function. That is not tidiness: the two must agree exactly, or a heading silently
    /// stops matching. Before this it was applied to free headings and name banners but NOT to the
    /// typed ones (they got a bare <c>ToLowerInvariant()</c>), so a typed variant added with a
    /// trailing colon or a double space would have been dead on arrival — in the map that decides
    /// what "Erfarenhet" means. The integrity suite carried a third, weaker copy (no whitespace
    /// collapse) and it was the copy guarding the data.</para>
    /// </summary>
    internal static string NormalizeHeading(string line)
    {
        var trimmed = line.Trim().TrimEnd(':', '.', ' ', '\t');
        if (trimmed.Length == 0)
            return string.Empty;

        return WhitespaceRegex().Replace(trimmed.ToLowerInvariant(), " ");
    }

    /// <summary>
    /// THE banner normalizer (#898) — <see cref="NormalizeHeading"/> over a glue-trimmed line.
    ///
    /// <para><b>Why it is a named function and not two inlined expressions.</b> The banner question
    /// had two spellings and they disagreed about "- Curriculum Vitae". Replacing them with the same
    /// composite written twice fixes today's disagreement and leaves tomorrow's available: the STORE
    /// side and the ASK side (<see cref="CvParsingLexiconData.IsNameBanner"/>) both call THIS
    /// function, and an architecture test pins that no other source file may interrogate
    /// <c>NameBanners</c> at all — so the single ownership is a build-time property, not a
    /// convention someone has to remember.
    ///
    /// The integrity suite closes the third side by reading the STORED set rather than re-normalising
    /// the raw file, which is stronger than calling this function: it guards exactly the data
    /// production consumes. Its own header states the rule — "guarding data with a different function
    /// than the one that consumes it is not a test" — and before #898 that suite normalised banners
    /// WITHOUT the glue trim, so a banner authored as "- projekt" would have been stored as
    /// <c>projekt</c>, collided with the free-section synonym, and the disjointness guard would have
    /// gone green looking at "- projekt".</para>
    ///
    /// <para>The glue trim is bound to the BANNER question deliberately. <see cref="NormalizeHeading"/>
    /// stays glue-blind for section headings: giving <c>CvHeadingDetector</c> the same treatment would
    /// change how every CV is segmented, which is a different change with a different risk profile.</para>
    /// </summary>
    internal static string NormalizeBanner(string line) =>
        NormalizeHeading(InlineSeparators.TrimGlue(line));

    private static ParsedSectionKind MapSection(string key) =>
        TryMapTypedSectionId(key, out var kind)
            ? kind
            : throw new InvalidOperationException(
                $"CV-parsing lexicon: unknown typed-heading key '{key}'. A skipped key would make every " +
                "heading under it silently stop being recognised.");

    /// <summary>
    /// The TYPED section id-space, in ONE home. The six typed ids are keys of this lexicon's
    /// <c>headings</c> block and members of <see cref="ParsedSectionKind"/>; both this loader and
    /// <c>CvConventionsLoader</c> (8b.4b) must agree on what "experience" denotes, and a second
    /// switch in the other file would be a fork of exactly the kind ADR 0107 §3 forbids for the
    /// free-section ids. Deliberately NOT <c>Enum.TryParse</c>: that also accepts "0" and "3", so a
    /// numeric typo in an asset would resolve to a real section instead of failing loud.
    /// </summary>
    internal static bool TryMapTypedSectionId(string key, out ParsedSectionKind kind)
    {
        switch (key.ToLowerInvariant())
        {
            case "contact": kind = ParsedSectionKind.Contact; return true;
            case "profile": kind = ParsedSectionKind.Profile; return true;
            case "experience": kind = ParsedSectionKind.Experience; return true;
            case "education": kind = ParsedSectionKind.Education; return true;
            case "skills": kind = ParsedSectionKind.Skills; return true;
            case "languages": kind = ParsedSectionKind.Languages; return true;
            default: kind = default; return false;
        }
    }

    private static FrozenSet<string> ToHintSet(Dictionary<string, string[]> hints, string key) =>
        hints.TryGetValue(key, out var words)
            ? words.Select(w => w.ToLowerInvariant()).ToFrozenSet(StringComparer.Ordinal)
            : FrozenSet<string>.Empty;

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    private sealed record LexiconFile(
        int Version,
        Dictionary<string, string[]>? Headings,
        Dictionary<string, string[]>? LanguageHints,
        string[]? NameBanners,
        string[]? NameParticles,
        ContactLabelsFile? ContactLabels,
        Dictionary<string, string[]>? FreeSections,
        Dictionary<string, string>? DisplayForms,
        OrganisationFormsFile? OrganisationForms,
        HeaderOrderFile? HeaderOrder,
        SchoolFormsFile? SchoolForms,
        string[]? HeadingQualifiers);

    /// <summary>Contact-field label vocabulary — versioned data, never inline C# strings (§5).</summary>
    private sealed record ContactLabelsFile(string[]? Location);

    /// <summary>v8 (#2353): the legal-form and public-body words an employer field ends in or opens with.</summary>
    private sealed record OrganisationFormsFile(string[]? Suffixes, string[]? Prefixes, string[]? Names);

    private sealed record HeaderOrderFile(
        string[]? WorkplacePrepositions, string[]? RegionCodeForms, string[]? UnitEndings, string[]? EmploymentForms);

    private sealed record SchoolFormsFile(
        string[]? Suffixes, string[]? Endings, string[]? StudyEndings, string[]? SubjectPrepositions);
}
