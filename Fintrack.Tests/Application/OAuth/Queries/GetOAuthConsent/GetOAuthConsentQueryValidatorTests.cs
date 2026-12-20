using Fintrack.Server.Application.OAuth.Queries.GetOAuthConsent;
using Fintrack.Tests.Abstractions;
using FluentValidation.TestHelper;

namespace Fintrack.Tests.Application.OAuth.Queries.GetOAuthConsent;

public sealed class GetOAuthConsentQueryValidatorTests : BaseUnitTest
{
    private readonly GetOAuthConsentQueryValidator _validator = new();

    [Fact]
    public void Validate_Should_HaveError_When_UserIdEmpty()
    {
        var result = _validator.TestValidate(new GetOAuthConsentQuery(string.Empty, "client-1", ["budgets:read"]));

        result.ShouldHaveValidationErrorFor(x => x.UserId);
    }

    [Fact]
    public void Validate_Should_HaveError_When_ClientIdEmpty()
    {
        var result = _validator.TestValidate(new GetOAuthConsentQuery("user-1", string.Empty, ["budgets:read"]));

        result.ShouldHaveValidationErrorFor(x => x.ClientId);
    }

    [Fact]
    public void Validate_Should_HaveError_When_ScopesEmpty()
    {
        var result = _validator.TestValidate(new GetOAuthConsentQuery("user-1", "client-1", []));

        result.ShouldHaveValidationErrorFor(x => x.Scopes);
    }

    [Fact]
    public void Validate_Should_HaveError_When_AScopeIsBlank()
    {
        var result = _validator.TestValidate(new GetOAuthConsentQuery("user-1", "client-1", ["budgets:read", " "]));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_Should_BeValid_When_AllRulesSatisfied()
    {
        var result = _validator.TestValidate(new GetOAuthConsentQuery("user-1", "client-1", ["budgets:read"]));

        result.ShouldNotHaveAnyValidationErrors();
    }
}
