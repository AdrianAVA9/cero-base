using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.Abstractions.OAuth;

/// <summary>
/// What a user is asked to approve when an OAuth client requests access.
/// </summary>
/// <param name="ClientId">Public identifier of the requesting client.</param>
/// <param name="ClientName">Human-readable client name shown on the consent screen.</param>
/// <param name="Scopes">The requested scopes, already validated for this client.</param>
/// <param name="AlreadyGranted">True when the user has previously approved these scopes for this client.</param>
public sealed record OAuthConsentDetails(
    string ClientId,
    string ClientName,
    IReadOnlyList<string> Scopes,
    bool AlreadyGranted);

/// <summary>
/// Records and looks up a user's consent for an OAuth client. Implemented over the authorization server store.
/// </summary>
public interface IOAuthConsentService
{
    Task<Result<OAuthConsentDetails>> GetDetailsAsync(
        string userId,
        string clientId,
        IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken = default);

    /// <summary>Stores the user's approval so the authorization endpoint can issue a code. Idempotent.</summary>
    Task<Result> GrantAsync(
        string userId,
        string clientId,
        IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken = default);
}
