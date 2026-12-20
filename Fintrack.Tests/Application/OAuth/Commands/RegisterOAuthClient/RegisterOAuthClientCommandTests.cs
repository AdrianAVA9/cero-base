using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth.Commands.RegisterOAuthClient;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using FluentValidation.TestHelper;
using NSubstitute;

namespace Fintrack.Tests.Application.OAuth.Commands.RegisterOAuthClient;

public sealed class RegisterOAuthClientCommandHandlerTests : BaseUnitTest
{
    private readonly IOAuthClientRegistrationService _registrationService = Mock<IOAuthClientRegistrationService>();
    private readonly RegisterOAuthClientCommandHandler _handler;

    public RegisterOAuthClientCommandHandlerTests()
    {
        _handler = new RegisterOAuthClientCommandHandler(_registrationService);

        _registrationService
            .RegisterAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new RegisteredOAuthClient(
                "generated-id",
                DateTimeOffset.UnixEpoch,
                call.ArgAt<string>(0),
                call.ArgAt<IReadOnlyList<string>>(1),
                call.ArgAt<string>(2),
                ["budgets:read"]));
    }

    [Fact]
    public async Task Handle_Should_RegisterNormalizedClient_When_MetadataIsValid()
    {
        var command = new RegisterOAuthClientCommand(
            ["http://127.0.0.1/callback", "http://127.0.0.1/callback"], "  Desktop app ", null, null, null);

        var result = await _handler.Handle(command, CancellationToken);

        result.IsSuccess.Should().BeTrue();
        result.Value.ClientId.Should().Be("generated-id");
        await _registrationService.Received(1).RegisterAsync(
            "Desktop app",
            Arg.Is<IReadOnlyList<string>>(uris => uris.SequenceEqual(new[] { "http://127.0.0.1/callback" })),
            "native",
            CancellationToken);
    }

    [Fact]
    public async Task Handle_Should_UseFallbackName_When_ClientNameIsMissing()
    {
        var command = new RegisterOAuthClientCommand(["https://client.example/callback"], null, null, null, null);

        var result = await _handler.Handle(command, CancellationToken);

        result.Value.ClientName.Should().Be("Unnamed application");
        result.Value.ApplicationType.Should().Be("web");
    }

    [Theory]
    [InlineData("javascript:alert(1)", "invalid_redirect_uri")]
    [InlineData("http://evil.example/callback", "invalid_redirect_uri")]
    public async Task Handle_Should_FailWithoutRegistering_When_RedirectUriIsUnsafe(string redirectUri, string expectedCode)
    {
        var command = new RegisterOAuthClientCommand([redirectUri], "Client", null, null, null);

        var result = await _handler.Handle(command, CancellationToken);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(expectedCode);
        await _registrationService.DidNotReceiveWithAnyArgs().RegisterAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Handle_Should_FailWithoutRegistering_When_GrantTypeIsUnsupported()
    {
        var command = new RegisterOAuthClientCommand(
            ["https://client.example/callback"], "Client", ["authorization_code", "client_credentials"], null, null);

        var result = await _handler.Handle(command, CancellationToken);

        result.Error.Code.Should().Be("invalid_client_metadata");
        await _registrationService.DidNotReceiveWithAnyArgs().RegisterAsync(default!, default!, default!, default);
    }
}

public sealed class RegisterOAuthClientCommandValidatorTests : BaseUnitTest
{
    private readonly RegisterOAuthClientCommandValidator _validator = new();

    [Fact]
    public void Validate_Should_BeValid_When_MetadataIsAcceptable()
    {
        var result = _validator.TestValidate(
            new RegisterOAuthClientCommand(["https://client.example/callback"], "Client", null, null, null));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_Should_HaveError_When_RedirectUrisMissing()
    {
        var result = _validator.TestValidate(new RegisterOAuthClientCommand(null, "Client", null, null, null));

        Assert.False(result.IsValid);
        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("invalid_redirect_uri");
    }

    [Fact]
    public void Validate_Should_HaveError_When_ResponseTypeIsUnsupported()
    {
        var result = _validator.TestValidate(
            new RegisterOAuthClientCommand(["https://client.example/callback"], "Client", null, ["token"], null));

        Assert.False(result.IsValid);
        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("invalid_client_metadata");
    }
}
