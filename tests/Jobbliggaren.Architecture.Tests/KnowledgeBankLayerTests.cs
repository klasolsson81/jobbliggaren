using System.Reflection;
using Jobbliggaren.Infrastructure;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Microsoft.Extensions.DependencyInjection;
using NetArchTest.Rules;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// Fas 4 STEG 7 (F4-7) anti-regression — the CV knowledge-bank contract (rubric +
/// cliché lexicon + verb mapping) respects Clean Architecture and pins the data-driven
/// shape so the rejected "thresholds as C# literals" / "score baked into the criterion"
/// branches cannot creep in (ADR 0071/0074; CLAUDE.md §5).
///
/// Goodhart parity with MatchScorerLayerTests / FullMatchScorerLayerTests:
///   - RubricCriterion is pinned to exactly its 13 named props and asserted to carry
///     NO scalar numeric property — a criterion must never become a hidden opaque score.
///     (Per-criterion thresholds are a NAMED keyed dict — rubric v1.2, PR-5 CTO-bind D1 —
///     explainable tuning data, not a scalar grade; the shape-pin admits it deliberately.)
///   - Rubric is pinned to EXPOSE Weights/CategoryWeights/Bands/CriticalFailIds/
///     Criteria, forcing the thresholds into DATA fields (loaded from JSON) rather than
///     C# literals inside a scorer — realised per-criterion in rubric v1.2.
///
/// HONEST LIMIT (stated for the reviewer): reflection proves the contract SHAPE — that
/// the thresholds are carried as data fields and the criterion has no numeric score. It
/// does NOT prove the VALUES originate from a JSON file rather than a C# literal
/// initialiser; a true "no inline threshold literal" guard would need a Roslyn analyzer,
/// which is out of F4-7 scope. The RubricProviderTests embedded-resource load is the
/// behavioural complement that the data IS file-sourced.
///
/// Ports live in Jobbliggaren.Application.KnowledgeBank.Abstractions; the provider/
/// loader impls are internal sealed in Jobbliggaren.Infrastructure.KnowledgeBank
/// (parity MatchScorer / OccupationCodeDeriver).
///
/// RED until the contract types ship in Application and the providers/loader ship
/// internal sealed in Infrastructure.
/// </summary>
public class KnowledgeBankLayerTests
{
    private const string ProviderNamespace = "Jobbliggaren.Infrastructure.KnowledgeBank";

    private static readonly Assembly ApplicationAsm =
        typeof(Jobbliggaren.Application.AssemblyMarker).Assembly;
    private static readonly Assembly InfrastructureAsm =
        typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly;

