using System.Text.Json.Serialization;
using Asp.Versioning;
using Fintrack.Server.Application.OAuth;
using Fintrack.Server.Application.OAuth.Commands.RegisterOAuthClient;
using Fintrack.Server.Infrastructure.OAuth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fintrack.Server.Api.Controllers.OAuth;

/// <summary>Client metadata sent by a self-registering client (RFC 7591 §2). Unknown members are ignored.</summary>
public sealed record ClientRegistrationRequest(
    [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string>? RedirectUris,
    [property: JsonPropertyName("client_name")] string? ClientName,
    [property: JsonPropertyName("grant_types")] IReadOnlyList<string>? GrantTypes,
    [property: JsonPropertyName("response_types")] IReadOnlyList<string>? ResponseTypes,
    [property: JsonPropertyName("application_type")] string? ApplicationType);

/// <summary>Registered client metadata (RFC 7591 §3.2.1). The server's values win over what was requested.</summary>
public sealed record ClientRegistrationResponse(
    [property: JsonPropertyName("client_id")] string ClientId,
    [property: JsonPropertyName("client_id_issued_at")] long ClientIdIssuedAt,
    [property: JsonPropertyName("client_name")] string ClientName,
    [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string> RedirectUris,
    [property: JsonPropertyName("grant_types")] IReadOnlyList<string> GrantTypes,
    [property: JsonPropertyName("response_types")] IReadOnlyList<string> ResponseTypes,
    [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
    [property: JsonPropertyName("application_type")] string ApplicationType,
    [property: JsonPropertyName("scope")] string Scope);

public sealed record ClientRegistrationError(
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("error_description")] string ErrorDescription);

/// <summary>
/// OAuth 2.0 Dynamic Client Registration (RFC 7591), used by MCP clients to obtain a client_id.
/// Open to anonymous callers by design; rate limited, and every client it creates is public,
/// limited to read scopes and subject to user consent.
/// </summary>
[AllowAnonymous]
[ApiController]
[ApiVersionNeutral]
[ApiExplorerSettings(IgnoreApi = true)]
public class ClientRegistrationController : ControllerBase
{
    private readonly ISender _sender;

    public ClientRegistrationController(ISender sender)
    {
        _sender = sender;
    }

    // ═══════════════════════════════════════════════════════════════
    // POST: connect/register
    // ═══════════════════════════════════════════════════════════════
    [HttpPost("~/" + OAuthServerExtensions.RegistrationEndpointPath)]
    [EnableRateLimiting(OAuthServerExtensions.RegistrationRateLimitPolicy)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ClientRegistrationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ClientRegistrationError), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(
        [FromBody] ClientRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RegisterOAuthClientCommand(
            request.RedirectUris,
            request.ClientName,
            request.GrantTypes,
            request.ResponseTypes,
            request.ApplicationType);

        var result = await _sender.Send(command, cancellationToken);

        Response.Headers.CacheControl = "no-store";

        if (result.IsFailure)
        {
            return BadRequest(new ClientRegistrationError(result.Error.Code, result.Error.Description));
        }

        var client = result.Value;

        return StatusCode(StatusCodes.Status201Created, new ClientRegistrationResponse(
            client.ClientId,
            client.IssuedAt.ToUnixTimeSeconds(),
            client.ClientName,
            client.RedirectUris,
            GrantTypes: [OAuthClientMetadataRules.GrantAuthorizationCode, OAuthClientMetadataRules.GrantRefreshToken],
            ResponseTypes: [OAuthClientMetadataRules.ResponseTypeCode],
            TokenEndpointAuthMethod: "none",
            client.ApplicationType,
            string.Join(' ', client.Scopes)));
    }
}
