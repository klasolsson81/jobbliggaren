namespace Jobbliggaren.QA.Corpus.Layout;

/// <summary>One employment block. <paramref name="Marker"/> is the EMPLOYER string, and it is
/// the marker because it is the field that survives the whole chain into
/// <c>ExperienceDto.Company</c> (<c>AutoPromoteContentMapper.ToContentDto</c>) and therefore into
/// the promoted CV. Tracing it end-to-end is what turns "content loss" from a count into a
/// per-employment fact.</summary>
public sealed record EmploymentBlock(string Marker, string Role, string Period, string Bullet);

/// <summary>One education block. Marker = the institution string (reaches
/// <c>EducationDto.Institution</c>). <paramref name="Detail"/> is one line written below it (#2358),
/// null when the document writes none.</summary>
public sealed record EducationBlock(string Marker, string Degree, string Period, string? Detail = null);

/// <summary>
/// A block the document renders under the EXPERIENCE heading that names a role and a period but
/// NO employer — freelance or self-directed work, which is a normal thing for a CV to say and not
/// a parse defect (#1060 D3(β-3)).
///
/// <para><b>Deliberately not an <see cref="EmploymentBlock"/>, and it carries no marker.</b> That
/// type's <c>Marker</c> is the EMPLOYER string, and it is the marker precisely because it is the
/// field that survives the chain into <c>ExperienceDto.Company</c>. A block with no employer has
/// no such field, so it cannot carry the oracle: an empty marker would make
/// <c>text.Contains("")</c> true against every string <c>CvGroundTruth</c> compares, turning the
/// whole corpus into an instrument failure. Making <c>Marker</c> nullable instead would reach
/// further still — <c>GroundTruthEmployments</c> and <c>EmploymentMarkers</c> both DERIVE from
/// that list, and "derived, never a literal" is the property that stops this corpus measuring its
/// own constants.</para>
///
/// <para><b>It is therefore not an employment the parse lost.</b> It is a block that never
/// carried the field the canonical type requires, so <see cref="CvModel.GroundTruthEmployments"/>
/// stays <c>Employments.Count</c> and remains TRUE of the document: the file names that many
/// employers. What this block adds is a SIXTH entry the segmenter will find and the Domain will
/// refuse — which is the subject of the arm that renders it.</para>
///
/// <para><b>Its text is still checked by the oracle, not exempted from it.</b>
/// <c>CvGroundTruth.Validate</c> folds <see cref="Role"/> and <see cref="Bullet"/> into the
/// non-entry text every marker is compared against, so no employer or institution may be a
/// substring of them. A block introduced without that check could make a genuinely dropped marker
/// read as present.</para>
/// </summary>
public sealed record UnattributedBlock(string Role, string Period, string Bullet);

/// <summary>
/// An intro paragraph the document renders under the EXPERIENCE heading, above the first
/// employment, written as prose about the section rather than as an entry (#2347).
///
/// <para>It names no role, period or employer, so it carries no marker and leaves the ground-truth
/// counts unchanged. Its lines are still folded into the non-entry text every marker is compared
/// against (<c>CvGroundTruth.Validate</c>), so it cannot make a dropped marker read as present.</para>
/// </summary>
public sealed record SectionIntro(IReadOnlyList<string> Lines);

/// <summary>
/// An experience block that names a role and one sentence about it, and no period and no employer
/// (#2347, the β-1 fallback). It is not an <see cref="UnattributedBlock"/>, which carries a period.
/// It carries no marker, and its text is folded into the non-entry text as that block's is.
/// </summary>
public sealed record UndatedRoleOnlyBlock(string Role, string Description);

/// <summary>Which authored entry list a block came from (#2357). The two marker-less kinds have their
/// own members because they are traced by their role, never by an employer they do not have.</summary>
public enum AuthoredBlockKind
{
    Employment,
    Education,
    UnattributedExperience,
    UndatedRoleOnlyExperience,
    EducationDetail,
    ProfileLink,
}

