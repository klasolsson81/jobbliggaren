using Jobbliggaren.Application.Resumes.Queries.GetParsedResume;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Queries;

/// <summary>
/// Fas 4 STEG B / B1b — the ParsedResume → ParsedResumeDetailDto projection. Pure (no DbContext):
/// asserts the loosely-parsed content is mapped VERBATIM — raw Period strings preserved, nothing
/// synthesised (CLAUDE.md §5, DQ3-3a) — and the PII-safe summary fields project correctly. (The
/// handler path can't exercise this with InMemory because the encrypted Content shadow is null
/// after AsNoTracking re-materialization — see GetParsedResumeQueryHandlerTests.)
/// </summary>
public class GetParsedResumeMapperTests
{
    private static ParsedResume BuildRichArtifact()
    {
        var content = new ParsedResumeContent(
            new ParsedContact("Anna Andersson", "anna@example.com", "070-1234567", "Stockholm"),
            profile: "Erfaren backend-utvecklare.",
            experience:
            [
                new ParsedExperience("Backend-utvecklare", "Acme AB", "2021–2024", "Acme AB, 2021–2024"),
                new ParsedExperience("Konsult", "Beta AB", null, "Beta AB"),
            ],
            education: [new ParsedEducation("KTH", "Civilingenjör", "2015–2020", "KTH 2015–2020",
                Description: "Examensarbete om testautomation.")],
            skills: ["C#", "PostgreSQL"],
            languages: ["Svenska", "Engelska"]);

        var confidence = ParseConfidence.FromSections(
        [
            new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, ["e-post hittad"]),
            new SectionConfidence(ParsedSectionKind.Experience, SectionConfidenceLevel.Degraded, []),
        ]);

