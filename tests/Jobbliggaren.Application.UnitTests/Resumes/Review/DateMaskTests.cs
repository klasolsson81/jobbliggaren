using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Jobbliggaren.Infrastructure.Resumes.Review.Rules;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// The date mask behind A1/A6/A8/A9's measurable-digit test: a whole lone date is masked (#2355), a
/// 19xx/20xx number that reads as a quantity is not (#2095), and when a number can be either it stays
/// masked (#487). The residual theories pin what the rule knowingly gets wrong today.
/// </summary>
public class DateMaskTests
{
    [Theory]
    // #2355's own rows.
    [InlineData("Befordrad till teamledare 03/2021")]
    [InlineData("Befordrad till teamledare 2021-03")]
    [InlineData("2021-03")]
    [InlineData("Ledde projektet 2019 – jan 2021 – 04/2022 tillsammans med teamet")]
    // Month and year.
    [InlineData("Befordrad 3/2021")]
    [InlineData("Befordrad 03-2021")]
    [InlineData("Befordrad 03.2021")]
    [InlineData("Befordrad 2021/03")]
    [InlineData("Befordrad 2021.03")]
    [InlineData("Befordrad (03/2021)")]
    [InlineData("Befordrad i mars 2021")]
    [InlineData("Befordrad i mars -21")]
    [InlineData("Befordrad i mars '21")]
    [InlineData("Befordrad i mars 21.")]
    [InlineData("Befordrad dec. 2021")]
    // Day, month and year.
    [InlineData("Lanserade 2021-03-15")]
    [InlineData("Lanserade 2021/03/15")]
    [InlineData("Lanserade 2021.03.15")]
    [InlineData("Lanserade 20210315")]
    [InlineData("Lanserade 21-03-15")]
    [InlineData("Lanserade 15.03.21")]
    [InlineData("Lanserade 15.3.2021")]
    [InlineData("Lanserade 15-03-2021")]
    [InlineData("Lanserade 15/3/2021")]
    [InlineData("Lanserade 15/3 2021")]
    [InlineData("Lanserade 15/3-21")]
    [InlineData("Lanserade den 15/3")]
    [InlineData("Lanserade 15 mars 2021")]
    [InlineData("Lanserade den 15:e mars 2021")]
    [InlineData("Lanserade 15 mars")]
    [InlineData("Mässa 13–15 mars 2021")]
    [InlineData("Launched March 15, 2021")]
    [InlineData("Launched March 15th")]
    [InlineData("Launched on the 15th of March 2021")]
    [InlineData("Launched 3/15/2021")]
    // Quarters, terms, weeks, seasons, financial and academic years, decades.
    [InlineData("Nådde målet Q3 2021")]
    [InlineData("Nådde målet Q3-2021")]
    [InlineData("Nådde målet 2021 Q3")]
    [InlineData("Nådde målet i Q3")]
    [InlineData("Nådde målet Q1–Q3 2021")]
    [InlineData("Nådde målet kvartal 3 2021")]
    [InlineData("Nådde målet H1 2021")]
    [InlineData("Nådde målet FY21")]
    [InlineData("Undervisade HT21")]
    [InlineData("Undervisade vt 2021")]
    [InlineData("Flyttade vecka 12 2021")]
    [InlineData("Flyttade hösten -21")]
    [InlineData("Undervisade läsåret 2019/20")]
    [InlineData("Undervisade läsåret 2019-20")]
    [InlineData("Utvecklade system på 90-talet")]
    [InlineData("Built systems in the 1990s")]
    public void ALoneDate_IsMaskedWhole(string text) =>
        ReviewText.ContainsMeasurableDigit(text).ShouldBeFalse($"[{DatePatterns.StripDates(text)}]");

