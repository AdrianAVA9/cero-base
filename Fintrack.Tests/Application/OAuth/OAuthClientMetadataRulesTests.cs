using Fintrack.Server.Application.OAuth;
using Fintrack.Tests.Abstractions;
using FluentAssertions;

namespace Fintrack.Tests.Application.OAuth;

public sealed class OAuthClientMetadataRulesTests : BaseUnitTest
{
    private static readonly string[] ValidRedirects = ["https://client.example/callback"];

    // ── Redirect URIs ───────────────────────────────────────────────

    [Theory]
    [InlineData("https://client.example/callback")]
    [InlineData("https://client.example/callback?x=1")]
    [InlineData("http://localhost/callback")]
    [InlineData("http://localhost:8080/callback")]
    [InlineData("http://127.0.0.1/callback")]
    [InlineData("http://[::1]:5000/callback")]
    [InlineData("cursor://anysphere.cursor-retrieval/oauth/callback")]
    [InlineData("com.example.app:/oauth2redirect")]
    public void ValidateRedirectUri_Should_Accept(string redirectUri)
    {
        OAuthClientMetadataRules.ValidateRedirectUri(redirectUri).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/relative")]
    [InlineData("client.example/callback")]
    [InlineData("http://client.example/callback")]
    [InlineData("http://192.168.1.10/callback")]
    [InlineData("https://client.example/callback#fragment")]
    [InlineData("javascript:alert(1)")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("vbscript:msgbox(1)")]
    public void ValidateRedirectUri_Should_Reject(string? redirectUri)
    {
        OAuthClientMetadataRules.ValidateRedirectUri(redirectUri).Should().NotBeNull();
    }

    [Fact]
    public void ValidateRedirectUri_Should_Reject_When_TooLong()
    {
        var redirectUri = "https://client.example/" + new string('a', OAuthClientMetadataRules.MaxRedirectUriLength);

        OAuthClientMetadataRules.ValidateRedirectUri(redirectUri).Should().NotBeNull();
    }

    // ── Whole metadata ──────────────────────────────────────────────

    [Fact]
    public void Validate_Should_Pass_When_OnlyRedirectUrisAreGiven()
    {
        OAuthClientMetadataRules.Validate(ValidRedirects, null, null, null, null).Should().BeNull();
    }

    [Fact]
    public void Validate_Should_Pass_When_AllSupportedValuesAreGiven()
    {
        var error = OAuthClientMetadataRules.Validate(
            ValidRedirects, "Client", ["authorization_code", "refresh_token"], ["code"], "native");

        error.Should().BeNull();
    }

    [Fact]
    public void Validate_Should_FailWithInvalidRedirectUri_When_RedirectUrisMissingOrEmpty()
    {
        OAuthClientMetadataRules.Validate(null, null, null, null, null)!.Code.Should().Be("invalid_redirect_uri");
        OAuthClientMetadataRules.Validate([], null, null, null, null)!.Code.Should().Be("invalid_redirect_uri");
    }

    [Fact]
    public void Validate_Should_FailWithInvalidRedirectUri_When_TooManyRedirectUris()
    {
        var redirects = Enumerable.Range(0, OAuthClientMetadataRules.MaxRedirectUris + 1)
            .Select(i => $"https://client.example/callback{i}")
            .ToArray();

        OAuthClientMetadataRules.Validate(redirects, null, null, null, null)!.Code.Should().Be("invalid_redirect_uri");
    }

    [Fact]
    public void Validate_Should_FailWithInvalidRedirectUri_When_AnyRedirectUriIsUnsafe()
    {
        var error = OAuthClientMetadataRules.Validate(
            ["https://client.example/callback", "javascript:alert(1)"], null, null, null, null);

        error!.Code.Should().Be("invalid_redirect_uri");
    }

    [Fact]
    public void Validate_Should_Fail_When_ClientNameIsTooLong()
    {
        var name = new string('n', OAuthClientMetadataRules.MaxClientNameLength + 1);

        OAuthClientMetadataRules.Validate(ValidRedirects, name, null, null, null)!.Code
            .Should().Be("invalid_client_metadata");
    }

    [Theory]
    [InlineData("refresh_token")]
    [InlineData("authorization_code,client_credentials")]
    [InlineData("authorization_code,password")]
    [InlineData("implicit")]
    public void Validate_Should_Fail_When_GrantTypesAreUnsupported(string grantTypes)
    {
        var error = OAuthClientMetadataRules.Validate(ValidRedirects, null, grantTypes.Split(','), null, null);

        error!.Code.Should().Be("invalid_client_metadata");
    }

    [Theory]
    [InlineData("token")]
    [InlineData("code,token")]
    [InlineData("id_token")]
    public void Validate_Should_Fail_When_ResponseTypesAreUnsupported(string responseTypes)
    {
        var error = OAuthClientMetadataRules.Validate(ValidRedirects, null, null, responseTypes.Split(','), null);

        error!.Code.Should().Be("invalid_client_metadata");
    }

    [Fact]
    public void Validate_Should_Fail_When_ApplicationTypeIsUnknown()
    {
        OAuthClientMetadataRules.Validate(ValidRedirects, null, null, null, "service")!.Code
            .Should().Be("invalid_client_metadata");
    }

    // ── Application type and name ───────────────────────────────────

    [Theory]
    [InlineData("https://client.example/callback", null, "web")]
    [InlineData("https://client.example/callback", "web", "web")]
    [InlineData("https://client.example/callback", "native", "native")]
    [InlineData("http://127.0.0.1/callback", null, "native")]
    [InlineData("http://localhost:3000/callback", "web", "native")]
    [InlineData("myapp://callback", null, "native")]
    public void ResolveApplicationType_Should_TreatDeviceRedirectsAsNative(
        string redirectUri, string? requested, string expected)
    {
        OAuthClientMetadataRules.ResolveApplicationType([redirectUri], requested).Should().Be(expected);
    }

    [Theory]
    [InlineData("  Claude  ", "Claude")]
    [InlineData("Cla\u0000ude\r\n", "Claude")]
    [InlineData(null, "Unnamed application")]
    [InlineData("   ", "Unnamed application")]
    public void NormalizeClientName_Should_TrimAndStripControlCharacters(string? input, string expected)
    {
        OAuthClientMetadataRules.NormalizeClientName(input).Should().Be(expected);
    }
}
