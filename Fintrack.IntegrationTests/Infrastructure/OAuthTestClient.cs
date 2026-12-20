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

        public const string ExplicitConsentClientId = "integration-test-third-party";
        public const string ExplicitConsentClientName = "Third Party App";

        /// <summary>A third-party style client: the user must approve it on the consent screen.</summary>
        public static Task CreateExplicitConsentAsync(IServiceProvider services) =>
            CreateAsync(services, ExplicitConsentClientId, ExplicitConsentClientName, ConsentTypes.Explicit);

        public static Task CreateAsync(IServiceProvider services) =>
            CreateAsync(services, ClientId, "Integration test client", ConsentTypes.Implicit);

        private static async Task CreateAsync(
            IServiceProvider services, string clientId, string displayName, string consentType)
        {
            var manager = services.GetRequiredService<IOpenIddictApplicationManager>();

            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = clientId,
                ClientType = ClientTypes.Public,
                ConsentType = consentType,
                DisplayName = displayName,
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
