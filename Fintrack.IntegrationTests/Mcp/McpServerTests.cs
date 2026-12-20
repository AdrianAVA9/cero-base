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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.Mcp
{
    /// <summary>
    /// The MCP endpoint as an OAuth protected resource, driven over the real protocol (JSON-RPC on
    /// Streamable HTTP) with real access tokens. No <see cref="TestAuthHandler"/>.
    /// </summary>
    public class McpServerTests
        : BaseIntegrationTest, IClassFixture<OAuthIntegrationTestWebAppFactory>
    {
        private const string Origin = "https://localhost";
        private const string McpUrl = "/mcp";
        private const string McpResourceUri = Origin + "/mcp";
        private const string Email = "mcp-user@example.com";
        private const string Password = "Str0ng!Passw0rd";

        private static readonly string AllReadScopes = string.Join(' ',
            Permissions.BudgetsRead, Permissions.ExpensesRead, Permissions.IncomesRead, Permissions.CategoriesRead);

        private static readonly string WriteScopes = string.Join(' ', Permissions.ExpensesWrite, Permissions.IncomesWrite);

        private readonly OAuthIntegrationTestWebAppFactory _factory;

        public McpServerTests(OAuthIntegrationTestWebAppFactory factory) : base(factory)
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

        // ═══════════════════════════════════════════════════════════════
        // Discovery
        // ═══════════════════════════════════════════════════════════════

        [Theory]
        [InlineData("/.well-known/oauth-protected-resource/mcp")]
        [InlineData("/.well-known/oauth-protected-resource")]
        public async Task ProtectedResourceMetadata_Should_DescribeTheMcpServer(string url)
        {
            var response = await CreateClient().GetAsync(url);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;

            root.GetProperty("resource").GetString().Should().Be(McpResourceUri);
            root.GetProperty("authorization_servers").EnumerateArray().Select(s => s.GetString())
                .Should().Equal(Origin + "/");
            root.GetProperty("scopes_supported").EnumerateArray().Select(s => s.GetString())
                .Should().BeEquivalentTo(AllReadScopes.Split(' ').Concat(WriteScopes.Split(' ')));
        }

        [Theory]
        [InlineData("/.well-known/oauth-authorization-server")]
        [InlineData("/.well-known/openid-configuration")]
        public async Task AuthorizationServerMetadata_Should_MatchTheIssuerAdvertisedByTheResource(string url)
        {
            var response = await CreateClient().GetAsync(url);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;

            root.GetProperty("issuer").GetString().Should().Be(Origin + "/");
            root.GetProperty("authorization_endpoint").GetString().Should().Be(Origin + "/connect/authorize");
            root.GetProperty("token_endpoint").GetString().Should().Be(Origin + "/connect/token");
            root.GetProperty("code_challenge_methods_supported").EnumerateArray()
                .Select(m => m.GetString()).Should().Contain("S256");
        }

        // ═══════════════════════════════════════════════════════════════
        // Access control
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Mcp_Should_ChallengeWithResourceMetadata_When_NoTokenIsSent()
        {
            var response = await SendRpcAsync(CreateClient(), accessToken: null, "tools/list");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            var challenge = response.Headers.WwwAuthenticate.Should().ContainSingle().Subject;
            challenge.Scheme.Should().Be("Bearer");
            challenge.Parameter.Should().Contain(
                $"resource_metadata=\"{Origin}/.well-known/oauth-protected-resource/mcp\"");
        }

        [Fact]
        public async Task Mcp_Should_ReturnUnauthorized_When_OnlyTheLoginCookieIsSent()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await SendRpcAsync(client, accessToken: null, "tools/list");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Mcp_Should_RejectToken_When_ItWasNotIssuedForTheMcpResource()
        {
            // Valid token with every read scope, but requested without resource=<mcp>: API-only.
            var accessToken = await GetAccessTokenAsync(AllReadScopes, resource: null);

            var mcp = await SendRpcAsync(CreateClient(), accessToken, "tools/list");
            var api = await SendApiAsync("/api/v1/expensecategories", accessToken);

            mcp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            api.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Authorize_Should_RejectRequest_When_ResourceIsNotServedHere()
        {
            var client = await CreateLoggedInClientAsync();

            var response = await client.GetAsync(
                BuildAuthorizeUrl(AllReadScopes, CreatePkcePair().Challenge, "https://other.example/mcp"));

            var location = response.Headers.Location!;
            location.ToString().Should().StartWith(OAuthTestClient.RedirectUri);
            HttpUtility.ParseQueryString(location.Query)["error"].Should().Be("invalid_target");
        }

        // ═══════════════════════════════════════════════════════════════
        // Protocol and tools
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task Initialize_Should_IdentifyTheServer_When_TokenIsValid()
        {
            var accessToken = await GetAccessTokenAsync(AllReadScopes);

            var response = await SendRpcAsync(CreateClient(), accessToken, "initialize", new
            {
                protocolVersion = "2025-06-18",
                capabilities = new { },
                clientInfo = new { name = "integration-tests", version = "1.0.0" }
            });

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            using var json = await ReadRpcAsync(response);
            var result = json.RootElement.GetProperty("result");
            result.GetProperty("serverInfo").GetProperty("name").GetString().Should().Be("CeroBase");
            result.GetProperty("capabilities").TryGetProperty("tools", out _).Should().BeTrue();
        }

        [Fact]
        public async Task ToolsList_Should_ReturnAllReadOnlyTools_When_TokenHasEveryReadScope()
        {
            var accessToken = await GetAccessTokenAsync(AllReadScopes);

            var tools = await ListToolsAsync(accessToken);

            // Write tools exist but stay hidden: this token has no write scope.
            tools.Select(t => t.Name).Should().BeEquivalentTo(
                "list_budgets", "list_transactions", "get_dashboard_summary",
                "list_expense_categories", "list_income_categories");
            tools.Should().OnlyContain(t => t.ReadOnly);
        }

        [Fact]
        public async Task ToolsList_Should_HideTools_When_TokenLacksTheirScopes()
        {
            var accessToken = await GetAccessTokenAsync(Permissions.CategoriesRead);

            var tools = await ListToolsAsync(accessToken);

            tools.Select(t => t.Name).Should().Equal("list_expense_categories");
        }

        [Fact]
        public async Task ToolsCall_Should_ReturnTheUsersCategories_When_TokenHasScope()
        {
            var accessToken = await GetAccessTokenAsync(Permissions.CategoriesRead);

            using var json = await CallToolAsync(accessToken, "list_expense_categories");

            var result = json.RootElement.GetProperty("result");
            var isError = result.TryGetProperty("isError", out var flag) && flag.GetBoolean();
            isError.Should().BeFalse(json.RootElement.GetRawText());

            var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
            using var categories = JsonDocument.Parse(text);
            categories.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
            categories.RootElement.GetArrayLength().Should().BeGreaterThan(0, "default categories are seeded");
            categories.RootElement[0].TryGetProperty("name", out _).Should().BeTrue();
        }

        [Fact]
        public async Task ToolsCall_Should_Fail_When_TokenLacksTheToolsScope()
        {
            var accessToken = await GetAccessTokenAsync(Permissions.CategoriesRead);

            using var json = await CallToolAsync(accessToken, "list_transactions");

            var root = json.RootElement;
            var failed = root.TryGetProperty("error", out _) ||
                         (root.GetProperty("result").TryGetProperty("isError", out var isError) && isError.GetBoolean());
            failed.Should().BeTrue(root.GetRawText());
            root.GetRawText().Should().NotContain("\"amount\"");
        }

        [Fact]
        public async Task ToolsCall_Should_ReportInvalidArguments_AsToolError()
        {
            var accessToken = await GetAccessTokenAsync(AllReadScopes);

            using var json = await CallToolAsync(accessToken, "list_transactions", new { month = 13 });

            json.RootElement.GetRawText().Should().Contain("month must be between 1 and 12");
        }

        // ═══════════════════════════════════════════════════════════════
        // Write tools
        // ═══════════════════════════════════════════════════════════════

        [Fact]
        public async Task ToolsList_Should_ShowWriteToolsAsNotReadOnly_When_TokenHasWriteScopes()
        {
            var accessToken = await GetAccessTokenAsync($"{AllReadScopes} {WriteScopes}");

            var tools = await ListToolsAsync(accessToken);

            tools.Where(t => !t.ReadOnly).Select(t => t.Name)
                .Should().BeEquivalentTo("create_expense", "create_income");
        }

        [Fact]
        public async Task CreateExpense_Should_PersistExpenseForTheTokensUser()
        {
            var accessToken = await GetAccessTokenAsync($"{Permissions.CategoriesRead} {Permissions.ExpensesWrite}");
            var category = await DbContext.ExpenseCategories.AsNoTracking().FirstAsync(c => c.UserId == null);

            using var json = await CallToolAsync(accessToken, "create_expense", new
            {
                amount = 42.5,
                categoryId = category.Id,
                date = "2026-03-15",
                merchant = "Supermercado",
                description = "Compra semanal"
            });

            IsToolError(json).Should().BeFalse(json.RootElement.GetRawText());

            var userId = await GetUserIdAsync();
            var expense = await DbContext.Expenses.AsNoTracking().Include(e => e.Items).SingleAsync();
            expense.UserId.Should().Be(userId);
            expense.TotalAmount.Should().Be(42.5m);
            expense.Merchant.Should().Be("Supermercado");
            expense.Date.Should().Be(new DateTime(2026, 3, 15));
            expense.Items.Should().ContainSingle().Which.CategoryId.Should().Be(category.Id);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(10.123)]
        public async Task CreateExpense_Should_FailAndPersistNothing_When_AmountIsInvalid(double amount)
        {
            var accessToken = await GetAccessTokenAsync(Permissions.ExpensesWrite);
            var category = await DbContext.ExpenseCategories.AsNoTracking().FirstAsync(c => c.UserId == null);

            using var json = await CallToolAsync(accessToken, "create_expense", new { amount, categoryId = category.Id });

            IsToolError(json).Should().BeTrue(json.RootElement.GetRawText());
            (await DbContext.Expenses.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task CreateExpense_Should_FailAndPersistNothing_When_CategoryIsNotAvailableToTheUser()
        {
            var accessToken = await GetAccessTokenAsync(Permissions.ExpensesWrite);

            using var json = await CallToolAsync(
                accessToken, "create_expense", new { amount = 10, categoryId = Guid.NewGuid() });

            IsToolError(json).Should().BeTrue(json.RootElement.GetRawText());
            json.RootElement.GetRawText().Should().Contain("list_expense_categories");
            (await DbContext.Expenses.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task CreateExpense_Should_FailAndPersistNothing_When_TokenOnlyHasReadScopes()
        {
            var accessToken = await GetAccessTokenAsync(AllReadScopes);
            var category = await DbContext.ExpenseCategories.AsNoTracking().FirstAsync(c => c.UserId == null);

            using var json = await CallToolAsync(
                accessToken, "create_expense", new { amount = 10, categoryId = category.Id });

            var root = json.RootElement;
            (root.TryGetProperty("error", out _) || IsToolError(json)).Should().BeTrue(root.GetRawText());
            (await DbContext.Expenses.CountAsync()).Should().Be(0);
        }

        [Fact]
        public async Task CreateIncome_Should_PersistIncomeForTheTokensUser()
        {
            var accessToken = await GetAccessTokenAsync($"{Permissions.IncomesRead} {Permissions.IncomesWrite}");

            using var categories = await CallToolAsync(accessToken, "list_income_categories");
            using var categoryList = JsonDocument.Parse(
                categories.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!);
            var categoryId = categoryList.RootElement[0].GetProperty("id").GetGuid();

            using var json = await CallToolAsync(accessToken, "create_income", new
            {
                source = "Salario",
                amount = 1500,
                categoryId,
                date = "2026-03-01"
            });

            IsToolError(json).Should().BeFalse(json.RootElement.GetRawText());

            var userId = await GetUserIdAsync();
            var income = await DbContext.Incomes.AsNoTracking().SingleAsync();
            income.UserId.Should().Be(userId);
            income.Amount.Should().Be(1500m);
            income.Source.Should().Be("Salario");
            income.CategoryId.Should().Be(categoryId);
        }

        [Fact]
        public async Task Api_Should_RejectToken_When_ItWasIssuedForTheMcpResource()
        {
            // Same scopes the REST API would accept, but the token is bound to the MCP server.
            var accessToken = await GetAccessTokenAsync($"{AllReadScopes} {WriteScopes}");

            var read = await SendApiAsync("/api/v1/expensecategories", accessToken);
            var session = await SendApiAsync("/api/v1/auth/session", accessToken);

            read.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            session.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            read.Headers.WwwAuthenticate.ToString().Should().Contain("invalid_token");
        }

        // ═══════════════════════════════════════════════════════════════
        // Helpers
        // ═══════════════════════════════════════════════════════════════

        private sealed record ToolInfo(string Name, bool ReadOnly);

        private static bool IsToolError(JsonDocument json) =>
            json.RootElement.TryGetProperty("result", out var result) &&
            result.TryGetProperty("isError", out var flag) && flag.GetBoolean();

        private async Task<string> GetUserIdAsync()
        {
            var userManager = Scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            return (await userManager.FindByEmailAsync(Email))!.Id;
        }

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

        private static string BuildAuthorizeUrl(string scope, string codeChallenge, string? resource) =>
            "/connect/authorize" +
            $"?client_id={OAuthTestClient.ClientId}" +
            "&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(OAuthTestClient.RedirectUri)}" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&code_challenge={codeChallenge}" +
            "&code_challenge_method=S256" +
            "&state=xyz" +
            (resource is null ? string.Empty : $"&resource={Uri.EscapeDataString(resource)}");

        private async Task<string> GetAccessTokenAsync(string scope, string? resource = McpResourceUri)
        {
            var client = await CreateLoggedInClientAsync();
            var (verifier, challenge) = CreatePkcePair();

            var authorize = await client.GetAsync(BuildAuthorizeUrl(scope, challenge, resource));
            var code = HttpUtility.ParseQueryString(authorize.Headers.Location!.Query)["code"];
            code.Should().NotBeNullOrEmpty(authorize.Headers.Location!.ToString());

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = OAuthTestClient.ClientId,
                ["code"] = code!,
                ["redirect_uri"] = OAuthTestClient.RedirectUri,
                ["code_verifier"] = verifier
            };
            if (resource is not null)
            {
                form["resource"] = resource;
            }

            var token = await CreateClient().PostAsync("/connect/token", new FormUrlEncodedContent(form));
            token.StatusCode.Should().Be(HttpStatusCode.OK, await token.Content.ReadAsStringAsync());

            using var json = JsonDocument.Parse(await token.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("access_token").GetString()!;
        }

        private static async Task<HttpResponseMessage> SendRpcAsync(
            HttpClient client, string? accessToken, string method, object? parameters = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, McpUrl)
            {
                Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters ?? new { } })
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if (accessToken is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            return await client.SendAsync(request);
        }

        /// <summary>Reads a JSON-RPC response sent either as plain JSON or as a single SSE message.</summary>
        private static async Task<JsonDocument> ReadRpcAsync(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            {
                body = body.Split('\n')
                    .Select(line => line.TrimEnd('\r'))
                    .Last(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..]
                    .Trim();
            }

            return JsonDocument.Parse(body);
        }

        private async Task<List<ToolInfo>> ListToolsAsync(string accessToken)
        {
            var response = await SendRpcAsync(CreateClient(), accessToken, "tools/list");
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

            using var json = await ReadRpcAsync(response);
            return json.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray()
                .Select(tool => new ToolInfo(
                    tool.GetProperty("name").GetString()!,
                    tool.TryGetProperty("annotations", out var annotations) &&
                    annotations.TryGetProperty("readOnlyHint", out var readOnly) && readOnly.GetBoolean()))
                .ToList();
        }

        private async Task<JsonDocument> CallToolAsync(string accessToken, string name, object? arguments = null)
        {
            var response = await SendRpcAsync(
                CreateClient(), accessToken, "tools/call", new { name, arguments = arguments ?? new { } });
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

            return await ReadRpcAsync(response);
        }

        private async Task<HttpResponseMessage> SendApiAsync(string url, string accessToken)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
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
