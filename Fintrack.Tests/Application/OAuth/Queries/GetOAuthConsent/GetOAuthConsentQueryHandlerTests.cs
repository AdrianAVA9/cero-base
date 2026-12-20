using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth;
using Fintrack.Server.Application.OAuth.Queries.GetOAuthConsent;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using NSubstitute;

namespace Fintrack.Tests.Application.OAuth.Queries.GetOAuthConsent;

public sealed class GetOAuthConsentQueryHandlerTests : BaseUnitTest
{
    private readonly IOAuthConsentService _consentService = Mock<IOAuthConsentService>();
    private readonly GetOAuthConsentQueryHandler _handler;

    public GetOAuthConsentQueryHandlerTests()
    {
        _handler = new GetOAuthConsentQueryHandler(_consentService);
    }

    [Fact]
    public async Task Handle_Should_ReturnDetails_When_ServiceSucceeds()
    {
        var scopes = new[] { "budgets:read" };
        var details = new OAuthConsentDetails("client-1", "Client One", scopes, AlreadyGranted: false);
        _consentService.GetDetailsAsync("user-1", "client-1", scopes, CancellationToken)
            .Returns(Result.Success(details));

        var result = await _handler.Handle(new GetOAuthConsentQuery("user-1", "client-1", scopes), CancellationToken);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(details);
    }

    [Fact]
    public async Task Handle_Should_ReturnFailure_When_ClientNotFound()
    {
        var scopes = new[] { "budgets:read" };
        _consentService.GetDetailsAsync("user-1", "missing", scopes, CancellationToken)
            .Returns(Result.Failure<OAuthConsentDetails>(OAuthConsentErrors.ClientNotFound));

        var result = await _handler.Handle(new GetOAuthConsentQuery("user-1", "missing", scopes), CancellationToken);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(OAuthConsentErrors.ClientNotFound);
    }
}