    private static string[] PublicInstancePropNames(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract") // compiler-generated on records
            .Select(p => p.Name)
            .ToArray();

    // ===============================================================
    // 1. Contract types + ports live in the Application assembly
    // ===============================================================

    [Fact]
    public void Rubric_contract_types_are_in_Application_layer()
    {
        foreach (var t in new[]
        {
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.Rubric),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricCriterion),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricVersion),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ScoreBand),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.CategoryWeights),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ClicheList),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ClicheEntry),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.VerbMapping),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.StrongVerbGroup),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.WeakVerbMapping),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.FrameCatalog),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.CvFrame),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.FrameSlot),
            // Fas 4b PR-6a (#655): the versioned spelling-allowlist value the C7 criterion reads.
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.SpellingAllowlist),
            // Fas 4b 8b.4b (ADR 0108): the Swedish-ATS section-order convention the B1 transform
            // proposes against.
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.CvConventions),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.CvSectionOrderEntry),
        })
        {
            t.Assembly.ShouldBe(ApplicationAsm,
                $"{t.Name} ska ligga i Application-assemblyt (KnowledgeBank.Abstractions).");
        }
    }

    [Fact]
    public void Ports_are_in_Application_KnowledgeBank_Abstractions()
    {
        foreach (var port in new[]
        {
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IRubricProvider),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IClicheLexicon),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IVerbMapper),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IFrameProvider),
            // Fas 4b PR-6a (#655): the C7 spelling-allowlist port (parity the other KB ISP ports).
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ISpellingAllowlist),
            // Fas 4b 8b.4a (ADR 0107): the occupation-field->branschgrupp + section
            // rule-table port (parity the other KB ISP ports).
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IBranschgruppProvider),
            // Fas 4b 8b.4b (ADR 0108): the Swedish-ATS conventions port (section order).
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ICvConventionsProvider),
        })
        {
            port.Assembly.ShouldBe(ApplicationAsm,
                $"Porten {port.Name} ska ligga i Application.");
            port.Namespace.ShouldBe(
                "Jobbliggaren.Application.KnowledgeBank.Abstractions",
                $"Porten {port.Name} ska ligga i KnowledgeBank.Abstractions.");
        }
    }

    [Fact]
    public void Ports_are_not_in_Infrastructure_assembly()
    {
        foreach (var port in new[]
        {
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IRubricProvider),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IClicheLexicon),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IVerbMapper),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IFrameProvider),
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ISpellingAllowlist),
            // Fas 4b 8b.4a (ADR 0107): the occupation-field->branschgrupp + section
            // rule-table port (parity the other KB ISP ports).
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IBranschgruppProvider),
            // Fas 4b 8b.4b (ADR 0108): the Swedish-ATS conventions port (section order).
            typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ICvConventionsProvider),
        })
        {
            port.Assembly.ShouldNotBe(InfrastructureAsm);
        }
    }

    // ===============================================================
    // 2. Goodhart guard pinned BY SHAPE — RubricCriterion carries NO numeric score
    // ===============================================================

    [Fact]
    public void RubricCriterion_carries_exactly_the_sixteen_named_properties()
    {
        // Exactly the 16 named props — no more (a sneak field), no less.
        // NotAssessedReason added in rubric 1.0.1 (CV-UX wave STEG 1, CTO Decision D1):
        // the versioned, civic-Swedish user-facing reason a NotAssessed verdict reports
        // (ADR 0071 reasons-as-data) — a string, never a numeric (Goodhart pin below holds).
        // Thresholds + StyleOnly added in rubric 1.2.0 (Fas 4b PR-5, CTO-bind D1/D2):
        // per-criterion named numeric thresholds as a keyed DICT (not a scalar — the
        // Goodhart pin below still holds) + the fail-closed style-ignorable flag.
        // NotAssessedKind + PassCriterion added in #2083 (the reason's class, an enum, and the
        // "Godkänns när" clause, a string) — user-facing copy, outside the version (CTO F1).
        // ExemptTerms added in rubric 2.5.0 (#2466): the terms a rule leaves out of its count, a
        // list of strings (on C6 the acronyms every reader knows). Not a number, so the Goodhart
        // pin below holds; it changes verdicts, so it is inside the version.
        var criterion = typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricCriterion);

        PublicInstancePropNames(criterion).ShouldBe(
            [
                "Id", "Category", "Name", "Weight", "Profile", "Assessability",
                "AtsPassSignal", "AtsFailSignal", "VisualPassSignal", "VisualFailSignal",
                "NotAssessedReason", "Thresholds", "StyleOnly", "NotAssessedKind", "PassCriterion",
                "ExemptTerms",
            ],
            ignoreOrder: true,
            "RubricCriterion ska bära exakt de 16 namngivna properties — " +
            $"faktiska: [{string.Join(", ", PublicInstancePropNames(criterion))}].");
    }

    [Fact]
    public void RubricCriterion_has_no_numeric_property()
    {
        // Goodhart parity with MatchDimension: a RubricCriterion must NOT carry a
        // numeric Score/Value/Intensity (the opaque-number anti-pattern, CLAUDE.md §5).
        // NOTE: `Weight` here is the CriterionWeight ENUM (a tier label), which is fine —
        // the rejected shape is a numeric field (int/double/decimal/float/etc). The
        // numeric weight VALUES live in Rubric.Weights (data), keyed by the enum.
        var criterion = typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricCriterion);

        var numericTypes = new[]
        {
            typeof(int), typeof(int?), typeof(long), typeof(long?),
            typeof(double), typeof(double?), typeof(decimal), typeof(decimal?),
            typeof(float), typeof(float?), typeof(short), typeof(short?),
            typeof(byte), typeof(byte?),
        };

        var numericProps = criterion
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => numericTypes.Contains(p.PropertyType))
            .Select(p => $"{p.Name}:{p.PropertyType.Name}")
            .ToList();

        numericProps.ShouldBeEmpty(
            "RubricCriterion får INTE bära en numerisk property (opak-poäng-" +
            "antimönster, CLAUDE.md §5 — Weight är en enum-tier, inte ett tal): " +
            $"[{string.Join(", ", numericProps)}].");
    }

    // ===============================================================
    // 3. Thresholds-carried-as-data pin — Rubric must EXPOSE the data fields
    // ===============================================================

    [Fact]
    public void Rubric_exposes_the_threshold_and_criteria_data_fields()
    {
        // The thresholds (Weights, CategoryWeights, Bands), the critical-fail set, and
        // the criteria are EXPOSED as data on the Rubric record — they cannot be omitted
        // and inlined as C# literals in a scorer. (Honest limit: see class summary —
        // this proves the carrier shape, not the literal source.)
        var rubric = typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.Rubric);
        var props = PublicInstancePropNames(rubric);

        foreach (var required in new[]
        {
            "Version", "EffectiveDate", "Weights", "CategoryWeights",
            "Bands", "CriticalFailIds", "Criteria",
        })
        {
            props.ShouldContain(required,
                $"Rubric ska exponera '{required}' (trösklar/kriterier bärs som DATA, " +
                "inte som C#-literaler i en scorer).");
        }
    }

    // ===============================================================
    // 4. Locked enum member sets (parity MatchDimensionVerdict pin)
    // ===============================================================

    [Fact]
    public void NotAssessedKind_is_the_locked_six_member_set()
    {
        // The review UI tags and filters on these names (#2083); another member would reach a
        // client that has no label for it.
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.NotAssessedKind>()
            .ShouldBe(["TextOnly", "InsufficientData", "NotInVersion", "RequiresJobAd", "BeyondLimit", "HeldAsFreeText"],
                ignoreOrder: true);
    }

    [Fact]
    public void CriterionAssessability_is_the_locked_three_member_set()
    {
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.CriterionAssessability>()
            .ShouldBe(["Deterministic", "DeterministicPlusNlp", "NotAssessedV1"],
                ignoreOrder: true);
    }

    [Fact]
    public void CriterionWeight_is_the_locked_four_member_set()
    {
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.CriterionWeight>()
            .ShouldBe(["Critical", "High", "Medium", "Low"], ignoreOrder: true);
    }

    [Fact]
    public void RubricProfile_is_the_locked_three_member_set()
    {
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricProfile>()
            .ShouldBe(["Both", "AtsOnly", "VisualOnly"], ignoreOrder: true);
    }

    [Fact]
    public void RubricCategory_is_the_locked_five_member_set()
    {
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.RubricCategory>()
            .ShouldBe(
                ["Content", "Structure", "Language", "AtsParsability", "VisualQuality"],
                ignoreOrder: true);
    }

    [Fact]
    public void ScoreBandLabel_is_the_locked_four_member_set()
    {
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.ScoreBandLabel>()
            .ShouldBe(
                ["NotReady", "NeedsRework", "Competitive", "TopTier"],
                ignoreOrder: true);
    }

    [Fact]
    public void FrameKind_is_the_locked_two_member_set()
    {
        // Fas 4b PR-5 (ADR 0093 §D2/§D3): sentence + measure are the ONLY frame
        // mechanics — field/format fixes are algorithm (code), never frame data.
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.FrameKind>()
            .ShouldBe(["Sentence", "Measure"], ignoreOrder: true);
    }

    [Fact]
    public void FrameSlotKind_is_the_locked_four_member_set()
    {
        // Each kind maps to one §D2 FromFrame provenance invariant (noun ⊆ Before-span,
        // verb ∈ list@version, number == user echo, text = user-parameterized token).
        Enum.GetNames<Jobbliggaren.Application.KnowledgeBank.Abstractions.FrameSlotKind>()
            .ShouldBe(["Noun", "Verb", "Number", "Text"], ignoreOrder: true);
    }

    // ===============================================================
    // 5. Domain does NOT depend on the KnowledgeBank contract
    // ===============================================================

    [Fact]
    public void KnowledgeBank_should_not_depend_on_the_review()
    {
        // NotAssessedKind is shared by RubricCriterion and CvCriterionVerdict (#2083); it lives in
        // the KnowledgeBank contract so the dependency stays Review -> KnowledgeBank (ADP). Two
        // namespaces in one assembly compile in a cycle, so only this test keeps it one-way.
        var result = Types.InAssembly(
                typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.Rubric).Assembly)
            .That()
            .ResideInNamespace("Jobbliggaren.Application.KnowledgeBank")
            .ShouldNot()
            .HaveDependencyOn("Jobbliggaren.Application.Resumes.Review")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            "KnowledgeBank beror på Review: " +
            $"{string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Domain_should_not_depend_on_KnowledgeBank_abstractions()
    {
        // The CV knowledge bank is an Application-/Infrastructure-concern (versioned
        // data + ports); Domain must not gain a dependency on the rubric/cliché/verb
        // contract. Parity with the Domain-purity pins in MatchScorerLayerTests.
        var result = Types.InAssembly(
                typeof(Jobbliggaren.Domain.Common.AggregateRoot<>).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Jobbliggaren.Application.KnowledgeBank.Abstractions",
                "Jobbliggaren.Infrastructure.KnowledgeBank")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            "Domain läcker mot KnowledgeBank-kontraktet (Clean Arch, CLAUDE.md §2.1): " +
            $"{string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // ===============================================================
    // 6. Provider/loader impls are internal sealed in Infrastructure
    //    (parity MatchScorer / OccupationCodeDeriver — proven BY NAME so RED
    //    requires the types to EXIST and be non-public)
    // ===============================================================

    [Fact]
    public void Providers_and_loader_exist_in_Infrastructure_KnowledgeBank()
    {
        var names = InfrastructureAsm.GetTypes()
            .Where(t => t.Namespace == ProviderNamespace)
            .Select(t => t.Name)
            .ToList();

        foreach (var expected in new[]
        {
            "RubricProvider", "ClicheLexicon", "VerbMapper", "RubricLoader",
            "FrameProvider", "FramesLoader",
            // Fas 4b PR-6a (#655): the embedded spelling-allowlist provider for C7.
            "SpellingAllowlistProvider",
            // Fas 4b 8b.4a (ADR 0107): the branschgrupp asset provider + its loader.
            "BranschgruppProvider", "BranschgruppLoader",
            // Fas 4b 8b.4b (ADR 0108): the cv-conventions asset provider + its loader.
            "CvConventionsProvider", "CvConventionsLoader",
        })
        {
            names.ShouldContain(expected,
                $"{expected} saknas i {ProviderNamespace} (F4-7 production-impl ej " +
                "skriven än — väntad RED).");
        }
    }

    [Fact]
    public void Provider_impls_are_internal()
    {
        // Public surface of the KnowledgeBank namespace must be empty — the impls are
        // internal (consumed via the ports + DI), parity MatchScorer (CTO V4-b).
        var publicTypes = InfrastructureAsm.GetTypes()
            .Where(t => t.Namespace == ProviderNamespace)
            .Where(t => t.IsPublic || (t.IsNested && t.IsNestedPublic))
            .Select(t => t.FullName)
            .ToList();

        publicTypes.ShouldBeEmpty(
            "KnowledgeBank-impls ska vara internal (parity MatchScorer / " +
            $"OccupationCodeDeriver). Public: {string.Join(", ", publicTypes!)}");
    }

    [Fact]
    public void Provider_impls_are_sealed()
    {
        foreach (var name in new[]
        {
            "RubricProvider", "ClicheLexicon", "VerbMapper", "FrameProvider",
            // Fas 4b PR-6a (#655): the spelling-allowlist provider is internal sealed too.
            "SpellingAllowlistProvider",
            // Fas 4b 8b.4a (ADR 0107): internal sealed too.
            "BranschgruppProvider",
            // Fas 4b 8b.4b (ADR 0108): internal sealed too.
            "CvConventionsProvider",
        })
        {
            var impl = InfrastructureAsm.GetTypes()
                .Single(t => t.Namespace == ProviderNamespace && t.Name == name);

            impl.IsSealed.ShouldBeTrue(
                $"{name} ska vara sealed (internal sealed, parity OccupationCodeDeriver).");
        }
    }

    [Fact]
    public void Provider_impls_implement_their_ports()
    {
        var infra = InfrastructureAsm.GetTypes()
            .Where(t => t.Namespace == ProviderNamespace)
            .ToList();

        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IRubricProvider)
            .IsAssignableFrom(infra.Single(t => t.Name == "RubricProvider"))
            .ShouldBeTrue("RubricProvider ska implementera IRubricProvider.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IClicheLexicon)
            .IsAssignableFrom(infra.Single(t => t.Name == "ClicheLexicon"))
            .ShouldBeTrue("ClicheLexicon ska implementera IClicheLexicon.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IVerbMapper)
            .IsAssignableFrom(infra.Single(t => t.Name == "VerbMapper"))
            .ShouldBeTrue("VerbMapper ska implementera IVerbMapper.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IFrameProvider)
            .IsAssignableFrom(infra.Single(t => t.Name == "FrameProvider"))
            .ShouldBeTrue("FrameProvider ska implementera IFrameProvider.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ISpellingAllowlist)
            .IsAssignableFrom(infra.Single(t => t.Name == "SpellingAllowlistProvider"))
            .ShouldBeTrue("SpellingAllowlistProvider ska implementera ISpellingAllowlist.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IBranschgruppProvider)
            .IsAssignableFrom(infra.Single(t => t.Name == "BranschgruppProvider"))
            .ShouldBeTrue("BranschgruppProvider ska implementera IBranschgruppProvider.");
        typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ICvConventionsProvider)
            .IsAssignableFrom(infra.Single(t => t.Name == "CvConventionsProvider"))
            .ShouldBeTrue("CvConventionsProvider ska implementera ICvConventionsProvider.");
    }

    // ===============================================================
    // Fas 4b 8b.4b (ADR 0108) — AddCvLexicon()'s composition contract.
    //
    // The module's doc-comment makes two strong claims: the lexicon is loaded ONCE (so recognition
    // and resolution provably cannot disagree), and the asset providers are registered by INSTANCE
    // (so a malformed asset fails at HOST BUILD, not inside a user's request). Both were UNTESTED —
    // deleting the idempotence guard, or switching the providers back to type registration, left the
    // whole suite green. A guarantee without a test is not a guarantee; it is a sentence.
    // ===============================================================

    [Fact]
    public void AddCvLexicon_ShouldRegisterExactlyOneLexicon_WhenEveryConsumingModuleAsksForIt()
    {
        // Three modules need the lexicon and every host calls a different subset. TWO instances
        // would mean the segmenter and the asset providers could hold different data and drift
        // apart, silently — the exact thing 8b.4a's single-instance registration bought.
        var services = new ServiceCollection();
        services.AddCvParsing();
        services.AddCvReview();
        services.AddCvImprovement();

        services.Count(d => d.ServiceType == typeof(CvParsingLexiconData)).ShouldBe(1,
            "Två lexikon-instanser = RECOGNITION och RESOLUTION kan drifta isär, tyst.");
    }

    [Theory]
    [InlineData("review")]
    [InlineData("improvement")]
    public void EachEngineModule_ShouldRegisterTheWholeLexiconGraph_Alone(string module)
    {
        // The Worker registers AddCvReview()/AddCvImprovement() WITHOUT AddCvParsing()
        // (WorkerTestFixture), and it runs ValidateOnBuild=false (TD-103) — so a module that does
        // not own its own dependency fails first at a Hangfire invocation, not at boot.
        var services = new ServiceCollection();
        if (module == "review")
        {
            services.AddCvReview();
        }
        else
        {
            services.AddCvImprovement();
        }

        services.ShouldContain(d => d.ServiceType == typeof(CvParsingLexiconData));
        services.ShouldContain(d =>
            d.ServiceType == typeof(Jobbliggaren.Application.Resumes.Abstractions.ICvParsingLexicon));
        services.ShouldContain(d =>
            d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ICvConventionsProvider));
        services.ShouldContain(d =>
            d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IBranschgruppProvider));
    }

    [Fact]
    public void AddCvLexicon_ShouldRegisterTheAssetProvidersByInstance_SoAMalformedAssetFailsAtHostBuild()
    {
        // AddSingleton<IPort, Impl>() constructs Impl at the first RESOLVE — i.e. inside the first
        // request that needs it — and ValidateOnBuild does not instantiate singletons. Both
        // providers run a full cross-asset pin in their ctor, so a TYPE registration would turn a
        // broken asset into a 500 cached for the life of the process. The INSTANCE registration IS
        // the fail-loud guarantee, and this is the only thing stopping 8b.4a's architect-Major from
        // crawling back in.
        var services = new ServiceCollection().AddCvLexicon();

        services.Single(d =>
                d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.ICvConventionsProvider))
            .ImplementationInstance.ShouldNotBeNull(
                "En typregistrering är LAT — 'fail loud at startup' vore då en lögn.");

        services.Single(d =>
                d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IBranschgruppProvider))
            .ImplementationInstance.ShouldNotBeNull();
    }

    [Fact]
    public void AddCvReview_ShouldRegisterTheLanguageListsByInstance_SoAMissingListStopsTheHost()
    {
        // Both lexicons refuse to construct when a CV language has no list (ADR 0191 D3), and only
        // an instance registration runs that check while the host is being built.
        var services = new ServiceCollection().AddCvReview();

        services.Single(d =>
                d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IClicheLexicon))
            .ImplementationInstance.ShouldNotBeNull();

        services.Single(d =>
                d.ServiceType == typeof(Jobbliggaren.Application.KnowledgeBank.Abstractions.IVerbMapper))
            .ImplementationInstance.ShouldNotBeNull();
    }
}
