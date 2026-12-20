using Fintrack.Server.Application.Abstractions.Messaging;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;

public record GrantOAuthConsentCommand(
    string UserId,
    string ClientId,
    IReadOnlyCollection<string> Scopes) : ICommand;

internal sealed class GrantOAuthConsentCommandHandler : ICommandHandler<GrantOAuthConsentCommand>
{
    private readonly IOAuthConsentService _consentService;

    public GrantOAuthConsentCommandHandler(IOAuthConsentService consentService)
    {
        _consentService = consentService;
    }

    public Task<Result> Handle(GrantOAuthConsentCommand request, CancellationToken cancellationToken) =>
        _consentService.GrantAsync(request.UserId, request.ClientId, request.Scopes, cancellationToken);
}
