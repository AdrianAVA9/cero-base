using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;

namespace Fintrack.Server.Infrastructure.Authorization
{
    internal sealed class RoleToPermissionClaimsTransformation
        : IClaimsTransformation
    {
        // Claim types used by OAuth access tokens (cookie principals use the long ClaimTypes.* URIs).
        private const string SubjectClaim = OpenIddictConstants.Claims.Subject;
        private const string RoleClaim = OpenIddictConstants.Claims.Role;

        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            // Do not mutate the original principal. Clone it.
            var clone = principal.Clone();

            // Only OAuth access tokens carry "sub"; the Identity cookie does not.
            var subject = clone.FindFirst(SubjectClaim)?.Value;
            var isOAuthToken = subject is not null;

            var roles = clone
                .FindAll(ClaimTypes.Role)
                .Concat(clone.FindAll(RoleClaim))
                .Select(c => c.Value)
                .Distinct()
                .ToList();

            // Default fallback: if the user has no explicit roles assigned
            if (!roles.Any())
            {
                roles.Add(Roles.User);
            }

            IEnumerable<string> permissions = RolePermissions.GetPermissionsForRoles(roles);

            if (isOAuthToken)
            {
                // A token grants only what the user consented to: role permissions ∩ granted scopes.
                var scopes = clone.GetScopes();
                permissions = permissions.Where(scopes.Contains);
            }

            var newIdentity = new ClaimsIdentity();
            var addedAny = false;

            // Controllers read the user id from ClaimTypes.NameIdentifier.
            if (isOAuthToken && !clone.HasClaim(c => c.Type == ClaimTypes.NameIdentifier))
            {
                newIdentity.AddClaim(new Claim(ClaimTypes.NameIdentifier, subject!));
                addedAny = true;
            }

            foreach (var permission in permissions)
            {
                if (!clone.HasClaim("permission", permission))
                {
                    newIdentity.AddClaim(new Claim("permission", permission));
                    addedAny = true;
                }
            }

            if (addedAny)
            {
                clone.AddIdentity(newIdentity);
            }

            return Task.FromResult(clone);
        }
    }
}
