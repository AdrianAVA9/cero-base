using FluentValidation;

namespace Fintrack.Server.Application.OAuth.Commands.RegisterOAuthClient;

/// <summary>Applies <see cref="OAuthClientMetadataRules"/>, the same rules the handler enforces.</summary>
internal sealed class RegisterOAuthClientCommandValidator : AbstractValidator<RegisterOAuthClientCommand>
{
    public RegisterOAuthClientCommandValidator()
    {
        RuleFor(x => x).Custom((command, context) =>
        {
            var problem = OAuthClientMetadataRules.Validate(
                command.RedirectUris,
                command.ClientName,
                command.GrantTypes,
                command.ResponseTypes,
                command.ApplicationType);

            if (problem is not null)
            {
                context.AddFailure(problem.Code, problem.Description);
            }
        });
    }
}
