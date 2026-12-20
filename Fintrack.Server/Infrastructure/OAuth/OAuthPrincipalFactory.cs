using System.Collections.Immutable;
using System.Security.Claims;
using Fintrack.Server.Domain.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fintrack.Server.Infrastructure.OAuth;

public interface IOAuthPrincipalFactory
{
    /// <summary>
    /// Builds the principal OpenIddict turns into tokens for <paramref name="user"/>, limited to <paramref name="scopes"/>.
    /// <paramref name="resources"/> are the resource servers the tokens are issued for (RFC 8707); they become the token audience.
    /// </summary>
    Task<ClaimsPrincipal> CreateAsync(ApplicationUser user, IEnumerable<string> scopes, IEnumerable<string> resources);
}

internal sealed class OAuthPrincipalFactory : IOAuthPrincipalFactory
{
    private readonly UserManager<ApplicationUser> _userManager;

    public OAuthPrincipalFactory(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<ClaimsPrincipal> CreateAsync(
        ApplicationUser user,
        IEnumerable<string> scopes,
        IEnumerable<string> resources)
    {
        var identity = new ClaimsIdentity(
            authenticationType: TokenValidationParameters.DefaultAuthenticationType,
            nameType: Claims.Name,
            roleType: Claims.Role);

        identity.SetClaim(Claims.Subject, user.Id)
                .SetClaim(Claims.Name, user.UserName)
                .SetClaim(Claims.Email, user.Email);

        if (_userManager.SupportsUserRole)
        {
            var roles = await _userManager.GetRolesAsync(user);
            identity.SetClaims(Claims.Role, roles.ToImmutableArray());
        }

        identity.SetScopes(scopes);
        identity.SetResources(resources);
        identity.SetDestinations(GetDestinations);

        return new ClaimsPrincipal(identity);
    }

    private static IEnumerable<string> GetDestinations(Claim claim)
    {
        var identity = claim.Subject;

        switch (claim.Type)
        {
            case Claims.Name:
                yield return Destinations.AccessToken;
                if (identity is not null && identity.HasScope(Scopes.Profile))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case Claims.Email:
                yield return Destinations.AccessToken;
                if (identity is not null && identity.HasScope(Scopes.Email))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case Claims.Role:
                yield return Destinations.AccessToken;
                if (identity is not null && identity.HasScope(Scopes.Roles))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            // Never leak the Identity security stamp into tokens.
            case "AspNet.Identity.SecurityStamp":
                yield break;

            default:
                yield return Destinations.AccessToken;
                yield break;
        }
    }
}
