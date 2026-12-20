using System.Collections.Immutable;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth;
using Fintrack.Server.Domain.Abstractions;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fintrack.Server.Infrastructure.OAuth;

internal sealed class OAuthConsentService : IOAuthConsentService
{
    private readonly IOpenIddictApplicationManager _applicationManager;
    private readonly IOpenIddictAuthorizationManager _authorizationManager;

    public OAuthConsentService(
        IOpenIddictApplicationManager applicationManager,
        IOpenIddictAuthorizationManager authorizationManager)
    {
        _applicationManager = applicationManager;
        _authorizationManager = authorizationManager;
    }

    public async Task<Result<OAuthConsentDetails>> GetDetailsAsync(
        string userId,
        string clientId,
        IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken = default)
    {
        var resolved = await ResolveAsync(clientId, scopes, cancellationToken);
        if (resolved.IsFailure)
        {
            return Result.Failure<OAuthConsentDetails>(resolved.Error);
        }

        var (application, applicationId, requested) = resolved.Value;

        var clientName = await _applicationManager.GetDisplayNameAsync(application, cancellationToken);
        var alreadyGranted = await HasAuthorizationAsync(userId, applicationId, requested, cancellationToken);

        return new OAuthConsentDetails(
            clientId,
            string.IsNullOrWhiteSpace(clientName) ? clientId : clientName,
            requested,
            alreadyGranted);
    }

    public async Task<Result> GrantAsync(
        string userId,
        string clientId,
        IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken = default)
    {
        var resolved = await ResolveAsync(clientId, scopes, cancellationToken);
        if (resolved.IsFailure)
        {
            return Result.Failure(resolved.Error);
        }

        var (_, applicationId, requested) = resolved.Value;

        if (await HasAuthorizationAsync(userId, applicationId, requested, cancellationToken))
        {
            return Result.Success();
        }

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = userId,
            Status = Statuses.Valid,
            Type = AuthorizationTypes.Permanent,
            CreationDate = DateTimeOffset.UtcNow
        };
        descriptor.Scopes.UnionWith(requested);

        await _authorizationManager.CreateAsync(descriptor, cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Finds the client and checks that every requested scope exists and is permitted for it.
    /// </summary>
    private async Task<Result<(object Application, string ApplicationId, ImmutableArray<string> Scopes)>> ResolveAsync(
        string clientId,
        IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken)
    {
        var requested = scopes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .ToImmutableArray();

        if (requested.IsEmpty)
        {
            return Result.Failure<(object, string, ImmutableArray<string>)>(OAuthConsentErrors.ScopesRequired);
        }

        var application = await _applicationManager.FindByClientIdAsync(clientId, cancellationToken);
        if (application is null)
        {
            return Result.Failure<(object, string, ImmutableArray<string>)>(OAuthConsentErrors.ClientNotFound);
        }

        foreach (var scope in requested)
        {
            // "openid" and "offline_access" need no explicit client permission; every other scope does.
            var allowed = OAuthScopes.All.Contains(scope) &&
                (scope is Scopes.OpenId or Scopes.OfflineAccess ||
                 await _applicationManager.HasPermissionAsync(
                     application, Permissions.Prefixes.Scope + scope, cancellationToken));

            if (!allowed)
            {
                return Result.Failure<(object, string, ImmutableArray<string>)>(
                    OAuthConsentErrors.ScopeNotAllowed(scope));
            }
        }

        var applicationId = await _applicationManager.GetIdAsync(application, cancellationToken);

        return Result.Success<(object, string, ImmutableArray<string>)>((application, applicationId!, requested));
    }

    private async Task<bool> HasAuthorizationAsync(
        string userId,
        string applicationId,
        ImmutableArray<string> scopes,
        CancellationToken cancellationToken)
    {
        await foreach (var _ in _authorizationManager.FindAsync(
            subject: userId,
            client: applicationId,
            status: Statuses.Valid,
            type: AuthorizationTypes.Permanent,
            scopes: scopes,
            cancellationToken: cancellationToken))
        {
            return true;
        }

        return false;
    }
}
