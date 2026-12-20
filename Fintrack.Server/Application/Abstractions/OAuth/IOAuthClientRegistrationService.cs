namespace Fintrack.Server.Application.Abstractions.OAuth;

/// <summary>A client as stored after dynamic registration (RFC 7591). Always a public client using PKCE.</summary>
public sealed record RegisteredOAuthClient(
    string ClientId,
    DateTimeOffset IssuedAt,
    string ClientName,
    IReadOnlyList<string> RedirectUris,
    string ApplicationType,
    IReadOnlyList<string> Scopes);

/// <summary>
/// Stores self-registered OAuth clients in the authorization server. Implementations decide which
/// scopes such clients may ever be granted; the caller only supplies already-validated metadata.
/// </summary>
public interface IOAuthClientRegistrationService
{
    Task<RegisteredOAuthClient> RegisterAsync(
        string clientName,
        IReadOnlyList<string> redirectUris,
        string applicationType,
        CancellationToken cancellationToken = default);
}
