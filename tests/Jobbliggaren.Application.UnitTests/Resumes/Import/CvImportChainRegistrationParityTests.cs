using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure;
using Jobbliggaren.Infrastructure.Resumes.Import;
using Jobbliggaren.Infrastructure.Taxonomy;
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
            hosted.ImplementationInstance?.GetType()
                .ShouldBe(replayed.ImplementationInstance?.GetType(), replayed.ServiceType.Name);
        }
    }

    [Fact]
    public void TheChainModule_RegistersTheReadModelTheIndexesTheOccupationArtefactsTheDeriverTheResolverAndTheNeverProposedConcepts()
    {
        new ServiceCollection().AddCvImportChain()
            .Select(descriptor => descriptor.ServiceType.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                "INeverProposedSkillConcepts", "IOccupationCodeDeriver", "ISkillResolver", "ITaxonomyReadModel",
                "OccupationNameHeadRule", "OccupationNameIndex", "OccupationTitleForm", "OccupationWords",
                "SkillTaxonomyIndex", "TaxonomyReadModel",
            ]);
    }

    // An instance, built from the committed artefact when the module is called: a malformed rule stops
    // the host at registration, and every reader of the deriver gets the one rule (#2367).
    [Fact]
    public void TheOccupationHeadRule_IsTheLoadedArtefact_RegisteredAsAnInstance()
    {
        var descriptor = new ServiceCollection().AddCvImportChain()
            .Single(d => d.ServiceType == typeof(OccupationNameHeadRule));

        descriptor.ImplementationInstance.ShouldBeOfType<OccupationNameHeadRule>()
            .HeadsOf("Exempelledare, exempeltjänst/Exempelchef: exempel/1:e Exempelskötare (inom exempel)/Föreståndare exempelcamping/stugby")
            .ShouldBe(["Exempelledare", "Exempelchef", "1:e Exempelskötare", "Föreståndare exempelcamping/stugby"]);
    }

    // The replay reads the same words and the same title form as the hosts, so a line measures the import (#2365).
    [Fact]
    public void TheOccupationWordsAndTheTitleForm_AreTheLoadedArtefacts_RegisteredAsInstances()
    {
        var chain = new ServiceCollection().AddCvImportChain();

        chain.Single(d => d.ServiceType == typeof(OccupationWords)).ImplementationInstance
            .ShouldBeOfType<OccupationWords>().All.ShouldContain(w => w.Word == "Lastbilschaufför" && !w.Refused);
        chain.Single(d => d.ServiceType == typeof(OccupationTitleForm)).ImplementationInstance
            .ShouldBeOfType<OccupationTitleForm>().TitlesIn("Junior exempelyrke, vikarie").ShouldBe(["exempelyrke"]);
    }

    // An instance, built from the committed artefact when the module is called: a malformed artefact
    // stops the host at registration, and no substitute can stand in for the list (#2365, K3 (A)).
    [Fact]
    public void TheNeverProposedConcepts_AreTheLoadedArtefact_RegisteredAsAnInstance()
    {
        var descriptor = new ServiceCollection().AddCvImportChain()
            .Single(d => d.ServiceType == typeof(INeverProposedSkillConcepts));

        descriptor.ImplementationInstance.ShouldBeOfType<NeverProposedSkillConcepts>()
            .Contains("43Qr_j5v_RHo").ShouldBeTrue();
    }
}
