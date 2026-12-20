using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth;
using Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Fintrack.Tests.Application.OAuth.Commands.GrantOAuthConsent;

public sealed class GrantOAuthConsentCommandHandlerTests : BaseUnitTest
{
    private readonly IOAuthConsentService _consentService = Mock<IOAuthConsentService>();
    private readonly GrantOAuthConsentCommandHandler _handler;

    public GrantOAuthConsentCommandHandlerTests()
    {
        _handler = new GrantOAuthConsentCommandHandler(_consentService);
    }

    [Fact]
    public async Task Handle_Should_GrantConsentForUserClientAndScopes_When_Valid()
    {
        var scopes = new[] { "budgets:read", "expenses:read" };
        _consentService.GrantAsync("user-1", "client-1", scopes, CancellationToken).Returns(Result.Success());

        var result = await _handler.Handle(new GrantOAuthConsentCommand("user-1", "client-1", scopes), CancellationToken);

        result.IsSuccess.Should().BeTrue();
        await _consentService.Received(1).GrantAsync("user-1", "client-1", scopes, CancellationToken);
    }

    [Fact]
    public async Task Handle_Should_ReturnFailure_When_ScopeNotAllowed()
    {
        var scopes = new[] { "admin:everything" };
        var error = OAuthConsentErrors.ScopeNotAllowed("admin:everything");
        _consentService.GrantAsync("user-1", "client-1", scopes, CancellationToken).Returns(Result.Failure(error));

        var result = await _handler.Handle(new GrantOAuthConsentCommand("user-1", "client-1", scopes), CancellationToken);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(error);
    }
}
