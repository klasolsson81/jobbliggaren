using Jobbliggaren.Infrastructure.CompanyRegister;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Pins where the SCB key may be sent and what a usable key looks like. The key is personal and may
/// not be shared, so a base URL that is one character off must be refused, not followed.
/// </summary>
public class ScbRegisterOptionsTests
{
    [Fact]
    public void TheDefaultBaseUrl_IsScbsVersionedApi_AndIsAllowed()
    {
        var options = new ScbRegisterOptions();

        options.BaseUrl.ShouldBe("https://apiafr.scb.se/v1/");
        ScbRegisterOptions.IsAllowedBaseUrl(options.BaseUrl).ShouldBeTrue();
        options.Enabled.ShouldBeFalse();
        options.ApiKey.ShouldBeNull();
        options.PageLimit.ShouldBe(5000);
    }

    [Theory]
    [InlineData("https://apiafr.scb.se/v2/")]
    [InlineData("https://APIAFR.SCB.SE/v1/")] // Uri lower-cases the host
    public void ABaseUrlOnTheSameHost_IsAllowed(string baseUrl) =>
        ScbRegisterOptions.IsAllowedBaseUrl(baseUrl).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("apiafr.scb.se/v1/")]                       // not absolute
    [InlineData("http://apiafr.scb.se/v1/")]                // the key in clear text
    [InlineData("https://apiafr.scb.se/v1")]                // no trailing slash: a relative path would replace v1
    [InlineData("https://apiafr.scb.se:8443/v1/")]          // another port
    [InlineData("https://privateapi.scb.se/nv0101/v1/sokpavar/")] // the certificate API
    [InlineData("https://api.scb.se/v1/")]
    [InlineData("https://apiafr.scb.se.example.org/v1/")]   // SCB's host as a prefix of another
    [InlineData("https://example.org/apiafr.scb.se/v1/")]   // SCB's host as a path
    [InlineData("https://user@apiafr.scb.se/v1/")]
    [InlineData("https://apiafr.scb.se@example.org/v1/")]   // SCB's host as user info
    [InlineData("https://apiafr.scb.se/v1/?x=1")]
    [InlineData("https://apiafr.scb.se/v1/#x")]
    public void AnyOtherBaseUrl_IsRefused(string? baseUrl) =>
        ScbRegisterOptions.IsAllowedBaseUrl(baseUrl).ShouldBeFalse();

    [Theory]
    [InlineData("abcDEF0123456789")]
    [InlineData("a-b_c.d~e+f/g=hi")]
    [InlineData("00000000-0000-4000-8000-000000000000")]
    [InlineData("  padded-on-both-sides\n")] // a file's trailing newline is trimmed, not refused
    public void AKeyOfLettersDigitsAndTheListedMarks_IsUsable(string key) =>
        ScbRegisterOptions.IsUsableApiKey(key).ShouldBeTrue();

    [Fact]
    public void AKey_IsUsableUpTo512Characters_AndNotBeyond()
    {
        ScbRegisterOptions.IsUsableApiKey(new string('a', 512)).ShouldBeTrue();
        ScbRegisterOptions.IsUsableApiKey(new string('a', 513)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two words")]
    [InlineData("line-one\nline-two")]            // a header injected through a second line
    [InlineData("line-one\r\nX-Other: value")]
    [InlineData("tab\tseparated")]
    [InlineData("fifteen-chars-x")]                // one short of the shortest key accepted
    [InlineData("label:0123456789abcdef0123")]    // a key behind a label: the colon is not a key character
    [InlineData("\"0123456789abcdef0123\"")]      // a quoted key
    [InlineData("nyckel-med-å")]                  // not ASCII: it would not survive a header as written
    public void AnythingElse_IsNotAUsableKey(string? key) =>
        ScbRegisterOptions.IsUsableApiKey(key).ShouldBeFalse();
}
