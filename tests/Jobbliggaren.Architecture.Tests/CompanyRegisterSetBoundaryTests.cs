using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// The boundaries of the deletion of stored rows by set file (#2403, ADR 0198 Amendment
/// 2026-12-15 (2)). <c>CompanyRegister.Purge</c> is the one place <c>company_register</c>
/// is hard-deleted from, and it holds organisation numbers that are handled as personal data. So who may reach it
/// is pinned by namespace, which statements may delete from the register is pinned by a source sweep,
/// and that it logs nothing is pinned fail-closed.
///
/// <para>The dependency sweeps read IL over every production assembly, the way
/// <see cref="CvImportReplayBoundaryTests"/> does. Compiler-generated types are folded into the type
/// that declares them.</para>
/// </summary>
public class CompanyRegisterSetBoundaryTests
{
    private const string Purge = "Jobbliggaren.Infrastructure.CompanyRegister.Purge";
    private const string MigrateTypePrefix = "Jobbliggaren.Migrate.CompanyRegisterSet";
    private const string Modes = "Jobbliggaren.Migrate.CompanyRegisterSetModes";

    private const string PurgeFolder = "src/Jobbliggaren.Infrastructure/CompanyRegister/Purge";
    private const string PurgeStatements = "Jobbliggaren.Infrastructure/CompanyRegister/Purge/CompanyRegisterSetSql.cs";

    private const string MigrateFolder = "src/Jobbliggaren.Migrate";

    [Fact]
    public void ThePurge_IsReachedFromTheMigrateModesAndFromNoHost()
    {
        var outside = DependantsOf(Purge)
            .Where(type => !type.StartsWith(Purge + ".", StringComparison.Ordinal))
            .ToList();

        // No type of the Api, of the Worker, of any other Migrate mode or of the rest of Infrastructure:
        // the deletion is not a job, not a hosted service and has no endpoint.
        outside.ShouldAllBe(type => type.StartsWith(MigrateTypePrefix, StringComparison.Ordinal));

        // The vacuity guard: the modes do reach it, so the sweep sees a dependency when there is one.
        outside.ShouldContain(Modes);
    }

