using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jobbliggaren.Infrastructure.Resumes.Import;

/// <summary>
/// The taxonomy services the import chain reads: the read model, the occupation index with its words, the
/// head rule, the title form and the deriver, the skill index and resolver, and the skill concepts that are never proposed. One module,
/// called by the hosts from <c>AddJobSources</c> and by the counts-only replay of the import (ADR 0197),
/// which cannot call <c>AddJobSources</c> itself: that module also brings the job sources and their
/// HTTP clients.
/// </summary>
public static class CvImportChainRegistration
{
    public static IServiceCollection AddCvImportChain(this IServiceCollection services)
    {
        services.TryAddSingleton<TaxonomyReadModel>();
        services.TryAddSingleton<ITaxonomyReadModel>(sp => sp.GetRequiredService<TaxonomyReadModel>());
        services.TryAddSingleton(OccupationWordsLoader.Load());
        services.TryAddSingleton<OccupationNameIndex>();
        services.TryAddSingleton(OccupationNameHeadRuleLoader.Load());
        services.TryAddSingleton(OccupationTitleFormLoader.Load());
        services.TryAddSingleton<IOccupationCodeDeriver, OccupationCodeDeriver>();
        services.TryAddSingleton<SkillTaxonomyIndex>();
        services.TryAddSingleton<ISkillResolver, SkillResolver>();
        services.TryAddSingleton<INeverProposedSkillConcepts>(NeverProposedSkillConceptsLoader.Load());
        // Read here so that a malformed list stops the host and not the first import.
        _ = OccupationsThatTellAnAffiliation.Titles;
        return services;
    }
}
