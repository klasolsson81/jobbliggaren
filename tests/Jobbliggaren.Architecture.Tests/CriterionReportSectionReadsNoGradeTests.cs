using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.Matching;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #1665 (DPIA K10): the Branschbevakning mail consent covers no profiling, so the report's section for it reaches
/// neither the profile builder, the grading search nor a grade. The sections beside it are the positive controls.
/// </summary>
public class CriterionReportSectionReadsNoGradeTests
{
    private const string Section = "Jobbliggaren.Application.PeriodicReport.CriterionReport";

    [Theory]
    [InlineData(typeof(IMatchProfileBuilder), true)]
    [InlineData(typeof(IPerUserJobAdSearchQuery), true)]
    [InlineData(typeof(NotifiableMatchGrade), true)]
    [InlineData(typeof(MatchGrade), false)]
    public void The_section_never_references(Type grading, bool theReportDoes)
    {
        var owners = ProductionTypeSweep.OwnersReferencing(grading.FullName!);

        owners.ShouldNotBeEmpty();
        if (theReportDoes)
            owners.ShouldContain(owner => owner.StartsWith("Jobbliggaren.Application.PeriodicReport.", StringComparison.Ordinal));
        owners.Where(owner => owner.StartsWith(Section, StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void The_sections_content_holds_no_grade_id_or_watch()
    {
        typeof(CriterionReportContent).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal)
            .ShouldBe([nameof(CriterionReportContent.Count), nameof(CriterionReportContent.Items)]);
        typeof(PeriodicReportJob).Assembly.GetTypes()
            .Count(type => type.FullName!.StartsWith(Section, StringComparison.Ordinal))
            .ShouldBeGreaterThan(0, "a rename must not empty the sweep");
    }
}
