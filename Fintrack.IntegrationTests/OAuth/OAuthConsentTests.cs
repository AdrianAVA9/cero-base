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
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.OAuth
{
    /// <summary>
    /// Consent for third-party (explicit-consent) clients: the authorization endpoint sends the user
    /// to the consent screen, which records the decision through /api/v1/oauth/consent.
    /// Runs on the real cookie / bearer pipeline (no <see cref="TestAuthHandler"/>).
    /// </summary>
    public class OAuthConsentTests
        : BaseIntegrationTest, IClassFixture<OAuthIntegrationTestWebAppFactory>
    {
        private const string ClientId = OAuthTestClient.ExplicitConsentClientId;
        private const string RedirectUri = OAuthTestClient.RedirectUri;
        private const string ConsentApi = "/api/v1/oauth/consent";
        private const string Email = "consent-user@example.com";
        private const string Password = "Str0ng!Passw0rd";

        private readonly OAuthIntegrationTestWebAppFactory _factory;

        public OAuthConsentTests(OAuthIntegrationTestWebAppFactory factory) : base(factory)
        {
            _factory = factory;
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();

            await OAuthTestClient.CreateExplicitConsentAsync(Scope.ServiceProvider);
            await OAuthTestClient.CreateAsync(Scope.ServiceProvider);

            var userManager = Scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await userManager.CreateAsync(
                new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true },
                Password);
            created.Succeeded.Should().BeTrue();
        }

        // ═══════════════════════════════════════════════════════════════
        // Authorization endpoint ↔ consent screen
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Authorize_Should_RedirectToConsentScreen_When_UserHasNotApprovedClient()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.GetAsync(BuildAuthorizeUrl(Permissions.BudgetsRead));

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            var location = response.Headers.Location!.ToString();
            location.Should().StartWith("/auth/consent?returnUrl=");

            var returnUrl = HttpUtility.ParseQueryString(location.Split('?', 2)[1])["returnUrl"]!;
            returnUrl.Should().Contain("/connect/authorize?").And.Contain($"client_id={ClientId}");
        }

        [Fact]
        public async Task Authorize_Should_IssueCode_When_UserApprovedOnConsentScreen()
        {
            var client = await CreateLoggedInClientAsync();
            var (verifier, challenge) = CreatePkcePair();
            var scope = $"{Permissions.CategoriesRead} offline_access";

            var grant = await client.PostAsJsonAsync(
                ConsentApi, new { clientId = ClientId, scopes = scope.Split(' ') });
            grant.StatusCode.Should().Be(HttpStatusCode.OK);

            var authorize = await client.GetAsync(BuildAuthorizeUrl(scope, challenge));
            var code = GetCallbackParameter(authorize, "code");
            code.Should().NotBeNullOrEmpty();

            var accessToken = await RedeemCodeAsync(code!, verifier);
            var api = await SendWithBearerAsync(HttpMethod.Get, "/api/v1/expensecategories", accessToken);
            api.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Authorize_Should_AskAgain_When_RequestedScopesExceedApprovedOnes()
        {
            var client = await CreateLoggedInClientAsync();
            await client.PostAsJsonAsync(ConsentApi, new { clientId = ClientId, scopes = new[] { Permissions.BudgetsRead } });

            var response = await client.GetAsync(
                BuildAuthorizeUrl($"{Permissions.BudgetsRead} {Permissions.BudgetsWrite}"));

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            response.Headers.Location!.ToString().Should().StartWith("/auth/consent?returnUrl=");
        }

        [Fact]
        public async Task Authorize_Should_ReturnAccessDeniedToClient_When_UserDeclines()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.GetAsync(BuildAuthorizeUrl(Permissions.BudgetsRead) + "&consent=denied");

            GetCallbackParameter(response, "error").Should().Be("access_denied");
            GetCallbackParameter(response, "state").Should().Be("xyz");
            GetCallbackParameter(response, "code").Should().BeNull();
        }

        [Fact]
        public async Task Authorize_Should_ReturnConsentRequired_When_PromptNoneAndNotApproved()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.GetAsync(BuildAuthorizeUrl(Permissions.BudgetsRead) + "&prompt=none");

            GetCallbackParameter(response, "error").Should().Be("consent_required");
        }

        // ═══════════════════════════════════════════════════════════════
        // GET /api/v1/oauth/consent
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Get_Should_ReturnClientAndScopes_When_RequestIsValid()
        {
            var client = await CreateLoggedInClientAsync();
            var scope = Uri.EscapeDataString($"{Permissions.BudgetsRead} {Permissions.ExpensesRead}");

            var response = await client.GetAsync($"{ConsentApi}?clientId={ClientId}&scope={scope}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            root.GetProperty("clientId").GetString().Should().Be(ClientId);
            root.GetProperty("clientName").GetString().Should().Be(OAuthTestClient.ExplicitConsentClientName);
            root.GetProperty("alreadyGranted").GetBoolean().Should().BeFalse();
            root.GetProperty("scopes").EnumerateArray().Select(s => s.GetString())
                .Should().BeEquivalentTo(Permissions.BudgetsRead, Permissions.ExpensesRead);
        }

        [Fact]
        public async Task Get_Should_ReportAlreadyGranted_When_UserApprovedBefore()
        {
            var client = await CreateLoggedInClientAsync();
            await client.PostAsJsonAsync(ConsentApi, new { clientId = ClientId, scopes = new[] { Permissions.BudgetsRead } });

            var response = await client.GetAsync($"{ConsentApi}?clientId={ClientId}&scope={Permissions.BudgetsRead}");

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("alreadyGranted").GetBoolean().Should().BeTrue();
        }

        [Fact]
        public async Task Get_Should_ReturnNotFound_When_ClientIsUnknown()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.GetAsync($"{ConsentApi}?clientId=nope&scope={Permissions.BudgetsRead}");

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task Get_Should_ReturnUnauthorized_When_NotLoggedIn()
        {
            var response = await CreateClient().GetAsync($"{ConsentApi}?clientId={ClientId}&scope={Permissions.BudgetsRead}");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // ═══════════════════════════════════════════════════════════════
        // POST /api/v1/oauth/consent
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Grant_Should_ReturnBadRequest_When_ScopeIsNotRegistered()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.PostAsJsonAsync(
                ConsentApi, new { clientId = ClientId, scopes = new[] { "admin:everything" } });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Grant_Should_ReturnNotFound_When_ClientIsUnknown()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.PostAsJsonAsync(
                ConsentApi, new { clientId = "nope", scopes = new[] { Permissions.BudgetsRead } });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task Grant_Should_ReturnUnauthorized_When_NotLoggedIn()
        {
            var response = await CreateClient().PostAsJsonAsync(
                ConsentApi, new { clientId = ClientId, scopes = new[] { Permissions.BudgetsRead } });

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Grant_Should_ReturnUnauthorized_And_NotRecordConsent_When_CalledWithAccessToken()
        {
            // A token (obtained through the pre-trusted client) must not be able to approve another client.
            var client = await CreateLoggedInClientAsync();
            var (verifier, challenge) = CreatePkcePair();
            var authorize = await client.GetAsync(
                BuildAuthorizeUrl(Permissions.CategoriesRead, challenge, OAuthTestClient.ClientId));
            var accessToken = await RedeemCodeAsync(
                GetCallbackParameter(authorize, "code")!, verifier, OAuthTestClient.ClientId);

            var response = await SendWithBearerAsync(
                HttpMethod.Post,
                ConsentApi,
                accessToken,
                JsonContent.Create(new { clientId = ClientId, scopes = new[] { Permissions.BudgetsWrite } }));

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var stillAsks = await client.GetAsync(BuildAuthorizeUrl(Permissions.BudgetsWrite));
            stillAsks.Headers.Location!.ToString().Should().StartWith("/auth/consent?returnUrl=");
        }

        // ═══════════════════════════════════════════════════════════════
        // Helpers
        // ═══════════════════════════════════════════════════════════════

        private HttpClient CreateClient() =>
            _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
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

        private static string BuildAuthorizeUrl(string scope, string? codeChallenge = null, string clientId = ClientId) =>
            "/connect/authorize" +
            $"?client_id={clientId}" +
            "&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&code_challenge={codeChallenge ?? CreatePkcePair().Challenge}" +
            "&code_challenge_method=S256" +
            "&state=xyz";

        /// <summary>Reads a parameter from the redirect back to the client's redirect_uri (null if not redirected there).</summary>
        private static string? GetCallbackParameter(HttpResponseMessage response, string name)
        {
            var location = response.Headers.Location;
            if (location is null || !location.IsAbsoluteUri || !location.ToString().StartsWith(RedirectUri))
            {
                return null;
            }

            return HttpUtility.ParseQueryString(location.Query)[name];
        }

        private async Task<string> RedeemCodeAsync(string code, string codeVerifier, string clientId = ClientId)
        {
            var response = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = clientId,
                    ["code"] = code,
                    ["redirect_uri"] = RedirectUri,
                    ["code_verifier"] = codeVerifier
                }));
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("access_token").GetString()!;
        }

        private async Task<HttpResponseMessage> SendWithBearerAsync(
            HttpMethod method, string url, string accessToken, HttpContent? content = null)
        {
            var request = new HttpRequestMessage(method, url) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return await CreateClient().SendAsync(request);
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