    [Theory]
    // #2095's own rows (1500 lies outside the year band and always counted).
    [InlineData("Ökade kundbasen till 2000 kunder")]
    [InlineData("Hanterade 1500 ärenden")]
    // Signal 1: money and percentages.
    [InlineData("Sänkte kostnaden med 2019 kr")]
    [InlineData("Sänkte kostnaden med 1950 SEK")]
    [InlineData("Sänkte kostnaden med 2000:-")]
    [InlineData("Saved $2000")]
    [InlineData("Growth of 2000 %")]
    // Signal 2: a unit, a rate, or a limit word.
    [InlineData("Fakturerade 2019 timmar")]
    [InlineData("Levererade 2050 st")]
    [InlineData("Hanterade 2019 ärenden per år")]
    [InlineData("2000 ärenden per månad")]
    [InlineData("Handled 1950 calls a week")]
    [InlineData("Ansvarade för drygt 2019 kunder")]
    [InlineData("Fler än 2050 besök")]
    [InlineData("Served up to 1950 customers")]
    [InlineData("Portfölj med 2019+ kunder")]
    // Signal 3: a round number between an ordinary word and a counted noun.
    [InlineData("Hanterade 2000 ärenden")]
    [InlineData("Hanterade 2000 kundsamtal")]
    [InlineData("Utbildade 1950 medarbetare")]
    [InlineData("Ökade från 1500 till 2000 kunder")]
    [InlineData("Över 2000 kunder i portföljen")]
    [InlineData("Support till ca. 2000 anställda")]
    [InlineData("Värvade 2000 nya kunder")]
    [InlineData("Supported 2000 active users")]
    [InlineData("- Hanterade 2000 ärenden")]
    // A quantity beside a date, and digits that are no date at all.
    [InlineData("Ökade från 03/2021 kundbasen med 12 procent")]
    [InlineData("Hanterade 5000 kunder")]
    [InlineData("Ansvarade för 15 marknader")]
    [InlineData("Ledde 3 jul-kampanjer")]
    [InlineData("Rekryterade i mars 21 säljare")]
    [InlineData("Ledde ett 20-tal konsulter")]
    [InlineData("Bolag med 10-2000 anställda")]
    [InlineData("Support 24/7")]
    [InlineData("Betyg 4/5")]
    public void AQuantity_SurvivesTheMask(string text) =>
        ReviewText.ContainsMeasurableDigit(text).ShouldBeTrue($"[{DatePatterns.StripDates(text)}]");

    [Theory]
    // A clause-initial year and its verb, whose present tense ends like a plural.
    [InlineData("2019 lanserade vi tjänsten")]
    [InlineData("2000 lanserade vi tjänsten")]
    [InlineData("2019 ansvarar jag för budgeten")]
    [InlineData("2000 säljare, därefter chef")]
    [InlineData("Ansvarade för 2020 års budget")]
    [InlineData("Ansvarade för 2000 års budget")]
    // A word that introduces a year.
    [InlineData("Under 2000 kampanjer mot nya kunder")]
    [InlineData("Sedan 2019 ansvarar jag för budgeten")]
    [InlineData("Hanterade sedan 2019 ärenden varje vecka")]
    [InlineData("Fakturerade under 2019 timmar i projektet")]
    [InlineData("Från 1995 till 2000 säljare")]
    [InlineData("Arbetade fram till 2000 projektledare")]
    [InlineData("In 2019 customers were moved")]
    // Year before a noun that is not a count.
    [InlineData("Genomförde 2018 utbildningar för personalen")]
    [InlineData("Ledde 2019 omorganisationen")]
    [InlineData("Ledde 2000 omorganisationen")]
    [InlineData("Presented the 2019 results")]
    [InlineData("Arbetade till 2000 och därefter som chef")]
    [InlineData("Kontoret som 2000 byggdes om")]
    [InlineData("Administrerade Windows 2000 servrar")]
    [InlineData("Migrerade 1998-systemet")]
    [InlineData("Systemet från 2000-talet")]
    [InlineData("Vann priset 2019")]
    public void ANumberThatCanBeAYear_StaysMasked(string text) =>
        ReviewText.ContainsMeasurableDigit(text).ShouldBeFalse($"[{DatePatterns.StripDates(text)}]");

    [Theory]
    // No signal separates these from a year, so #487 wins and a real count is lost.
    [InlineData("Ökade kundbasen till 2019 kunder")]
    [InlineData("2000 kunder i portföljen")]
    [InlineData("Support, 2000 ärenden")]
    [InlineData("Levererade till 50 butiker och i 2000 hushåll", true)]
    [InlineData("Levererade i 2000 hushåll")]
    [InlineData("I mars 2000 nya kunder")]
    // The row grammar reads any NNNN – NNNN as a range (ADR 0136).
    [InlineData("Hanterade 1500 – 2000 ärenden")]
    public void Residual_AQuantityThatIsStillMasked(string text, bool expected = false) =>
        ReviewText.ContainsMeasurableDigit(text).ShouldBe(expected);

