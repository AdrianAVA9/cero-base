using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Fintrack.IntegrationTests.Infrastructure;
using Fintrack.Server.Domain.Users;
using Fintrack.Server.Infrastructure.Authorization;
using Fintrack.Server.Infrastructure.OAuth;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.OAuth
{
    /// <summary>
    /// End-to-end OAuth 2.1 authorization code + PKCE flow against the real authentication pipeline
    /// (no <see cref="TestAuthHandler"/>): login cookie → /connect/authorize → /connect/token → API with bearer.
    /// </summary>
    public class AuthorizationCodeFlowTests
        : BaseIntegrationTest, IClassFixture<OAuthIntegrationTestWebAppFactory>
    {
        private const string ClientId = OAuthTestClient.ClientId;
        private const string RedirectUri = OAuthTestClient.RedirectUri;
        private const string Email = "oauth-user@example.com";
        private const string Password = "Str0ng!Passw0rd";
        private const string CategoriesUrl = "/api/v1/expensecategories";

        private readonly OAuthIntegrationTestWebAppFactory _factory;

        public AuthorizationCodeFlowTests(OAuthIntegrationTestWebAppFactory factory) : base(factory)
        {
            _factory = factory;
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();

            await OAuthTestClient.CreateAsync(Scope.ServiceProvider);

            var userManager = Scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await userManager.CreateAsync(
                new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true },
                Password);
            created.Succeeded.Should().BeTrue(string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        // ═══════════════════════════════════════════════════════════════
        // Happy path
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Should_IssueTokens_And_AuthorizeApiCall_When_CodeFlowWithPkceCompletes()
        {
            var client = CreateClient();
            await LoginAsync(client);

            var tokens = await RunCodeFlowAsync(client, $"openid offline_access {Permissions.CategoriesRead}");

            tokens.AccessToken.Should().NotBeNullOrEmpty();
            tokens.RefreshToken.Should().NotBeNullOrEmpty();
            tokens.TokenType.Should().Be("Bearer");

            var response = await GetWithBearerAsync(CategoriesUrl, tokens.AccessToken!);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Should_RotateRefreshToken_When_RefreshTokenIsRedeemed()
        {
            var client = CreateClient();
            await LoginAsync(client);
            var tokens = await RunCodeFlowAsync(client, $"openid offline_access {Permissions.CategoriesRead}");

            var refreshResponse = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = ClientId,
                    ["refresh_token"] = tokens.RefreshToken!
                }));

            refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var refreshed = await ReadTokensAsync(refreshResponse);
            refreshed.AccessToken.Should().NotBeNullOrEmpty();
            refreshed.RefreshToken.Should().NotBeNullOrEmpty().And.NotBe(tokens.RefreshToken);

            var response = await GetWithBearerAsync(CategoriesUrl, refreshed.AccessToken!);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // ═══════════════════════════════════════════════════════════════
        // Scopes limit permissions
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Should_ReturnForbidden_When_TokenLacksScopeForEndpoint()
        {
            var client = CreateClient();
            await LoginAsync(client);

            // The user (default role) may read expenses, but this token was only granted categories:read.
            var tokens = await RunCodeFlowAsync(client, Permissions.CategoriesRead);

            var categories = await GetWithBearerAsync(CategoriesUrl, tokens.AccessToken!);
            var expense = await GetWithBearerAsync($"/api/v1/expenses/{Guid.NewGuid()}", tokens.AccessToken!);

            categories.StatusCode.Should().Be(HttpStatusCode.OK);
            expense.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Theory]
        [InlineData("/api/v1/transactions?year=2026&month=1")]
        [InlineData("/api/v1/dashboard/summary")]
        public async Task Should_ReturnForbidden_When_TokenLacksScopesForAggregateEndpoint(string url)
        {
            var client = CreateClient();
            await LoginAsync(client);

            // These endpoints combine several resources; a token scoped to categories must not read them.
            var tokens = await RunCodeFlowAsync(client, Permissions.CategoriesRead);

            var response = await GetWithBearerAsync(url, tokens.AccessToken!);

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // ═══════════════════════════════════════════════════════════════
        // Protocol rejections
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Should_RedirectToLogin_When_AuthorizeIsCalledWithoutSession()
        {
            var client = CreateClient();
            var (_, challenge) = CreatePkcePair();

            var response = await client.GetAsync(BuildAuthorizeUrl(Permissions.CategoriesRead, challenge));

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            var location = response.Headers.Location!.ToString();
            location.Should().StartWith("/auth/login?returnUrl=");
            Uri.UnescapeDataString(location).Should().Contain("/connect/authorize").And.Contain($"client_id={ClientId}");
        }

        [Fact]
        public async Task Should_RejectAuthorizationRequest_When_PkceChallengeIsMissing()
        {
            var client = CreateClient();
            await LoginAsync(client);

            var url = "/connect/authorize" +
                      $"?client_id={ClientId}" +
                      "&response_type=code" +
                      $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                      $"&scope={Uri.EscapeDataString(Permissions.CategoriesRead)}";

            var response = await client.GetAsync(url);

            GetAuthorizationCode(response).Should().BeNull();
            (await DescribeAsync(response)).Should().Contain("code_challenge");
        }

        [Fact]
        public async Task Should_RejectAuthorizationRequest_When_RedirectUriIsNotRegistered()
        {
            var client = CreateClient();
            await LoginAsync(client);
            var (_, challenge) = CreatePkcePair();

            var response = await client.GetAsync(
                BuildAuthorizeUrl(Permissions.CategoriesRead, challenge, redirectUri: "https://evil.example/callback"));

            // Must NOT redirect to the unregistered URI.
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Should_RejectAuthorizationRequest_When_ImplicitFlowIsRequested()
        {
            var client = CreateClient();
            await LoginAsync(client);

            var url = "/connect/authorize" +
                      $"?client_id={ClientId}" +
                      "&response_type=token" +
                      $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                      $"&scope={Uri.EscapeDataString(Permissions.CategoriesRead)}";

            var response = await client.GetAsync(url);

            (await DescribeAsync(response)).Should().NotContain("access_token=");
            GetAuthorizationCode(response).Should().BeNull();
        }

        [Fact]
        public async Task Should_RejectTokenRequest_When_CodeVerifierIsWrong()
        {
            var client = CreateClient();
            await LoginAsync(client);
            var (_, challenge) = CreatePkcePair();

            var authorize = await client.GetAsync(BuildAuthorizeUrl(Permissions.CategoriesRead, challenge));
            var code = GetAuthorizationCode(authorize);
            code.Should().NotBeNullOrEmpty();

            var response = await RedeemCodeAsync(code!, codeVerifier: CreatePkcePair().Verifier);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("invalid_grant");
        }

        [Fact]
        public async Task Should_RejectTokenRequest_When_PasswordGrantIsUsed()
        {
            var response = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "password",
                    ["client_id"] = ClientId,
                    ["username"] = Email,
                    ["password"] = Password
                }));

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("unsupported_grant_type");
        }

        // ═══════════════════════════════════════════════════════════════
        // Resource server behaviour (cookie + bearer side by side)
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Should_ReturnUnauthorized_When_NoCredentialsAreSent()
        {
            var response = await CreateClient().GetAsync(CategoriesUrl);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            response.Headers.WwwAuthenticate.Should().Contain(h => h.Scheme == "Bearer");
        }

        [Fact]
        public async Task Should_ReturnUnauthorized_When_BearerTokenIsInvalid()
        {
            var response = await GetWithBearerAsync(CategoriesUrl, "not-a-real-token");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Should_StillAuthorizeApiCall_When_OnlyLoginCookieIsSent()
        {
            var client = CreateClient();
            await LoginAsync(client);

            var response = await client.GetAsync(CategoriesUrl);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // ═══════════════════════════════════════════════════════════════
        // Helpers
        // ═══════════════════════════════════════════════════════════════

        private sealed record TokenResult(string? AccessToken, string? RefreshToken, string? TokenType);

        /// <summary>HTTPS base address (the login cookie is Secure) and manual redirects (to inspect Location).</summary>
        private HttpClient CreateClient() =>
            _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        private static async Task LoginAsync(HttpClient client)
        {
            var response = await client.PostAsJsonAsync(
                "/login?useCookies=true",
                new { email = Email, password = Password });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        private async Task<TokenResult> RunCodeFlowAsync(HttpClient loggedInClient, string scope)
        {
            var (verifier, challenge) = CreatePkcePair();

            var authorize = await loggedInClient.GetAsync(BuildAuthorizeUrl(scope, challenge));
            var code = GetAuthorizationCode(authorize);
            code.Should().NotBeNullOrEmpty($"authorize should redirect back with a code, got: {await DescribeAsync(authorize)}");

            var tokenResponse = await RedeemCodeAsync(code!, verifier);
            tokenResponse.StatusCode.Should().Be(
                HttpStatusCode.OK, await tokenResponse.Content.ReadAsStringAsync());

            return await ReadTokensAsync(tokenResponse);
        }

        // A fresh, cookie-less client: the token endpoint must not depend on the login session.
        private Task<HttpResponseMessage> RedeemCodeAsync(string code, string codeVerifier) =>
            CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = ClientId,
                    ["code"] = code,
                    ["redirect_uri"] = RedirectUri,
                    ["code_verifier"] = codeVerifier
                }));

        private async Task<HttpResponseMessage> GetWithBearerAsync(string url, string accessToken)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return await CreateClient().SendAsync(request);
        }

        private static string BuildAuthorizeUrl(string scope, string codeChallenge, string redirectUri = RedirectUri) =>
            "/connect/authorize" +
            $"?client_id={ClientId}" +
            "&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&code_challenge={codeChallenge}" +
            "&code_challenge_method=S256" +
            "&state=xyz";

        private static string? GetAuthorizationCode(HttpResponseMessage response)
        {
            var location = response.Headers.Location;
            if (location is null || !location.IsAbsoluteUri || !location.ToString().StartsWith(RedirectUri))
            {
                return null;
            }

            return HttpUtility.ParseQueryString(location.Query)["code"];
        }

        private static async Task<string> DescribeAsync(HttpResponseMessage response) =>
            $"{(int)response.StatusCode} Location={response.Headers.Location} Body={await response.Content.ReadAsStringAsync()}";

        private static async Task<TokenResult> ReadTokensAsync(HttpResponseMessage response)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;

            return new TokenResult(
                root.TryGetProperty("access_token", out var access) ? access.GetString() : null,
                root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
                root.TryGetProperty("token_type", out var type) ? type.GetString() : null);
        }

        private static (string Verifier, string Challenge) CreatePkcePair()
        {
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            return (verifier, challenge);
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
