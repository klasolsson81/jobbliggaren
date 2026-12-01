using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Infrastructure.Security;

namespace Jobbliggaren.Migrate;

/// <summary>
/// What the <c>replay-cv-import</c> mode reads from its environment. It holds the connection string and
/// the master key, so it is a class whose <c>ToString</c> shows neither.
/// </summary>
internal sealed class CvImportReplayInputs
{
    internal const string ReleaseCommitVariable = "CV_REPLAY_RELEASE_COMMIT";

    private CvImportReplayInputs(
        string appConnectionString, FieldEncryptionOptions fieldEncryption, StatedReleaseCommit commit)
    {
        AppConnectionString = appConnectionString;
        FieldEncryption = fieldEncryption;
        Commit = commit;
    }

    public string AppConnectionString { get; }

    public FieldEncryptionOptions FieldEncryption { get; }

    public StatedReleaseCommit Commit { get; }

    /// <summary>
    /// The three secrets-bearing values resolve through the <c>_FILE</c> seam the box uses. The release
    /// commit is the run's one argument; a value that is not 7 to 40 hexadecimal characters is refused
    /// and never echoed.
    /// </summary>
    public static CvImportReplayInputs Read(Func<string, string?> getEnv, Func<string, string> readFile)
    {
        string Required(string name) =>
            MigrateEnv.Resolve(name, getEnv, readFile)
            ?? throw new InvalidOperationException($"Missing configuration: '{name}' or '{name}_FILE'.");

        var appConnectionString = Required("MIGRATE_APP_CONNECTION_STRING");
        var fieldEncryption = new FieldEncryptionOptions
        {
            Provider = MigrateEnv.Resolve("FieldEncryption__Provider", getEnv, readFile) ?? FieldEncryptionOptions.LocalProvider,
            LocalMasterKeyBase64 = Required("FieldEncryption__LocalMasterKeyBase64"),
            LocalMasterKeyId = Required("FieldEncryption__LocalMasterKeyId"),
        };

        if (!StatedReleaseCommit.TryParse(getEnv(ReleaseCommitVariable), out var commit))
            throw new FormatException($"'{ReleaseCommitVariable}' is not a commit id.");

        return new CvImportReplayInputs(appConnectionString, fieldEncryption, commit);
    }

    public override string ToString() => nameof(CvImportReplayInputs);
}
