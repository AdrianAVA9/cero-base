using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;

namespace Fintrack.Server.Infrastructure.Mcp;

/// <summary>
/// The access token must have been issued for the MCP server (its audience contains the MCP
/// resource URI). A token obtained for anything else is not accepted here.
/// </summary>
public sealed class McpAudienceRequirement : IAuthorizationRequirement
{
}

internal sealed class McpAudienceAuthorizationHandler : AuthorizationHandler<McpAudienceRequirement>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public McpAudienceAuthorizationHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        McpAudienceRequirement requirement)
    {
        var request = _httpContextAccessor.HttpContext?.Request;

        if (request is not null && context.User.HasAudience(McpResource.GetUri(request)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
