using System.Reflection;
using Jobbliggaren.Application.JobAds.Publication;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Publication;

/// <summary>
/// #2297 (ADR 0190 D1 item 3) — what a public list may be filtered by, and the one way from it to the shared filter. The
/// members are exhaustive: a seventh would be a widening of ADR 0166 trigger 22, never a quiet addition.
/// </summary>
public class PublicJobAdFilterTests
{
    private static readonly PublicJobAdFilter EveryAxis = new(
        Municipality: "AvNB_uwa_6n6",
        Region: "CifL_Rzy_Mku",
        Remote: true,
        OccupationGroup: "DJh5_yyF_hEM",
        EmploymentType: "PFZr_Syz_cUq",
        WorktimeExtent: "6YE1_gAC_R2G");

    [Fact]
    public void PublicJobAdFilter_IsTheSixAxes_AndNothingElse()
    {
        var properties = typeof(PublicJobAdFilter)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .ToDictionary(p => p.Name, p => p.PropertyType, StringComparer.Ordinal);

        properties.Keys.Order(StringComparer.Ordinal).ToList().ShouldBe(
            ["EmploymentType", "Municipality", "OccupationGroup", "Region", "Remote", "WorktimeExtent"],
            customMessage: "never a free-text search, an employer key or an occupation name.");
        properties["Remote"].ShouldBe(typeof(bool));
        properties.Where(p => p.Key != "Remote").ShouldAllBe(p => p.Value == typeof(string));
    }

    [Fact]
    public void None_ChoosesNoAxis()
    {
        PublicJobAdFilter.None.ShouldBe(new PublicJobAdFilter(null, null, false, null, null, null));
    }

    [Fact]
    public void ToJuniorItCriteria_CarriesEachChosenValueAlone_OnItsOwnAxis()
    {
        var criteria = EveryAxis.ToJuniorItCriteria();

        criteria.Municipality.ShouldBe(["AvNB_uwa_6n6"]);
        criteria.Region.ShouldBe(["CifL_Rzy_Mku"]);
        criteria.Remote.ShouldBeTrue();
        criteria.OccupationGroup.ShouldBe(["DJh5_yyF_hEM"]);
        criteria.EmploymentType.ShouldBe(["PFZr_Syz_cUq"]);
        criteria.WorktimeExtent.ShouldBe(["6YE1_gAC_R2G"]);
    }

    [Fact]
    public void ToJuniorItCriteria_OfNoAxis_FiltersNothing()
    {
        var criteria = PublicJobAdFilter.None.ToJuniorItCriteria();

        criteria.Municipality.ShouldBeEmpty();
        criteria.Region.ShouldBeEmpty();
        criteria.Remote.ShouldBeFalse();
        criteria.OccupationGroup.ShouldBeEmpty();
        criteria.EmploymentType.ShouldBeEmpty();
        criteria.WorktimeExtent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToJuniorItCriteria_NeverCarriesFreeTextAnEmployerOrAnOccupationName_AndAlwaysTheJuniorList(bool everyAxis)
    {
        var criteria = (everyAxis ? EveryAxis : PublicJobAdFilter.None).ToJuniorItCriteria();

        criteria.Q.ShouldBeNull();
        criteria.Employer.ShouldBeEmpty();
        criteria.OccupationName.ShouldBeEmpty();
        criteria.JuniorIt.ShouldBeTrue();
    }
}
