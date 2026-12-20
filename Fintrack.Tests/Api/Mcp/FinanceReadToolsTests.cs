using System.Reflection;
using System.Security.Claims;
using Fintrack.Server.Api.Mcp;
using Fintrack.Server.Application.Budgets.Queries.GetBudgets;
using Fintrack.Server.Application.Dashboard.Queries;
using Fintrack.Server.Application.ExpenseCategories.Queries.GetAllExpenseCategories;
using Fintrack.Server.Application.IncomeCategories.Queries.GetIncomeCategories;
using Fintrack.Server.Application.Transactions.Queries;
using Fintrack.Server.Domain.Abstractions;
using Fintrack.Server.Domain.Budgets;
using Fintrack.Server.Domain.ExpenseCategories;
using Fintrack.Server.Infrastructure.Authorization;
using Fintrack.Tests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using NSubstitute;
using TransactionDto = Fintrack.Server.Application.Transactions.Queries.TransactionDto;

namespace Fintrack.Tests.Api.Mcp;

/// <summary>
/// Tool-focused unit tests: MediatR is mocked and there is no MCP transport. Token, audience and
/// per-tool scope enforcement over the real protocol are covered in <c>Fintrack.IntegrationTests</c>.
/// </summary>
public sealed class FinanceReadToolsTests : BaseUnitTest
{
    private const string UserId = "user-1";

    private readonly ISender _sender = Mock<ISender>();

