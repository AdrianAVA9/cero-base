using System.Text.Json;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Infrastructure.Mcp;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fintrack.Server.Infrastructure.OAuth;

internal sealed class OAuthClientRegistrationService : IOAuthClientRegistrationService
{
    /// <summary>Marks clients created through dynamic registration, so they can be told apart later.</summary>
    public const string RegistrationProperty = "registration";
    public const string DynamicRegistration = "dynamic";

    private readonly IOpenIddictApplicationManager _applicationManager;

    public OAuthClientRegistrationService(IOpenIddictApplicationManager applicationManager)
    {
        _applicationManager = applicationManager;
    }

    public async Task<RegisteredOAuthClient> RegisterAsync(
        string clientName,
        IReadOnlyList<string> redirectUris,
        string applicationType,
        CancellationToken cancellationToken = default)
    {
        var issuedAt = DateTimeOffset.UtcNow;

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = Guid.NewGuid().ToString("N"),
            // Anyone can register, so the client is untrusted: public (no secret), PKCE required,
            // and the user must approve it on the consent screen.
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Explicit,
            ApplicationType = applicationType,
            DisplayName = clientName,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange }
        };

        descriptor.Properties[RegistrationProperty] = JsonSerializer.SerializeToElement(DynamicRegistration);

        foreach (var redirectUri in redirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(redirectUri, UriKind.Absolute));
        }

        // Self-registered clients can only ever be granted what the MCP server uses (read-only).
        foreach (var scope in McpResource.Scopes)
        {
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
        }

        await _applicationManager.CreateAsync(descriptor, cancellationToken);

        return new RegisteredOAuthClient(
            descriptor.ClientId,
            issuedAt,
            clientName,
            redirectUris,
            applicationType,
            McpResource.Scopes);
    }
}
