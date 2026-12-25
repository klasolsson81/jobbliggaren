using System.Text.Json;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Security;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #815 — the parse artifact is persisted as an ENCRYPTED JSON shadow (Form B), so a row written
/// before <c>Sections</c> existed simply has no "sections" key. The expand half of expand/contract
/// (ADR 0095 D-D): the optional trailing constructor parameter takes its default and the property
/// lands as an empty list. No migration, no backfill — and no guessing about what those older
/// parses contained.
///
/// This test IS the contract. Make <c>Sections</c> a required member and it goes red, before a
/// deserialization failure reaches a real user's stored CV.
/// </summary>
public class ParsedResumeContentBackCompatTests
{
    // PRODUKTIONENS serializer, inte en lokal kopia. Ett back-compat-test som kallar sig
    // "kontraktet" måste köra samma JsonSerializerOptions som den krypterade shadow-kolumnen
    // faktiskt använder (EncryptedFieldRegistry.ContentJsonOptions) — annars pinnar det en
    // konfiguration ingen användares data någonsin rör.
    private static readonly JsonSerializerOptions Options =
        EncryptedFieldRegistry.ContentJsonOptions;

    [Fact]
    public void Deserialize_LegacyJsonWithoutSectionsKey_YieldsEmptyList_NotNull_NotThrow()
    {
        // Exactly the shape written before #815 — note: no "sections".
        const string legacy =
            """
            {
              "contact": { "fullName": "Anna Andersson", "email": "anna@example.com", "phone": null, "location": null },
              "profile": "Erfaren utvecklare.",
              "experience": [],
              "education": [],
              "skills": ["C#"],
              "languages": ["Svenska"]
            }
            """;

        var content = JsonSerializer.Deserialize<ParsedResumeContent>(legacy, Options);

        content.ShouldNotBeNull();
        content.Sections.ShouldNotBeNull();
        content.Sections.ShouldBeEmpty();
        // Och resten överlever oförändrat.
        content.Profile.ShouldBe("Erfaren utvecklare.");
        content.Skills.ShouldContain("C#");
    }

    [Fact]
    public void Roundtrip_WithSections_PreservesHeadingVerbatimAndEntryOrder()
    {
        var original = new ParsedResumeContent(
            new ParsedContact("Anna Andersson", null, null, null),
            sections:
            [
                new ParsedSection("PROJEKT",
                [
                    new ParsedSectionEntry("Betalplattform", ["Byggde en betaltjänst."]),
                    new ParsedSectionEntry(null, ["- Punkt utan titel"]),
                ]),
                new ParsedSection("Referenser",
                [
                    new ParsedSectionEntry(null, ["Lämnas på begäran."]),
                ]),
            ]);

        var json = JsonSerializer.Serialize(original, Options);
        var restored = JsonSerializer.Deserialize<ParsedResumeContent>(json, Options);

        restored.ShouldNotBeNull();
        restored.Sections.Count.ShouldBe(2);
        // Rubriken är användarens text — versaliseringen får inte normaliseras bort.
        restored.Sections[0].Heading.ShouldBe("PROJEKT");
        restored.Sections[1].Heading.ShouldBe("Referenser");
        restored.Sections[0].Entries[0].Title.ShouldBe("Betalplattform");
        restored.Sections[0].Entries[1].Title.ShouldBeNull();
    }

    // #2357: the entries' SectionHeading and RoutedEntriesBefore are the same expand half. An entry an
    // artifact stored before them has neither key; it lands with no heading and position 0, and the
    // automatic save therefore never moves it (senior-cto-advisor 2026-12-01, R2).
    [Fact]
    public void Deserialize_LegacyEntriesWithoutTheCarrierKeys_YieldNoHeadingAndPositionZero_NotThrow()
    {
        // Exactly the entry shape written before #2357: no "sectionHeading", no "routedEntriesBefore".
        const string legacy =
            """
            {
              "contact": { "fullName": null, "email": "anna@example.com", "phone": null, "location": null },
              "experience": [
                { "title": "Frilansare", "organization": null, "period": null, "rawText": "Frilansare", "description": null }
              ],
              "education": [
                { "institution": "KTH", "degree": null, "period": "2015-2020", "rawText": "KTH\n2015-2020" }
              ]
            }
            """;

        var content = JsonSerializer.Deserialize<ParsedResumeContent>(legacy, Options);

        content.ShouldNotBeNull();
        var experience = content.Experience.ShouldHaveSingleItem();
        experience.SectionHeading.ShouldBeNull();
        experience.RoutedEntriesBefore.ShouldBe(0);
        var education = content.Education.ShouldHaveSingleItem();
        education.SectionHeading.ShouldBeNull();
        education.RoutedEntriesBefore.ShouldBe(0);
        education.Description.ShouldBeNull();
    }

    [Fact]
    public void Roundtrip_TheCarrier_KeepsTheHeadingVerbatimAndThePosition()
    {
        var original = new ParsedResumeContent(
            new ParsedContact(null, "anna@example.com", null, null),
            experience: [new ParsedExperience("Testledare", null, "2020 – 2023", "Testledare\n2020 – 2023",
                SectionHeading: "ARBETSLIVSERFARENHET", RoutedEntriesBefore: 2)],
            education: [new ParsedEducation(null, "Kurs: Databaser 7,5 hp", null, "Kurs: Databaser 7,5 hp",
                SectionHeading: "Utbildning", RoutedEntriesBefore: 1, Description: "Fördjupning i relationsdatabaser.")]);

        var json = JsonSerializer.Serialize(original, Options);
        var restored = JsonSerializer.Deserialize<ParsedResumeContent>(json, Options);

        restored.ShouldNotBeNull();
        restored.Experience.ShouldHaveSingleItem().SectionHeading.ShouldBe("ARBETSLIVSERFARENHET");
        restored.Experience[0].RoutedEntriesBefore.ShouldBe(2);
        restored.Education.ShouldHaveSingleItem().SectionHeading.ShouldBe("Utbildning");
        restored.Education[0].RoutedEntriesBefore.ShouldBe(1);
        restored.Education[0].Description.ShouldBe("Fördjupning i relationsdatabaser.");
    }
}