        var owner = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value.Id;
        return ParsedResume.Create(
            owner, "CV_Anna.pdf", "application/pdf", ResumeLanguage.Sv,
            content, "Anna Andersson\nLedde teamet.", confidence,
            PersonnummerScanOutcome.None,
            [
                new ProposedOccupation("q8wL_kdi_WaW", "Systemutvecklare", "Backend-utvecklare", 7),
                new ProposedOccupation("a1B2_c3D4_e5F", "Mjukvaruutvecklare", "Backend-utvecklare", null),
                // Stored before #2369: it rests on a role name without a trade, and is left out.
                new ProposedOccupation("Pz9M_srJ_Lc9", "Försäljnings- och marknadschefer", "Teamledare", 21),
                // Stored before #2365's rule: a religious office, left out.
                new ProposedOccupation("x9mo_1VH_Rps", "Chefer och ledare inom trossamfund", "Kyrkoherde", 4),
            ],
            FakeDateTimeProvider.Default).Value;
    }

    [Fact]
    public void ToDetailDto_MapsTopLevelAndSummary_Faithfully()
    {
        var artifact = BuildRichArtifact();

        var dto = artifact.ToDetailDto(blockReason: null, hasOriginal: false);

        dto.Id.ShouldBe(artifact.Id.Value);
        dto.Status.ShouldBe("PendingReview");
        dto.DetectedLanguage.ShouldBe(ResumeLanguage.Sv.Name);
        dto.SourceFileName.ShouldBe("CV_Anna.pdf");
        dto.Personnummer.Found.ShouldBeFalse();
        dto.Personnummer.Count.ShouldBe(0);
        dto.Confidence.Sections.Count.ShouldBe(2);
        dto.Confidence.Sections[0].Evidence.ShouldContain("e-post hittad");
        dto.OccupationProposals.Count.ShouldBe(2);
        dto.OccupationProposals[0].ConceptId.ShouldBe("q8wL_kdi_WaW");
        dto.OccupationProposals[0].Label.ShouldBe("Systemutvecklare");
        dto.OccupationProposals[0].MatchedOn.ShouldBe("Backend-utvecklare");
        dto.OccupationProposals[0].ApproximateYears.ShouldBe(7); // ADR 0079-amendment projection
        dto.OccupationProposals[1].ApproximateYears.ShouldBeNull(); // null branch on the detail path
    }

    [Fact]
    public void ToDetailDto_MapsContentVerbatim_PreservingRawPeriodStrings_AndNulls()
    {
        var artifact = BuildRichArtifact();

        var content = artifact.ToDetailDto(blockReason: null, hasOriginal: false).Content;

        content.Contact.FullName.ShouldBe("Anna Andersson");
        content.Contact.Email.ShouldBe("anna@example.com");
        content.Contact.Location.ShouldBe("Stockholm");
        content.Profile.ShouldBe("Erfaren backend-utvecklare.");

        content.Experiences.Count.ShouldBe(2);
        content.Experiences[0].Title.ShouldBe("Backend-utvecklare");
        content.Experiences[0].Organization.ShouldBe("Acme AB");
        content.Experiences[0].Period.ShouldBe("2021–2024"); // raw string, never a guessed date
        content.Experiences[0].RawText.ShouldBe("Acme AB, 2021–2024");
        content.Experiences[1].Period.ShouldBeNull(); // honest about what was not found

        content.Educations.Count.ShouldBe(1);
        content.Educations[0].Institution.ShouldBe("KTH");
        content.Educations[0].Degree.ShouldBe("Civilingenjör");
        content.Educations[0].Period.ShouldBe("2015–2020");
        content.Educations[0].Description.ShouldBe("Examensarbete om testautomation.");

        content.Skills.ShouldBe(["C#", "PostgreSQL"]);
        content.Languages.ShouldBe(["Svenska", "Engelska"]);
    }

    [Fact]
    public void ToDetailDto_DegradedContent_MapsHonestly_EmptyListsNotNull_RawTextSurvives()
    {
        // A degraded parse is first-class (OQ5): the projection stays honest about what was NOT
        // found (null structured fields, empty lists — never synthesised) while the verbatim
        // RawText still surfaces so the gap-fill form can show the user the source line.
        var content = new ParsedResumeContent(
            new ParsedContact(null, null, null, null),
            profile: null,
            experience: [new ParsedExperience(null, null, null, "Obekant rad ur CV:t")]);
        var confidence = ParseConfidence.Failed(ParseFallbackReason.ExtractionFailed);
        var owner = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value.Id;
        var artifact = ParsedResume.Create(
            owner, "scan.pdf", "application/pdf", ResumeLanguage.Sv,
            content, "Obekant rad ur CV:t", confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        var dto = artifact.ToDetailDto(blockReason: null, hasOriginal: false);

        dto.Content.Profile.ShouldBeNull();
        dto.Content.Contact.FullName.ShouldBeNull();
        dto.Content.Skills.ShouldBeEmpty();
        dto.Content.Languages.ShouldBeEmpty();
        dto.Content.Educations.ShouldBeEmpty();
        dto.Content.Experiences.Count.ShouldBe(1);
        dto.Content.Experiences[0].Title.ShouldBeNull();
        dto.Content.Experiences[0].Period.ShouldBeNull();
        dto.Content.Experiences[0].RawText.ShouldBe("Obekant rad ur CV:t");
        dto.OccupationProposals.ShouldBeEmpty();
        dto.Confidence.Overall.ShouldBe(OverallConfidenceLevel.Failed.ToString());
        dto.Confidence.RequiresManualReview.ShouldBeTrue();
    }

    // ===============================================================
    // #844 / ADR 0109 (5c-b) — the unclassified preamble carrier reaches the DTO, verbatim and
    // pnr-redacted at the mapper egress (parity with GetResumeAtsText). The engine describes; the
    // user classifies — the field is shown back, never graded, never synthesised.
    // ===============================================================

    /// <summary>The established Luhn-valid synthetic vector (parity PersonnummerRedactorTests).</summary>
    private const string Personnummer = "811218-9876";
    private const string PersonnummerMask = "******-****";

    private static ParsedResume BuildArtifactWithPreamble(
        string? preamble, PersonnummerScanOutcome? scan = null)
    {
        var content = new ParsedResumeContent(
            new ParsedContact("Anna Andersson", null, null, null),
            profile: null,
            preamble: preamble);
        var confidence = ParseConfidence.Failed(ParseFallbackReason.NoSectionsDetected);
        var owner = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value.Id;
        return ParsedResume.Create(
            owner, "cv.pdf", "application/pdf", ResumeLanguage.Sv,
            content, "Anna Andersson", confidence, scan ?? PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
    }

    [Fact]
    public void ToDetailDto_FlaggedParse_SuppressesPreambleEntirely_NotJustRedacts()
    {
        // #844 Domain binding (PreambleResidue): NEVER surface a preamble from a flagged parse.
        // Suppression is the primary guard, not redaction — the residue can carry a personnummer
        // the egress re-scan (over the reconstructed carrier) would miss. A flagged parse whose
        // preamble itself carries a pnr ⇒ the whole field is null, not a masked string.
        var flagged = PersonnummerScanOutcome.FromMatches(
            PersonnummerScanner.Scan($"Pnr {Personnummer} i CV."));
        var preamble = $"Anna Andersson {Personnummer}\nErfaren sjuksköterska.";

        var dto = BuildArtifactWithPreamble(preamble, flagged).ToDetailDto(blockReason: null, hasOriginal: false);

        dto.Content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void ToDetailDto_MapsPreamble_Verbatim_PreservingLineBreaks_WhenNoPersonnummer()
    {
        // Multi-line un-headed prose that no contact extractor claimed — surfaced exactly as the
        // user wrote it (newlines intact), so the neutral affordance can show it back unaltered.
        const string preamble = "Erfaren undersköterska med tio år i yrket.\nSöker nya utmaningar.";

        var dto = BuildArtifactWithPreamble(preamble).ToDetailDto(blockReason: null, hasOriginal: false);

        dto.Content.Preamble.ShouldBe(preamble);
    }

    [Fact]
    public void ToDetailDto_RedactsPersonnummerInPreamble_AtEgress()
    {
        // The residue can hold anything above the first heading, including a personnummer the user
        // typed there. It is the ONLY content field rendered inline on the review, so it egresses
        // pnr-redacted — the raw value never crosses the wire (CLAUDE.md §5, highest-priority guard).
        var preamble = $"Anna Andersson\nPersonnummer {Personnummer}\nErfaren sjuksköterska.";

        var mapped = BuildArtifactWithPreamble(preamble).ToDetailDto(blockReason: null, hasOriginal: false).Content.Preamble;

        mapped.ShouldNotBeNull();
        mapped.ShouldNotContain(Personnummer);
        mapped.ShouldNotContain("8112189876"); // separator-free raw digits
        mapped.ShouldContain(PersonnummerMask);
        mapped.ShouldContain("Erfaren sjuksköterska."); // surrounding prose preserved
        mapped.ShouldStartWith("Anna Andersson");
    }

    [Fact]
    public void ToDetailDto_NullPreamble_ProjectsNull_NotEmptyString()
    {
        // null = the preamble was fully accounted for (the common case). The mapper must preserve
        // null and NOT collapse it to "" via the redactor — the affordance keys its absence on null.
        var dto = BuildArtifactWithPreamble(null).ToDetailDto(blockReason: null, hasOriginal: false);

        dto.Content.Preamble.ShouldBeNull();
    }
}
