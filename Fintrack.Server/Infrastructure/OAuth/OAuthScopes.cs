using Fintrack.Server.Infrastructure.Authorization;
using OpenIddict.Abstractions;

namespace Fintrack.Server.Infrastructure.OAuth;

/// <summary>
/// Scopes the authorization server can grant. API scopes use the same names as
/// <see cref="Permissions"/>, so a token can never carry more than the permissions its scopes name.
/// </summary>
public static class OAuthScopes
{
    public static readonly IReadOnlyList<string> Api = new[]
    {
        Permissions.CategoriesRead, Permissions.CategoriesWrite, Permissions.CategoriesDelete,
        Permissions.ExpensesRead, Permissions.ExpensesWrite, Permissions.ExpensesDelete,
        Permissions.InvoicesRead, Permissions.InvoicesWrite, Permissions.InvoicesDelete,
        Permissions.BudgetsRead, Permissions.BudgetsWrite,
        Permissions.IncomesRead, Permissions.IncomesWrite, Permissions.IncomesDelete
    };

    public static readonly IReadOnlyList<string> Standard = new[]
    {
        OpenIddictConstants.Scopes.OpenId,
        OpenIddictConstants.Scopes.Profile,
        OpenIddictConstants.Scopes.Email,
        OpenIddictConstants.Scopes.Roles,
        OpenIddictConstants.Scopes.OfflineAccess
    };

    public static readonly IReadOnlyList<string> All = Standard.Concat(Api).ToArray();
}
