using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Infrastructure.KnowledgeBank;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.KnowledgeBank;

/// <summary>
/// The rubric's <c>exemptTerms</c> (#2466): the terms a criterion's rule leaves out of its count.
/// Only C6 carries one, the acronyms every reader knows. The shipped list is pinned word for word,
/// because every change to it changes which CVs get which verdict and so is a rubric version bump.
/// The loader's fail-loud paths are driven through <see cref="RubricLoader.LoadFrom"/> with the
/// shipped JSON mutated in memory.
/// </summary>
public partial class RubricExemptTermsTests
{
    // What C6 can ever see as an acronym: 2 to 5 capitals. A term of another shape exempts nothing.
    [GeneratedRegex(@"^\p{Lu}{2,5}$", RegexOptions.CultureInvariant)]
    private static partial Regex AcronymShape();

    private static Rubric LoadRubric() => new RubricProvider().GetRubric();

    [Fact]
    public void ShippedRubric_ShouldCarryTheListOfGenerallyKnownAcronyms_OnC6()
    {
        var c6 = LoadRubric().Criteria.Single(c => c.Id == "C6");

        // A change here is a change of verdicts: bump the rubric version with it.
        c6.RequiredExemptTerms().ShouldBe(
        [
            "AB", "AI", "CEO", "CV", "DKK", "EU", "EUR", "FN", "GBP", "GDPR", "HB", "HLR", "HR", "ID", "ISO", "IT",
            "KB", "KSEK", "MBA", "MKR", "MSEK", "NOK", "OK", "PC", "PDF", "PR", "SEK", "SMS", "TKR", "TSEK", "TV",
            "UK", "UN", "USA", "USD", "VD", "VVS",
        ]);
    }

    [Fact]
    public void ShippedRubric_ShouldCarryAList_OnC6Alone()
    {
        LoadRubric().Criteria.Where(c => c.ExemptTerms is not null).Select(c => c.Id).ShouldBe(["C6"]);
    }

    [Fact]
    public void ShippedRubric_ShouldListOnlyTermsTheRuleCanMeet()
    {
        var terms = LoadRubric().Criteria.Single(c => c.Id == "C6").RequiredExemptTerms();

        terms.Where(t => !AcronymShape().IsMatch(t)).ShouldBeEmpty();
    }

    [Fact]
    public void RequiredExemptTerms_ShouldThrowNamingTheCriterion_WhenItCarriesNoList()
    {
        var a1 = LoadRubric().Criteria.Single(c => c.Id == "A1");

        var act = () => a1.RequiredExemptTerms();

        var message = act.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("A1");
        message.ShouldContain("exemptTerms");
    }

    [Fact]
    public void Load_ShouldLeaveTheListNull_WhenAnAssetDoesNotCarryTheField()
    {
        // An asset from before the field: it loads, and the rule that needs the list fails loud.
        var json = WithC6Terms(null);

        var c6 = LoadFrom(json).Criteria.Single(c => c.Id == "C6");

        c6.ExemptTerms.ShouldBeNull();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[\"VD\", \"\"]")]
    [InlineData("[\"VD\", \"  \"]")]
    [InlineData("[\"VD\", \" EU\"]")]
    [InlineData("[\"VD\", \"EU\", \"VD\"]")]
    public void Load_ShouldFailLoud_WhenTheListIsEmptyOrHoldsABlankPaddedOrRepeatedTerm(string terms)
    {
        var json = WithC6Terms(terms);

        var act = () => LoadFrom(json);

        var message = act.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("C6");
        message.ShouldContain("exemptTerms");
    }

    // The shipped JSON with C6's list replaced, or removed when terms is null.
    private static string WithC6Terms(string? terms)
    {
        var json = ShippedRubricJson();
        var shipped = ShippedTermsField().Matches(json);
        shipped.Count.ShouldBe(1, "the shipped asset carries the field once, on C6.");

        return terms is null
            ? json.Replace(shipped[0].Value, string.Empty, StringComparison.Ordinal)
            : json.Replace(shipped[0].Value, $", \"exemptTerms\": {terms}", StringComparison.Ordinal);
    }

    // The field with the comma before it, so removing it leaves valid JSON.
    [GeneratedRegex("""
        ,\s*"exemptTerms":\s*\[[^\]]*\]
        """, RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex ShippedTermsField();

    private static Rubric LoadFrom(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return RubricLoader.LoadFrom(stream);
    }

    private static string ShippedRubricJson()
    {
        var assembly = typeof(RubricProvider).Assembly;
        using var stream = assembly.GetManifestResourceStream(
            "Jobbliggaren.Infrastructure.KnowledgeBank.rubric.v2.5.0.json")
            ?? throw new InvalidOperationException("Det inbäddade rubrik-assetet saknas.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