    private FinanceReadTools CreateTools(string? userId = UserId)
    {
        var httpContext = new DefaultHttpContext();
        if (userId is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)], authenticationType: "Test"));
        }

        var accessor = Mock<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        return new FinanceReadTools(_sender, accessor);
    }

    // ── list_budgets ────────────────────────────────────────────────

    [Fact]
    public async Task ListBudgets_Should_QueryRequestedMonthForCurrentUser()
    {
        var budgets = new BudgetListDto(Budgets: [], MonthlyIncome: 1500m);
        _sender.Send(Arg.Any<GetBudgetsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(budgets));

        var result = await CreateTools().ListBudgets(month: 3, year: 2026, CancellationToken);

        result.Should().Be(budgets);
        await _sender.Received(1).Send(new GetBudgetsQuery(UserId, 3, 2026), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListBudgets_Should_DefaultToCurrentMonth_When_PeriodIsOmitted()
    {
        _sender.Send(Arg.Any<GetBudgetsQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new BudgetListDto([], 0m)));
        var before = DateTime.UtcNow;

        await CreateTools().ListBudgets(cancellationToken: CancellationToken);

        var after = DateTime.UtcNow;
        await _sender.Received(1).Send(
            Arg.Is<GetBudgetsQuery>(q =>
                q.UserId == UserId &&
                (q.Month == before.Month || q.Month == after.Month) &&
                (q.Year == before.Year || q.Year == after.Year)),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0, 2026)]
    [InlineData(13, 2026)]
    [InlineData(5, 26)]
    public async Task ListBudgets_Should_ThrowToolError_When_PeriodIsInvalid(int month, int year)
    {
        var act = () => CreateTools().ListBudgets(month, year, CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<GetBudgetsQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListBudgets_Should_ThrowToolErrorWithDescription_When_QueryFails()
    {
        _sender.Send(Arg.Any<GetBudgetsQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<BudgetListDto>(BudgetErrors.NotFound));

        var act = () => CreateTools().ListBudgets(3, 2026, CancellationToken);

        (await act.Should().ThrowAsync<McpException>()).WithMessage(BudgetErrors.NotFound.Description);
    }

    // ── list_transactions ───────────────────────────────────────────

    [Theory]
    [InlineData("All", "All")]
    [InlineData("income", "Income")]
    [InlineData("EXPENSE", "Expense")]
    public async Task ListTransactions_Should_NormalizeType_And_Query(string type, string expectedType)
    {
        var transactions = new List<TransactionDto>();
        _sender.Send(Arg.Any<GetTransactionsQuery>(), Arg.Any<CancellationToken>()).Returns(transactions);

        var result = await CreateTools().ListTransactions(month: 7, year: 2026, type, CancellationToken);

        result.Should().BeSameAs(transactions);
        await _sender.Received(1).Send(
            new GetTransactionsQuery(UserId, 2026, 7, expectedType), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListTransactions_Should_ThrowToolError_When_TypeIsUnknown()
    {
        var act = () => CreateTools().ListTransactions(7, 2026, "Transfers", CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<GetTransactionsQuery>(), Arg.Any<CancellationToken>());
    }

    // ── get_dashboard_summary ───────────────────────────────────────

    [Fact]
    public async Task GetDashboardSummary_Should_QueryForCurrentUserAndDate()
    {
        var referenceDate = new DateTimeOffset(2026, 3, 15, 0, 0, 0, TimeSpan.Zero);
        var summary = new DashboardSummaryDto(100m, 50m, 20m, 1.5, -2.5, [], [], [], [], new UnbudgetedSpendingDto(0m, 0));
        _sender.Send(Arg.Any<GetDashboardSummaryQuery>(), Arg.Any<CancellationToken>()).Returns(summary);

        var result = await CreateTools().GetDashboardSummary(referenceDate, CancellationToken);

        result.Should().Be(summary);
        await _sender.Received(1).Send(
            new GetDashboardSummaryQuery(UserId, referenceDate), Arg.Any<CancellationToken>());
    }

    // ── list_expense_categories ─────────────────────────────────────

    [Fact]
    public async Task ListExpenseCategories_Should_MapToSlimCategories()
    {
        var builtIn = ExpenseCategory.Create("Comida", "Supermercado", null, null, groupId: null, userId: null, isEditable: false).Value;
        var custom = ExpenseCategory.Create("Mascotas", null, null, null, groupId: null, userId: UserId, isEditable: true).Value;
        _sender.Send(Arg.Any<GetAllExpenseCategoriesQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<ExpenseCategory>>([builtIn, custom]));

        var result = await CreateTools().ListExpenseCategories(CancellationToken);

        result.Should().BeEquivalentTo(new[]
        {
            new McpExpenseCategory(builtIn.Id, "Comida", "Supermercado", null, IsCustom: false),
            new McpExpenseCategory(custom.Id, "Mascotas", null, null, IsCustom: true)
        });
        await _sender.Received(1).Send(new GetAllExpenseCategoriesQuery(UserId), Arg.Any<CancellationToken>());
    }

    // ── list_income_categories ──────────────────────────────────────

    [Fact]
    public async Task ListIncomeCategories_Should_MapToSlimCategories()
    {
        var id = Guid.NewGuid();
        _sender.Send(Arg.Any<GetIncomeCategoriesQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<IncomeCategoryDto>>(
                [new IncomeCategoryDto(id, "Salario", "payments", "#00ff00", IsEditable: false)]));

        var result = await CreateTools().ListIncomeCategories(CancellationToken);

        result.Should().Equal(new McpIncomeCategory(id, "Salario"));
        await _sender.Received(1).Send(new GetIncomeCategoriesQuery(UserId), Arg.Any<CancellationToken>());
    }

    // ── Cross-cutting ───────────────────────────────────────────────

    [Fact]
    public async Task Tools_Should_ThrowToolError_When_NoUserIsSignedIn()
    {
        var act = () => CreateTools(userId: null).ListExpenseCategories(CancellationToken);

        await act.Should().ThrowAsync<McpException>();
        await _sender.DidNotReceive().Send(Arg.Any<GetAllExpenseCategoriesQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void EveryTool_Should_BeReadOnly_And_RequireAtLeastOnePermission()
    {
        var tools = typeof(FinanceReadTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => (Method: method, Tool: method.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Tool is not null)
            .ToList();

        tools.Should().HaveCount(5);
        foreach (var (method, tool) in tools)
        {
            tool!.ReadOnly.Should().BeTrue($"{method.Name} must be declared read-only");
            method.GetCustomAttributes<HasPermissionAttribute>().Should().NotBeEmpty(
                $"{method.Name} must require a permission, otherwise any token could call it");
            method.GetCustomAttributes<HasPermissionAttribute>()
                .Should().OnlyContain(a => a.Policy!.EndsWith(":read"), $"{method.Name} is a read tool");
        }
    }
}
