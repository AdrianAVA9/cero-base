using Fintrack.Server.Api.Mcp;
using Fintrack.Server.Infrastructure.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Protocol;
using OpenIddict.Abstractions;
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
                    "Access to the signed-in user's personal finances in CeroBase: read budgets, expenses, " +
                    "incomes and categories, and record new expenses and incomes. Amounts are in the user's " +
                    "own currency. Recording tools add real entries: confirm amount, category and date with " +
                    "the user before calling them, and never call one twice for the same entry.";
            })
            // Stateless: no session affinity needed behind the reverse proxy.
            .WithHttpTransport(options => options.Stateless = true)
            // Enforces [HasPermission] on each tool and hides tools the token cannot use.
            .AddAuthorizationFilters()
            .WithTools<FinanceReadTools>()
            .WithTools<FinanceWriteTools>();

        return services;
    }

    /// <summary>
    /// A token issued for a specific resource (it has an audience) is only good at that resource.
    /// Today the only such resource is the MCP server, so its tokens are refused everywhere else:
    /// an MCP client can do what the MCP tools offer, not everything its scopes allow on the REST API.
    /// Must run after <c>UseAuthentication</c>.
    /// </summary>
    public static IApplicationBuilder UseResourceBoundTokens(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (context.User.Identity?.IsAuthenticated == true &&
                !context.Request.Path.StartsWithSegments(McpResource.EndpointPath) &&
                !context.User.GetAudiences().IsDefaultOrEmpty)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate =
                    "Bearer error=\"invalid_token\", error_description=\"The access token was not issued for this resource.\"";
                return Task.CompletedTask;
            }

            return next(context);
        });

    public static IEndpointConventionBuilder MapMcpModule(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapMcp(McpResource.EndpointPath)
                 .RequireAuthorization(McpResource.AuthorizationPolicy);
}
