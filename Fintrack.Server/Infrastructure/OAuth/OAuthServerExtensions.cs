using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Infrastructure.Data;
using Fintrack.Server.Infrastructure.Mcp;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using OpenIddict.Server;
using OpenIddict.Validation.AspNetCore;

namespace Fintrack.Server.Infrastructure.OAuth;

public static class OAuthServerExtensions
{
    /// <summary>
    /// Default authentication scheme: picks the OAuth access token when the request carries
    /// <c>Authorization: Bearer</c>, otherwise the Identity application cookie.
    /// </summary>
    public const string CookieOrBearerScheme = "CookieOrBearer";

    public const string AuthorizationEndpointPath = "connect/authorize";
    public const string TokenEndpointPath = "connect/token";
    public const string RevocationEndpointPath = "connect/revoke";
    public const string RegistrationEndpointPath = "connect/register";

    /// <summary>Rate limit applied to dynamic client registration.</summary>
    public const string RegistrationRateLimitPolicy = "oauth-client-registration";

    /// <summary>
    /// Adds the OAuth 2.1 authorization server (authorization code + PKCE, rotating refresh tokens)
    /// and makes the API accept its access tokens alongside the existing cookie.
    /// Must be called AFTER <c>AddIdentityApiEndpoints</c> so the default scheme override wins.
    /// </summary>
    public static IServiceCollection AddOAuthServer(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var oauthSection = configuration.GetSection(OAuthOptions.SectionName);
        services.Configure<OAuthOptions>(oauthSection);
        var oauthOptions = oauthSection.Get<OAuthOptions>() ?? new OAuthOptions();

        services.AddScoped<IOAuthPrincipalFactory, OAuthPrincipalFactory>();
        services.AddScoped<IOAuthConsentService, OAuthConsentService>();
        services.AddScoped<IOAuthClientRegistrationService, OAuthClientRegistrationService>();

        // Registration is anonymous and writes to the database, so it is capped for the whole server.
        // One shared window (not per IP): behind the reverse proxy every caller has the same address.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RegistrationRateLimitPolicy, _ => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: RegistrationRateLimitPolicy,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, oauthOptions.RegistrationsPerHour),
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0
                }));
        });

        services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                       .UseDbContext<ApplicationDbContext>();
            })
            .AddServer(options =>
            {
                if (!string.IsNullOrWhiteSpace(oauthOptions.Issuer))
                {
                    options.SetIssuer(new Uri(oauthOptions.Issuer, UriKind.Absolute));
                }

                options.SetAuthorizationEndpointUris(AuthorizationEndpointPath)
                       .SetTokenEndpointUris(TokenEndpointPath)
                       .SetRevocationEndpointUris(RevocationEndpointPath);

                // OAuth 2.1: authorization code + PKCE only. No implicit, no password grant.
                options.AllowAuthorizationCodeFlow()
                       .AllowRefreshTokenFlow()
                       .RequireProofKeyForCodeExchange();

                options.RegisterScopes(OAuthScopes.All.ToArray());

                // Resource indicators (RFC 8707) are checked in the authorization endpoint against the
                // MCP resource URI, which depends on the public origin and is only known per request.
                options.DisableResourceValidation()
                       .IgnoreResourcePermissions();

                // Advertise dynamic client registration (RFC 7591) in the discovery documents.
                options.AddEventHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>(builder => builder
                    .UseInlineHandler(context =>
                    {
                        var issuer = context.Issuer ?? context.BaseUri;
                        if (issuer is not null)
                        {
                            context.Metadata["registration_endpoint"] =
                                new Uri(issuer, RegistrationEndpointPath).AbsoluteUri;
                        }

                        return default;
                    })
                    .SetOrder(int.MaxValue - 100_000));

                ConfigureCredentials(options, oauthOptions, environment);

                var aspNetCore = options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();

                if (environment.IsDevelopment())
                {
                    // Lets the plain-HTTP launch profile work locally. Never disabled elsewhere.
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieOrBearerScheme;
            })
            .AddPolicyScheme(CookieOrBearerScheme, displayName: null, options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    string? authorization = context.Request.Headers[HeaderNames.Authorization];

                    return authorization is not null
                           && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                        ? OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme
                        : IdentityConstants.ApplicationScheme;
                };
            });

        // Requests without a bearer token are challenged by the cookie scheme. This is an API:
        // answer 401/403 instead of redirecting to a login page, and advertise Bearer so API and
        // MCP clients know how to authenticate.
        services.ConfigureApplicationCookie(options =>
        {
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers[HeaderNames.WWWAuthenticate] = "Bearer";
                return Task.CompletedTask;
            };

            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        return services;
    }

    /// <summary>
    /// Behind a host-rewriting reverse proxy, makes the OAuth protocol routes see the public origin
    /// (<c>OAuth:Issuer</c>) instead of the internal host, so discovery metadata and redirects are
    /// correct. Scoped to the protocol routes on purpose: the rest of the app keeps its current behaviour.
    /// No-op when <c>OAuth:Issuer</c> is not configured. Must run before <c>UseAuthentication</c>.
    /// </summary>
    public static IApplicationBuilder UseOAuthPublicOrigin(this IApplicationBuilder app)
    {
        var issuer = app.ApplicationServices
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<OAuthOptions>>().Value.Issuer;

        if (string.IsNullOrWhiteSpace(issuer))
        {
            return app;
        }

        var publicOrigin = new Uri(issuer, UriKind.Absolute);
        var host = new HostString(publicOrigin.Authority);

        return app.Use((context, next) =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments("/connect") ||
                path.StartsWithSegments("/.well-known") ||
                path.StartsWithSegments(McpResource.EndpointPath))
            {
                context.Request.Scheme = publicOrigin.Scheme;
                context.Request.Host = host;
            }

            return next(context);
        });
    }

    private static void ConfigureCredentials(
        OpenIddictServerBuilder options,
        OAuthOptions oauthOptions,
        IHostEnvironment environment)
    {
        if (environment.IsEnvironment("Testing"))
        {
            options.AddEphemeralEncryptionKey()
                   .AddEphemeralSigningKey();
            return;
        }

        var hasConfiguredCertificates =
            !string.IsNullOrWhiteSpace(oauthOptions.SigningCertificate) ||
            !string.IsNullOrWhiteSpace(oauthOptions.EncryptionCertificate);

        // Development falls back to automatic certificates only when none are configured, so the
        // production certificate path can be exercised locally by simply configuring them.
        if (environment.IsDevelopment() && !hasConfiguredCertificates)
        {
            options.AddDevelopmentEncryptionCertificate()
                   .AddDevelopmentSigningCertificate();
            return;
        }

        // Fails fast at startup when a certificate is missing or unreadable.
        var signing = OAuthCertificateLoader.Load(
            "OAuth:SigningCertificate",
            oauthOptions.SigningCertificate,
            oauthOptions.SigningCertificatePassword);

        var encryption = OAuthCertificateLoader.Load(
            "OAuth:EncryptionCertificate",
            oauthOptions.EncryptionCertificate,
            oauthOptions.EncryptionCertificatePassword);

        options.AddSigningKey(signing)
               .AddEncryptionKey(encryption);
    }
}
