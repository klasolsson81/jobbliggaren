using FluentValidation.TestHelper;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.JobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// The shape the anonymous list accepts (ADR 0186, #2297): a page inside the cap, one of the two orders, and on each of the
/// five valued axes either nothing or one value shaped like a JobTech concept id. Everything else is the pipeline's 400;
/// whether a well-shaped value is offered is the handler's.
/// </summary>
public class GetPublicJuniorItJobAdsQueryValidatorTests
{
    private const string Marker = "zz_marker_2297";

    private readonly GetPublicJuniorItJobAdsQueryValidator _validator = new();

    private static GetPublicJuniorItJobAdsQuery Query(
        PublicJobAdFilter? filter = null, JobAdSortBy sortBy = JobAdSortBy.PublishedAtDesc, int page = 1) =>
        new(filter ?? PublicJobAdFilter.None, sortBy, page);

    [Theory]
    [InlineData(JobAdSortBy.PublishedAtDesc, 1)]
    [InlineData(JobAdSortBy.ExpiresAtAsc, PublicJuniorItJobAdLimits.MaxPage)]
    public void Validate_NoAxisInEitherOrder_IsValid(JobAdSortBy sortBy, int page) =>
        _validator.TestValidate(Query(sortBy: sortBy, page: page)).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Validate_AConceptIdOnEveryAxis_WithDistans_IsValid() =>
        _validator.TestValidate(Query(new PublicJobAdFilter(
                Municipality: "AvNB_uwa_6n6", Region: "CifL_Rzy_Mku", Remote: true, OccupationGroup: "DJh5_yyF_hEM",
                EmploymentType: "PFZr_Syz_cUq", WorktimeExtent: "6YE1_gAC_R2G")))
            .ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PublicJuniorItJobAdLimits.MaxPage + 1)]
    public void Validate_APageOutsideTheCap_IsInvalid(int page) =>
        _validator.TestValidate(Query(page: page)).ShouldHaveValidationErrorFor(q => q.Page);

    [Theory]
    [InlineData(JobAdSortBy.PublishedAtAsc)]
    [InlineData(JobAdSortBy.ExpiresAtDesc)]
    [InlineData(JobAdSortBy.Relevance)]
    [InlineData((JobAdSortBy)99)]
    public void Validate_AnOrderTheListDoesNotOffer_IsInvalid(JobAdSortBy sortBy) =>
        _validator.TestValidate(Query(sortBy: sortBy)).ShouldHaveValidationErrorFor(q => q.SortBy);

    public static TheoryData<string> ValuesThatAreNoConceptId =>
    [
        "",
        "AvNB uwa 6n6",
        "Göteborg",
        "x' OR '1'='1",
        "%",
        "../AvNB_uwa_6n6",
        "AvNB_uwa_6n6,CifL_Rzy_Mku",
        new string('a', 33),
    ];

    [Theory]
    [MemberData(nameof(ValuesThatAreNoConceptId))]
    public void Validate_AValueThatIsNoConceptId_IsInvalid_OnEveryAxis(string value)
    {
        _validator.TestValidate(Query(PublicJobAdFilter.None with { Municipality = value }))
            .ShouldHaveValidationErrorFor(q => q.Filter.Municipality);
        _validator.TestValidate(Query(PublicJobAdFilter.None with { Region = value }))
            .ShouldHaveValidationErrorFor(q => q.Filter.Region);
        _validator.TestValidate(Query(PublicJobAdFilter.None with { OccupationGroup = value }))
            .ShouldHaveValidationErrorFor(q => q.Filter.OccupationGroup);
        _validator.TestValidate(Query(PublicJobAdFilter.None with { EmploymentType = value }))
            .ShouldHaveValidationErrorFor(q => q.Filter.EmploymentType);
        _validator.TestValidate(Query(PublicJobAdFilter.None with { WorktimeExtent = value }))
            .ShouldHaveValidationErrorFor(q => q.Filter.WorktimeExtent);
    }

    [Fact]
    public void Validate_AConceptIdAtTheGrammarsLengthCap_IsValid() =>
        _validator.TestValidate(Query(PublicJobAdFilter.None with { Municipality = new string('a', 32) }))
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Validate_ARefusedValue_IsNeverEchoedInAMessage()
    {
        var refused = $"{Marker} '";

        var errors = _validator.Validate(Query(new PublicJobAdFilter(
            Municipality: refused, Region: refused, Remote: false, OccupationGroup: refused, EmploymentType: refused,
            WorktimeExtent: refused))).Errors;

        errors.Count.ShouldBe(5);
        errors.ShouldAllBe(e => !e.ErrorMessage.Contains(Marker, StringComparison.Ordinal));
    }
}
