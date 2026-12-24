using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Worker.Auditing;
using NetArchTest.Rules;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// The job market figures are counted by the Api and nowhere else (ADR 0211), like the listed-ad snapshot: the figures live in
/// the Api's memory, so a count in the Worker would have no reader. And only the publication namespace knows a true count.
/// </summary>
public class JobMarketInsightsBoundaryTests
{
    private static readonly string Sampler = typeof(JobMarketPublicationSampler).FullName!;

    [Fact]
    public void Worker_should_not_reference_the_job_market_sampler() =>
        ShouldHold(Types.InAssembly(typeof(WorkerSystemUser).Assembly).ShouldNot().HaveDependencyOn(Sampler));

    [Fact]
    public void Infrastructure_should_not_compose_the_job_market_sampler() =>
        ShouldHold(Types.InAssembly(typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly)
            .ShouldNot().HaveDependencyOn(Sampler));

    [Fact]
    public void Application_should_not_know_a_true_count_outside_the_publication_namespace() =>
        ShouldHold(Types.InAssembly(typeof(Jobbliggaren.Application.AssemblyMarker).Assembly)
            .That().DoNotResideInNamespaceStartingWith(typeof(NewAdCount).Namespace!)
            .ShouldNot().HaveDependencyOnAny(typeof(NewAdCount).FullName!, typeof(CountedCell).FullName!));

    [Fact]
    public void Api_should_not_know_a_true_count() =>
        ShouldHold(Types.InAssembly(typeof(Jobbliggaren.Api.Endpoints.InsightsEndpoints).Assembly)
            .ShouldNot().HaveDependencyOnAny(typeof(NewAdCount).FullName!, typeof(CountedCell).FullName!));

    private static void ShouldHold(ConditionList rule)
    {
        var result = rule.GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
