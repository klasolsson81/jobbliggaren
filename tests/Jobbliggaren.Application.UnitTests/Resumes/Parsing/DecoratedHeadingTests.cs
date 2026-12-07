using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2365 PR 2 (ADR 0195 D9, senior-cto-advisor 2026-12-06): a Skills or Languages heading written with
// a list mark or a number in front of it, a listed qualifier in a parenthesis after it, letter spacing,
// or as two headings of one kind joined by a slash. Every fixture is synthetic.
public class DecoratedHeadingTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private const string JobOne = "Testledare — Kund Ett AB 2020 – 2023";

    private const ParsedSectionKind Profile = ParsedSectionKind.Profile;
    private const ParsedSectionKind Skills = ParsedSectionKind.Skills;
    private const ParsedSectionKind Languages = ParsedSectionKind.Languages;

    private static readonly string[] Contact = ["Testa Testsson", "testa.testsson@example.com", ""];

    private static HeadingReading Detect(params string[] lines) => CvHeadingDetector.Detect(lines, Lexicon);

    private static string Cv(params string[] lines) => string.Join('\n', Contact.Concat(lines));

    // ── The forms that are read ─────────────────────────────────────────────────────────────

    // Matched is the lexicon key, the evidence that reaches the unencrypted parse_confidence column;
    // Heading is the line as it was written.
    [Theory]
    [InlineData("● KOMPETENSER", "kompetenser", "● KOMPETENSER")]
    [InlineData("- Kompetenser", "kompetenser", "- Kompetenser")]
    [InlineData("3. Kompetenser", "kompetenser", "3. Kompetenser")]
    [InlineData("Kompetenser (urval)", "kompetenser", "Kompetenser (urval)")]
    [InlineData("Kompetenser (Urval):", "kompetenser", "Kompetenser (Urval)")]
    [InlineData("K O M P E T E N S E R", "kompetenser", "K O M P E T E N S E R")]
    [InlineData("T E K N I S K A   K O M P E T E N S E R", "tekniska kompetenser", "T E K N I S K A   K O M P E T E N S E R")]
    [InlineData("KOMPETENSER / SKILLS", "kompetenser", "KOMPETENSER / SKILLS")]
    [InlineData("Kompetenser/Skills", "kompetenser", "Kompetenser/Skills")]
    [InlineData("● IT-kunskaper (urval)", "it-kunskaper", "● IT-kunskaper (urval)")]
    public void Detect_DecoratedSkillsHeading_IsTheSkillsHeading(string line, string matched, string heading)
    {
        var reading = Detect("Profil", "Trivs i team", line, "C#", "SQL");

        reading.Headings.Select(h => h.Kind).ShouldBe([Profile, Skills]);
        var decorated = reading.Headings[1];
        decorated.Line.ShouldBe(2);
        decorated.Matched.ShouldBe(matched);
        decorated.Heading.ShouldBe(heading);
        decorated.FreeId.ShouldBeNull();
        decorated.InlineContent.ShouldBeNull();
    }

    [Theory]
    [InlineData("2) Språk", "språk")]
    [InlineData("SPRÅK / LANGUAGES", "språk")]
    [InlineData("• Språkkunskaper", "språkkunskaper")]
    public void Detect_DecoratedLanguagesHeading_IsTheLanguagesHeading(string line, string matched)
    {
        var reading = Detect("Profil", "Trivs i team", line, "Svenska", "Engelska");

        reading.Headings.Select(h => h.Kind).ShouldBe([Profile, Languages]);
        reading.Headings[1].Matched.ShouldBe(matched);
    }

    // Two decorations at once, a number of two digits, a heading of two words under a decoration, and
    // a word gap of exactly two spaces.
    [Theory]
    [InlineData("3. K O M P E T E N S E R", "kompetenser")]
    [InlineData("● K O M P E T E N S E R", "kompetenser")]
    [InlineData("K O M P E T E N S E R (urval)", "kompetenser")]
    [InlineData("KOMPETENSER / SKILLS (urval)", "kompetenser")]
    [InlineData("10. Kompetenser", "kompetenser")]
    [InlineData("1) Kompetenser", "kompetenser")]
    [InlineData("● Tekniska kompetenser", "tekniska kompetenser")]
    [InlineData("Tekniska kompetenser (urval)", "tekniska kompetenser")]
    [InlineData("T E K N I S K A  K O M P E T E N S E R", "tekniska kompetenser")]
    [InlineData("K O M P E T E N S E R", "kompetenser")]
    [InlineData("K\tO\tM\tP\tE\tT\tE\tN\tS\tE\tR", "kompetenser")]
    public void Detect_DecoratedSkillsHeadingAtTheEdgeOfItsForm_IsTheSkillsHeading(string line, string matched)
    {
        var reading = Detect("Profil", "Trivs i team", line, "C#", "SQL");

        reading.Headings.Select(h => h.Kind).ShouldBe([Profile, Skills]);
        reading.Headings[1].Matched.ShouldBe(matched);
    }

    [Fact]
    public void EveryListSynonym_WithAMarkANumberOrTheQualifier_IsReadAsItsKind()
    {
        foreach (var (synonym, kind) in Lexicon.HeadingMap.Where(pair => pair.Value is Skills or Languages))
        {
            foreach (var form in new[] { $"● {synonym}", $"- {synonym}", $"3. {synonym}", $"12) {synonym}", $"{synonym} (urval)" })
                CvHeadingDetector.KindOfHeadingLine(form, Lexicon).ShouldBe(kind, form);
        }
    }

    // A decorated heading on the document's first or last line has a neighbour on one side only.
    [Fact]
    public void Detect_DecoratedHeadingOnTheFirstLine_IsTheHeading() =>
        Detect("● KOMPETENSER", "C#", "SQL").Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Skills)]);

    [Fact]
    public void Detect_DecoratedHeadingOnTheLastLine_IsTheHeading() =>
        Detect("Profil", "Trivs i team", "● KOMPETENSER").Headings.Select(h => (h.Line, h.Kind))
            .ShouldBe([(0, Profile), (2, Skills)]);

    [Fact]
    public void Segment_DecoratedSkillsHeading_ReadsTheSkillsAndKeepsTheLineOutOfTheEvidence()
    {
        var result = _sut.Segment(Cv("Profil", "Trivs i team", "● KOMPETENSER", "C#", "SQL"));

        result.Content.Skills.ShouldBe(["C#", "SQL"]);
        var skills = result.Confidence.Sections.Single(s => s.Kind == Skills);
        skills.Level.ShouldBe(SectionConfidenceLevel.Confident);
        skills.Evidence.ShouldContain("heading 'kompetenser' matched");
        skills.Evidence.ShouldAllBe(evidence => !evidence.Contains('●'));
    }

    // ── The forms that are not read ─────────────────────────────────────────────────────────

    [Theory]
    // Two headings of different kinds, and a heading beside a word that is none.
    [InlineData("Kompetenser / Språk")]
    [InlineData("Kompetenser / C#")]
    [InlineData("Kompetenser / Skills / Tools")]
    // Decorations are read on Skills and Languages only: not on Experience or Profile, and never on a
    // free heading (#815).
    [InlineData("• ARBETSLIVSERFARENHET")]
    [InlineData("● PROFIL")]
    [InlineData("PROJEKT (URVAL)")]
    [InlineData("3. Referenser")]
    // A decorated inline form and a mark with no space after it are out of scope.
    [InlineData("• Kompetenser: C#")]
    [InlineData("•Kompetenser")]
    // Letter spacing closes to a word that is no list heading.
    [InlineData("C V")]
    [InlineData("S Q L")]
    // dotnet-architect V1: a spaced line holding a mark that is no letter stays an entry header.
    [InlineData("I T - K U N S K A P E R")]
    // The parenthesis is a decoration only when it holds one listed qualifier.
    [InlineData("Språk (engelska)")]
    [InlineData("Språk (svenska och engelska)")]
    [InlineData("Kompetenser (10 år)")]
    [InlineData("Kompetenser ()")]
    [InlineData("Kompetenser (urval) (urval)")]
    // A number is one or two digits.
    [InlineData("2019. Kompetenser")]
    [InlineData("123. Kompetenser")]
    // A number holds a digit and is followed by white space.
    [InlineData(". Kompetenser")]
    [InlineData(") Kompetenser")]
    [InlineData("3.Kompetenser")]
    [InlineData("3)Kompetenser")]
    // A number or a mark alone on its line.
    [InlineData("3)")]
    [InlineData("12)")]
    [InlineData("●")]
    // A parenthesis that is not closed, and one that is not last on the line.
    [InlineData("Kompetenser (urval]")]
    [InlineData("Kompetenser (urval) / Skills")]
    // Letter spacing and a slash together.
    [InlineData("K O M P E T E N S E R / S K I L L S")]
    [InlineData("K O M P E T E N S E R / Skills")]
    public void Detect_LineThatOnlyLooksLikeADecoratedListHeading_IsNoHeading(string line) =>
        Detect("Profil", "Trivs i team", line, "C#", "SQL").Headings.ShouldHaveSingleItem().Kind.ShouldBe(Profile);

    // Measured before the change (2026-12-06): the line is a skill item. Its word is the content.
    [Fact]
    public void Segment_LanguageNamedInAParenthesisInsideASkillsList_StaysASkill() =>
        _sut.Segment(Cv("Erfarenhet", JobOne, "", "KOMPETENSER", "C#", "Språk (engelska)", "SQL"))
            .Content.Skills.ShouldBe(["C#", "Språk (engelska)", "SQL"]);

    // ── The list-item guard ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("• Språk", "• Kommunikation", "• Ledarskap")]
    [InlineData("• Kommunikation", "• Språk", "• Ledarskap")]
    [InlineData("• Kommunikation", "• Ledarskap", "• Språk")]
    [InlineData("1. Språk", "2. Kommunikation", "3. Ledarskap")]
    [InlineData("1. Kommunikation", "2. Språk", "3. Ledarskap")]
    [InlineData("1) Kommunikation", "2) Ledarskap", "3) Språk")]
    [InlineData("Kommunikation (urval)", "Språk (urval)", "Ledarskap (urval)")]
    public void Detect_DecoratedHeadingWordAmongItemsWrittenTheSameWay_IsAnItem(string first, string second, string third) =>
        Detect("KOMPETENSER", first, second, third).Headings.ShouldHaveSingleItem().Kind.ShouldBe(Skills);

    [Fact]
    public void Segment_HeadingWordAsOneBulletOfASkillsList_StaysASkill() =>
        _sut.Segment(Cv("KOMPETENSER", "• Kommunikation", "• Språk", "• Ledarskap"))
            .Content.Skills.ShouldBe(["Kommunikation", "Språk", "Ledarskap"]);

    // The neighbour is read across blank lines: it is the nearest line that holds text.
    [Fact]
    public void Detect_DecoratedHeadingWordWithABlankLineBeforeTheItemWrittenTheSameWay_IsAnItem() =>
        Detect("KOMPETENSER", "• Kommunikation", "", "• Språk").Headings.ShouldHaveSingleItem().Kind.ShouldBe(Skills);

    [Fact]
    public void Detect_DecoratedHeadingWordWithABlankLineAfterItBeforeTheItemWrittenTheSameWay_IsAnItem() =>
        Detect("KOMPETENSER", "• Språk", "", "• Kommunikation").Headings.ShouldHaveSingleItem().Kind.ShouldBe(Skills);

    [Theory]
    [InlineData("C#", "SQL")]
    [InlineData("• C#", "• SQL")]
    [InlineData("- C#", "- SQL")]
    [InlineData("1. C#", "2. SQL")]
    [InlineData("C# (5 år)", "SQL (3 år)")]
    public void Detect_DecoratedHeadingAboveItemsWrittenAnotherWay_IsTheHeading(string first, string second) =>
        Detect("Profil", "Trivs i team", "● KOMPETENSER", first, second).Headings.Select(h => h.Kind).ShouldBe([Profile, Skills]);

    [Fact]
    public void Detect_QualifiedHeadingAboveItemsWithAParenthesisOfTheirOwn_IsTheHeading() =>
        Detect("Profil", "Trivs i team", "Kompetenser (urval)", "C# (5 år)", "SQL (3 år)")
            .Headings.Select(h => h.Kind).ShouldBe([Profile, Skills]);

    // A neighbour's parenthesis is written the same way only when its one word is a listed qualifier.
    [Theory]
    [InlineData("Kompetenser (urval)", "C# (avancerad)", "SQL (grundläggande)", ParsedSectionKind.Skills)]
    [InlineData("Språk (urval)", "Engelska (flytande)", "Svenska (modersmål)", ParsedSectionKind.Languages)]
    public void Detect_QualifiedHeadingAboveItemsWithAOneWordParenthesis_IsTheHeading(
        string line, string first, string second, ParsedSectionKind kind) =>
        Detect("Profil", "Trivs i team", line, first, second).Headings.Select(h => h.Kind).ShouldBe([Profile, kind]);

    // Accepted and known (senior-cto-advisor 2026-12-06): the guard reads the line above as well, so a
    // marked heading directly under a job's last bullet with the same mark stays in the job.
    [Theory]
    [InlineData("● Byggde en testrigg", "● KOMPETENSER", "C#")]
    [InlineData("C#", "● KOMPETENSER", "● SQL")]
    public void Detect_MarkedHeadingBesideALineWithTheSameMark_IsNoHeading_AcceptedAndKnown(string above, string line, string below) =>
        Detect("Erfarenhet", JobOne, above, line, below)
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);

    // The guard and the qualifier list reach decorated lines only: a plain synonym between two marked
    // lines is the heading it is today.
    [Fact]
    public void Detect_PlainHeadingBetweenMarkedLines_IsTheHeadingAsBefore() =>
        Detect("Profil", "• Trivs i team", "Kompetenser", "• C#").Headings.Select(h => h.Kind).ShouldBe([Profile, Skills]);

    // ── The same kind for a reader of one line ──────────────────────────────────────────────

    [Theory]
    [InlineData("● KOMPETENSER", Skills)]
    [InlineData("Kompetenser (urval)", Skills)]
    [InlineData("3. Språk", Languages)]
    [InlineData("K O M P E T E N S E R", Skills)]
    public void KindOfHeadingLine_OnADecoratedListHeading_IsTheKindDetectReads(string line, ParsedSectionKind kind) =>
        CvHeadingDetector.KindOfHeadingLine(line, Lexicon).ShouldBe(kind);

    [Theory]
    [InlineData("Språk (engelska)")]
    [InlineData("• ARBETSLIVSERFARENHET")]
    [InlineData("PROJEKT (URVAL)")]
    public void KindOfHeadingLine_OnALineThatIsNoDecoratedListHeading_IsNoKind(string line) =>
        CvHeadingDetector.KindOfHeadingLine(line, Lexicon).ShouldBeNull();

    // Accepted and known (ADR 0195): a reader of one line has no neighbours, so the list-item guard is
    // not asked there. The same line among items written the same way is an item to Detect.
    [Fact]
    public void KindOfHeadingLine_OnAHeadingWordWrittenAsAListItem_IsItsKind_AcceptedAndKnown()
    {
        CvHeadingDetector.KindOfHeadingLine("• Språk", Lexicon).ShouldBe(Languages);

        Detect("KOMPETENSER", "• Kommunikation", "• Språk", "• Ledarskap").Headings.ShouldHaveSingleItem().Kind.ShouldBe(Skills);
    }

    // ── dotnet-architect V1: a decorated heading is never an entry's header line ─────────────

    // An entry reading that looks past a date line reads only a complete header below it. A decorated
    // heading is never one, so a block cut at it loses no entry.
    [Fact]
    public void EveryDecoratedFormOfEveryListSynonym_IsNeverACompleteEntryHeader()
    {
        var synonyms = Lexicon.HeadingMap
            .Where(pair => pair.Value is Skills or Languages)
            .Select(pair => pair.Key)
            .ToList();
        var read = 0;

        foreach (var synonym in synonyms)
        {
            string[] forms =
            [
                $"● {synonym}", $"- {synonym}", $"3. {synonym}", $"12) {synonym}", $"{synonym} (urval)",
                string.Join(' ', synonym.Replace(" ", "  ", StringComparison.Ordinal).ToCharArray()),
                $"{synonym} / {synonym}", $"● {synonym} / {synonym} (urval):",
            ];

            foreach (var form in forms)
            {
                if (CvHeadingDetector.KindOfHeadingLine(form, Lexicon) is null)
                    continue;

                read++;
                (CvLineShapes.IsMarkerLed(form)
                        || form.Contains(':', StringComparison.Ordinal)
                        || !CvLineShapes.TryReadHeaderFields(form, out _, out _, out _))
                    .ShouldBeTrue($"'{form}' reads as a decorated heading and as an entry header");
            }
        }

        read.ShouldBeGreaterThan(synonyms.Count * 5, "too few of the generated forms were read as decorated headings");
    }
}
