using System.Reflection;
using System.Security.Claims;
using Fintrack.Server.Api.Mcp;
using Fintrack.Server.Application.ExpenseCategories.Queries.GetExpenseCategoryById;
using Fintrack.Server.Application.Expenses.Commands.CreateExpense;
using Fintrack.Server.Application.IncomeCategories.Queries.GetIncomeCategories;
using Fintrack.Server.Application.IncomeCategories.Queries.GetIncomeCategoryById;
using Fintrack.Server.Application.Incomes.Commands.CreateIncome;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Server.Domain.ExpenseCategories;
using Fintrack.Server.Infrastructure.Authorization;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using NSubstitute;

namespace Fintrack.Tests.Api.Mcp;

/// <summary>
/// Tool-focused unit tests: MediatR is mocked and there is no MCP transport. Scope enforcement and
/// persistence over the real protocol are covered in <c>Fintrack.IntegrationTests</c>.
/// </summary>
public sealed class FinanceWriteToolsTests : BaseUnitTest
{
    private const string UserId = "user-1";

    private readonly ISender _sender = Mock<ISender>();
    private readonly ExpenseCategory _expenseCategory =
        ExpenseCategory.Create("Comida", null, null, null, groupId: null, userId: null, isEditable: false).Value;
    private readonly IncomeCategoryDto _incomeCategory = new(Guid.NewGuid(), "Salario", null, null, false);
    private readonly Guid _createdId = Guid.NewGuid();

