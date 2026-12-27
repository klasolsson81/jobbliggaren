using System.Text.Json;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Security;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Common;

// #2357 (#1060 β-4): the automatic save keeps an entry the Domain cannot build word for word under the
// user's own heading, unless moving it would empty its kind. Inputs come from text through the real
// segmenter and ParsedResume.Create, so every premise is one an import produces, except where a test
// says otherwise. Every fixture is synthetic.
public class AutoPromoteEntryRouterTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private const string Experience = "Arbetslivserfarenhet";
    private static readonly string[] EntryOne = ["Testledare — Kund Ett AB", "2020 – 2023"];
    private static readonly string[] EntryTwo = ["Testare — Kund Två AB", "2017 – 2020"];

    // A job with no employer: the role over one sentence (ADR 0193 amendment D4, L3b).
    private static readonly string[] Freelance = ["Frilansande fotograf", "Fotograferade bröllop och evenemang."];

    private static readonly string[] Degree = ["Civilingenjör — Exempeluniversitetet", "2012 – 2017"];

    // An education with no school: the course over its detail sentence (C-5).
    private static readonly string[] Course = ["Kurs: Databaser 7,5 hp", "Fördjupning i relationsdatabaser."];

    private static string Cv(params string[][] blocks) =>
        string.Join('\n', ["Testa Testsson", "testa@example.com", "", .. blocks.SelectMany(b => b)]);

    private static string[] Section(string heading, params string[][] runs) =>
        [heading, .. runs.SelectMany(run => (string[])["", .. run]), ""];

    private (string Text, ParsedResumeContent Content) Parse(params string[][] blocks)
    {
        var text = Cv(blocks);
        return (text, _sut.Segment(text).Content);
    }

    private AutoPromoteGateVerdict Gate(params string[][] blocks)
    {
        var text = Cv(blocks);
        var result = _sut.Segment(text);
        return Evaluate(result.Content, text);
    }

    private static AutoPromoteGateVerdict Evaluate(ParsedResumeContent content, string rawText)
    {
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ResumeLanguage.Sv, content, rawText, ConfidentResult(), PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default);
    }

    private static ParseConfidence ConfidentResult() =>
        ParseConfidence.FromSections(
        [
            new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, []),
        ]);

    private static ResumeContent Saved(AutoPromoteGateVerdict verdict) =>
        verdict.ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;

    private static string? CodeOf(AutoPromoteGateVerdict verdict) =>
        verdict.ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode;

    // ── What moves ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Route_WhenEveryEntryIsBuildable_ReturnsTheSameInstance()
    {
        var (_, content) = Parse(Section(Experience, EntryOne, EntryTwo), Section("Utbildning", Degree));

        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
    }

    [Fact]
    public void Gate_AJobWithoutAnEmployerBesideAnotherJob_IsSavedWithItWordForWordUnderItsOwnHeading()
    {
        var saved = Saved(Gate(Section(Experience, Freelance, EntryOne)));

        saved.Experiences.ShouldHaveSingleItem().Company.ShouldBe("Kund Ett AB");
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe(Experience);
        var entry = section.Entries.ShouldHaveSingleItem();
        entry.Title.ShouldBeNull();
        entry.Lines.ShouldBe(Freelance);
    }

    [Fact]
    public void Gate_AnEducationWithoutASchoolBesideAnother_IsSavedWithItUnderItsOwnHeading()
    {
        var saved = Saved(Gate(Section(Experience, EntryOne), Section("Utbildning", Degree, Course)));

        saved.Educations.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Utbildning");
        section.Entries.ShouldHaveSingleItem().Lines.ShouldBe(Course);
    }

    [Fact]
    public void Gate_AnEducationInACvWithNoExperienceSection_IsMoved_TheFloorIsCausal()
    {
        // A kind that has no entries to begin with has no floor: moving an education does not empty
        // the experience list, which was empty before.
        var saved = Saved(Gate(Section("Utbildning", Degree, Course)));

        saved.Experiences.ShouldBeEmpty();
        saved.Educations.ShouldHaveSingleItem();
        saved.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe(Course);
    }

    [Fact]
    public void Route_AJobWithAnEmployerAndADescriptionOverTheCap_StaysStructured()
    {
        // Buildable through the mapper's own projection: the Description policy fits the description,
        // so the Domain never sees it over the cap and the entry stays structured. Each line fits a
        // free-section entry, so only the projection keeps the job from moving whole.
        string[] flows = ["betalflödet", "bokningsflödet", "kassaflödet"];
        string[] paragraphs =
            [.. flows.Select(flow => string.Join(' ', Enumerable.Repeat($"Ledde testarbetet för {flow}.", 26)))];
        var (_, content) = Parse(Section(Experience, [.. EntryOne, .. paragraphs], EntryTwo));
        content.Experience[0].Description!.Length.ShouldBeGreaterThan(Jobbliggaren.Domain.Resumes.Experience.DescriptionMaxLength);

        AutoPromoteEntryRouter.Route(content).Experience.Select(e => e.Organization)
            .ShouldBe(["Kund Ett AB", "Kund Två AB"]);
    }

    // ── The floors ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Gate_TheOnlyJob_IsNeverMoved_AndTheCvIsHeldBackOnItsCode()
    {
        var (text, content) = Parse(Section(Experience, Freelance), Section("Utbildning", Degree));

        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
        CodeOf(Evaluate(content, text)).ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Gate_EveryJobUnbuildable_MovesNoJob()
    {
        var (text, content) = Parse(Section(Experience, Freelance, ["Frilansande illustratör", "Ritade omslag åt förlag."]));

        content.Experience.Count.ShouldBe(2);
        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
        CodeOf(Evaluate(content, text)).ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Gate_TheOnlyEducation_IsNeverMoved_AndTheCvIsHeldBackOnItsCode()
    {
        // Klas 2026-12-01: "Håll tillbaka CV:t (Rek.)".
        CodeOf(Gate(Section(Experience, EntryOne), Section("Utbildning", Course)))
            .ShouldBe("Resume.EducationInstitutionRequired");
    }

    [Fact]
    public void Gate_JobsMovedButTheOnlyEducationHeldBack_ReportsTheEducationsCode()
    {
        // Before #2357 this CV reported the job's code, the first in the aggregate's order. The job is
        // now moved, so what holds the CV back is the education, and the code says so.
        CodeOf(Gate(Section(Experience, Freelance, EntryOne), Section("Utbildning", Course)))
            .ShouldBe("Resume.EducationInstitutionRequired");
    }

    // ── Where it goes ───────────────────────────────────────────────────────────────────

    [Fact]
    public void Gate_AnEntryOfALaterOccurrence_GoesUnderThatOccurrencesHeading()
    {
        var saved = Saved(Gate(Section(Experience, EntryOne), Section("Anställningar", Freelance)));

        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Anställningar");
        section.Entries.ShouldHaveSingleItem().Lines.ShouldBe(Freelance);
    }

    [Fact]
    public void Gate_AnOccurrenceWithARoutedLead_TakesTheEntryAfterTheLead()
    {
        string[] intro = ["Uppdragen nedan är ett urval av mina anställningar."];

        var saved = Saved(Gate(Section(Experience, intro, Freelance, EntryOne)));

        saved.Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines).ShouldBe([intro, Freelance]);
    }

    [Fact]
    public void Gate_TwoJobsMovedIntoTheirOccurrencesSection_KeepTheirDocumentOrderAfterTheLead()
    {
        string[] intro = ["Uppdragen nedan är ett urval av mina anställningar."];
        string[] illustrator = ["Frilansande illustratör", "Ritade omslag åt förlag."];

        var saved = Saved(Gate(Section(Experience, intro, Freelance, illustrator, EntryOne)));

        saved.Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines).ShouldBe([intro, Freelance, illustrator]);
    }

    [Fact]
    public void Gate_AMovedEducationWithALineAboveAndAParagraphBelow_KeepsItsPlaceAndItsDescription()
    {
        // R3 (senior-cto-advisor 2026-12-01): the segmenter has already set aside the line above the
        // entry's anchor, so the entry lands after it. The paragraph below is its description (#2358).
        string[] above = ["Utbytesår vid ett partneruniversitet."];
        string[] middle = ["Exempelhögskolan AB, Göteborg", "2017 – 2018"];
        string[] below = ["Examensarbete om testautomation."];

        var (text, content) = Parse(Section(Experience, EntryOne),
            Section("Utbildning", Degree, [.. above, .. middle], below, ["Gymnasieexamen — Exempelgymnasiet", "2009 – 2012"]));

        content.Education.Count.ShouldBe(3);
        content.Education[1].Degree.ShouldBeNull();
        Saved(Evaluate(content, text)).Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines)
            .ShouldBe([above, [.. middle, .. below]]);
    }

    [Fact]
    public void Gate_TheHeading_IsTheOneTheUserWroteInItsCasing()
    {
        var saved = Saved(Gate(Section("ARBETSLIVSERFARENHET", Freelance, EntryOne)));

        saved.Sections.ShouldHaveSingleItem().Heading.ShouldBe("ARBETSLIVSERFARENHET");
    }

    [Fact]
    public void Gate_TheEducationHeading_IsTheOneTheUserWroteInItsCasing()
    {
        var saved = Saved(Gate(Section(Experience, EntryOne), Section("UTBILDNING", Degree, Course)));

        saved.Sections.ShouldHaveSingleItem().Heading.ShouldBe("UTBILDNING");
    }

    [Fact]
    public void Gate_ARepeatedHeadingWhoseFirstOccurrenceHasAnIntro_TakesTheEntryAtItsOwnOffset_AcceptedAndKnown()
    {
        // senior-cto-advisor R4, addition 1: the second occurrence repeats the heading byte for byte
        // and has no lead, so exactly one section carries the heading, the first occurrence's. The
        // entry is inserted at its own occurrence's offset, 0, which is above the other's intro. The
        // text stays verbatim and under the user's own heading.
        string[] intro = ["Uppdragen nedan är ett urval av mina anställningar."];

        var saved = Saved(Gate(Section(Experience, intro, EntryOne), Section(Experience, Freelance, EntryTwo)));

        saved.Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines).ShouldBe([Freelance, intro]);
    }

    [Fact]
    public void Gate_ARepeatedHeadingWhereBothOccurrencesHaveAnIntro_JoinsTheFirstSectionAtItsEnd_AcceptedAndKnown()
    {
        // ADR 0196 D4: two sections carry the heading, so the entry joins the first, at its end, though
        // it stands in the second occurrence.
        string[] firstIntro = ["Uppdragen nedan är ett urval av mina anställningar."];
        string[] secondIntro = ["Här följer mina tidigare anställningar i urval."];

        var (text, content) = Parse(Section(Experience, firstIntro, EntryOne),
            Section(Experience, secondIntro, Freelance, EntryTwo));

        content.Sections.Select(s => s.Heading).ShouldBe([Experience, Experience]);
        Saved(Evaluate(content, text)).Sections.Select(s => s.Entries.Select(e => e.Lines))
            .ShouldBe([[firstIntro, Freelance], [secondIntro]]);
    }

    [Fact]
    public void Gate_AJobAndAnEducationMovedIntoNewSections_PutTheJobsSectionFirst_AcceptedAndKnown()
    {
        // ADR 0196 D4: sections the save creates come jobs before educations, here against the
        // document's own order, which is not a contract between sections (senior-cto-advisor R4).
        var saved = Saved(Gate(Section("Utbildning", Degree, Course), Section(Experience, Freelance, EntryOne)));

        saved.Sections.Select(s => s.Heading).ShouldBe([Experience, "Utbildning"]);
    }

    [Fact]
    public void Gate_TwoJobsMovedUnderAHeadingWithNoSection_ShareOneSectionInDocumentOrder()
    {
        string[] illustrator = ["Frilansande illustratör", "Ritade omslag åt förlag."];

        var saved = Saved(Gate(Section("Anställningar", Freelance, EntryOne, illustrator)));

        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Anställningar");
        section.Entries.Select(e => e.Lines).ShouldBe([Freelance, illustrator]);
    }

    [Fact]
    public void Gate_ASectionTheSaveCreates_ComesAfterEveryExistingSection_AcceptedAndKnown()
    {
        // senior-cto-advisor R4, addition 2: order between sections is not a contract. The moved job's
        // occurrence ("Anställningar") stands before Utbildning in the document, but its new section is
        // placed after the section the segmenter made for Utbildning's intro.
        string[] educationIntro = ["Jag har studerat både teknik och ekonomi."];

        var saved = Saved(Gate(Section("Anställningar", Freelance, EntryOne),
            Section("Utbildning", educationIntro, Degree)));

        saved.Sections.Select(s => s.Heading).ShouldBe(["Utbildning", "Anställningar"]);
    }

    // PdfReaderAnswer refuses a negative offset, and the router holds on its own: a stored content is routed too.
    [Fact]
    public void Route_AnOffsetOutsideTheSection_PutsTheEntryAtTheNearestEnd()
    {
        ParsedExperience Job(string title, int offset) =>
            new(title, null, null, title + "\nFotograferade bröllop.", SectionHeading: Experience, RoutedEntriesBefore: offset);

        var content = new ParsedResumeContent(
            new ParsedContact(null, "testa@example.com", null, null),
            experience:
            [
                new ParsedExperience("Testledare", "Kund Ett AB", "2020 – 2023", "Testledare — Kund Ett AB\n2020 – 2023",
                    SectionHeading: Experience),
                Job("Frilansande fotograf", -1),
                Job("Frilansande skribent", int.MaxValue),
            ],
            sections: [new ParsedSection(Experience, [new ParsedSectionEntry(null, ["Ett urval."])])]);

        AutoPromoteEntryRouter.Route(content).Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines[0])
            .ShouldBe(["Frilansande fotograf", "Ett urval.", "Frilansande skribent"]);
    }

    [Fact]
    public void Route_AnOffsetPastTheSectionsEnd_IsDeclaredUnreachable_AndTheEntryIsAppendedNotLost()
    {
        // Declared unreachable (AutoPromoteEntryRouter.Place): the segmenter writes the offset and the
        // section in one pass, so the offset never passes the section's end. The only claim made here
        // is that, were the invariant to break, the entry would be appended rather than lost.
        var content = new ParsedResumeContent(
            new ParsedContact(null, "testa@example.com", null, null),
            experience:
            [
                new ParsedExperience("Testledare", "Kund Ett AB", "2020 – 2023", "Testledare — Kund Ett AB\n2020 – 2023",
                    SectionHeading: Experience),
                new ParsedExperience("Frilansande fotograf", null, null, "Frilansande fotograf\nFotograferade bröllop.",
                    SectionHeading: Experience, RoutedEntriesBefore: 5),
            ],
            sections: [new ParsedSection(Experience, [new ParsedSectionEntry(null, ["Ett urval."])])]);

        AutoPromoteEntryRouter.Route(content).Sections.ShouldHaveSingleItem().Entries.Select(e => e.Lines)
            .ShouldBe([["Ett urval."], ["Frilansande fotograf", "Fotograferade bröllop."]]);
    }

    // ── What the aggregate could not hold stays where it is ─────────────────────────────

    [Fact]
    public void Gate_AJobWithALineOverTheSectionCap_IsNotMoved_AndTheCvIsHeldBackOnItsOwnCode()
    {
        // Moved, the line would make the aggregate refuse the free section; held back on the job's own
        // code, the user is told what to fix (senior-cto-advisor R5).
        var (text, content) = Parse(Section(Experience, ["Frilansare", new string('a', 2_001)], EntryOne));

        content.Experience.Count.ShouldBe(2);
        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
        CodeOf(Evaluate(content, text)).ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Gate_AJobUnderAHeadingOverTheSectionHeadingCap_IsNotMoved_AndTheCvIsHeldBackOnItsOwnCode()
    {
        // A typed heading is matched on its normalised form, which collapses inner whitespace, while
        // the heading the user wrote keeps it: so a heading can be read as Experience and still be
        // longer than a section heading may be (measured 2026-12-01, senior-cto-advisor R5 (iii)).
        var heading = "Work" + new string(' ', ResumeSection.HeadingMaxLength) + "experience";
        var (text, content) = Parse(Section(heading, Freelance, EntryOne));

        content.Experience.ShouldAllBe(e => e.SectionHeading == heading);
        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
        CodeOf(Evaluate(content, text)).ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Gate_AnEntryStoredBeforeHeadingsWereCarried_IsNotMoved()
    {
        // The actor: an artifact the import stored before #2357, read back by the automatic save or the
        // hub's read path. Its entries have no "sectionHeading" key, so the production serializer gives
        // them none, and the engine never writes one for them. That the current writer never produces
        // this shape is pinned by TypedEntryCarrierTests.Segment_NoEntryTheCurrentWriterProduces_CarriesANullHeading.
        const string stored =
            """
            {
              "contact": { "fullName": null, "email": "testa@example.com", "phone": null, "location": null },
              "experience": [
                { "title": "Frilansande fotograf", "organization": null, "period": null,
                  "rawText": "Frilansande fotograf\nFotograferade bröllop och evenemang.", "description": null },
                { "title": "Testledare", "organization": "Kund Ett AB", "period": "2020 – 2023",
                  "rawText": "Testledare — Kund Ett AB\n2020 – 2023", "description": null }
              ]
            }
            """;
        var content = JsonSerializer.Deserialize<ParsedResumeContent>(stored, EncryptedFieldRegistry.ContentJsonOptions)!;

        AutoPromoteEntryRouter.Route(content).ShouldBeSameAs(content);
        CodeOf(Evaluate(content, "stored")).ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // ── The guard reads what was moved ──────────────────────────────────────────────────

    [Fact]
    public void Gate_APersonnummerOnlyInAMovedEntrysOwnLine_BlocksOnPersonnummerPresent()
    {
        // Declared unreachable today: the import scans the whole document with the guard's own profile
        // in the same pass, so a stored artifact with headings never holds a clean outcome for text the
        // scanner flags. Only a scanner widening landing after such an artifact was stored could produce
        // it; #665 (eec4c31f2) is the precedent for that class, and PersonnummerTextNormalizerTests
        // .Scan_DoubleSeparatorNoSpace_FalseNegativeDirectly_FlaggedAfterNormalize pins that today's
        // scanner flags the form used here. The only claim made is that the gate then holds the CV back:
        // the text is an education's own detail line in an artifact stored before an education had a
        // description (#2358), so only the moved entry carries it to the guard (senior-cto-advisor R10).
        var content = new ParsedResumeContent(
            new ParsedContact(null, "testa@example.com", null, null),
            experience: [new ParsedExperience("Testledare", "Kund Ett AB", "2020 – 2023",
                "Testledare — Kund Ett AB\n2020 – 2023", SectionHeading: Experience)],
            education:
            [
                new ParsedEducation("Exempeluniversitetet", "Civilingenjör", "2012 – 2017",
                    "Civilingenjör — Exempeluniversitetet\n2012 – 2017", SectionHeading: "Utbildning"),
                new ParsedEducation(null, "Kurs: Databaser 7,5 hp", null,
                    "Kurs: Databaser 7,5 hp\nReferens 811218--9876", SectionHeading: "Utbildning"),
            ]);

        Evaluate(content, "stored").ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().Reason
            .ShouldBe(AutoPromoteBlockReason.PersonnummerPresent);
    }
}
