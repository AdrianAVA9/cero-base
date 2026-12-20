using Fintrack.Server.Application.Abstractions.Messaging;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.OAuth.Queries.GetOAuthConsent;

public record GetOAuthConsentQuery(
    string UserId,
    string ClientId,
    IReadOnlyCollection<string> Scopes) : IQuery<OAuthConsentDetails>;

internal sealed class GetOAuthConsentQueryHandler : IQueryHandler<GetOAuthConsentQuery, OAuthConsentDetails>
{
    private readonly IOAuthConsentService _consentService;

    public GetOAuthConsentQueryHandler(IOAuthConsentService consentService)
    {
        _consentService = consentService;
    }

    public Task<Result<OAuthConsentDetails>> Handle(GetOAuthConsentQuery request, CancellationToken cancellationToken) =>
        _consentService.GetDetailsAsync(request.UserId, request.ClientId, request.Scopes, cancellationToken);
}