    public FinanceWriteToolsTests()
    {
        _sender.Send(Arg.Any<GetExpenseCategoryByIdQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(_expenseCategory));
        _sender.Send(Arg.Any<GetIncomeCategoryByIdQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(_incomeCategory));
        _sender.Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(_createdId));
        _sender.Send(Arg.Any<CreateIncomeCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(_createdId));
    }

    private FinanceWriteTools CreateTools(string? userId = UserId)
    {
        var httpContext = new DefaultHttpContext();
        if (userId is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)], authenticationType: "Test"));
        }

        var accessor = Mock<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        return new FinanceWriteTools(_sender, accessor);
    }

    // ── create_expense ──────────────────────────────────────────────

    [Fact]
    public async Task CreateExpense_Should_SendSingleItemExpenseForCurrentUser()
    {
        var result = await CreateTools().CreateExpense(
            42.50m, _expenseCategory.Id, "2026-03-15", "  Supermercado ", "Compra semanal", CancellationToken);

        result.Should().Be(new McpRecordedTransaction(
            _createdId, "Expense", 42.50m, "2026-03-15", "Comida", "Compra semanal"));

        await _sender.Received(1).Send(
            Arg.Is<CreateExpenseCommand>(c =>
                c.UserId == UserId &&
                c.TotalAmount == 42.50m &&
                c.Date == new DateTime(2026, 3, 15, 0, 0, 0, DateTimeKind.Utc) &&
                c.Date.Kind == DateTimeKind.Utc &&
                c.Merchant == "Supermercado" &&
                c.InvoiceNumber == null && c.InvoiceImageUrl == null && c.Invoice == null &&
                c.Items.Count == 1 &&
                c.Items[0].CategoryId == _expenseCategory.Id &&
                c.Items[0].ItemAmount == 42.50m &&
                c.Items[0].Description == "Compra semanal"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateExpense_Should_DefaultToToday_When_DateIsOmitted()
    {
        var result = await CreateTools().CreateExpense(10m, _expenseCategory.Id, cancellationToken: CancellationToken);

        var today = DateTime.UtcNow.Date;
        DateTime.Parse(result.Date).Should().BeOnOrAfter(today.AddDays(-1)).And.BeOnOrBefore(today);
    }

    [Fact]
    public async Task CreateExpense_Should_CheckTheCategoryBelongsToTheUser_BeforeCreating()
    {
        _sender.Send(Arg.Any<GetExpenseCategoryByIdQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ExpenseCategory>(ExpenseCategoryErrors.AccessDenied));
        var otherUsersCategory = Guid.NewGuid();

        var act = () => CreateTools().CreateExpense(10m, otherUsersCategory, cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.Received(1).Send(
            new GetExpenseCategoryByIdQuery(otherUsersCategory, UserId), Arg.Any<CancellationToken>());
        await _sender.DidNotReceive().Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.001")]
    [InlineData("1000000000.01")]
    public async Task CreateExpense_Should_ThrowToolError_When_AmountIsInvalid(string amount)
    {
        var act = () => CreateTools().CreateExpense(
            decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture),
            _expenseCategory.Id,
            cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("15/03/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-03-15T10:00:00Z")]
    [InlineData("yesterday")]
    [InlineData("1800-01-01")]
    public async Task CreateExpense_Should_ThrowToolError_When_DateIsInvalid(string date)
    {
        var act = () => CreateTools().CreateExpense(10m, _expenseCategory.Id, date, cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateExpense_Should_ThrowToolError_When_TextIsTooLongOrHasControlCharacters()
    {
        var tooLong = new string('x', FinanceWriteTools.MaxTextLength + 1);

        var longMerchant = () => CreateTools().CreateExpense(
            10m, _expenseCategory.Id, merchant: tooLong, cancellationToken: CancellationToken);
        var controlChars = () => CreateTools().CreateExpense(
            10m, _expenseCategory.Id, description: "line1\nline2", cancellationToken: CancellationToken);

        await longMerchant.Should().ThrowAsync<McpException>();
        await controlChars.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateExpense_Should_ThrowToolErrorWithDescription_When_CommandFails()
    {
        var error = new Error("Expense.Invalid", "The expense could not be saved.");
        _sender.Send(Arg.Any<CreateExpenseCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<Guid>(error));

        var act = () => CreateTools().CreateExpense(10m, _expenseCategory.Id, cancellationToken: CancellationToken);

        (await act.Should().ThrowAsync<McpException>()).WithMessage(error.Description);
    }

    // ── create_income ───────────────────────────────────────────────

    [Fact]
    public async Task CreateIncome_Should_SendNonRecurringIncomeForCurrentUser()
    {
        var result = await CreateTools().CreateIncome(
            " Acme S.A. ", 1500m, _incomeCategory.Id, "2026-03-01", "Marzo", CancellationToken);

        result.Should().Be(new McpRecordedTransaction(
            _createdId, "Income", 1500m, "2026-03-01", "Salario", "Acme S.A."));

        await _sender.Received(1).Send(
            Arg.Is<CreateIncomeCommand>(c =>
                c.UserId == UserId &&
                c.Source == "Acme S.A." &&
                c.Amount == 1500m &&
                c.CategoryId == _incomeCategory.Id &&
                c.Date == new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) &&
                c.Notes == "Marzo" &&
                c.IsRecurring == false &&
                c.Frequency == null),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateIncome_Should_ThrowToolError_When_SourceIsBlank(string source)
    {
        var act = () => CreateTools().CreateIncome(source, 100m, _incomeCategory.Id, cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<CreateIncomeCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateIncome_Should_CheckTheCategoryBelongsToTheUser_BeforeCreating()
    {
        _sender.Send(Arg.Any<GetIncomeCategoryByIdQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IncomeCategoryDto>(new Error("IncomeCategory.NotFound", "Not found")));

        var act = () => CreateTools().CreateIncome("Acme", 100m, Guid.NewGuid(), cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<CreateIncomeCommand>(), Arg.Any<CancellationToken>());
    }

    // ── Cross-cutting ───────────────────────────────────────────────

    [Fact]
    public async Task Tools_Should_ThrowToolError_When_NoUserIsSignedIn()
    {
        var act = () => CreateTools(userId: null).CreateExpense(
            10m, _expenseCategory.Id, cancellationToken: CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateExpenseCommand)!, default);
    }

    [Fact]
    public void EveryTool_Should_RequireAWritePermission_And_NotClaimToBeReadOnly()
    {
        var tools = typeof(FinanceWriteTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => (Method: method, Tool: method.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Tool is not null)
            .ToList();

        tools.Should().HaveCount(2);
        foreach (var (method, tool) in tools)
        {
            tool!.ReadOnly.Should().BeFalse($"{method.Name} changes data");
            tool.Idempotent.Should().BeFalse($"calling {method.Name} twice creates two records");
            method.GetCustomAttributes<HasPermissionAttribute>()
                .Should().ContainSingle($"{method.Name} must require exactly its write permission")
                .Which.Policy.Should().EndWith(":write");
        }
    }
}
