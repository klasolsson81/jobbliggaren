using System.Text;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// The mode's own handling around a run (#2365, ADR 0197): what it does with a run it cannot compose
/// and with a line it cannot write. A run over stored originals is in
/// <c>Jobbliggaren.Worker.IntegrationTests</c>.
/// </summary>
public class CvImportReplayModeTests
{
    [Fact]
    public async Task ARunThatCannotBeComposed_WritesOneLineThatSaysSo_AndReturnsOne()
    {
        var stdout = new StringWriter();

        var exitCode = await CvImportReplayMode.RunAsync(
            stdout, _ => null, _ => throw new FileNotFoundException(), CancellationToken.None);

        exitCode.ShouldBe(1);
        var line = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldContain("\"result\":\"Failed\"");
        line.ShouldContain("\"failure\":\"System.InvalidOperationException\"");
    }

    // A closed pipe: `docker compose run` whose reader has gone.
    [Fact]
    public async Task ALineThatCannotBeWritten_EndsWithExitCodeOne_AndNoExceptionLeavesTheMode()
    {
        var exitCode = await CvImportReplayMode.RunAsync(
            new ClosedPipe(), _ => null, _ => throw new FileNotFoundException(), CancellationToken.None);

        exitCode.ShouldBe(1);
    }

    private sealed class ClosedPipe : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteLineAsync(string? value) => throw new IOException("Broken pipe");
    }
}
