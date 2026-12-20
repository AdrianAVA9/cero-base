using System.Security.Claims;
using Asp.Versioning;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;
using Fintrack.Server.Application.OAuth.Queries.GetOAuthConsent;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fintrack.Server.Api.Controllers.OAuth;

public sealed record GrantOAuthConsentRequest(string ClientId, IReadOnlyCollection<string> Scopes);

/// <summary>
/// Backs the SPA consent screen. Restricted to the login session (cookie): an OAuth access token
/// must never be able to approve access for a client.
/// </summary>
[Authorize(AuthenticationSchemes = OAuthConsentController.LoginSessionScheme)]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/oauth/consent")]
public class OAuthConsentController : ApiControllerBase
{
    /// <summary>Same value as <c>IdentityConstants.ApplicationScheme</c>, which is not a compile-time constant.</summary>
    public const string LoginSessionScheme = "Identity.Application";

    public OAuthConsentController(ISender sender) : base(sender)
    {
    }

    // ═══════════════════════════════════════════════════════════════
    // GET: api/v1/oauth/consent?clientId=...&scope=a%20b
    // ═══════════════════════════════════════════════════════════════
    [HttpGet]
    [ProducesResponseType(typeof(OAuthConsentDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        [FromQuery] string clientId,
        [FromQuery] string scope,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var scopes = (scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var result = await Sender.Send(new GetOAuthConsentQuery(userId, clientId, scopes), cancellationToken);
        return HandleResult(result);
    }

    // ═══════════════════════════════════════════════════════════════
    // POST: api/v1/oauth/consent
    // ═══════════════════════════════════════════════════════════════
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Grant(
        [FromBody] GrantOAuthConsentRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var command = new GrantOAuthConsentCommand(userId, request.ClientId, request.Scopes ?? Array.Empty<string>());

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }
}
