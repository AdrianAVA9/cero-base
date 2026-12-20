using System.ComponentModel;
using System.Globalization;
using Fintrack.Server.Application.ExpenseCategories.Queries.GetExpenseCategoryById;
using Fintrack.Server.Application.Expenses.Commands.CreateExpense;
using Fintrack.Server.Application.IncomeCategories.Queries.GetIncomeCategoryById;
using Fintrack.Server.Application.Incomes.Commands.CreateIncome;
using Fintrack.Server.Infrastructure.Authorization;
using MediatR;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Fintrack.Server.Api.Mcp;

/// <summary>What a write tool recorded, echoed back so the client can confirm it to the user.</summary>
public sealed record McpRecordedTransaction(
    Guid Id,
    string Type,
    decimal Amount,
    string Date,
    string Category,
    string? Description);

/// <summary>
/// MCP tools that add data. They only create records (never edit or delete) and validate their
/// input here: the caller is an AI client, and nothing downstream checks amounts, text lengths or
/// that a category is one the user can use.
/// </summary>
[McpServerToolType]
public sealed class FinanceWriteTools
{
    public const decimal MaxAmount = 1_000_000_000m;
    public const int MaxTextLength = 200;

    private const string DateFormat = "yyyy-MM-dd";

    private readonly ISender _sender;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public FinanceWriteTools(ISender sender, IHttpContextAccessor httpContextAccessor)
    {
        _sender = sender;
        _httpContextAccessor = httpContextAccessor;
    }

    [McpServerTool(Name = "create_expense", Title = "Record an expense", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Records one expense for the user. Each call adds a new expense, so do not repeat a call that succeeded. Get valid category ids from list_expense_categories.")]
    [HasPermission(Permissions.ExpensesWrite)]
    public async Task<McpRecordedTransaction> CreateExpense(
        [Description("Amount spent, greater than zero, in the user's currency.")] decimal amount,
        [Description("Id of the expense category, from list_expense_categories.")] Guid categoryId,
        [Description("Date of the expense as YYYY-MM-DD. Defaults to today.")] string? date = null,
        [Description("Where the money was spent (store or payee). Optional.")] string? merchant = null,
        [Description("Short note about what was bought. Optional.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        ValidateAmount(amount);
        var expenseDate = ParseDate(date);
        merchant = NormalizeText(merchant, nameof(merchant));
        description = NormalizeText(description, nameof(description));

        var category = await _sender.Send(new GetExpenseCategoryByIdQuery(categoryId, userId), cancellationToken);
        if (category.IsFailure)
        {
            throw new McpException("categoryId is not an expense category available to this user. Use list_expense_categories.");
        }

        var result = await _sender.Send(
            new CreateExpenseCommand(
                userId,
                TotalAmount: amount,
                Date: expenseDate,
                Merchant: merchant,
                InvoiceNumber: null,
                InvoiceImageUrl: null,
                Items: [new ExpenseItemDto(categoryId, amount, description)],
                Invoice: null),
            cancellationToken);

        if (result.IsFailure)
        {
            throw new McpException(result.Error.Description);
        }

        return new McpRecordedTransaction(
            result.Value, "Expense", amount, expenseDate.ToString(DateFormat, CultureInfo.InvariantCulture),
            category.Value.Name, description ?? merchant);
    }

    [McpServerTool(Name = "create_income", Title = "Record an income", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Records one income for the user (not recurring). Each call adds a new income, so do not repeat a call that succeeded. Get valid category ids from list_income_categories.")]
    [HasPermission(Permissions.IncomesWrite)]
    public async Task<McpRecordedTransaction> CreateIncome(
        [Description("Where the money came from, e.g. an employer or client name.")] string source,
        [Description("Amount received, greater than zero, in the user's currency.")] decimal amount,
        [Description("Id of the income category, from list_income_categories.")] Guid categoryId,
        [Description("Date of the income as YYYY-MM-DD. Defaults to today.")] string? date = null,
        [Description("Short note. Optional.")] string? notes = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        ValidateAmount(amount);
        var incomeDate = ParseDate(date);
        notes = NormalizeText(notes, nameof(notes));
        source = NormalizeText(source, nameof(source))
            ?? throw new McpException("source is required.");

        var category = await _sender.Send(new GetIncomeCategoryByIdQuery(categoryId, userId), cancellationToken);
        if (category.IsFailure)
        {
            throw new McpException("categoryId is not an income category available to this user. Use list_income_categories.");
        }

        var result = await _sender.Send(
            new CreateIncomeCommand(userId, source, amount, categoryId, incomeDate, notes, IsRecurring: false),
            cancellationToken);

        if (result.IsFailure)
        {
            throw new McpException(result.Error.Description);
        }

        return new McpRecordedTransaction(
            result.Value, "Income", amount, incomeDate.ToString(DateFormat, CultureInfo.InvariantCulture),
            category.Value.Name, source);
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0)
        {
            throw new McpException("amount must be greater than zero.");
        }

        if (amount > MaxAmount)
        {
            throw new McpException("amount is too large.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new McpException("amount can have at most two decimal places.");
        }
    }

    private static DateTime ParseDate(string? date)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            return DateTime.UtcNow.Date;
        }

        if (!DateOnly.TryParseExact(date.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            throw new McpException("date must be in YYYY-MM-DD format.");
        }

        if (parsed.Year is < 1900 or > 2100)
        {
            throw new McpException("date is out of range.");
        }

        return parsed.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    /// <summary>Trims, treats blank as absent and rejects text that is too long or has control characters.</summary>
    private static string? NormalizeText(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        if (trimmed.Length > MaxTextLength)
        {
            throw new McpException($"{name} must be at most {MaxTextLength} characters.");
        }

        if (trimmed.Any(char.IsControl))
        {
            throw new McpException($"{name} cannot contain control characters.");
        }

        return trimmed;
    }

    private string GetUserId() =>
        _httpContextAccessor.HttpContext?.User.GetUserId()
        ?? throw new McpException("The request is not associated with a signed-in user.");
}
