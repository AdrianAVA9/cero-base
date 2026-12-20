using Fintrack.Server.Infrastructure.OAuth;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fintrack.IntegrationTests.Infrastructure
{
    /// <summary>
    /// Registers a pre-trusted public OAuth client (authorization code + PKCE) for tests.
    /// The application itself seeds no clients.
    /// </summary>
    public static class OAuthTestClient
    {
        public const string ClientId = "integration-test-client";
        public const string RedirectUri = "http://localhost:5173/auth/callback";

        public static async Task CreateAsync(IServiceProvider services)
        {
            var manager = services.GetRequiredService<IOpenIddictApplicationManager>();

            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = ClientId,
                ClientType = ClientTypes.Public,
                ConsentType = ConsentTypes.Implicit,
                DisplayName = "Integration test client",
                RedirectUris = { new Uri(RedirectUri) },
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

            // "openid" and "offline_access" need no explicit permission; every other scope does.
            foreach (var scope in OAuthScopes.All)
            {
                if (scope is Scopes.OpenId or Scopes.OfflineAccess)
                {
                    continue;
                }

                descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
            }

            await manager.CreateAsync(descriptor);
        }
    }
}
