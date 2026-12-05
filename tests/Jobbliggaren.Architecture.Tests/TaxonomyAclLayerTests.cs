using System.Reflection;
using NetArchTest.Rules;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// ADR 0043 anti-regression — taxonomi-ACL respekterar Clean Arch:
/// ITaxonomyReadModel-porten är Application (speglar IJobSource); snapshot-
/// entitet/seeder/Npgsql stannar i Infrastructure; Domain RÖRS INTE (ingen
/// ny Domain-typ — SearchCriteria oförändrad, ADR 0043 Beslut E).
/// </summary>
public class TaxonomyAclLayerTests
{
    [Fact]
    public void ITaxonomyReadModel_is_in_Application_layer()
    {
        // ADR 0043 §2 — porten är Application-abstraktion, inte Infra-detalj.
        var port = typeof(Jobbliggaren.Application.JobAds.Abstractions.ITaxonomyReadModel);
        port.Assembly.ShouldBe(typeof(Jobbliggaren.Application.AssemblyMarker).Assembly);
    }

    [Fact]
    public void Application_should_not_depend_on_Npgsql_or_EF_relational()
    {
        // Taxonomi-ACL får inte läcka in databasprovider i Application.
        // ADR 0062 — vakthund även mot FTS-typer: NpgsqlTsVector ligger i
        // NpgsqlTypes-namespace (Npgsql-assemblyn). "Npgsql" prefix-matchar
        // redan NpgsqlTypes.*, men "NpgsqlTypes" listas explicit för
        // självdokumentation (FTS-LINQ får bara förekomma i Infrastructure-
        // impl:en JobAdSearchQuery, ej i Application).
        var result = Types.InAssembly(typeof(Jobbliggaren.Application.AssemblyMarker).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Npgsql",
                "NpgsqlTypes",
                "Npgsql.EntityFrameworkCore.PostgreSQL",
                "Microsoft.EntityFrameworkCore.Relational")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"Application läcker mot Npgsql/EF-relational: " +
            $"{string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Taxonomy_snapshot_types_are_internal_to_Infrastructure()
    {
        // TaxonomyConcept / TaxonomyConceptKind / seeder / file-form / meta
        // ska vara internal — EF-entitet + wire-form får inte refereras från
        // Application/Api/Worker (ACL-isolation, Evans kap. 14).
        var infrastructureAsm = typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly;

        var publicTaxonomyTypes = infrastructureAsm.GetTypes()
            .Where(t => t.Namespace == "Jobbliggaren.Infrastructure.Taxonomy"
                        && (t.IsPublic || (t.IsNested && t.IsNestedPublic)))
            .Select(t => t.FullName)
            .ToList();

        publicTaxonomyTypes.ShouldBeEmpty(
            "Taxonomi-snapshot-typer ska vara internal (ACL-isolation, ADR 0043). " +
            $"Public: {string.Join(", ", publicTaxonomyTypes!)}");
    }

    [Fact]
    public void Taxonomy_relation_types_are_internal_to_Infrastructure()
    {
        // ADR 0084 (PR-1) — the new substitutability types (relation entity, kind
        // enum, deserialization file-form) are Infrastructure-internal reference
        // data, parity TaxonomyConcept. They must NOT be public — the only way the
        // broadening op crosses into Application is the ITaxonomyReadModel port
        // (ACL-isolation, Evans ch. 14). Named assertion documents the intent in
        // addition to the namespace-wide scan above.
        var infrastructureAsm = typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly;
        var relationTypeNames = new[]
        {
            "Jobbliggaren.Infrastructure.Taxonomy.TaxonomyRelation",
            "Jobbliggaren.Infrastructure.Taxonomy.TaxonomyRelationKind",
            "Jobbliggaren.Infrastructure.Taxonomy.OccupationSubstitutabilityFile",
        };

        foreach (var name in relationTypeNames)
        {
            var type = infrastructureAsm.GetType(name, throwOnError: true)!;
            type.IsVisible.ShouldBeFalse(
                $"{name} ska vara internal (ACL-isolation, ADR 0084).");
        }
    }

    [Fact]
    public void Domain_should_not_contain_any_Taxonomy_type()
    {
        // ADR 0043 — taxonomi är INTE Jobbliggarens ubiquitous language. Ingen
        // ny Domain-typ skapas (SearchCriteria orörd). Vakthund mot framtida
        // drift där någon råkar lägga en Taxonomy*-typ i Domain.
        var domainAsm = typeof(Jobbliggaren.Domain.Common.AggregateRoot<>).Assembly;

        var taxonomyDomainTypes = domainAsm.GetTypes()
            .Where(t => t.Name.Contains("Taxonomy", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToList();

        taxonomyDomainTypes.ShouldBeEmpty(
            "Domain ska inte innehålla Taxonomy-typer (ACL utanför Domain, " +
            $"Evans kap. 14). Hittade: {string.Join(", ", taxonomyDomainTypes!)}");
    }

    [Fact]
    public void Only_allowlisted_read_side_consumers_inject_ITaxonomyReadModel_in_Application()
    {
        // Konsumentlista: porten ska bara injiceras i READ-SIDE-konsumenter
        // (reverse-lookup/picker-träd-query-handlare + den läs-sidiga match-
        // profilbyggaren) — ALDRIG i command-/write-use-cases.
        //
        // ADR 0043-utvidgning (CTO 2026-05-17, Approach A):
        // ListSavedSearchesQueryHandler är en LEGITIM tredje konsument —
        // den berikar /sokningar-listan med namn via samma
        // ResolveLabelsAsync-port (Application-port i Application-handler,
        // samma mönster som handlern redan har mot IAppDbContext; ingen
        // Clean Arch-brott — porten är Application-ägd, CLAUDE.md §2.1).
        // Allowlisten utökas ADDITIVT — inte öppnas upp.
        //
        // ADR 0084 (2026-06-28) — åttonde legitim konsument: MatchProfileBuilder
        // (yrkesmatchnings-breddning, #300 PR-3 SPOT-injektion §Architecture punkt 4).
        // Den är INTE en query-handler men ÄR läs-sidig (SSOT preference→profile-
        // mappern) och konsumerar GetRelatedOccupationGroupsAsync på exakt EN plats
        // (SPOT). En Application-klass som injicerar en Application-ägd port — inget
        // lagerläckage (ADR 0084 §Architecture: "No layer leak"; CLAUDE.md §2.1).
        var port = typeof(Jobbliggaren.Application.JobAds.Abstractions.ITaxonomyReadModel);
        var appAsm = typeof(Jobbliggaren.Application.AssemblyMarker).Assembly;

        var consumers = appAsm.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => t.GetConstructors()
                .Any(c => c.GetParameters().Any(p => p.ParameterType == port)))
            .Select(t => t.Name)
            .OrderBy(n => n)
            .ToList();

        // NB: jämförelsen är ordnings-känslig och `consumers` är OrderBy(namn) →
        // listan nedan MÅSTE vara alfabetisk. Allowlisten utökas ADDITIVT.
        consumers.ShouldBe(
        [
            // #316 (2026-06-28) — sjunde legitim konsument: AF-aktivitetsrapporten
            // resolvar JobAd:s kommun-concept-id (shadow-prop) till människo-läsbar
            // ort (ADR 0043 ACL — ett concept-id når aldrig användaren; CLAUDE.md §5
            // — opakt id är motsatsen till förklarbart). Tunn query-handler, samma
            // ResolveLabelsAsync-mönster; ingen Clean Arch-brott (§2.1). Sorterar
            // först: "GetA" < "GetJ".
            nameof(Jobbliggaren.Application.Applications.Queries.GetActivityReport.GetActivityReportQueryHandler),
            // #315 (2026-06-29, ADR 0086 D4) — nionde legitim konsument, READ-SIDE:
            // ansökningsdetaljen resolvar den bevarade annons-snapshotens FRUSNA
            // kommun-concept-id till människo-läsbar ort. Resolveringen lever
            // MEDVETET på read-vägen (concept-id-at-read) — write-side-capture-
            // handlern injicerar INTE porten, så det kodifierade read-side-only-
            // invariantet ("ALDRIG i command-/write-use-cases") består oförändrat
            // (CTO-dom 2026-06-29 option B; architect B1). Samma ResolveLabelsAsync-
            // mönster som #316. Sorterar "GetAp" mellan "GetAc" och "GetJ".
            nameof(Jobbliggaren.Application.Applications.Queries.GetApplicationById.GetApplicationByIdQueryHandler),
            // #2248 — the two list reads resolve the same municipality concept-id to the same "Ort"
            // the activity report shows (shared MunicipalityLabels, one batched call per read).
            nameof(Jobbliggaren.Application.Applications.Queries.GetApplications.GetApplicationsQueryHandler),
            // Fas 4b 8b.4a (2026-07-13, ADR 0107) — tionde legitim konsument, READ-SIDE: CV:ts
            // sektionsförslag slår upp yrkesgrupp→yrkesområde (GetContainingOccupationFieldsAsync,
            // portens 6:e metod) för att välja branschgrupp. Yrket kommer från den BEKRÄFTADE axeln
            // (MatchPreferences), inte från CV:ts ogissade förslag — och slicen är en ren läs-väg
            // (query-handler, ingen skrivning), så read-side-only-invariantet ("ALDRIG i command-/
            // write-use-cases") består. Samma Application-port-mönster som syskonen.
            // Sorterar "GetC" mellan "GetAp" och "GetJ".
            nameof(Jobbliggaren.Application.Resumes.Sections.Queries.GetCvSectionSuggestions.GetCvSectionSuggestionsQueryHandler),
            // F4-16 (2026-06-20) — sjätte legitim konsument: jobbmodalens match-detalj
            // resolvar SSYK/region/anställningsform-membership-evidensens RÅA concept-id
            // till människo-labels (ADR 0043 ACL — ett concept-id når aldrig användaren;
            // CLAUDE.md §5 — ett opakt id är motsatsen till förklarbart). Tunn query-
            // handler, samma ResolveLabelsAsync-mönster; ingen Clean Arch-brott (§2.1).
            // (Sorterar före GetTaxonomyTree: "GetJ" < "GetT".)
            nameof(Jobbliggaren.Application.Matching.Queries.GetJobAdMatchDetail.GetJobAdMatchDetailQueryHandler),
            // #2248 — see GetApplicationsQueryHandler above (lockstep pair).
            nameof(Jobbliggaren.Application.Applications.Queries.GetPipeline.GetPipelineQueryHandler),
            // #2090 S3 / ADR 0171 (2026-10-17) — the first ANONYMOUS consumer, read-side only: the public
            // job-ad read resolves the kommun and län concept ids to their snapshot names for the public
            // page and its JobPosting markup, and since #2203 S6 the occupation group for the page alone.
            // The port is user-agnostic (a cached snapshot, no DB hop per
            // request), the call is made only after the row is classified Listed (never for a 410/404),
            // and the write-side invariant ("ALDRIG i command-/write-use-cases") is untouched. Sorts
            // "GetP" between "GetJ" and "GetT".
            // #2090 S5 / ADR 0176 (2026-10-18) — the second anonymous consumer, read-side only: the public
            // catalogue names each row's kommun and län through the same port, one call per page, after the row is
            // read through the publication predicate. It keeps the port in its own constructor (the shared helper
            // PublicTaxonomyNames is static), so this list still sees it. Sorts "GetPublicJobAdC" before "GetPublicJobAdQ".
            nameof(Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue.GetPublicJobAdCatalogueQueryHandler),
            nameof(Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd.GetPublicJobAdQueryHandler),
            // #2260 / ADR 0186 (2026-11-19) — the fourth anonymous consumer, read-side only: the open junior IT list names
            // its rows' kommun and län, and its kommun options, through the same port, one call per page, after the rows
            // and counts are read through the publication predicate. Sorts "GetPublicJu" after "GetPublicJo".
            nameof(Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds.GetPublicJuniorItJobAdsQueryHandler),
            // #2203 S6b / ADR 0182 (2026-10-23) — the third anonymous consumer, read-side only: the related section under
            // a public job page names its rows' kommun and län through the same port, one call for at most five rows,
            // after the rows are read through the publication predicate. Sorts "GetR" between "GetP" and "GetT".
            nameof(Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds.GetRelatedPublicJobAdsQueryHandler),
            nameof(Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree.GetTaxonomyTreeQueryHandler),
            // #2264 / ADR 0187 (2026-11-20) — an admin read-side consumer: the junior queue names its rows' kommun through
            // the same port, one call per page, after the rows are read through the publication predicate. Sorts "ListJ"
            // after "GetT" and before "ListR".
            nameof(Jobbliggaren.Application.Admin.JuniorJobAds.Queries.ListJuniorJobAds.ListJuniorJobAdsQueryHandler),
            // ADR 0060 (2026-05-20) — fjärde legitim konsument: RecentJobSearches-
            // listans label-berikning, identiskt mönster med SavedSearch-listan.
            nameof(Jobbliggaren.Application.RecentJobSearches.Queries.ListRecentSearches.ListRecentSearchesQueryHandler),
            nameof(Jobbliggaren.Application.SavedSearches.Queries.ListSavedSearches.ListSavedSearchesQueryHandler),
            // ADR 0084 (#300 PR-3) — den läs-sidiga match-profilbyggaren (SPOT-injektion,
            // §Architecture punkt 4): breddar exakt→relaterad yrkesmängd via
            // GetRelatedOccupationGroupsAsync på exakt EN plats. Sorterar "MatchP" mellan
            // "ListS" och "Resolve" (L < M < R).
            nameof(Jobbliggaren.Application.Matching.Profiles.MatchProfileBuilder),
            nameof(Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree.ResolveTaxonomyLabelsQueryHandler),
            // ADR 0067 Beslut 5a (2026-06-10) — femte legitim konsument: utökad
            // typeahead-suggest unionar taxonomi-snapshot-prefix (SuggestByPrefixAsync)
            // med job_ads-titel-prefix. Tunn query-handler, samma Application-port-
            // mönster; ingen Clean Arch-brott (porten är Application-ägd, §2.1).
            nameof(Jobbliggaren.Application.JobAds.Queries.SuggestJobAdTerms.SuggestJobAdTermsQueryHandler),
        ]);
    }

    // #2143 (ADR 0167, ADR 0043 Amendment 2026-10-11) — the taxonomy ACL reaches the search path at
    // exactly one point: the search port's text resolver. A second consumer would be a second place
    // where a name turns into a filter.
    [Fact]
    public void Only_the_search_text_resolver_injects_ITaxonomyLabelMatcher()
    {
        var port = typeof(Jobbliggaren.Application.JobAds.Abstractions.ITaxonomyLabelMatcher);

        ConstructorConsumersOf(port).ShouldBe([nameof(Jobbliggaren.Infrastructure.JobAds.JobAdSearchTextResolver)]);
    }

    // #2199 — the occupation-name lineage reaches the search path at the same one point, so the
    // filter's expansion and the counts' fold cannot come from two readers.
    [Fact]
    public void Only_the_search_text_resolver_injects_IOccupationNameLineageProvider()
    {
        var port = typeof(Jobbliggaren.Application.JobAds.Abstractions.IOccupationNameLineageProvider);

        ConstructorConsumersOf(port).ShouldBe([nameof(Jobbliggaren.Infrastructure.JobAds.JobAdSearchTextResolver)]);
    }

    // #2199 PR 2b — the loaded lineage itself reaches exactly three constructors: the provider the search
    // reads, the religious occupations the recent-search capture gate reads, and (#2366) the classification
    // the labels query reads. A fourth taker would be a reader the provider pin above cannot see.
    [Fact]
    public void Only_the_lineage_provider_the_religious_occupations_and_the_classification_take_the_loaded_lineage()
    {
        ConstructorConsumersOf(typeof(Jobbliggaren.Application.JobAds.Abstractions.OccupationNameLineage))
            .ShouldBe(
                [
                    nameof(Jobbliggaren.Infrastructure.Taxonomy.OccupationNameLineageProvider),
                    nameof(Jobbliggaren.Infrastructure.Taxonomy.ReligiousOccupations),
                    nameof(Jobbliggaren.Infrastructure.Taxonomy.OccupationNameClassification),
                ],
                ignoreOrder: true);
    }

    // #2366 — the classification answers one question, a name's group, for one reader: the labels query's
    // wider value. A second reader would be using it for something ADR 0043 Amendment 2026-12-01 does not cover.
    [Fact]
    public void Only_the_labels_handler_injects_IOccupationNameClassification()
    {
        ConstructorConsumersOf(typeof(Jobbliggaren.Application.JobAds.Abstractions.IOccupationNameClassification))
            .ShouldBe(
            [
                nameof(Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree.ResolveTaxonomyLabelsQueryHandler),
            ]);
    }

    [Fact]
    public void Only_the_recent_search_capture_gate_injects_IReligiousOccupations()
    {
        ConstructorConsumersOf(typeof(Jobbliggaren.Application.RecentJobSearches.Abstractions.IReligiousOccupations))
            .ShouldBe([nameof(Jobbliggaren.Application.RecentJobSearches.Common.RecentSearchCaptureGate)]);
    }

    // security-auditor's 2b condition 6: the gate is a pure function of the search, so the verdict the list
    // answers and the capture can never disagree, and the verdict is no oracle for anything but the
    // caller's own request. It may depend on the parser and the religious occupations and nothing else: no
    // database, no current user, no clock, no capture outcome.
    [Fact]
    public void The_recent_search_capture_gate_depends_only_on_the_parser_and_the_religious_occupations()
    {
        var parameters = typeof(Jobbliggaren.Application.RecentJobSearches.Common.RecentSearchCaptureGate)
            .GetConstructors()
            .ShouldHaveSingleItem()
            .GetParameters()
            .Select(p => p.ParameterType);

        parameters.ShouldBe(
        [
            typeof(Jobbliggaren.Application.JobAds.Abstractions.ISearchQueryParser),
            typeof(Jobbliggaren.Application.RecentJobSearches.Abstractions.IReligiousOccupations),
        ]);
    }

    // The class names whose constructors take the dependency, in every production assembly.
    private static List<string> ConstructorConsumersOf(Type dependency)
    {
        return ProductionAssemblies.ReflectedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => t.GetConstructors(
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Instance)
                .Any(c => c.GetParameters().Any(p => dependency.IsAssignableFrom(p.ParameterType))))
            .Select(t => t.Name)
            .ToList();
    }
}
