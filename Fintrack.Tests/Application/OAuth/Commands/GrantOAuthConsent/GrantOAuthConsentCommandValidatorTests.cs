using Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;
using Fintrack.Tests.Abstractions;
using FluentValidation.TestHelper;

namespace Fintrack.Tests.Application.OAuth.Commands.GrantOAuthConsent;

public sealed class GrantOAuthConsentCommandValidatorTests : BaseUnitTest
{
    private readonly GrantOAuthConsentCommandValidator _validator = new();

    [Fact]
    public void Validate_Should_HaveError_When_UserIdEmpty()
    {
        var result = _validator.TestValidate(new GrantOAuthConsentCommand(string.Empty, "client-1", ["budgets:read"]));

        result.ShouldHaveValidationErrorFor(x => x.UserId);
    }

    [Fact]
    public void Validate_Should_HaveError_When_ClientIdEmpty()
    {
        var result = _validator.TestValidate(new GrantOAuthConsentCommand("user-1", string.Empty, ["budgets:read"]));

        result.ShouldHaveValidationErrorFor(x => x.ClientId);
    }

    [Fact]
    public void Validate_Should_HaveError_When_ScopesEmpty()
    {
        var result = _validator.TestValidate(new GrantOAuthConsentCommand("user-1", "client-1", []));

        result.ShouldHaveValidationErrorFor(x => x.Scopes);
    }

    [Fact]
    public void Validate_Should_HaveError_When_AScopeIsBlank()
    {
        var result = _validator.TestValidate(new GrantOAuthConsentCommand("user-1", "client-1", ["budgets:read", ""]));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_Should_BeValid_When_AllRulesSatisfied()
    {
        var result = _validator.TestValidate(new GrantOAuthConsentCommand("user-1", "client-1", ["budgets:read"]));

        result.ShouldNotHaveAnyValidationErrors();
    }
}
