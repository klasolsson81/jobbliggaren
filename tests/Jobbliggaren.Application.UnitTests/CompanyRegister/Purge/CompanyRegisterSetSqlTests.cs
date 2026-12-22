using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister.Purge;

/// <summary>
/// The connections the set operations open (#2403, ADR 0198; security-auditor K1 and Minor 2). The
/// export and the measurement read through a session whose transactions start read-only, and no
/// connection has error detail on, since with it a database error quotes the row it failed on. That the
/// read-only session refuses a write against a real server is in
/// <c>Jobbliggaren.Worker.IntegrationTests</c> (<c>CompanyRegisterSetExporterTests</c>).
/// </summary>
public class CompanyRegisterSetSqlTests
{
    private const string Password = "SENTINEL-PASSWORD-4471";
    private const string App = "Host=db.invalid;Database=jobbliggaren;Username=app;Password=" + Password;

    [Fact]
    public void ReadOnlyConnectionString_StartsEveryTransactionReadOnly()
    {
        var builder = new NpgsqlConnectionStringBuilder(CompanyRegisterSetSql.ReadOnlyConnectionString(App));

        builder.Options.ShouldBe("-c default_transaction_read_only=on");
        CompanyRegisterSetSql.ReadOnlySession.ShouldBe("-c default_transaction_read_only=on");
    }

    [Fact]
    public void WritingConnectionString_SetsNoSessionOptions()
    {
        var builder = new NpgsqlConnectionStringBuilder(CompanyRegisterSetSql.WritingConnectionString(App));

        builder.Options.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void BothConnectionStrings_AreUnpooled_WithoutErrorDetail_AndNamed()
    {
        foreach (var connectionString in new[]
                 {
                     CompanyRegisterSetSql.ReadOnlyConnectionString(App),
                     CompanyRegisterSetSql.WritingConnectionString(App),
                 })
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            builder.IncludeErrorDetail.ShouldBeFalse();
            builder.Pooling.ShouldBeFalse();
            builder.ApplicationName.ShouldBe("jbl-company-register-set");
            builder.GssEncryptionMode.ShouldBe(GssEncryptionMode.Disable);
            builder.Host.ShouldBe("db.invalid");
        }
    }

    public static TheoryData<string> RefusedConnectionStrings() =>
    [
        App + ";Include Error Detail=true",
        App + ";Options=-c search_path=public",
    ];

    [Theory]
    [MemberData(nameof(RefusedConnectionStrings))]
    public void BothConnectionStrings_RefuseErrorDetailAndExistingOptions_WithoutEchoingTheString(string connectionString)
    {
        var readOnly = Should.Throw<InvalidOperationException>(() => CompanyRegisterSetSql.ReadOnlyConnectionString(connectionString));
        var writing = Should.Throw<InvalidOperationException>(() => CompanyRegisterSetSql.WritingConnectionString(connectionString));

        readOnly.Message.ShouldNotContain(Password);
        writing.Message.ShouldNotContain(Password);
    }

    [Theory]
    [MemberData(nameof(RefusedConnectionStrings))]
    public void EveryOperation_RefusesSuchAConnectionString_WhenItIsBuilt(string connectionString)
    {
        Should.Throw<InvalidOperationException>(() => new CompanyRegisterSetExporter(connectionString));
        Should.Throw<InvalidOperationException>(() => new CompanyRegisterSetMeasurer(connectionString));
        Should.Throw<InvalidOperationException>(() => new CompanyRegisterSetDeleter(connectionString));
    }

    [Fact]
    public void TheLockIsTheSelfExcludingWriterLock_AndDoesNotWait()
    {
        // SHARE ROW EXCLUSIVE conflicts with ROW EXCLUSIVE (every INSERT/UPDATE/DELETE), with SHARE
        // UPDATE EXCLUSIVE (VACUUM, ANALYZE) and with itself, and lets readers through. NOWAIT raises
        // lock_not_available at once instead of queueing behind a sync.
        CompanyRegisterSetSql.LockTable.ShouldBe("LOCK TABLE public.company_register IN SHARE ROW EXCLUSIVE MODE NOWAIT;");
        CompanyRegisterSetSql.LockNotAvailableSqlState.ShouldBe("55P03");
    }

    [Fact]
    public void TheVacuumIsPlain_NeverFull()
    {
        CompanyRegisterSetSql.Vacuum.ShouldBe("VACUUM public.company_register;");
        CompanyRegisterSetSql.VacuumCommandTimeoutSeconds.ShouldBe(600);
        CompanyRegisterSetSql.CommandTimeoutSeconds.ShouldBe(120);
    }

    // K2: the set is one bound array parameter and never part of a statement's text.
    [Fact]
    public void EveryStatementThatTakesTheSet_BindsItAsOneArrayParameter()
    {
        foreach (var statement in new[]
                 {
                     CompanyRegisterSetSql.MeasureSet,
                     CompanyRegisterSetSql.CountMemberRows,
                     CompanyRegisterSetSql.CountDeletable,
                     CompanyRegisterSetSql.DeleteSet,
                     CompanyRegisterSetSql.CountBeginningWith1OutsideSet,
                 })
        {
            statement.ShouldContain("organization_number = ANY(@set)");
        }
    }

    [Fact]
    public void TheDeletion_CarriesTheCutoffInItsOwnStatement() =>
        CompanyRegisterSetSql.DeleteSet.ShouldContain("synced_at <= @cutoff");

    // K10: the group number of the estates' set is a constant of the statement's text, the one the
    // parser's rule uses, and never an input.
    [Fact]
    public void TheEstatesStatements_CarryTheGroupNumberInTheirText_AndTakeNoParameterForIt()
    {
        var prefix = $"organization_number LIKE '{CompanyRegisterSetKindRules.EstateGroupNumber}%'";

        foreach (var statement in new[]
                 {
                     CompanyRegisterSetSql.CountBeginningWith1NotSyncedAfter,
                     CompanyRegisterSetSql.SelectBeginningWith1NotSyncedAfter,
                     CompanyRegisterSetSql.CountBeginningWith1OutsideSet,
                 })
        {
            statement.ShouldContain(prefix);
            Parameters(statement).ShouldBeSubsetOf(["@active", "@cutoff", "@set"]);
        }

        CompanyRegisterSetSql.CountBeginningWith1NotSyncedAfter.ShouldContain("synced_at <= @cutoff");
        CompanyRegisterSetSql.SelectBeginningWith1NotSyncedAfter.ShouldContain("synced_at <= @cutoff");
        // Any status is selected: an Active row is a refusal, never a filter.
        CompanyRegisterSetSql.SelectBeginningWith1NotSyncedAfter.ShouldNotContain("status");
        CompanyRegisterSetSql.SelectAtStamp.ShouldNotContain("status");
    }

    // The stamped export selects by equality, so it cannot reach a row of another run.
    [Fact]
    public void TheStampedStatements_SelectByEquality_AndNotByPrefix()
    {
        foreach (var statement in new[] { CompanyRegisterSetSql.CountAtStamp, CompanyRegisterSetSql.SelectAtStamp })
        {
            statement.ShouldContain("synced_at = @stamp");
            statement.ShouldNotContain("LIKE");
        }
    }

    private static string[] Parameters(string statement) =>
        [.. System.Text.RegularExpressions.Regex.Matches(statement, "@[a-z_]+").Select(match => match.Value).Distinct()];
}
