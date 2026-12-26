using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateNotificationMailConsent;

/// <summary>
/// #1665 — the version a client sends stands beside the e-mail consent's text, and the server compares it with its
/// constant. A grant is evidence of the text that was shown (GDPR Art. 7(1)), so a changed text takes a new version, in
/// the catalogues and here. Only then is it decided anew whether the new text still says that Top and Good matches are listed.
/// </summary>
public class MailConsentTextVersionTests
{
    // The SHA-256 of each language's text at the version the server knows.
    [Theory]
    [InlineData("sv", "DC8E32ADC75B0C272B7BFD9CE2DC46565ECDDB09605F96F8816BCA4213B749D7")]
    [InlineData("en", "8E167D4522CBE2CBB5CA4904D836517ED2AD3EC3F787C26E9FA446F8FDE50945")]
    public void TheText_IsTheOneItsVersionStandsFor(string language, string textHash)
    {
        var consent = Consent(language);

        consent.GetProperty("textVersion").GetString().ShouldBe(UpdateNotificationMailConsentCommand.TextCoveringTheReport);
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
