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
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.OAuth
{
    /// <summary>
    /// Dynamic client registration (RFC 7591) and the complete journey of an MCP client that starts
    /// with nothing: register → user logs in and consents → token for the MCP resource → tool call.
    /// </summary>
    public class ClientRegistrationTests
        : BaseIntegrationTest, IClassFixture<OAuthIntegrationTestWebAppFactory>
    {
        private const string Origin = "https://localhost";
        private const string RegisterUrl = "/connect/register";
        private const string McpResourceUri = Origin + "/mcp";
        private const string Email = "dcr-user@example.com";
        private const string Password = "Str0ng!Passw0rd";

        private readonly OAuthIntegrationTestWebAppFactory _factory;

        public ClientRegistrationTests(OAuthIntegrationTestWebAppFactory factory) : base(factory)
        {
            _factory = factory;
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();

            var userManager = Scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await userManager.CreateAsync(
                new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true },
                Password);
            created.Succeeded.Should().BeTrue();
        }

        // ═══════════════════════════════════════════════════════════════
        // Registration
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Register_Should_CreatePublicClientLimitedToMcpScopes_When_MetadataIsValid()
        {
            var response = await CreateClient().PostAsJsonAsync(RegisterUrl, new
            {
                client_name = "  Claude  ",
                redirect_uris = new[] { "https://claude.example/api/mcp/auth_callback" },
                grant_types = new[] { "authorization_code", "refresh_token" },
                response_types = new[] { "code" },
                // Asked for a secret-based method: the server only issues public clients.
                token_endpoint_auth_method = "client_secret_post"
            });

            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            response.Headers.CacheControl!.NoStore.Should().BeTrue();

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            root.GetProperty("client_id").GetString().Should().NotBeNullOrEmpty();
            root.GetProperty("client_name").GetString().Should().Be("Claude");
            root.GetProperty("token_endpoint_auth_method").GetString().Should().Be("none");
            root.GetProperty("application_type").GetString().Should().Be("web");
            root.TryGetProperty("client_secret", out _).Should().BeFalse();
            root.GetProperty("redirect_uris").EnumerateArray().Select(u => u.GetString())
                .Should().Equal("https://claude.example/api/mcp/auth_callback");
            root.GetProperty("scope").GetString()!.Split(' ').Should().BeEquivalentTo(
                Permissions.BudgetsRead, Permissions.ExpensesRead, Permissions.IncomesRead, Permissions.CategoriesRead,
                Permissions.ExpensesWrite, Permissions.IncomesWrite);
        }

        [Fact]
        public async Task Metadata_Should_AdvertiseTheRegistrationEndpoint()
        {
            var response = await CreateClient().GetAsync("/.well-known/oauth-authorization-server");

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("registration_endpoint").GetString()
                .Should().Be(Origin + "/connect/register");
        }

        [Theory]
        [InlineData("javascript:alert(1)")]
        [InlineData("data:text/html,x")]
        [InlineData("file:///c:/windows/win.ini")]
        [InlineData("http://evil.example/callback")]
        [InlineData("/relative/callback")]
        [InlineData("https://client.example/callback#fragment")]
        [InlineData("")]
        public async Task Register_Should_RejectUnsafeRedirectUri(string redirectUri)
        {
            var response = await CreateClient().PostAsJsonAsync(RegisterUrl, new
            {
                client_name = "Bad client",
                redirect_uris = new[] { redirectUri }
            });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("error").GetString().Should().Be("invalid_redirect_uri");
            json.RootElement.GetProperty("error_description").GetString().Should().NotBeNullOrEmpty();
        }

        [Fact]
        public async Task Register_Should_RejectRequest_When_RedirectUrisAreMissing()
        {
            var response = await CreateClient().PostAsJsonAsync(RegisterUrl, new { client_name = "No redirects" });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("error").GetString().Should().Be("invalid_redirect_uri");
        }

        [Theory]
        [InlineData("client_credentials")]
        [InlineData("password")]
        [InlineData("implicit")]
        public async Task Register_Should_RejectUnsupportedGrantType(string grantType)
        {
            var response = await CreateClient().PostAsJsonAsync(RegisterUrl, new
            {
                redirect_uris = new[] { "https://client.example/callback" },
                grant_types = new[] { "authorization_code", grantType }
            });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("error").GetString().Should().Be("invalid_client_metadata");
        }

        // ═══════════════════════════════════════════════════════════════
        // What a registered client can and cannot do
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task RegisteredClient_Should_ReachMcpTools_After_UserLogsInAndConsents()
        {
            // A desktop client: loopback redirect, registered without a port (it picks one at runtime).
            var clientId = await RegisterAsync("http://127.0.0.1/callback");
            const string runtimeRedirect = "http://127.0.0.1:53124/callback";
            var scope = $"{Permissions.CategoriesRead} {Permissions.BudgetsRead}";

            var browser = await CreateLoggedInClientAsync();
            var (verifier, challenge) = CreatePkcePair();
            var authorizeUrl = BuildAuthorizeUrl(clientId, runtimeRedirect, scope, challenge);

            // 1. Unknown to the user so far: the authorization endpoint asks for consent.
            var first = await browser.GetAsync(authorizeUrl);
            first.StatusCode.Should().Be(HttpStatusCode.Redirect, await first.Content.ReadAsStringAsync());
            first.Headers.Location!.ToString().Should().StartWith("/auth/consent?returnUrl=");

            // 2. The consent screen shows the registered name and records the approval.
            var details = await browser.GetAsync(
                $"/api/v1/oauth/consent?clientId={clientId}&scope={Uri.EscapeDataString(scope)}");
            details.StatusCode.Should().Be(HttpStatusCode.OK);
            using (var detailsJson = JsonDocument.Parse(await details.Content.ReadAsStringAsync()))
            {
                detailsJson.RootElement.GetProperty("clientName").GetString().Should().Be("Desktop MCP client");
            }

            var grant = await browser.PostAsJsonAsync(
                "/api/v1/oauth/consent", new { clientId, scopes = scope.Split(' ') });
            grant.StatusCode.Should().Be(HttpStatusCode.OK);

            // 3. Back at the authorization endpoint: a code is issued to the runtime redirect URI.
            var second = await browser.GetAsync(authorizeUrl);
            var callback = second.Headers.Location!;
            callback.ToString().Should().StartWith(runtimeRedirect);
            var code = HttpUtility.ParseQueryString(callback.Query)["code"];
            code.Should().NotBeNullOrEmpty();

            // 4. Code → access token for the MCP resource.
            var token = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = clientId,
                    ["code"] = code!,
                    ["redirect_uri"] = runtimeRedirect,
                    ["code_verifier"] = verifier,
                    ["resource"] = McpResourceUri
                }));
            token.StatusCode.Should().Be(HttpStatusCode.OK, await token.Content.ReadAsStringAsync());
            using var tokenJson = JsonDocument.Parse(await token.Content.ReadAsStringAsync());
            var accessToken = tokenJson.RootElement.GetProperty("access_token").GetString()!;

            // 5. The token works against the MCP server.
            var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list", @params = new { } })
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var mcp = await CreateClient().SendAsync(request);
            mcp.StatusCode.Should().Be(HttpStatusCode.OK, await mcp.Content.ReadAsStringAsync());
            var body = await mcp.Content.ReadAsStringAsync();
            body.Should().Contain("list_expense_categories").And.Contain("list_budgets");
            body.Should().NotContain("list_transactions", "the token has no expenses/incomes scopes");
        }

        [Fact]
        public async Task RegisteredClient_Should_NotObtainScopesOutsideTheMcpSet()
        {
            var clientId = await RegisterAsync("https://client.example/callback");
            var browser = await CreateLoggedInClientAsync();

            var consent = await browser.PostAsJsonAsync(
                "/api/v1/oauth/consent", new { clientId, scopes = new[] { Permissions.BudgetsWrite } });
            var authorize = await browser.GetAsync(BuildAuthorizeUrl(
                clientId, "https://client.example/callback", Permissions.BudgetsWrite, CreatePkcePair().Challenge));

            consent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var location = authorize.Headers.Location?.ToString() ?? string.Empty;
            location.Should().NotContain("code=");
            location.Should().NotStartWith("/auth/consent");
        }

        [Fact]
        public async Task RegisteredClient_Should_NotRedirectToUnregisteredUri()
        {
            var clientId = await RegisterAsync("https://client.example/callback");
            var browser = await CreateLoggedInClientAsync();

            var authorize = await browser.GetAsync(BuildAuthorizeUrl(
                clientId, "https://evil.example/callback", Permissions.BudgetsRead, CreatePkcePair().Challenge));

            authorize.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // ═══════════════════════════════════════════════════════════════
        // Helpers
        // ═══════════════════════════════════════════════════════════════

        private HttpClient CreateClient() =>
            _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri(Origin),
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        private async Task<HttpClient> CreateLoggedInClientAsync()
        {
            var client = CreateClient();
            var login = await client.PostAsJsonAsync("/login?useCookies=true", new { email = Email, password = Password });
            login.StatusCode.Should().Be(HttpStatusCode.OK);
            return client;
        }

        private async Task<string> RegisterAsync(string redirectUri)
        {
            var response = await CreateClient().PostAsJsonAsync(RegisterUrl, new
            {
                client_name = "Desktop MCP client",
                redirect_uris = new[] { redirectUri }
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("client_id").GetString()!;
        }

        private static string BuildAuthorizeUrl(string clientId, string redirectUri, string scope, string codeChallenge) =>
            "/connect/authorize" +
            $"?client_id={clientId}" +
            "&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&code_challenge={codeChallenge}" +
            "&code_challenge_method=S256" +
            "&state=xyz" +
            $"&resource={Uri.EscapeDataString(McpResourceUri)}";

        private static (string Verifier, string Challenge) CreatePkcePair()
        {
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            return (verifier, challenge);
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Same host with registration capped at one client per hour.</summary>
    public class RateLimitedRegistrationWebAppFactory : OAuthIntegrationTestWebAppFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("OAuth:RegistrationsPerHour", "1");
            base.ConfigureWebHost(builder);
        }
    }

    public class ClientRegistrationRateLimitTests
        : BaseIntegrationTest, IClassFixture<RateLimitedRegistrationWebAppFactory>
    {
        private readonly RateLimitedRegistrationWebAppFactory _factory;

        public ClientRegistrationRateLimitTests(RateLimitedRegistrationWebAppFactory factory) : base(factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task Register_Should_ReturnTooManyRequests_When_HourlyLimitIsExceeded()
        {
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            var body = new { redirect_uris = new[] { "https://client.example/callback" } };

            var first = await client.PostAsJsonAsync("/connect/register", body);
            var second = await client.PostAsJsonAsync("/connect/register", body);

            first.StatusCode.Should().Be(HttpStatusCode.Created);
            second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        }
    }
}
