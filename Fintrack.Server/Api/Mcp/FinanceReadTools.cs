using System.ComponentModel;
using Fintrack.Server.Application.Budgets.Queries.GetBudgets;
using Fintrack.Server.Application.Dashboard.Queries;
using Fintrack.Server.Application.ExpenseCategories.Queries.GetAllExpenseCategories;
using Fintrack.Server.Application.IncomeCategories.Queries.GetIncomeCategories;
using Fintrack.Server.Application.Transactions.Queries;
using Fintrack.Server.Infrastructure.Authorization;
using MediatR;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using TransactionDto = Fintrack.Server.Application.Transactions.Queries.TransactionDto;

namespace Fintrack.Server.Api.Mcp;

/// <summary>An expense category as exposed to MCP clients (no navigation properties or audit fields).</summary>
public sealed record McpExpenseCategory(Guid Id, string Name, string? Description, Guid? GroupId, bool IsCustom);

/// <summary>An income category as exposed to MCP clients.</summary>
public sealed record McpIncomeCategory(Guid Id, string Name);

/// <summary>
/// Read-only MCP tools (see <see cref="FinanceWriteTools"/> for the ones that add data). Like the API controllers they are thin: each one checks the same permission
/// as its REST counterpart and delegates to the existing MediatR query for the signed-in user.
/// </summary>
[McpServerToolType]
public sealed class FinanceReadTools
{
    private readonly ISender _sender;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public FinanceReadTools(ISender sender, IHttpContextAccessor httpContextAccessor)
    {
        _sender = sender;
        _httpContextAccessor = httpContextAccessor;
    }

    [McpServerTool(Name = "list_budgets", Title = "List budgets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the user's budgets for one month: limit and amount spent per category, plus the month's income.")]
    [HasPermission(Permissions.BudgetsRead)]
    public async Task<BudgetListDto> ListBudgets(
        [Description("Month number, 1-12. Defaults to the current month.")] int? month = null,
        [Description("Four-digit year. Defaults to the current year.")] int? year = null,
        CancellationToken cancellationToken = default)
    {
        var (resolvedMonth, resolvedYear) = ResolvePeriod(month, year);

        var result = await _sender.Send(new GetBudgetsQuery(GetUserId(), resolvedMonth, resolvedYear), cancellationToken);
        if (result.IsFailure)
        {
            throw new McpException(result.Error.Description);
        }

        return result.Value;
    }

    [McpServerTool(Name = "list_transactions", Title = "List transactions", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the user's expenses and incomes for one month, newest first.")]
    [HasPermission(Permissions.ExpensesRead)]
    [HasPermission(Permissions.IncomesRead)]
    public async Task<List<TransactionDto>> ListTransactions(
        [Description("Month number, 1-12. Defaults to the current month.")] int? month = null,
        [Description("Four-digit year. Defaults to the current year.")] int? year = null,
        [Description("Which transactions to return: All, Income or Expense. Defaults to All.")] string type = "All",
        CancellationToken cancellationToken = default)
    {
        var (resolvedMonth, resolvedYear) = ResolvePeriod(month, year);

        var normalizedType = AllowedTransactionTypes.FirstOrDefault(
            allowed => string.Equals(allowed, type, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException("type must be one of: All, Income, Expense.");

        return await _sender.Send(
            new GetTransactionsQuery(GetUserId(), resolvedYear, resolvedMonth, normalizedType),
            cancellationToken);
    }

    [McpServerTool(Name = "get_dashboard_summary", Title = "Get dashboard summary", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Summarises the user's finances for the month of the reference date: income, expenses and their net (totalBalance), change against the previous month, income and expenses for each month of that year, top spending categories, every budget with its progress, spending in categories without a budget and recent transactions.")]
    [HasPermission(Permissions.BudgetsRead)]
    [HasPermission(Permissions.ExpensesRead)]
    [HasPermission(Permissions.IncomesRead)]
    public Task<DashboardSummaryDto> GetDashboardSummary(
        [Description("Date the summary is calculated for, ISO 8601 (e.g. 2026-03-15). Defaults to today.")] DateTimeOffset? referenceDate = null,
        CancellationToken cancellationToken = default) =>
        _sender.Send(new GetDashboardSummaryQuery(GetUserId(), referenceDate), cancellationToken);

    [McpServerTool(Name = "list_expense_categories", Title = "List expense categories", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the expense categories available to the user (built-in and their own).")]
    [HasPermission(Permissions.CategoriesRead)]
    public async Task<IReadOnlyList<McpExpenseCategory>> ListExpenseCategories(CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetAllExpenseCategoriesQuery(GetUserId()), cancellationToken);
        if (result.IsFailure)
        {
            throw new McpException(result.Error.Description);
        }

        return result.Value
            .Select(c => new McpExpenseCategory(c.Id, c.Name, c.Description, c.GroupId, IsCustom: c.UserId is not null))
            .ToList();
    }

    [McpServerTool(Name = "list_income_categories", Title = "List income categories", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the income categories available to the user (built-in and their own).")]
    [HasPermission(Permissions.IncomesRead)]
    public async Task<IReadOnlyList<McpIncomeCategory>> ListIncomeCategories(CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetIncomeCategoriesQuery(GetUserId()), cancellationToken);
        if (result.IsFailure)
        {
            throw new McpException(result.Error.Description);
        }

        return result.Value.Select(c => new McpIncomeCategory(c.Id, c.Name)).ToList();
    }

    private static readonly string[] AllowedTransactionTypes = ["All", "Income", "Expense"];

    private static (int Month, int Year) ResolvePeriod(int? month, int? year)
    {
        var now = DateTime.UtcNow;
        var resolvedMonth = month ?? now.Month;
        var resolvedYear = year ?? now.Year;

        if (resolvedMonth is < 1 or > 12)
        {
            throw new McpException("month must be between 1 and 12.");
        }

        if (resolvedYear is < 1900 or > 2100)
        {
            throw new McpException("year must be a four-digit year.");
        }

        return (resolvedMonth, resolvedYear);
    }

    private string GetUserId() =>
        _httpContextAccessor.HttpContext?.User.GetUserId()
        ?? throw new McpException("The request is not associated with a signed-in user.");
}
