using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateNotificationMailConsent;

/// <summary>
/// #1665 — the version a client sends stands beside the e-mail consent's text, and the server compares it with its
/// constant. A grant is evidence of the text that was shown (GDPR Art. 7(1)), so a changed text takes a new version, in
/// the catalogues and here. Only then is it decided anew whether the new text still says that Good matches are listed.
/// </summary>
public class MailConsentTextVersionTests
{
    // The SHA-256 of each language's text at the version the server knows.
    [Theory]
    [InlineData("sv", "0197EC08D503B0E4860B321849798BF617AE3553C17CFD50E0A2CD05522614AB")]
    [InlineData("en", "D2C7ABA2D7CF5A69FB3E4E3A1BB1AFEB644CF4B006562B7BC58D4A8C5169A8CF")]
    public void TheText_IsTheOneItsVersionStandsFor(string language, string textHash)
    {
        var consent = Consent(language);

        consent.GetProperty("textVersion").GetString().ShouldBe(UpdateNotificationMailConsentCommand.TextCoveringGoodMatches);
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(consent.GetProperty("toggleDescription").GetString()!)))
            .ShouldBe(textHash, "the text has changed: give it a new textVersion in both languages, and decide what a grant of it covers");
    }

    private static JsonElement Consent(string language)
    {
        var relative = Path.Combine("web", "jobbliggaren-web", "messages", language, "settings.json");
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return JsonDocument.Parse(File.ReadAllText(candidate)).RootElement.GetProperty("notificationMailConsent").Clone();
        }

        throw new FileNotFoundException($"Could not find {relative} by walking up from {AppContext.BaseDirectory}.");
    }
}
