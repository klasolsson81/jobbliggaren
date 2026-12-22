using Jobbliggaren.Infrastructure.CompanyRegister.Purge;

namespace Jobbliggaren.Migrate;

/// <summary>
/// The three company-register set modes (ADR 0198 Amendment 2026-12-15 (2), ADR 0033 amendment): the
/// export that writes a set file for stored rows the sync no longer delivers, the measurement that
/// counts what a set file reaches, and the deletion. Measuring and deleting are separate modes so
/// that no run can delete because a variable was left set: the deletion has no default for the
/// number of rows it must find.
///
/// <para>Each run writes exactly one line to stdout, of counts, timestamps and fixed strings, and
/// never a log line. Of an exception only the type name is ever printed. Each run on the box needs
/// Klas's own GO (docs/runbooks/scb-live-population.md §9).</para>
/// </summary>
internal static class CompanyRegisterSetModes
{
    internal const string Export = "export-company-register-set";
    internal const string Measure = "measure-company-register-set";
    internal const string Delete = "delete-company-register-set";

    internal const int ExitRefused = 3;
    internal const int ExitLockNotAvailable = 4;

    internal static Task<int> RunAsync(string mode, TextWriter stdout, CancellationToken cancellationToken) =>
        RunAsync(mode, stdout, Environment.GetEnvironmentVariable, File.ReadAllText, OperateAsync, cancellationToken);

    /// <summary>The operation itself is a parameter, so a test can stand in its place.</summary>
    internal static async Task<int> RunAsync(
        string mode,
        TextWriter stdout,
        Func<string, string?> getEnv,
        Func<string, string> readFile,
        Func<string, CompanyRegisterSetInputs, CancellationToken, Task<CompanyRegisterSetOutcome>> operate,
        CancellationToken cancellationToken)
    {
        // Read on its own, ahead of every other input, so that a line about any of them carries it.
        CompanyRegisterSetKind? kind =
            CompanyRegisterSetKindText.TryParse(getEnv(CompanyRegisterSetInputs.KindVariable), out var stated)
                ? stated
                : null;

        CompanyRegisterSetOutcome outcome;
        try
        {
            var inputs = CompanyRegisterSetInputs.Read(getEnv, readFile);
            outcome = await operate(mode, inputs, cancellationToken);
        }
        catch (CompanyRegisterSetInputException ex)
        {
            outcome = new CompanyRegisterSetOutcome
            {
                Operation = OperationOf(mode),
                Result = CompanyRegisterSetResult.Refused,
                Kind = kind,
                Reason = CompanyRegisterSetRefusal.InvalidInput,
                Input = ex.Variable,
            };
        }
        // A database or file error can quote what it failed on, so its message is never printed.
        catch (Exception ex)
        {
            outcome = new CompanyRegisterSetOutcome
            {
                Operation = OperationOf(mode),
                Result = CompanyRegisterSetResult.Failed,
                Kind = kind,
                ErrorType = ex.GetType().FullName,
            };
        }

        try
        {
            await stdout.WriteLineAsync(CompanyRegisterSetLine.Format(outcome));
        }
        // The line could not be written. The exit code is what is left to say so.
        catch (Exception)
        {
            return 1;
        }

        return outcome.Result switch
        {
            CompanyRegisterSetResult.Exported
                or CompanyRegisterSetResult.Measured
                or CompanyRegisterSetResult.Deleted => 0,
            CompanyRegisterSetResult.Refused => ExitRefused,
            CompanyRegisterSetResult.LockNotAvailable => ExitLockNotAvailable,
            _ => 1,
        };
    }

    internal static Task<CompanyRegisterSetOutcome> OperateAsync(
        string mode, CompanyRegisterSetInputs inputs, CancellationToken cancellationToken) =>
        mode switch
        {
            Export when inputs.Kind == CompanyRegisterSetKind.LegalForms21And22 =>
                CompanyRegisterSetOperations.ExportStampedAsync(
                    inputs.AppConnectionString,
                    inputs.ExportStamp(),
                    inputs.ExpectedCount(),
                    inputs.Path,
                    cancellationToken),
            Export when inputs.Kind == CompanyRegisterSetKind.OrgNrBeginningWith1 =>
                CompanyRegisterSetOperations.ExportBeginningWith1Async(
                    inputs.AppConnectionString,
                    inputs.ExportNotSyncedAfter(),
                    inputs.ExpectedCount(),
                    inputs.Path,
                    cancellationToken),
            Measure =>
                CompanyRegisterSetOperations.MeasureAsync(
                    inputs.AppConnectionString,
                    inputs.Kind,
                    inputs.Path,
                    inputs.Size(),
                    inputs.NotSyncedAfterIfStated(),
                    cancellationToken),
            Delete =>
                CompanyRegisterSetOperations.DeleteAsync(
                    inputs.AppConnectionString,
                    inputs.Kind,
                    inputs.Path,
                    inputs.Size(),
                    inputs.ExpectedCount(),
                    inputs.NotSyncedAfter(),
                    cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

    private static CompanyRegisterSetOperation OperationOf(string mode) =>
        mode switch
        {
            Export => CompanyRegisterSetOperation.Export,
            Measure => CompanyRegisterSetOperation.Measure,
            _ => CompanyRegisterSetOperation.Delete,
        };
}
