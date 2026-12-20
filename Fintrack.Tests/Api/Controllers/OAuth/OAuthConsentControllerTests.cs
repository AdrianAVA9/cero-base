using System.Security.Claims;
using Fintrack.Server.Api.Controllers.OAuth;
using Fintrack.Server.Application.Abstractions.OAuth;
using Fintrack.Server.Application.OAuth;
using Fintrack.Server.Application.OAuth.Commands.GrantOAuthConsent;
using Fintrack.Server.Application.OAuth.Queries.GetOAuthConsent;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Fintrack.Tests.Api.Controllers.OAuth;

/// <summary>
/// Controller-focused unit tests: MediatR is mocked; no HTTP pipeline or authorization filters.
/// Cookie-only access and status codes over HTTP are covered in <c>Fintrack.IntegrationTests</c>.
/// </summary>
public sealed class OAuthConsentControllerTests : BaseUnitTest
{
    private readonly ISender _sender = Mock<ISender>();

    private static OAuthConsentController CreateController(ISender sender, string? userId = "user-1")
    {
        var httpContext = new DefaultHttpContext();
        if (userId is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)],
                authenticationType: "Test"));
        }

        return new OAuthConsentController(sender)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    // ── GET ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Get_Should_ReturnUnauthorized_When_UserIdMissing()
    {
        var controller = CreateController(_sender, userId: null);

        var result = await controller.Get("client-1", "budgets:read", CancellationToken);

        result.Should().BeOfType<UnauthorizedResult>();
        await _sender.DidNotReceive().Send(Arg.Any<GetOAuthConsentQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_Should_SplitScopeString_And_ReturnOk_When_Success()
    {
        var details = new OAuthConsentDetails("client-1", "Client One", ["budgets:read", "expenses:read"], false);
        _sender.Send(Arg.Any<GetOAuthConsentQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(details));

        var result = await CreateController(_sender).Get("client-1", "budgets:read  expenses:read", CancellationToken);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(details);
        await _sender.Received(1).Send(
            Arg.Is<GetOAuthConsentQuery>(q =>
                q.UserId == "user-1" &&
                q.ClientId == "client-1" &&
                q.Scopes.SequenceEqual(new[] { "budgets:read", "expenses:read" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_Should_ReturnNotFound_When_ClientNotFound()
    {
        _sender.Send(Arg.Any<GetOAuthConsentQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<OAuthConsentDetails>(OAuthConsentErrors.ClientNotFound));

        var result = await CreateController(_sender).Get("missing", "budgets:read", CancellationToken);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    // ── POST ────────────────────────────────────────────────────────

    [Fact]
    public async Task Grant_Should_ReturnUnauthorized_When_UserIdMissing()
    {
        var controller = CreateController(_sender, userId: null);

        var result = await controller.Grant(new GrantOAuthConsentRequest("client-1", ["budgets:read"]), CancellationToken);

        result.Should().BeOfType<UnauthorizedResult>();
        await _sender.DidNotReceive().Send(Arg.Any<GrantOAuthConsentCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Grant_Should_SendCommandForCurrentUser_And_ReturnOk_When_Success()
    {
        _sender.Send(Arg.Any<GrantOAuthConsentCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        var result = await CreateController(_sender).Grant(
            new GrantOAuthConsentRequest("client-1", ["budgets:read"]), CancellationToken);

        result.Should().BeOfType<OkResult>();
        await _sender.Received(1).Send(
            Arg.Is<GrantOAuthConsentCommand>(c =>
                c.UserId == "user-1" &&
                c.ClientId == "client-1" &&
                c.Scopes.SequenceEqual(new[] { "budgets:read" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Grant_Should_ReturnBadRequest_When_ScopeNotAllowed()
    {
        _sender.Send(Arg.Any<GrantOAuthConsentCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure(OAuthConsentErrors.ScopeNotAllowed("admin:everything")));

        var result = await CreateController(_sender).Grant(
            new GrantOAuthConsentRequest("client-1", ["admin:everything"]), CancellationToken);

        result.Should().BeOfType<BadRequestObjectResult>();
    }
}
