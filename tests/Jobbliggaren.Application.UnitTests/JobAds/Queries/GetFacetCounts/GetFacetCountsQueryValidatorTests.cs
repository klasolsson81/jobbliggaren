using System.Globalization;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Domain.SavedSearches;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetFacetCounts;

// Fas E2c — validator-ytan speglar ListJobAdsQueryValidator (defense-in-depth;
// Domain SearchCriteria = sanningskälla för konstanterna). IsInEnum() på
// Dimension är primärskyddet mot numeriska out-of-range-bindningar
// (?dimension=7) — utan den blir Infrastructure-switchens throw ett 500.
public class GetFacetCountsQueryValidatorTests
{
    private readonly GetFacetCountsQueryValidator _validator = new();

    [Fact]
    public void Valid_minimal_query_passes()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.OccupationGroup));
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Out_of_range_numeric_dimension_fails()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery((FacetDimension)7));
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Dimension");
    }

    [Fact]
    public void List_exceeding_MaxConceptIds_fails()
    {
        var tooMany = Enumerable.Range(0, SearchCriteria.MaxConceptIds + 1)
            .Select(i => $"id{i}")
            .ToList();
        var result = _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.Municipality, Region: tooMany));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Invalid_concept_id_format_fails()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.Municipality, Municipality: ["bad id!"]));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Q_below_parser_minimum_passes()
    {
        // #831 — symmetriskt med list-vägen: minimum bor i ISearchQueryParser, som
        // nollar residualen, inte här.
        var result = _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.Region, Q: "a"));
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Q_above_max_length_fails()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.Region, Q: new string('a', SearchCriteria.QMaxLength + 1)));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Q_within_bounds_passes()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.Region, Q: "lärare"));
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Max_size_lists_on_all_dimensions_pass()
    {
        var maxList = Enumerable.Range(0, SearchCriteria.MaxConceptIds)
            .Select(i => $"id{i}")
            .ToList();
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.OccupationGroup,
                OccupationGroup: maxList,
                Municipality: maxList,
                Region: maxList,
                EmploymentType: maxList,
                WorktimeExtent: maxList));
        result.IsValid.ShouldBeTrue();
    }

    // --- B2 (ADR 0067 Beslut 6/7) — EmploymentType + WorktimeExtent ---

    [Fact]
    public void EmploymentType_valid_list_passes()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.EmploymentType, EmploymentType: ["et_fast"]));
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void EmploymentType_exceeding_MaxConceptIds_fails()
    {
        var tooMany = Enumerable.Range(0, SearchCriteria.MaxConceptIds + 1)
            .Select(i => $"et{i}")
            .ToList();
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.EmploymentType, EmploymentType: tooMany));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void EmploymentType_invalid_concept_id_format_fails()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.EmploymentType, EmploymentType: ["bad id!"]));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void WorktimeExtent_valid_list_passes()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.WorktimeExtent, WorktimeExtent: ["wt_heltid"]));
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void WorktimeExtent_exceeding_MaxConceptIds_fails()
    {
        var tooMany = Enumerable.Range(0, SearchCriteria.MaxConceptIds + 1)
            .Select(i => $"wt{i}")
            .ToList();
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.WorktimeExtent, WorktimeExtent: tooMany));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void WorktimeExtent_invalid_concept_id_format_fails()
    {
        var result = _validator.Validate(
            new GetFacetCountsQuery(
                FacetDimension.WorktimeExtent, WorktimeExtent: ["bad id!"]));
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void New_dimension_enum_members_are_in_range()
    {
        // B2: EmploymentType/WorktimeExtent är definierade enum-medlemmar →
        // IsInEnum() släpper igenom (regression om de råkar tas bort).
        _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.EmploymentType)).IsValid.ShouldBeTrue();
        _validator.Validate(
            new GetFacetCountsQuery(FacetDimension.WorktimeExtent)).IsValid.ShouldBeTrue();
    }

    // #2199 — the occupation-name dimension and filter context.
    [Fact]
    public void Validate_OccupationNameDimension_Passes() =>
        new GetFacetCountsQueryValidator()
            .Validate(new GetFacetCountsQuery(FacetDimension.OccupationName, OccupationName: ["z5AM_ayf_WcL"]))
            .IsValid.ShouldBeTrue();

    [Fact]
    public void Validate_AnOccupationNameOutsideTheGrammar_FailsOnThatProperty() =>
        new GetFacetCountsQueryValidator()
            .Validate(new GetFacetCountsQuery(FacetDimension.OccupationName, OccupationName: ["dot.notation"]))
            .Errors.ShouldContain(e => e.PropertyName.StartsWith("OccupationName", StringComparison.Ordinal));

    [Fact]
    public void Validate_ExactlyTheCapOfOccupationNames_Passes() =>
        new GetFacetCountsQueryValidator()
            .Validate(new GetFacetCountsQuery(
                FacetDimension.OccupationName,
                OccupationName: [.. Enumerable.Range(0, SearchCriteria.MaxConceptIds).Select(i => $"n{i}")]))
            .IsValid.ShouldBeTrue();

    [Fact]
    public void Validate_OneOccupationNameOverTheCap_Fails() =>
        new GetFacetCountsQueryValidator()
            .Validate(new GetFacetCountsQuery(
                FacetDimension.OccupationGroup,
                OccupationName: [.. Enumerable.Range(0, SearchCriteria.MaxConceptIds + 1).Select(i => $"n{i}")]))
            .IsValid.ShouldBeFalse();

    // #2073 — the employer filter as context: the list's own ten-digit rule and cap.
    [Fact]
    public void Validate_AnOrganisationNumberOfTenDigits_Passes() =>
        _validator
            .Validate(new GetFacetCountsQuery(FacetDimension.Municipality, Employer: ["5566010101"]))
            .IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("556601010")]
    [InlineData("55660101011")]
    [InlineData("556601-0101")]
    [InlineData("5566010101\n")]
    [InlineData("")]
    public void Validate_AnEmployerOutsideTheFormat_FailsOnThatProperty(string employer) =>
        _validator
            .Validate(new GetFacetCountsQuery(FacetDimension.Municipality, Employer: [employer]))
            .Errors.ShouldContain(e => e.PropertyName.StartsWith("Employer", StringComparison.Ordinal));

    [Theory]
    [InlineData(SearchCriteria.MaxConceptIds, true)]
    [InlineData(SearchCriteria.MaxConceptIds + 1, false)]
    public void Validate_TheEmployerCap_IsTheLists(int count, bool valid) =>
        _validator
            .Validate(new GetFacetCountsQuery(
                FacetDimension.Municipality,
                Employer: [.. Enumerable.Range(0, count).Select(i => (5_566_000_000 + i).ToString(CultureInfo.InvariantCulture))]))
            .IsValid.ShouldBe(valid);

    // #2565 — the list's view choices, by the list's rules.
    [Fact]
    public void Validate_MatchGrades_AcceptsExactlyTheBandTheListAccepts()
    {
        MatchGrade[] accepted = [MatchGrade.Basic, MatchGrade.Related, MatchGrade.Good, MatchGrade.Strong];

        foreach (var grade in Enum.GetValues<MatchGrade>())
        {
            _validator
                .Validate(new GetFacetCountsQuery(FacetDimension.Municipality, MatchGrades: [grade]))
                .IsValid.ShouldBe(accepted.Contains(grade), grade.ToString());
        }

        _validator
            .Validate(new GetFacetCountsQuery(FacetDimension.Municipality, MatchGrades: accepted))
            .IsValid.ShouldBeTrue();
        _validator
            .Validate(new GetFacetCountsQuery(FacetDimension.Municipality, MatchGrades: [.. accepted, MatchGrade.Good]))
            .IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, false)]
    public void Validate_StatusChoices_RefuseOnlyAppliedTogetherWithHidden(
        bool savedOnly, bool appliedOnly, bool hideApplied, bool valid) =>
        _validator
            .Validate(new GetFacetCountsQuery(
                FacetDimension.Municipality, SavedOnly: savedOnly, AppliedOnly: appliedOnly, HideApplied: hideApplied))
            .IsValid.ShouldBe(valid);
}
