using Fintrack.Server.Infrastructure.Authorization;
using Microsoft.AspNetCore.Http.Extensions;

namespace Fintrack.Server.Infrastructure.Mcp;

/// <summary>
/// Identity of the MCP server as an OAuth protected resource.
/// </summary>
public static class McpResource
{
    /// <summary>Route of the MCP endpoint (Streamable HTTP transport).</summary>
    public const string EndpointPath = "/mcp";

    /// <summary>Authenticates with the OAuth access token only and challenges the MCP way (resource metadata).</summary>
    public const string AuthenticationScheme = "McpBearer";

    /// <summary>Authorization policy every MCP request must pass.</summary>
    public const string AuthorizationPolicy = "McpAccess";

    /// <summary>
    /// Scopes the MCP server uses: reading, plus recording new expenses and incomes. Dynamically
    /// registered clients can never be granted more than this, whatever they ask for.
    /// </summary>
    public static readonly IReadOnlyList<string> Scopes = new[]
    {
        Permissions.BudgetsRead,
        Permissions.ExpensesRead,
        Permissions.IncomesRead,
        Permissions.CategoriesRead,
        Permissions.ExpensesWrite,
        Permissions.IncomesWrite
    };

    /// <summary>
    /// The resource identifier (RFC 8707) clients must request tokens for, e.g. <c>https://cerobase.com/mcp</c>.
    /// Derived from the request, which already carries the public origin on the OAuth and MCP routes.
    /// </summary>
    public static string GetUri(HttpRequest request) =>
        UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, EndpointPath);

    /// <summary>The authorization server (issuer) identifier as published in its metadata, e.g. <c>https://cerobase.com/</c>.</summary>
    public static string GetIssuer(HttpRequest request, string? configuredIssuer) =>
        string.IsNullOrWhiteSpace(configuredIssuer)
            ? UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, "/")
            : new Uri(configuredIssuer, UriKind.Absolute).AbsoluteUri;
}
