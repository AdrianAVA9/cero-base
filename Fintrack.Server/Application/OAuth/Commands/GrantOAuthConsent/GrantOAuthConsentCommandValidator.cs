using FluentValidation;

namespace Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;

internal sealed class GrantOAuthConsentCommandValidator : AbstractValidator<GrantOAuthConsentCommand>
{
    public GrantOAuthConsentCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required");

        RuleFor(x => x.ClientId)
            .NotEmpty()
            .WithMessage("Client ID is required");

        RuleFor(x => x.Scopes)
            .NotEmpty()
            .WithMessage("At least one scope is required");

        RuleForEach(x => x.Scopes)
            .NotEmpty()
            .WithMessage("Scopes cannot be blank");
    }
}
