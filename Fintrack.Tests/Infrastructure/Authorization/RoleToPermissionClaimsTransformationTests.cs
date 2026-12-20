using System.Security.Claims;
using Fintrack.Server.Infrastructure.Authorization;
using FluentAssertions;
using OpenIddict.Abstractions;

namespace Fintrack.Tests.Infrastructure.Authorization;

public class RoleToPermissionClaimsTransformationTests
{
    private readonly RoleToPermissionClaimsTransformation _sut = new();

    private static string[] PermissionsOf(ClaimsPrincipal principal) =>
        principal.FindAll("permission").Select(c => c.Value).ToArray();

    private static ClaimsPrincipal CookiePrincipal(params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "user-1") };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Identity.Application"));
    }

    private static ClaimsPrincipal OAuthPrincipal(string[] scopes, params string[] roles)
    {
        var identity = new ClaimsIdentity("OAuth");
        identity.AddClaim(new Claim(OpenIddictConstants.Claims.Subject, "user-1"));
        foreach (var role in roles)
        {
            identity.AddClaim(new Claim(OpenIddictConstants.Claims.Role, role));
        }
        identity.SetScopes(scopes);
        return new ClaimsPrincipal(identity);
    }

    // ── Cookie principals (existing behaviour) ──────────────────────

    [Fact]
    public async Task Should_GrantDefaultUserPermissions_When_CookiePrincipalHasNoRoles()
    {
        var result = await _sut.TransformAsync(CookiePrincipal());

        PermissionsOf(result).Should().BeEquivalentTo(RolePermissions.GetPermissionsForRole(Roles.User));
    }

    [Fact]
    public async Task Should_GrantOnlyRolePermissions_When_CookiePrincipalHasRestrictedRole()
    {
        var result = await _sut.TransformAsync(CookiePrincipal(Roles.IntegrationTestBudgetReadOnly));

        PermissionsOf(result).Should().BeEquivalentTo(Permissions.CategoriesRead, Permissions.BudgetsRead);
    }

    [Fact]
    public async Task Should_NotMutateOriginalPrincipal_When_Transforming()
    {
        var original = CookiePrincipal();

        await _sut.TransformAsync(original);

        PermissionsOf(original).Should().BeEmpty();
    }

    // ── OAuth access-token principals ───────────────────────────────

    [Fact]
    public async Task Should_GrantOnlyScopedPermissions_When_OAuthTokenHasSubsetOfScopes()
    {
        var principal = OAuthPrincipal(new[] { Permissions.BudgetsRead, OpenIddictConstants.Scopes.OpenId });

        var result = await _sut.TransformAsync(principal);

        PermissionsOf(result).Should().BeEquivalentTo(Permissions.BudgetsRead);
    }

    [Fact]
    public async Task Should_GrantNoPermissions_When_OAuthTokenHasNoApiScopes()
    {
        var principal = OAuthPrincipal(new[] { OpenIddictConstants.Scopes.OpenId });

        var result = await _sut.TransformAsync(principal);

        PermissionsOf(result).Should().BeEmpty();
    }

    [Fact]
    public async Task Should_NotExceedRolePermissions_When_OAuthTokenScopeIsNotAllowedByRole()
    {
        // Role only allows categories:read + budgets:read; the budgets:write scope must not add anything.
        var principal = OAuthPrincipal(
            new[] { Permissions.BudgetsRead, Permissions.BudgetsWrite },
            Roles.IntegrationTestBudgetReadOnly);

        var result = await _sut.TransformAsync(principal);

        PermissionsOf(result).Should().BeEquivalentTo(Permissions.BudgetsRead);
    }

    [Fact]
    public async Task Should_MapSubjectToNameIdentifier_When_OAuthToken()
    {
        var principal = OAuthPrincipal(new[] { Permissions.BudgetsRead });

        var result = await _sut.TransformAsync(principal);

        result.GetUserId().Should().Be("user-1");
    }

    [Fact]
    public async Task Should_StayScopeLimited_When_OAuthPrincipalIsTransformedTwice()
    {
        var principal = OAuthPrincipal(new[] { Permissions.BudgetsRead });

        var once = await _sut.TransformAsync(principal);
        var twice = await _sut.TransformAsync(once);

        PermissionsOf(twice).Should().BeEquivalentTo(Permissions.BudgetsRead);
        twice.FindAll(ClaimTypes.NameIdentifier).Should().ContainSingle();
    }
}