    [Theory]
    // Without a year or a mark these are as likely a fraction, a count or a number.
    [InlineData("Lanserade 15/3")]
    [InlineData("Flyttade vecka 12")]
    [InlineData("Lanserade mars 21 i Lund")]
    [InlineData("Undervisade läsåret 19/20")]
    [InlineData("Lanserade 210315")]
    [InlineData("Lanserade 202103")]
    [InlineData("Lanserade den 13 och 15 mars")]
    [InlineData("Mötet började 14:32")]
    // A round year directly before a role that is spelled the same in the plural.
    [InlineData("Examen 2000 lärare")]
    public void Residual_ADateThatStillCounts(string text) =>
        ReviewText.ContainsMeasurableDigit(text).ShouldBeTrue();

    [Theory]
    [InlineData("Befordrad till teamledare 03/2021", CriterionVerdict.Fail)]
    [InlineData("Befordrad till teamledare 2021-03", CriterionVerdict.Fail)]
    [InlineData("Befordrad till teamledare 15 mars 2021", CriterionVerdict.Fail)]
    [InlineData("2019 lanserade vi tjänsten", CriterionVerdict.Fail)]
    [InlineData("Ansvarade för 2020 års budget", CriterionVerdict.Fail)]
    [InlineData("Ökade kundbasen till 2000 kunder", CriterionVerdict.Pass)]
    public async Task ReviewAsync_ReadsTheBulletThroughTheMask_InA1AndA6(string bullet, CriterionVerdict expected)
    {
        var result = await ReviewAsync(Resume(experience: [Experience(bullets: [bullet])]));

        VerdictOf(result, "A1").ShouldBe(expected);
        VerdictOf(result, "A6").ShouldBe(expected);
    }

    [Theory]
    [InlineData("Social, noggrann 03/2021", CriterionVerdict.Fail)]
    // A9 splits on ".", so the date has to be masked before the split.
    [InlineData("Social, noggrann 15.3.2021", CriterionVerdict.Fail)]
    [InlineData("Social, noggrann med 2000 kunder", CriterionVerdict.Pass)]
    public async Task ReviewAsync_ReadsTheProfileThroughTheMask_InA9(string profile, CriterionVerdict expected) =>
        VerdictOf(await ReviewAsync(Resume(profile: profile)), "A9").ShouldBe(expected);

    [Theory]
    [InlineData("Social, noggrann 03/2021", CriterionVerdict.Fail)]
    [InlineData("Social, noggrann, 2000 kr", CriterionVerdict.Pass)]
    public async Task ReviewAsync_ReadsTheProfileThroughTheMask_InA8(string profile, CriterionVerdict expected) =>
        VerdictOf(await ReviewAsync(Resume(profile: profile)), "A8").ShouldBe(expected);

    [Fact]
    public void HasMeasurableExampleNear_DoesNotJoinSentencesAcrossALineBreak() =>
        ReviewText.HasMeasurableExampleNear("Noggrann sedan 2019\n– 2021 med 40 kunder", "Noggrann")
            .ShouldBeFalse();

    [Theory]
    // CV text is user input, so the patterns must stay linear on long runs of what they repeat.
    [InlineData("mars ", ' ')]
    [InlineData("2000 ", 'a')]
    [InlineData("Q3 2000", ' ')]
    [InlineData("över 2000 ", 'd')]
    public void StripDates_StaysFast_OnALongRun(string start, char repeated)
    {
        var text = start + new string(repeated, 100_000) + "!";
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        DatePatterns.StripDates(text);

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    private static Task<CvReviewResult> ReviewAsync(Jobbliggaren.Domain.Resumes.Parsing.ParsedResume resume) =>
        new CvReviewEngine(RealRubricProvider(), RealClicheLexicon(), RealVerbMapper(), Analyzer(),
                AllCorrectSpellChecker(), RealAllowlist(), RealCvConventionsProvider(), RealParsingLexicon())
            .ReviewAsync(CvReviewContext.FromParsed(resume), RenderProfile.Ats,
                TestContext.Current.CancellationToken).AsTask();
}
