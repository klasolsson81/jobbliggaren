namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// What the architecture rules count as the CV import replay (#2365, ADR 0197): its two namespaces and
/// the Migrate types that start it. One definition, so the rules about the replay read the same types.
/// </summary>
internal static class CvImportReplayScope
{
    internal const string Application = "Jobbliggaren.Application.Resumes.Replay";
    internal const string Infrastructure = "Jobbliggaren.Infrastructure.Resumes.Replay";
    internal const string MigrateTypePrefix = "Jobbliggaren.Migrate.CvImportReplay";

    /// <summary>Takes the full name of a top-level type; a nested type is asked about by the type that declares it.</summary>
    internal static bool Holds(string typeName) =>
        typeName.StartsWith(Application + ".", StringComparison.Ordinal)
        || typeName.StartsWith(Infrastructure + ".", StringComparison.Ordinal)
        || typeName.StartsWith(MigrateTypePrefix, StringComparison.Ordinal);
}
