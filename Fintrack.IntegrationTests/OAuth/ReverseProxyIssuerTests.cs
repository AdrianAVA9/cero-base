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
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.OAuth
{
    /// <summary>
    /// Production topology: the browser talks to the public origin while a reverse proxy forwards
    /// to the app under a different (internal) host. Here the test client's host plays the internal
    /// host and <c>OAuth:Issuer</c> is the public origin.
    /// </summary>
    public class ProxiedOAuthIntegrationTestWebAppFactory : OAuthIntegrationTestWebAppFactory
    {
        public const string PublicOrigin = "https://public.example";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("OAuth:Issuer", PublicOrigin + "/");
            base.ConfigureWebHost(builder);
        }
    }

    public class ReverseProxyIssuerTests
        : BaseIntegrationTest, IClassFixture<ProxiedOAuthIntegrationTestWebAppFactory>
    {
        private const string InternalOrigin = "https://internal.example";
        private const string ClientId = OAuthTestClient.ClientId;
        private const string RedirectUri = OAuthTestClient.RedirectUri;
        private const string Email = "proxied-user@example.com";
        private const string Password = "Str0ng!Passw0rd";

        private readonly ProxiedOAuthIntegrationTestWebAppFactory _factory;

        public ReverseProxyIssuerTests(ProxiedOAuthIntegrationTestWebAppFactory factory) : base(factory)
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
            created.Succeeded.Should().BeTrue();
        }

        [Fact]
        public async Task Should_SendLoginReturnUrlThroughPublicOrigin_When_RequestArrivesOnInternalHost()
        {
            var response = await CreateClient().GetAsync(BuildAuthorizeUrl(CreatePkcePair().Challenge));

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            var returnUrl = HttpUtility.ParseQueryString(
                response.Headers.Location!.ToString().Split('?', 2)[1])["returnUrl"];

            returnUrl.Should().StartWith($"{ProxiedOAuthIntegrationTestWebAppFactory.PublicOrigin}/connect/authorize?");
            returnUrl.Should().NotContain("internal.example");
        }

        [Fact]
        public async Task Should_AdvertisePublicOriginInMetadata_When_RequestArrivesOnInternalHost()
        {
            var response = await CreateClient().GetAsync("/.well-known/openid-configuration");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            const string origin = ProxiedOAuthIntegrationTestWebAppFactory.PublicOrigin;

            root.GetProperty("issuer").GetString().Should().Be(origin + "/");
            root.GetProperty("authorization_endpoint").GetString().Should().Be(origin + "/connect/authorize");
            root.GetProperty("token_endpoint").GetString().Should().Be(origin + "/connect/token");
            root.GetProperty("code_challenge_methods_supported").EnumerateArray()
                .Select(m => m.GetString()).Should().Contain("S256");
            root.GetProperty("grant_types_supported").EnumerateArray()
                .Select(g => g.GetString()).Should().BeEquivalentTo("authorization_code", "refresh_token");
        }

        [Fact]
        public async Task Should_CompleteCodeFlowAndAcceptToken_When_RequestsArriveOnInternalHost()
        {
            var client = CreateClient();
            var login = await client.PostAsJsonAsync("/login?useCookies=true", new { email = Email, password = Password });
            login.StatusCode.Should().Be(HttpStatusCode.OK);

            var (verifier, challenge) = CreatePkcePair();
            var authorize = await client.GetAsync(BuildAuthorizeUrl(challenge));
            authorize.StatusCode.Should().Be(HttpStatusCode.Redirect);
            var callback = authorize.Headers.Location!;
            callback.ToString().Should().StartWith(RedirectUri);

            var callbackQuery = HttpUtility.ParseQueryString(callback.Query);
            callbackQuery["iss"].Should().Be(ProxiedOAuthIntegrationTestWebAppFactory.PublicOrigin + "/");

            var tokenResponse = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = ClientId,
                    ["code"] = callbackQuery["code"]!,
                    ["redirect_uri"] = RedirectUri,
                    ["code_verifier"] = verifier
                }));
            tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK, await tokenResponse.Content.ReadAsStringAsync());

            using var json = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync());
            var accessToken = json.RootElement.GetProperty("access_token").GetString();

            var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/expensecategories");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var api = await CreateClient().SendAsync(request);

            api.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        private HttpClient CreateClient() =>
            _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri(InternalOrigin),
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        private static string BuildAuthorizeUrl(string codeChallenge) =>
            "/connect/authorize" +
            $"?client_id={ClientId}" +
            "&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
            $"&scope={Uri.EscapeDataString(Permissions.CategoriesRead)}" +
            $"&code_challenge={codeChallenge}" +
            "&code_challenge_method=S256" +
            "&state=xyz";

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
