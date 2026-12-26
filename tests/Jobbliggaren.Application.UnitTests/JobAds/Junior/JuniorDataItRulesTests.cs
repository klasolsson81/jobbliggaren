using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds.Junior;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Junior;

/// <summary>
/// #2278 — the shipped Data/IT rules, not the loader test's synthetic file: <c>text-seek-junior</c>. The title
/// carries no junior, senior or student word, the ad has no reading id and no experience mark, so only the text
/// decides. Every text is synthetic.
/// </summary>
public class JuniorDataItRulesTests
{
    private static readonly JuniorRuleSet Rules = JuniorRuleSetLoader.LoadDataIt();

    private static JuniorClassification Classify(string text) =>
        JuniorClassifier.Classify(Rules, new JuniorClassificationInput("80000000", "IT-tekniker", text, ExperienceRequired: null));

    [Theory]
    [InlineData("Vi söker en junior utvecklare till vårt team.")]
    [InlineData("We are looking for a junior developer.")]
    [InlineData("Du som är junior får en bred introduktion.")]
    [InlineData("Vi söker en junior utvecklare. Detta är inte en seniortjänst.")]
    [InlineData("Du behöver inte ha erfarenhet av vår bransch, vi söker en junior.")]
    public void Classify_ATextThatSeeksAJunior_IsShownByTextSeekJunior(string text)
    {
        Classify(text).ShouldBe(new JuniorClassification(JuniorVerdict.Junior, "text-seek-junior", Rules.Version));
    }

    [Theory]
    [InlineData("Detta är inte en junior tjänst.")]
    [InlineData("Detta är ingen juniortjänst.")]
    [InlineData("Vi söker inte en junior.")]
    [InlineData("Tjänsten passar inte någon junior; du som är junior kan söka vårt traineeprogram i stället.")]
    [InlineData("We are not looking for a junior.")]
    [InlineData("We aren't looking for a junior.")]
    [InlineData("We aren’t hiring a junior this time.")]
    [InlineData("We aren´t looking for a junior.")]
    public void Classify_ATextThatSaysThePostIsNotJunior_IsQueuedAndNeverShownByTextSeekJunior(string text)
    {
        // The word "junior" still makes the ad a candidate, so it reaches the queue instead of the list.
        Classify(text).ShouldBe(new JuniorClassification(JuniorVerdict.Unclear, "candidate-only", Rules.Version));
    }

    // #2486: what /junior says about its own list (publicjob.json, junior.about). Change that copy with these.

    [Fact]
    public void Classify_AnAdWhoseOnlySignalIsTheNoExperienceMark_IsNeverShownByARule()
    {
        // The passage says such an ad comes in only once it has been judged junior.
        JuniorClassifier.Classify(Rules, new JuniorClassificationInput("80000000", "IT-tekniker", "Du arbetar i vårt team.", ExperienceRequired: false))
            .ShouldBe(new JuniorClassification(JuniorVerdict.Unclear, "flag-no-experience", Rules.Version));
    }

    [Fact]
    public void TheAreasThePassageNames_AreGroupsOfTheFieldTheRulesAreFor()
    {
        var groups = TaxonomySnapshotLoader.Load().OccupationFields
            .Single(field => field.ConceptId == Rules.OccupationFieldConceptId)
            .OccupationGroups!
            .Select(group => group.Label)
            .ToList();

        // systemutveckling, test, support, drift, IT-säkerhet
        string[] named =
        [
            "Mjukvaru- och systemutvecklare m.fl.", "Systemtestare och testledare", "Supporttekniker, IT",
            "Drifttekniker, IT", "IT-säkerhetsspecialister",
        ];
        named.ShouldBeSubsetOf(groups);
    }
}
