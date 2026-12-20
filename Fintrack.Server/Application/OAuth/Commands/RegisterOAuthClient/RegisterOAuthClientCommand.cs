using Fintrack.Server.Application.Abstractions.Messaging;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.OAuth.Commands.RegisterOAuthClient;

public record RegisterOAuthClientCommand(
    IReadOnlyCollection<string>? RedirectUris,
    string? ClientName,
    IReadOnlyCollection<string>? GrantTypes,
    IReadOnlyCollection<string>? ResponseTypes,
    string? ApplicationType) : ICommand<RegisteredOAuthClient>;

internal sealed class RegisterOAuthClientCommandHandler
    : ICommandHandler<RegisterOAuthClientCommand, RegisteredOAuthClient>
{
    private readonly IOAuthClientRegistrationService _registrationService;

    public RegisterOAuthClientCommandHandler(IOAuthClientRegistrationService registrationService)
    {
        _registrationService = registrationService;
    }

    public async Task<Result<RegisteredOAuthClient>> Handle(
        RegisterOAuthClientCommand request,
        CancellationToken cancellationToken)
    {
        // Enforced here (not only in the validator): this endpoint is open to anonymous callers.
        var problem = OAuthClientMetadataRules.Validate(
            request.RedirectUris,
            request.ClientName,
            request.GrantTypes,
            request.ResponseTypes,
            request.ApplicationType);

        if (problem is not null)
        {
            return Result.Failure<RegisteredOAuthClient>(problem);
        }

        var redirectUris = request.RedirectUris!.Distinct(StringComparer.Ordinal).ToList();

        var client = await _registrationService.RegisterAsync(
            OAuthClientMetadataRules.NormalizeClientName(request.ClientName),
            redirectUris,
            OAuthClientMetadataRules.ResolveApplicationType(redirectUris, request.ApplicationType),
            cancellationToken);

        return client;
    }
}
