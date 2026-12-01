using Jobbliggaren.Infrastructure;
using Jobbliggaren.Infrastructure.Resumes.Import;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// The hosts and the replay register the taxonomy services of the import chain through one module, which
// AddJobSources calls. What AddJobSources ends up registering for each of them is held to the module's.
public class CvImportChainRegistrationParityTests
{
    [Fact]
    public void EveryServiceOfTheChainModule_IsWhatAddJobSourcesRegisters()
    {
        var chain = new ServiceCollection().AddCvImportChain();
        var hosts = new ServiceCollection().AddJobSources(new ConfigurationBuilder().Build());

        chain.ShouldNotBeEmpty();
        foreach (var replayed in chain)
        {
            var hosted = hosts.LastOrDefault(descriptor => descriptor.ServiceType == replayed.ServiceType);

            hosted.ShouldNotBeNull($"the hosts do not register {replayed.ServiceType.Name}");
            hosted.Lifetime.ShouldBe(replayed.Lifetime, replayed.ServiceType.Name);
            hosted.ImplementationType.ShouldBe(replayed.ImplementationType, replayed.ServiceType.Name);
            (hosted.ImplementationFactory is null).ShouldBe(replayed.ImplementationFactory is null, replayed.ServiceType.Name);
        }
    }

    [Fact]
    public void TheChainModule_RegistersTheReadModelTheIndexesTheDeriverAndTheResolver()
    {
        new ServiceCollection().AddCvImportChain()
            .Select(descriptor => descriptor.ServiceType.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                "IOccupationCodeDeriver", "ISkillResolver", "ITaxonomyReadModel", "OccupationNameIndex",
                "SkillTaxonomyIndex", "TaxonomyReadModel",
            ]);
    }
}
