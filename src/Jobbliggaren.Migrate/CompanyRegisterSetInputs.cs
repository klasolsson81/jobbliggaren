using System.Globalization;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;

namespace Jobbliggaren.Migrate;

/// <summary>
/// What the three company-register set modes read from their environment (ADR 0198). It holds the
/// connection string, so it is a class whose <c>ToString</c> shows nothing. A value that is refused
/// is named by its variable and never echoed.
/// </summary>
internal sealed class CompanyRegisterSetInputs
{
    internal const string ConnectionStringVariable = "MIGRATE_APP_CONNECTION_STRING";
    internal const string KindVariable = "COMPANY_REGISTER_SET_KIND";
    internal const string StampVariable = "COMPANY_REGISTER_SET_STAMP";
    internal const string ExpectedCountVariable = "COMPANY_REGISTER_SET_EXPECTED_COUNT";
    internal const string PathVariable = "COMPANY_REGISTER_SET_PATH";
    internal const string SizeVariable = "COMPANY_REGISTER_SET_SIZE";
    internal const string NotSyncedAfterVariable = "COMPANY_REGISTER_SET_NOT_SYNCED_AFTER";

    private readonly Func<string, string?> _getEnv;

    private CompanyRegisterSetInputs(
        string appConnectionString, CompanyRegisterSetKind kind, string path, Func<string, string?> getEnv)
    {
        AppConnectionString = appConnectionString;
        Kind = kind;
        Path = path;
        _getEnv = getEnv;
    }

    public string AppConnectionString { get; }

    /// <summary>Which set the run is about. Every mode requires it, and it alone decides the
    /// export's selection, what a line of the file may be, and the audit row's ground.</summary>
    public CompanyRegisterSetKind Kind { get; }

    /// <summary>The set file. A path, not a <c>_FILE</c> variable: the file is not read into a value.</summary>
    public string Path { get; }

    /// <summary>The connection string resolves through the <c>_FILE</c> seam the box uses.</summary>
    public static CompanyRegisterSetInputs Read(Func<string, string?> getEnv, Func<string, string> readFile)
    {
        if (!CompanyRegisterSetKindText.TryParse(getEnv(KindVariable), out var kind))
            throw new CompanyRegisterSetInputException(KindVariable);

        var appConnectionString = MigrateEnv.Resolve(ConnectionStringVariable, getEnv, readFile)
            ?? throw new CompanyRegisterSetInputException(ConnectionStringVariable);

        var path = getEnv(PathVariable);
        if (string.IsNullOrWhiteSpace(path))
            throw new CompanyRegisterSetInputException(PathVariable);

        return new CompanyRegisterSetInputs(appConnectionString, kind, path, getEnv);
    }

    /// <summary>The <c>synced_at</c> value the export of legal forms 21 and 22 selects by:
    /// equality, not a bound. That export is not given a cutoff, and a stated one is refused
    /// instead of ignored.</summary>
    public DateTimeOffset ExportStamp()
    {
        RefuseIfStated(NotSyncedAfterVariable);
        return RequiredInstant(StampVariable);
    }

    /// <summary>The cutoff the export of rows beginning with 1 selects by. That export is not
    /// given a stamp, and a stated one is refused instead of ignored.</summary>
    public DateTimeOffset ExportNotSyncedAfter()
    {
        RefuseIfStated(StampVariable);
        return RequiredInstant(NotSyncedAfterVariable);
    }

    /// <summary>The rows an export or a deletion must find. There is no default: an operation that
    /// is not told what to expect does not run.</summary>
    public int ExpectedCount() => RequiredPositive(ExpectedCountVariable);

    /// <summary>The number of lines the set file is stated to have.</summary>
    public int Size() => RequiredPositive(SizeVariable);

    public DateTimeOffset NotSyncedAfter() => RequiredInstant(NotSyncedAfterVariable);

    public DateTimeOffset? NotSyncedAfterIfStated() =>
        string.IsNullOrWhiteSpace(_getEnv(NotSyncedAfterVariable)) ? null : NotSyncedAfter();

    private void RefuseIfStated(string name)
    {
        if (!string.IsNullOrWhiteSpace(_getEnv(name)))
            throw new CompanyRegisterSetInputException(name);
    }

    private DateTimeOffset RequiredInstant(string name) =>
        CompanyRegisterSetTime.TryParse(_getEnv(name), out var value)
            ? value
            : throw new CompanyRegisterSetInputException(name);

    private int RequiredPositive(string name) =>
        int.TryParse(_getEnv(name), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1
            ? value
            : throw new CompanyRegisterSetInputException(name);

    public override string ToString() => nameof(CompanyRegisterSetInputs);
}

/// <summary>A variable that is missing, not in its form, or stated for an operation that does not
/// take it. It carries the variable's name only.</summary>
internal sealed class CompanyRegisterSetInputException(string variable)
    : Exception($"'{variable}' is missing, not in its form, or not taken by this operation.")
{
    public string Variable { get; } = variable;
}
