using MediatR;
using Fintrack.Server.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Fintrack.Server.Application.Dashboard.Queries
{
    /// <param name="IncomeChangePercentage">Change against the previous month; null when the previous month had no income to compare with.</param>
    /// <param name="ExpenseChangePercentage">Change against the previous month; null when the previous month had no expenses to compare with.</param>
    /// <param name="MonthlyData">The twelve months, January to December, of the reference date's year.</param>
    /// <param name="TopBudgets">Every budget of the reference month, most used first.</param>
    /// <param name="UnbudgetedSpending">Spending of the reference month in categories that have no budget.</param>
    public record DashboardSummaryDto(
        decimal TotalBalance,
        decimal MonthlyIncome,
        decimal MonthlyExpenses,
        double? IncomeChangePercentage,
        double? ExpenseChangePercentage,
        List<MonthlyDataDto> MonthlyData,
        List<CategorySummaryDto> TopSpendingCategories,
        List<TransactionDto> RecentTransactions,
        List<BudgetSummaryDto> TopBudgets,
        UnbudgetedSpendingDto UnbudgetedSpending
    );

    public record MonthlyDataDto(string Month, decimal Income, decimal Expense);

    public record CategorySummaryDto(string CategoryName, decimal Amount, double Percentage, string? Color);

    public record BudgetSummaryDto(Guid Id, string CategoryName, decimal TotalBudget, decimal SpentAmount, decimal RemainingAmount, double Percentage, string? Icon, string? Color);

    public record UnbudgetedSpendingDto(decimal Amount, int CategoryCount);

    public record TransactionDto(
        string Id,
        string Description,
        string CategoryName,
        string? CategoryIcon,
        string? CategoryColor,
        DateTime Date,
        decimal Amount,
        string Type // "Income" or "Expense"
    )
    {
        /// <summary>How many distinct categories the transaction is split across. <see cref="CategoryName"/> is the first one.</summary>
        public int CategoryCount { get; init; } = 1;
    }

    public record GetDashboardSummaryQuery(string UserId, DateTimeOffset? ReferenceDate = null) : IRequest<DashboardSummaryDto>;

    public class GetDashboardSummaryQueryHandler : IRequestHandler<GetDashboardSummaryQuery, DashboardSummaryDto>
    {
        private const int TopSpendingCategoryCount = 3;
        private const int RecentTransactionCount = 10;

        private readonly ApplicationDbContext _dbContext;

        public GetDashboardSummaryQueryHandler(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<DashboardSummaryDto> Handle(GetDashboardSummaryQuery request, CancellationToken cancellationToken)
        {
            // Transaction dates are calendar dates stored as UTC, so the month the user is looking at
            // (taken from their own offset) maps directly onto UTC month boundaries.
            // Every window is half-open: [start, nextStart). That keeps entries carrying a time of day
            // on the last day of a month, and keeps later months out of the reference month.
            var referenceDate = request.ReferenceDate ?? DateTimeOffset.UtcNow;
            var monthStart = new DateTime(referenceDate.Year, referenceDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var nextMonthStart = monthStart.AddMonths(1);
            var lastMonthStart = monthStart.AddMonths(-1);
            var yearStart = new DateTime(referenceDate.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var nextYearStart = yearStart.AddYears(1);

            // 1. Income and expenses per month for the whole year (feeds the yearly chart and the month totals)
            var incomeByMonth = (await _dbContext.Incomes
                    .Where(i => i.UserId == request.UserId && i.Date >= yearStart && i.Date < nextYearStart)
                    .Select(i => new { i.Date, i.Amount })
                    .ToListAsync(cancellationToken))
                .GroupBy(i => i.Date.Month)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.Amount));

            var expensesByMonth = (await _dbContext.Expenses
                    .Where(e => e.UserId == request.UserId && e.Date >= yearStart && e.Date < nextYearStart)
                    .Select(e => new { e.Date, e.TotalAmount })
                    .ToListAsync(cancellationToken))
                .GroupBy(e => e.Date.Month)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.TotalAmount));

            var monthlyData = Enumerable.Range(1, 12)
                .Select(month => new MonthlyDataDto(
                    new DateTime(referenceDate.Year, month, 1).ToString("MMM", CultureInfo.InvariantCulture),
                    incomeByMonth.GetValueOrDefault(month, 0m),
                    expensesByMonth.GetValueOrDefault(month, 0m)))
                .ToList();

            var monthlyIncome = incomeByMonth.GetValueOrDefault(referenceDate.Month, 0m);
            var monthlyExpenses = expensesByMonth.GetValueOrDefault(referenceDate.Month, 0m);

            // Period net shown as TotalBalance: same window as the month's income and expenses.
            var totalBalance = monthlyIncome - monthlyExpenses;

            // 2. Previous month, for the percentage change. January compares against December of the year before.
            decimal lastMonthIncome;
            decimal lastMonthExpenses;
            if (referenceDate.Month > 1)
            {
                lastMonthIncome = incomeByMonth.GetValueOrDefault(referenceDate.Month - 1, 0m);
                lastMonthExpenses = expensesByMonth.GetValueOrDefault(referenceDate.Month - 1, 0m);
            }
            else
            {
                lastMonthIncome = (await _dbContext.Incomes
                    .Where(i => i.UserId == request.UserId && i.Date >= lastMonthStart && i.Date < monthStart)
                    .Select(i => i.Amount)
                    .ToListAsync(cancellationToken))
                    .Sum();

                lastMonthExpenses = (await _dbContext.Expenses
                    .Where(e => e.UserId == request.UserId && e.Date >= lastMonthStart && e.Date < monthStart)
                    .Select(e => e.TotalAmount)
                    .ToListAsync(cancellationToken))
                    .Sum();
            }

            var incomeChange = PercentageChange(monthlyIncome, lastMonthIncome);
            var expenseChange = PercentageChange(monthlyExpenses, lastMonthExpenses);

            // 3. Spending per category in the reference month
            var categorySpending = (await _dbContext.ExpenseItems
                    .Where(ei => ei.Expense!.UserId == request.UserId
                        && ei.Expense.Date >= monthStart
                        && ei.Expense.Date < nextMonthStart)
                    .Select(ei => new
                    {
                        ei.CategoryId,
                        CategoryName = ei.Category!.Name,
                        CategoryColor = ei.Category.Color,
                        ei.ItemAmount
                    })
                    .ToListAsync(cancellationToken))
                .GroupBy(ei => ei.CategoryId)
                .Select(g => new
                {
                    CategoryId = g.Key,
                    g.First().CategoryName,
                    Color = g.First().CategoryColor,
                    Amount = g.Sum(ei => ei.ItemAmount)
                })
                .OrderByDescending(c => c.Amount)
                .ToList();

            var topSpendingCategories = categorySpending
                .Take(TopSpendingCategoryCount)
                .Select(cs => new CategorySummaryDto(
                    cs.CategoryName,
                    cs.Amount,
                    monthlyExpenses == 0 ? 0 : (double)(cs.Amount / monthlyExpenses) * 100,
                    cs.Color))
                .ToList();

            // 4. Latest transactions up to the end of the reference month
            var recentIncomes = (await _dbContext.Incomes
                    .Include(i => i.Category)
                    .Where(i => i.UserId == request.UserId && i.Date < nextMonthStart)
                    .OrderByDescending(i => i.Date)
                    .Take(RecentTransactionCount)
                    .ToListAsync(cancellationToken))
                .Select(i => new TransactionDto(
                    "inc_" + i.Id,
                    i.Source,
                    i.Category?.Name ?? "General",
                    i.Category?.Icon,
                    i.Category?.Color,
                    i.Date,
                    i.Amount,
                    "Income"));

            var recentExpenses = (await _dbContext.Expenses
                    .Include(e => e.Items)
                        .ThenInclude(ei => ei.Category)
                    .Where(e => e.UserId == request.UserId && e.Date < nextMonthStart)
                    .OrderByDescending(e => e.Date)
                    .Take(RecentTransactionCount)
                    .ToListAsync(cancellationToken))
                .Select(e =>
                {
                    var firstCategory = e.Items.FirstOrDefault()?.Category;
                    return new TransactionDto(
                        "exp_" + e.Id,
                        e.Merchant ?? "Expense",
                        firstCategory?.Name ?? "General",
                        firstCategory?.Icon ?? "receipt_long",
                        firstCategory?.Color,
                        e.Date,
                        -e.TotalAmount,
                        "Expense")
                    {
                        CategoryCount = Math.Max(1, e.Items.Select(ei => ei.CategoryId).Distinct().Count())
                    };
                });

            var recentTransactions = recentIncomes.Concat(recentExpenses)
                .OrderByDescending(t => t.Date)
                .Take(RecentTransactionCount)
                .ToList();

            // 5. Budgets of the reference month, and the spending that falls outside them
            var currentBudgets = await _dbContext.Budgets
                .Include(b => b.Category)
                .Where(b => b.UserId == request.UserId && b.Month == referenceDate.Month && b.Year == referenceDate.Year)
                .ToListAsync(cancellationToken);

            var spentByCategory = categorySpending.ToDictionary(c => c.CategoryId, c => c.Amount);

            var topBudgets = currentBudgets.Select(b =>
            {
                var spent = spentByCategory.GetValueOrDefault(b.CategoryId, 0m);
                var remaining = b.Amount - spent;
                var percentage = b.Amount > 0 ? (double)(spent / b.Amount) * 100 : 0;

                return new BudgetSummaryDto(
                    b.Id,
                    b.Category?.Name ?? "Unknown",
                    b.Amount,
                    spent,
                    remaining,
                    percentage,
                    b.Category?.Icon,
                    b.Category?.Color
                );
            })
            .OrderByDescending(b => b.Percentage)
            .ToList();

            var budgetedCategoryIds = currentBudgets.Select(b => b.CategoryId).ToHashSet();
            var unbudgetedCategories = categorySpending
                .Where(c => !budgetedCategoryIds.Contains(c.CategoryId))
                .ToList();
            var unbudgetedSpending = new UnbudgetedSpendingDto(
                unbudgetedCategories.Sum(c => c.Amount),
                unbudgetedCategories.Count);

            return new DashboardSummaryDto(
                totalBalance,
                monthlyIncome,
                monthlyExpenses,
                incomeChange,
                expenseChange,
                monthlyData,
                topSpendingCategories,
                recentTransactions,
                topBudgets,
                unbudgetedSpending
            );
        }

        private static double? PercentageChange(decimal current, decimal previous) =>
            previous == 0 ? null : (double)((current - previous) / previous) * 100;
    }
}
