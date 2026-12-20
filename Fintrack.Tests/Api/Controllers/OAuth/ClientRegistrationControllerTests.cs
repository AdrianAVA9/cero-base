using Fintrack.Server.Api.Controllers.OAuth;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth.Commands.RegisterOAuthClient;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Fintrack.Tests.Api.Controllers.OAuth;

/// <summary>
/// Controller-focused unit tests: MediatR is mocked. Rate limiting, JSON member names and the
/// end-to-end flow are covered in <c>Fintrack.IntegrationTests</c>.
/// </summary>
public sealed class ClientRegistrationControllerTests : BaseUnitTest
{
    private readonly ISender _sender = Mock<ISender>();

    private ClientRegistrationController CreateController() =>
        new(_sender) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    private static readonly ClientRegistrationRequest Request = new(
        RedirectUris: ["https://client.example/callback"],
        ClientName: "Client",
        GrantTypes: ["authorization_code"],
        ResponseTypes: ["code"],
        ApplicationType: "web");

    [Fact]
    public async Task Register_Should_ReturnCreatedWithPublicClientMetadata_When_Success()
    {
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        _sender.Send(Arg.Any<RegisterOAuthClientCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new RegisteredOAuthClient(
                "abc123", issuedAt, "Client", ["https://client.example/callback"], "web", ["budgets:read", "expenses:read"])));
        var controller = CreateController();

        var result = await controller.Register(Request, CancellationToken);

        var created = result.Should().BeOfType<ObjectResult>().Subject;
        created.StatusCode.Should().Be(StatusCodes.Status201Created);
        var body = created.Value.Should().BeOfType<ClientRegistrationResponse>().Subject;
        body.ClientId.Should().Be("abc123");
        body.ClientIdIssuedAt.Should().Be(1_800_000_000);
        body.TokenEndpointAuthMethod.Should().Be("none");
        body.GrantTypes.Should().Equal("authorization_code", "refresh_token");
        body.ResponseTypes.Should().Equal("code");
        body.Scope.Should().Be("budgets:read expenses:read");
        controller.Response.Headers.CacheControl.ToString().Should().Be("no-store");
    }

    [Fact]
    public async Task Register_Should_ForwardRequestedMetadata_ToTheCommand()
    {
        _sender.Send(Arg.Any<RegisterOAuthClientCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new RegisteredOAuthClient(
                "abc123", DateTimeOffset.UnixEpoch, "Client", ["https://client.example/callback"], "web", [])));

        await CreateController().Register(Request, CancellationToken);

        await _sender.Received(1).Send(
            Arg.Is<RegisterOAuthClientCommand>(c =>
                c.RedirectUris!.SequenceEqual(new[] { "https://client.example/callback" }) &&
                c.ClientName == "Client" &&
                c.GrantTypes!.SequenceEqual(new[] { "authorization_code" }) &&
                c.ResponseTypes!.SequenceEqual(new[] { "code" }) &&
                c.ApplicationType == "web"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_Should_ReturnBadRequestWithOAuthError_When_MetadataIsRejected()
    {
        _sender.Send(Arg.Any<RegisterOAuthClientCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<RegisteredOAuthClient>(
                new Error("invalid_redirect_uri", "http redirect_uris are only allowed for loopback addresses.")));

        var result = await CreateController().Register(Request, CancellationToken);

        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var body = badRequest.Value.Should().BeOfType<ClientRegistrationError>().Subject;
        body.Error.Should().Be("invalid_redirect_uri");
        body.ErrorDescription.Should().Contain("loopback");
    }
}
