using System.Text.Json;
using Jobbliggaren.Application.Admin.ServiceObservations;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Admin.ServiceObservations;

/// <summary>
/// #2403 (ADR 0159, amendment 2026-12-22) — the admin card says how far back a completed register run was looked for,
/// and that number is written in the web app's message files. It must be the window the API asks with.
/// </summary>
public sealed class CompanyRegisterWindowMirrorsAdminCopyTests
{
    [Theory]
    [InlineData("sv", "dygnen")]
    [InlineData("en", "days")]
    public void NoneRecorded_NamesTheWindowTheApiAsksWith(string locale, string unit)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(MessagesPath(locale)));

        document.RootElement
            .GetProperty("overview").GetProperty("services").GetProperty("register").GetProperty("noneRecorded")
            .GetString()
            .ShouldNotBeNull()
            .ShouldContain($" {ServiceObservationLimits.CompanyRegisterWindow.TotalDays}\u00a0{unit}");
    }

    private static string MessagesPath(string locale)
    {
        var relative = Path.Combine("web", "jobbliggaren-web", "messages", locale, "admin.json");

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException($"Could not find {relative} by walking up from {AppContext.BaseDirectory}.");
    }
}