/// <summary>
/// One entry block the model authors, as the §2b axis traces it (#2357). <see cref="Key"/> is the text
/// the block is traced by: the employer or institution marker, or the role of a block that names no
/// employer, or an education's detail line (#2358) or a profile link (#2356) itself. <see cref="Texts"/> is every field the block authors, the key included; a renderer may
/// leave a field out (the role-less and degree-less arms do), so a reader compares only the texts the
/// extracted text carries.
/// </summary>
public sealed record AuthoredEntryBlock(AuthoredBlockKind Kind, string Key, IReadOnlyList<string> Texts)
{
    /// <summary>True for the blocks the document writes under its EXPERIENCE heading.</summary>
    public bool IsExperienceSide => Kind
        is not (AuthoredBlockKind.Education or AuthoredBlockKind.EducationDetail or AuthoredBlockKind.ProfileLink);
}

/// <summary>The heading words a case renders. Swapping this record is what makes the English
/// case the SAME renderer over a different vocabulary rather than a second renderer.</summary>
public sealed record HeadingVocabulary(
    string Profile, string Experience, string Education, string Skills, string Languages,
    string KnownProjects, string UnknownProjects);

/// <summary>
/// The structured CV every renderer renders FROM. One model, many containers: the bytes and the
/// ground truth cannot desynchronise, because the ground truth is <i>derived</i> from this record
/// (<c>Employments.Count</c>) and never typed a second time. A corpus whose expected counts are
/// hand-written constants measures its own constants.
///
/// <para><b>Cardinalities are deliberately all-distinct — 5 / 3 / 7 / 2 / 4.</b> A count-only
/// oracle over equal cardinalities cannot tell which side it measured: if experience and
/// education were both 2, a bug that read the education list while reporting experience would
/// score green. This repo has that lesson written down (an asymmetric seed, never 1 and 1).</para>
///
/// <para>Content is synthetic throughout. The person, employers, schools and projects are
/// invented; the only personnummer that appears anywhere is the synthetic Luhn-valid one on the
/// pnr-bearing case, and it is never printed to the report, a log, or the committed baseline.</para>
/// </summary>
public sealed record CvModel(
    string PersonName,
    string Email,
    string Phone,
    string City,
    IReadOnlyList<string> ProfileLines,
    IReadOnlyList<EmploymentBlock> Employments,
    IReadOnlyList<EducationBlock> Educations,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Languages,
    IReadOnlyList<string> ProjectLines,
    HeadingVocabulary Headings,
    string? SyntheticPersonnummer = null,
    IReadOnlyList<UnattributedBlock>? UnattributedExperience = null,
    IReadOnlyList<SectionIntro>? ExperienceIntro = null,
    IReadOnlyList<UndatedRoleOnlyBlock>? UndatedRoleOnlyExperience = null)
{
    /// <summary>
    /// Experience-section blocks that name no employer (#1060 D3(β-3)). Additive trailing
    /// parameter defaulting to EMPTY, so every arm that renders <see cref="Swedish"/> unchanged
    /// is untouched and <c>LayoutCaseCatalog.ValidateModelSymmetry</c> — which reads only the two
    /// statics — never sees it. Only a <c>with</c>-derived variant behind one arm carries any.
    /// </summary>
    public IReadOnlyList<UnattributedBlock> UnattributedExperience { get; init; } =
        UnattributedExperience ?? [];

    /// <summary>Intro paragraphs above the first employment (#2347). Additive trailing parameter
    /// defaulting to EMPTY, as <see cref="UnattributedExperience"/> is.</summary>
    public IReadOnlyList<SectionIntro> ExperienceIntro { get; init; } = ExperienceIntro ?? [];

    /// <summary>Undated, employer-less blocks after the employments (#2347). Additive trailing
    /// parameter defaulting to EMPTY, as <see cref="UnattributedExperience"/> is.</summary>
    public IReadOnlyList<UndatedRoleOnlyBlock> UndatedRoleOnlyExperience { get; init; } =
        UndatedRoleOnlyExperience ?? [];

    /// <summary>The profile links in the contact part (#2356), each as the document writes it. Empty on
    /// every arm but the two that name them.</summary>
    public IReadOnlyList<string> Links { get; init; } = [];

    /// <summary>The lines under the name. A model with links writes the contact part as one row with the
    /// first link before the place, and the other links below it.</summary>
    public IReadOnlyList<string> ContactLines => Links.Count == 0
        ? [Email, Phone, City]
        : [$"{Phone} | {Email} | {Links[0]} | {City}", .. Links.Skip(1)];

    /// <summary>Ground truth, DERIVED. Never a literal.</summary>
    public int GroundTruthEmployments => Employments.Count;

    /// <summary>Ground truth, DERIVED. Never a literal.</summary>
    public int GroundTruthEducations => Educations.Count;

    /// <summary>Every employer marker, in authored order.</summary>
    public IReadOnlyList<string> EmploymentMarkers => [.. Employments.Select(e => e.Marker)];

    /// <summary>Every institution marker, in authored order.</summary>
    public IReadOnlyList<string> EducationMarkers => [.. Educations.Select(e => e.Marker)];

    /// <summary>Every authored entry block, DERIVED from the four entry lists in authored order, never
    /// a literal (#2357), with an education's detail line (#2358) and a profile link (#2356) as blocks of their own. An intro paragraph is not an entry block and is not traced.</summary>
    public IReadOnlyList<AuthoredEntryBlock> AuthoredEntryBlocks =>
    [
        .. Employments.Select(e => new AuthoredEntryBlock(
            AuthoredBlockKind.Employment, e.Marker, [e.Role, e.Marker, e.Period, e.Bullet])),
        .. UnattributedExperience.Select(u => new AuthoredEntryBlock(
            AuthoredBlockKind.UnattributedExperience, u.Role, [u.Role, u.Period, u.Bullet])),
        .. UndatedRoleOnlyExperience.Select(r => new AuthoredEntryBlock(
            AuthoredBlockKind.UndatedRoleOnlyExperience, r.Role, [r.Role, r.Description])),
        .. Educations.Select(e => new AuthoredEntryBlock(
            AuthoredBlockKind.Education, e.Marker, [e.Degree, e.Marker, e.Period])),
        .. Educations.Where(e => e.Detail is not null).Select(e => new AuthoredEntryBlock(
            AuthoredBlockKind.EducationDetail, e.Detail!, [e.Detail!])),
        .. Links.Select(link => new AuthoredEntryBlock(AuthoredBlockKind.ProfileLink, link, [link])),
    ];

    /// <summary>The Swedish baseline model. 5 employments, 3 educations, 7 skills, 2 languages,
    /// 4 project lines.</summary>
    public static CvModel Swedish { get; } = new(
        PersonName: "Anna Andersson",
        Email: "anna.andersson@example.com",
        Phone: "070-123 45 67",
        City: "Göteborg",
        ProfileLines:
        [
            "Erfaren backend-utvecklare med tyngdpunkt på betalflöden och integrationer.",
            "Har lett tre team genom plattformsmigrationer med mätbara driftresultat.",
            "Trivs närmast produktionen, med ansvar för både arkitektur och jour.",
            "Söker nu en roll där teknisk höjd och arkitekturansvar kan kombineras.",
        ],
        Employments:
        [
            new("Klarna AB", "Senior backend-utvecklare", "2021 - 2026",
                "Ansvarig för betalflödets tjänstelager och dess kapacitetsplanering."),
            new("Volvo Cars", "Backend-utvecklare", "2018 - 2021",
                "Byggde telemetri-ingången som tog emot fordonsdata i realtid."),
            new("Västra Götalandsregionen", "Systemutvecklare", "2015 - 2018",
                "Journalintegrationer mot regionens vårdsystem, med hög spårbarhet."),
            new("Consid AB", "Utvecklare", "2012 - 2015",
                "Konsultuppdrag inom e-handel och logistik för fyra kunder."),
            new("Sigma IT", "Junior utvecklare", "2010 - 2012",
                "Förvaltning och vidareutveckling av interna administrativa system."),
        ],
        Educations:
        [
            new("Chalmers tekniska högskola", "Civilingenjör, datateknik", "2005 - 2010"),
            new("Göteborgs universitet", "Fristående kurser i systemvetenskap", "2003 - 2005"),
            new("Hvitfeldtska gymnasiet", "Naturvetenskapligt program", "2000 - 2003"),
        ],
        Skills: ["C#", ".NET", "PostgreSQL", "Kubernetes", "Terraform", "React", "TypeScript"],
        Languages: ["Svenska - modersmål", "Engelska - flytande"],
        ProjectLines:
        [
            "Jobbliggaren - deterministisk CV-granskare i .NET och Next.js.",
            "Kartkollen - öppen data om kommunala beslut, byggd på PostGIS.",
            "Turlistan - reseplanerare för kollektivtrafik i Västsverige.",
            "Bokhyllan - katalogtjänst för folkbibliotekens fjärrlån.",
        ],
        Headings: new HeadingVocabulary(
            Profile: "PROFIL",
            Experience: "ARBETSLIVSERFARENHET",
            Education: "UTBILDNING",
            Skills: "TEKNISKA KOMPETENSER",
            Languages: "SPRÅK",
            KnownProjects: "PROJEKT",
            UnknownProjects: "PROJEKT (URVAL)"));

    /// <summary>
    /// The Swedish model plus ONE employer-less experience block (#1060 D3(β-3)). A
    /// <c>with</c>-derived variant, so it reaches exactly the one arm that names it and no other:
    /// <c>ValidateModelSymmetry</c> compares only <see cref="Swedish"/> and <see cref="English"/>
    /// and never sees this, while <c>CvGroundTruth.Validate</c> runs per case and does.
    ///
    /// <para><b>Ground truth is unchanged and stays true.</b> <c>GroundTruthEmployments</c> is
    /// still 5 — the document still names five employers — and this block is not a sixth. It is a
    /// SIXTH ENTRY the segmenter will find and the Domain will refuse, which is a different fact
    /// and the one the arm measures.</para>
    ///
    /// <para>The role text is deliberately distinct from every employer, institution, skill,
    /// language and project line, because <c>CvGroundTruth</c> folds it into the text every marker
    /// is compared against — a freelance line that contained "Sigma IT" would let a genuinely
    /// dropped employer read as present.</para>
    /// </summary>
    public static CvModel SwedishWithUnattributedExperience { get; } = Swedish with
    {
        UnattributedExperience =
        [
            new("Frilansande systemutvecklare", "2026 - 2026",
                "Uppdrag åt mindre uppdragsgivare utan fast anställningsförhållande."),
        ],
    };

    /// <summary>The Swedish model plus one intro paragraph under the experience heading (#2347). A
    /// <c>with</c>-derived variant, so it reaches only the arm that names it. The intro holds none of
    /// the nine header separators, no organisation form and no marker.</summary>
    public static CvModel SwedishWithExperienceIntro { get; } = Swedish with
    {
        ExperienceIntro = [new(["Uppdragen nedan är ett urval av mina anställningar."])],
    };

    /// <summary>The Swedish model with one sentence below the first and the last education (#2358). A
    /// <c>with</c>-derived variant, so it reaches only the arms that name it.</summary>
    public static CvModel SwedishWithEducationDetails { get; } = Swedish with
    {
        Educations =
        [
            Swedish.Educations[0] with { Detail = "Examensarbete om schemaläggning av batchjobb." },
            Swedish.Educations[1],
            Swedish.Educations[2] with { Detail = "Inriktning mot fysik och matematik." },
        ],
    };

    /// <summary>The Swedish model with two profile links (#2356): one inside the contact row, where text
    /// before the place was dropped, and one on the line below it, where it stayed unsorted.</summary>
    public static CvModel SwedishWithProfileLinks { get; } = Swedish with
    {
        Links = ["LinkedIn: testa-testsson", "Portfolio: https://example.com/testa"],
    };

    /// <summary>The Swedish model with no full stop after a job's text, as a list item is often written
    /// (#2465). A <c>with</c>-derived variant, so it reaches only the arm that names it.</summary>
    public static CvModel SwedishWithoutFullStops { get; } = Swedish with
    {
        Employments = [.. Swedish.Employments.Select(e => e with { Bullet = e.Bullet.TrimEnd('.') })],
    };

    /// <summary>The Swedish model with two tools glued by a middle dot as each employment's text (#2574).
    /// A <c>with</c>-derived variant, so it reaches only the arm that names it.</summary>
    public static CvModel SwedishWithDottedToolLines { get; } = Swedish with
    {
        Employments =
        [
            .. Swedish.Employments.Zip(
                ["Kafka · Grafana", "Python · RabbitMQ", "Oracle · Mirth", "Magento · Redis", "Delphi · Jenkins"],
                (employment, tools) => employment with { Bullet = tools }),
        ],
    };

    /// <summary>The Swedish model plus one undated, employer-less block (#2347). Its role has two
    /// words and its description is one sentence with no separator, organisation form or comma.</summary>
    public static CvModel SwedishWithUndatedRoleOnlyExperience { get; } = Swedish with
    {
        UndatedRoleOnlyExperience =
            [new("Frilansande fotograf", "Fotograferade bröllop och evenemang åt privatpersoner.")],
    };

    /// <summary>
    /// The English model. Same person, same cardinalities, same section set and — load-bearing for
    /// pin P5 — the same section ORDER. Section set and order hold STRUCTURALLY, because both the
    /// Swedish and English cases run the same renderer method and a renderer emits its sections in
    /// one order; only the cardinalities need a runtime check, and
    /// <c>LayoutCaseCatalog.ValidateModelSymmetry</c> is exactly that and nothing more. Stated
    /// precisely rather than generously: if this record drifts, P5 stops being a non-difference
    /// claim and becomes permanent noise.
    /// </summary>
    public static CvModel English { get; } = Swedish with
    {
        ProfileLines =
        [
            "Experienced backend developer focused on payment flows and integrations.",
            "Has led three teams through platform migrations with measurable results.",
            "Most at home close to production, owning both architecture and on-call.",
            "Now looking for a role combining technical depth with architecture ownership.",
        ],
        Employments =
        [
            new("Klarna AB", "Senior Backend Developer", "2021 - 2026",
                "Owned the payment flow service tier and its capacity planning."),
            new("Volvo Cars", "Backend Developer", "2018 - 2021",
                "Built the telemetry ingest that received vehicle data in real time."),
            new("Region Vastra Gotaland", "Systems Developer", "2015 - 2018",
                "Health record integrations with strong traceability requirements."),
            new("Consid AB", "Developer", "2012 - 2015",
                "Consulting assignments across e-commerce and logistics for four clients."),
            new("Sigma IT", "Junior Developer", "2010 - 2012",
                "Maintenance and extension of internal administrative systems."),
        ],
        Educations =
        [
            new("Chalmers University of Technology", "MSc, Computer Science", "2005 - 2010"),
            new("University of Gothenburg", "Courses in Information Systems", "2003 - 2005"),
            new("Hvitfeldtska Upper Secondary", "Natural Sciences Programme", "2000 - 2003"),
        ],
        Languages = ["Swedish - native", "English - fluent"],
        ProjectLines =
        [
            "Jobbliggaren - a deterministic CV reviewer in .NET and Next.js.",
            "Kartkollen - open data on municipal decisions, built on PostGIS.",
            "Turlistan - a public transport journey planner for western Sweden.",
            "Bokhyllan - a catalogue service for public library interlibrary loans.",
        ],
        Headings = new HeadingVocabulary(
            Profile: "SUMMARY",
            Experience: "EXPERIENCE",
            Education: "EDUCATION",
            Skills: "SKILLS",
            Languages: "LANGUAGES",
            KnownProjects: "PROJECTS",
            UnknownProjects: "SELECTED PROJECTS (SHORTLIST)"),
    };
}