    [Fact]
    public void ThePurgeTypes_AreNoHostedServiceAndNoMediatorMessageOrHandler()
    {
        var purgeTypes = ProductionAssemblies.ReflectedTypes()
            .Where(type => (type.Namespace is { } ns && ns.StartsWith(Purge, StringComparison.Ordinal))
                || (type.FullName is { } name && name.StartsWith(MigrateTypePrefix, StringComparison.Ordinal)))
            .ToList();

        purgeTypes.ShouldContain(type => type.FullName == Purge + ".CompanyRegisterSetDeleter");
        purgeTypes.ShouldContain(type => type.FullName == Modes);

        var offenders = purgeTypes
            .Where(type => type.GetInterfaces().Any(i =>
                i.FullName is { } name
                && (name.StartsWith("Mediator.", StringComparison.Ordinal)
                    || name == "Microsoft.Extensions.Hosting.IHostedService")))
            .Select(type => type.FullName)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // The sync only ever marks a row Deregistered (ADR 0091 D7). A second statement that deletes from
    // the register would be a deletion without the Purge's count, cutoff, lock and audit row.
    [Fact]
    public void OnlyThePurge_DeletesFromTheRegister()
    {
        var src = Path.Combine(RepoSourceText.Root(), "src");

        var deleting = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(file => DeletesFromTheRegister(StripComments(File.ReadAllText(file))))
            .Select(file => Path.GetRelativePath(src, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Exactly one file, and it is the Purge's own statements: this is also the vacuity guard, since
        // a sweep that sees nothing could not find the one DELETE that is meant to be there.
        deleting.ShouldBe([PurgeStatements]);
    }

    [Fact]
    public void TheRegisterDeleteScan_SeesTheFormsItGuardsAgainst()
    {
        DeletesFromTheRegister("""
            const string Sql = "DELETE FROM public.company_register WHERE organization_number = ANY(@set)";
            """).ShouldBeTrue("the Purge's own form, schema-qualified");
        DeletesFromTheRegister("cmd.CommandText = \"delete from company_register where status = 'Deregistered';\";")
            .ShouldBeTrue("lower case");
        DeletesFromTheRegister("""
            await db.Database.ExecuteSqlRawAsync("DELETE FROM \"public\".\"company_register\" WHERE x = @p0", x);
            """).ShouldBeTrue("a quoted schema and table");
        DeletesFromTheRegister("migrationBuilder.Sql(\"TRUNCATE TABLE company_register;\");").ShouldBeTrue();
        DeletesFromTheRegister("await db.Database.ExecuteSqlRawAsync(\"TRUNCATE company_register;\", ct);")
            .ShouldBeTrue();
        DeletesFromTheRegister("""
            await db.Set<ScbCompanyRegisterEntry>()
                .Where(e => e.Status == CompanyRegisterStatus.Deregistered)
                .ExecuteDeleteAsync(ct);
            """).ShouldBeTrue("a chained bulk delete spans lines");
        DeletesFromTheRegister("db.Set<ScbCompanyRegisterEntry>().Remove(entry);").ShouldBeTrue();
        DeletesFromTheRegister("db.Set<ScbCompanyRegisterEntry>().RemoveRange(entries);").ShouldBeTrue();

        DeletesFromTheRegister("migrationBuilder.Sql(\"DELETE FROM company_watch_criterion_members;\");")
            .ShouldBeFalse("the member table is derived from the register, and is not the register");
        DeletesFromTheRegister("""
            UPDATE company_register SET status = 'Deregistered' WHERE synced_at < @run_started_at;
            """).ShouldBeFalse("the sweep marks, it does not delete");
        DeletesFromTheRegister("await db.Set<ScbCompanyRegisterEntry>().Where(e => e.Id == id).ExecuteUpdateAsync(s => s, ct);")
            .ShouldBeFalse("an update is not a delete");
        DeletesFromTheRegister(StripComments("// never DELETE FROM company_register here")).ShouldBeFalse(
            "a comment describing the forbidden statement is not the statement");
    }

    // K1 of the security-auditor's conditions: the modes set up no logger and the Purge logs nothing.
    // Fail-closed: any logging surface at all is the finding, whatever it would carry.
    [Fact]
    public void ThePurgeAndItsModes_HaveNoLoggingSurface()
    {
        var root = RepoSourceText.Root();
        List<string> Sources(string folder, string pattern) =>
            [.. Directory.EnumerateFiles(
                    Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar)), pattern)
                .Select(file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'))];

        // By pattern, so that a file added to either side is swept without being listed.
        var sources = Sources(PurgeFolder, "*.cs").Concat(Sources(MigrateFolder, "CompanyRegisterSet*.cs")).ToList();

        // The vacuity guard: both folders are read.
        sources.ShouldContain(PurgeFolder + "/CompanyRegisterSetDeleter.cs");
        sources.ShouldContain(MigrateFolder + "/CompanyRegisterSetModes.cs");

        foreach (var relativePath in sources)
        {
            var source = File.ReadAllText(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

            OrgNrSurfaceScan.FindLoggingSurface(source, []).ShouldBeEmpty(
                $"{relativePath} has a logging surface. The company-register set operations print one line of "
                + "counts and never a log line (ADR 0198; security-auditor K1).");
        }
    }

    // The deleter's EF context is the one place EF could log a statement with its parameters, the set.
    [Fact]
    public void TheDeletersContext_LogsToTheNullLoggerFactory_AndNeverSensitiveData()
    {
        var source = StripComments(File.ReadAllText(Path.Combine(
            RepoSourceText.Root(), "src", "Jobbliggaren.Infrastructure", "CompanyRegister", "Purge",
            "CompanyRegisterSetDeleter.cs")));

        source.ShouldContain("UseLoggerFactory(NullLoggerFactory.Instance)");
        source.ShouldNotContain("EnableSensitiveDataLogging");
        source.ShouldNotContain("EnableDetailedErrors");
    }

    private const string RegisterSet = @"\bSet<ScbCompanyRegisterEntry>\(\)";

    private static bool DeletesFromTheRegister(string code) =>
        Regex.IsMatch(code, RegisterSet + @"\s*\.\s*Remove(?:Range)?\s*\(")
        || Regex.IsMatch(code, RegisterSet + @"[^;]*?\.ExecuteDelete(?:Async)?\s*\(")
        || Regex.IsMatch(code, @"\b(\w+)\s*=\s*[^;]*?" + RegisterSet
            + @"[^;]*;[\s\S]*?\b\1\s*(?:\.[^;]*?)?\.ExecuteDelete(?:Async)?\s*\(")
        || Regex.IsMatch(
            code,
            @"\b(?:DELETE\s+FROM|TRUNCATE(?:\s+TABLE)?(?:\s+ONLY)?)\s+(?:[\\""]*\w+[\\""]*\.)?[\\""]*company_register\b",
            RegexOptions.IgnoreCase);

    // Remove line, block and XML-doc comments while leaving string literals intact (parity
    // JobAdHardDeleteGuardTests).
    private static string StripComments(string source) =>
        Regex.Replace(
            source,
            @"(?<comment>//[^\n]*|/\*[\s\S]*?\*/)|(?<keep>@?""(?:[^""\\\n]|\\.|"""")*""|""""""[\s\S]*?"""""")",
            m => m.Groups["keep"].Success ? m.Groups["keep"].Value : " ");

    private static List<string> DependantsOf(string typeOrNamespace) =>
        [.. ProductionAssemblies.All
            .SelectMany(assembly => assembly.ArchTypes().That().HaveDependencyOn(typeOrNamespace).GetTypes())
            .Select(DeclaringName)
            .Where(name => name != typeOrNamespace)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static string DeclaringName(Type type)
    {
        var outermost = type;
        while (outermost.DeclaringType is { } declaring)
            outermost = declaring;
        return outermost.FullName!;
    }
}
