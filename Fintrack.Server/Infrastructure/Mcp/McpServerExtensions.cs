using Fintrack.Server.Api.Mcp;
using Fintrack.Server.Infrastructure.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Protocol;
using OpenIddict.Validation.AspNetCore;

namespace Fintrack.Server.Infrastructure.Mcp;

public static class McpServerExtensions
{
    /// <summary>
    /// Adds the MCP server (Streamable HTTP, stateless) as an OAuth protected resource:
    /// it accepts only access tokens issued for it and advertises where to get one.
    /// Must be called AFTER <c>AddOAuthServer</c>.
    /// </summary>
    public static IServiceCollection AddMcpModule(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthorizationHandler, McpAudienceAuthorizationHandler>();

        services.AddAuthentication()
            // Never the cookie: a browser session must not be usable against /mcp (CSRF).
            .AddPolicyScheme(McpResource.AuthenticationScheme, displayName: null, options =>
            {
                options.ForwardDefault = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
                // 401 answers carry WWW-Authenticate: Bearer resource_metadata="..." (RFC 9728).
                options.ForwardChallenge = McpAuthenticationDefaults.AuthenticationScheme;
            })
            // Serves /.well-known/oauth-protected-resource/mcp and issues the challenge above.
            .AddMcp(options =>
            {
                options.ResourceMetadata = new ProtectedResourceMetadata();

                options.Events.OnResourceMetadataRequest = context =>
                {
                    var request = context.HttpContext.Request;
                    var issuer = context.HttpContext.RequestServices
                        .GetRequiredService<IOptions<OAuthOptions>>().Value.Issuer;

                    context.ResourceMetadata = new ProtectedResourceMetadata
                    {
                        Resource = McpResource.GetUri(request),
                        ResourceName = "CeroBase",
                        AuthorizationServers = { McpResource.GetIssuer(request, issuer) },
                        ScopesSupported = [.. McpResource.Scopes],
                        BearerMethodsSupported = ["header"]
                    };

                    return Task.CompletedTask;
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(McpResource.AuthorizationPolicy, policy => policy
                .AddAuthenticationSchemes(McpResource.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new McpAudienceRequirement()));
        });

        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "CeroBase", Version = "1.0.0" };
                options.ServerInstructions =
                    "Read-only access to the signed-in user's personal finances in CeroBase: " +
                    "budgets, expenses, incomes and expense categories. Amounts are in the user's own currency.";
            })
            // Stateless: no session affinity needed behind the reverse proxy.
            .WithHttpTransport(options => options.Stateless = true)
            // Enforces [HasPermission] on each tool and hides tools the token cannot use.
            .AddAuthorizationFilters()
            .WithTools<FinanceReadTools>();

        return services;
    }

    public static IEndpointConventionBuilder MapMcpModule(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapMcp(McpResource.EndpointPath)
                 .RequireAuthorization(McpResource.AuthorizationPolicy);
}
