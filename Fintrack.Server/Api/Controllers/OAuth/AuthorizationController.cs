using System.Collections.Immutable;
using System.Security.Claims;
using Asp.Versioning;
using Fintrack.Server.Domain.Users;
using Fintrack.Server.Infrastructure.OAuth;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fintrack.Server.Api.Controllers.OAuth;

/// <summary>
/// OAuth 2.1 protocol endpoints. OpenIddict validates every request (client, redirect URI, PKCE,
/// scopes) before it reaches these actions; they only decide who the user is and what to grant.
/// </summary>
[ApiVersionNeutral]
[ApiExplorerSettings(IgnoreApi = true)]
public class AuthorizationController : ControllerBase
{
    private readonly IOpenIddictApplicationManager _applicationManager;
    private readonly IOpenIddictAuthorizationManager _authorizationManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IOAuthPrincipalFactory _principalFactory;
    private readonly OAuthOptions _options;

    public AuthorizationController(
        IOpenIddictApplicationManager applicationManager,
        IOpenIddictAuthorizationManager authorizationManager,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IOAuthPrincipalFactory principalFactory,
        IOptions<OAuthOptions> options)
    {
        _applicationManager = applicationManager;
        _authorizationManager = authorizationManager;
        _userManager = userManager;
        _signInManager = signInManager;
        _principalFactory = principalFactory;
        _options = options.Value;
    }

    // ═══════════════════════════════════════════════════════════════
    // GET|POST: connect/authorize
    // ═══════════════════════════════════════════════════════════════
    [HttpGet("~/" + OAuthServerExtensions.AuthorizationEndpointPath)]
    [HttpPost("~/" + OAuthServerExtensions.AuthorizationEndpointPath)]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Authorize(CancellationToken cancellationToken)
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        // Only the login session (cookie) may approve an authorization request, never a bearer token.
        var session = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var user = session.Succeeded && session.Principal is not null
            ? await _userManager.GetUserAsync(session.Principal)
            : null;

        if (user is null)
        {
            if (request.HasPromptValue(PromptValues.None))
            {
                return ForbidWithError(Errors.LoginRequired, "The user is not logged in.");
            }

            return Redirect(BuildLoginUrl());
        }

        if (!await _signInManager.CanSignInAsync(user))
        {
            return ForbidWithError(Errors.AccessDenied, "The user is not allowed to sign in.");
        }

        var application = await _applicationManager.FindByClientIdAsync(request.ClientId!, cancellationToken)
            ?? throw new InvalidOperationException("The calling client application cannot be found.");

        // Only pre-trusted (first-party) clients are auto-approved. Third-party clients need a
        // consent screen, which does not exist yet, so they are refused rather than silently granted.
        if (!await _applicationManager.HasConsentTypeAsync(application, ConsentTypes.Implicit, cancellationToken))
        {
            return ForbidWithError(Errors.ConsentRequired, "Interactive user consent is required.");
        }

        var applicationId = await _applicationManager.GetIdAsync(application, cancellationToken);
        var scopes = request.GetScopes();

        var principal = await _principalFactory.CreateAsync(user, scopes);
        var identity = (ClaimsIdentity)principal.Identity!;

        // Reuse (or create) the permanent authorization so issued tokens can be revoked as a group.
        object? authorization = null;
        await foreach (var candidate in _authorizationManager.FindAsync(
            subject: user.Id,
            client: applicationId,
            status: Statuses.Valid,
            type: AuthorizationTypes.Permanent,
            scopes: scopes,
            cancellationToken: cancellationToken))
        {
            authorization = candidate;
        }

        authorization ??= await _authorizationManager.CreateAsync(
            identity: identity,
            subject: user.Id,
            client: applicationId!,
            type: AuthorizationTypes.Permanent,
            scopes: scopes,
            cancellationToken: cancellationToken);

        identity.SetAuthorizationId(await _authorizationManager.GetIdAsync(authorization, cancellationToken));

        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // ═══════════════════════════════════════════════════════════════
    // POST: connect/token
    // ═══════════════════════════════════════════════════════════════
    [HttpPost("~/" + OAuthServerExtensions.TokenEndpointPath)]
    [IgnoreAntiforgeryToken]
    [Produces("application/json")]
    public async Task<IActionResult> Exchange()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
        {
            return ForbidWithError(Errors.UnsupportedGrantType, "The specified grant type is not supported.");
        }

        // The principal stored in the authorization code / refresh token being redeemed.
        var result = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var subject = result.Principal?.GetClaim(Claims.Subject);

        var user = subject is null ? null : await _userManager.FindByIdAsync(subject);
        if (user is null)
        {
            return ForbidWithError(Errors.InvalidGrant, "The token is no longer valid.");
        }

        if (!await _signInManager.CanSignInAsync(user))
        {
            return ForbidWithError(Errors.InvalidGrant, "The user is no longer allowed to sign in.");
        }

        // Rebuild the claims from the database so role changes apply on every refresh.
        var principal = await _principalFactory.CreateAsync(user, result.Principal!.GetScopes());
        ((ClaimsIdentity)principal.Identity!).SetAuthorizationId(result.Principal!.GetAuthorizationId());

        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private string BuildLoginUrl()
    {
        var parameters = Request.HasFormContentType
            ? Request.Form.SelectMany(p => p.Value, (p, value) => new KeyValuePair<string, string?>(p.Key, value))
            : Request.Query.SelectMany(p => p.Value, (p, value) => new KeyValuePair<string, string?>(p.Key, value));

        // Behind the reverse proxy the request host is the internal one; the browser must come
        // back through the public origin.
        var publicOrigin = string.IsNullOrWhiteSpace(_options.Issuer)
            ? null
            : new Uri(_options.Issuer, UriKind.Absolute);

        var returnUrl = UriHelper.BuildAbsolute(
            publicOrigin?.Scheme ?? Request.Scheme,
            publicOrigin is null ? Request.Host : new HostString(publicOrigin.Authority),
            Request.PathBase,
            Request.Path,
            QueryString.Create(parameters));

        var separator = _options.LoginUrl.Contains('?') ? '&' : '?';
        return $"{_options.LoginUrl}{separator}returnUrl={Uri.EscapeDataString(returnUrl)}";
    }

    private ForbidResult ForbidWithError(string error, string description) =>
        Forbid(
            authenticationSchemes: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            properties: new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
            }));
}
