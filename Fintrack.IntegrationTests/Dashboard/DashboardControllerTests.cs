using System.Net;
using System.Net.Http.Json;
using Fintrack.IntegrationTests.Infrastructure;
using Fintrack.Server.Application.Dashboard.Queries;
using Fintrack.Server.Domain.Budgets;
using Fintrack.Server.Domain.ExpenseCategories;
using Fintrack.Server.Domain.Expenses;
using Fintrack.Server.Domain.Incomes;
using Fintrack.Server.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fintrack.IntegrationTests.Dashboard;

/// <summary>
/// The dashboard is read-only, so there are no create, update or delete cases to cover.
/// </summary>
public sealed class DashboardControllerTests : BaseIntegrationTest
{
    private const string JuneSummaryUrl = "/api/v1/dashboard/summary?referenceDate=2024-06-20T10:00:00Z";

    private static readonly string[] DashboardPermissions =
    {
        Permissions.BudgetsRead,
        Permissions.ExpensesRead,
        Permissions.IncomesRead
    };

    public DashboardControllerTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task GetSummary_Should_ReturnUnauthorized_When_NotAuthenticated()
    {
        RemoveAuthentication();

        var response = await GetAsync(JuneSummaryUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetSummary_Should_ReturnForbidden_When_UserLacksBudgetReadPermission()
    {
        AuthenticateAs(
            userId: "no-budget-user",
            permissions: null,
            roles: new[] { Roles.IntegrationTestNoBudgets });

        var response = await GetAsync(JuneSummaryUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetSummary_Should_ReturnEmptySummary_When_UserHasNoData()
    {
        // Arrange
        AuthenticateAs(Guid.NewGuid().ToString(), DashboardPermissions);

        // Act
        var response = await GetAsync(JuneSummaryUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = await response.Content.ReadFromJsonAsync<DashboardSummaryDto>();
        summary.Should().NotBeNull();
        summary!.TotalBalance.Should().Be(0m);
        summary.IncomeChangePercentage.Should().BeNull();
        summary.ExpenseChangePercentage.Should().BeNull();
        summary.MonthlyData.Should().HaveCount(12);
        summary.TopBudgets.Should().BeEmpty();
        summary.RecentTransactions.Should().BeEmpty();
        summary.UnbudgetedSpending.Should().Be(new UnbudgetedSpendingDto(0m, 0));
    }

    [Fact]
    public async Task GetSummary_Should_SummariseReferenceMonth_And_IgnoreOtherMonthsAndUsers()
    {
        // Arrange
        var userId = Guid.NewGuid().ToString();
        AuthenticateAs(userId, DashboardPermissions);

        var group = ExpenseCategoryTestHelpers.CreateSystemGroup("Dashboard group");
        await AddAsync(group);
        var groceries = ExpenseCategoryTestHelpers.CreateWithGroup(group, name: "Dashboard groceries");
        var dining = ExpenseCategoryTestHelpers.CreateWithGroup(group, name: "Dashboard dining");
        var gifts = ExpenseCategoryTestHelpers.CreateWithGroup(group, name: "Dashboard gifts");
        await AddAsync(groceries);
        await AddAsync(dining);
        await AddAsync(gifts);

        var incomeCategoryId = await DbContext.IncomeCategories.Select(c => c.Id).FirstAsync();

        await AddAsync(Income.Create(userId, "Salary May", 1_000m, incomeCategoryId, Utc(2024, 5, 31, 18), null).Value);
        await AddAsync(Income.Create(userId, "Salary June", 1_250m, incomeCategoryId, Utc(2024, 6, 15), null).Value);
        await AddAsync(Income.Create(userId, "Salary July", 9_999m, incomeCategoryId, Utc(2024, 7, 1), null).Value);
        await AddAsync(Income.Create("another-user", "Not mine", 5_000m, incomeCategoryId, Utc(2024, 6, 15), null).Value);

        await AddAsync(NewExpense(userId, 400m, Utc(2024, 5, 31, 21), (groceries, 400m)));
        await AddAsync(NewExpense(userId, 500m, Utc(2024, 6, 3), (groceries, 500m)));
        await AddAsync(NewExpense(userId, 120m, Utc(2024, 6, 4), (dining, 120m)));
        await AddAsync(NewExpense(userId, 70m, Utc(2024, 6, 5), (gifts, 40m), (dining, 30m)));
        await AddAsync(NewExpense(userId, 800m, Utc(2024, 7, 2), (gifts, 800m)));

        await AddAsync(Budget.Create(userId, groceries.Id, 1_000m, false, 6, 2024).Value);
        await AddAsync(Budget.Create(userId, dining.Id, 100m, false, 6, 2024).Value);

        // Act
        var response = await GetAsync(JuneSummaryUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = await response.Content.ReadFromJsonAsync<DashboardSummaryDto>();
        summary.Should().NotBeNull();

        summary!.MonthlyIncome.Should().Be(1_250m);
        summary.MonthlyExpenses.Should().Be(690m);
        summary.TotalBalance.Should().Be(560m);
        summary.IncomeChangePercentage.Should().BeApproximately(25, 0.001);
        summary.ExpenseChangePercentage.Should().BeApproximately(72.5, 0.001);

        summary.MonthlyData.Should().HaveCount(12);
        summary.MonthlyData[4].Should().Be(new MonthlyDataDto("May", 1_000m, 400m));
        summary.MonthlyData[5].Should().Be(new MonthlyDataDto("Jun", 1_250m, 690m));
        summary.MonthlyData[6].Should().Be(new MonthlyDataDto("Jul", 9_999m, 800m));

        summary.TopBudgets.Select(b => b.CategoryName).Should().Equal("Dashboard dining", "Dashboard groceries");
        summary.TopBudgets[0].SpentAmount.Should().Be(150m);
        summary.TopBudgets[0].RemainingAmount.Should().Be(-50m);
        summary.TopBudgets[1].SpentAmount.Should().Be(500m);
        summary.UnbudgetedSpending.Should().Be(new UnbudgetedSpendingDto(40m, 1));

        summary.TopSpendingCategories.Select(c => c.CategoryName)
            .Should().Equal("Dashboard groceries", "Dashboard dining", "Dashboard gifts");

        summary.RecentTransactions.Should().HaveCount(6);
        var julyStart = Utc(2024, 7, 1);
        summary.RecentTransactions.Should().OnlyContain(t => t.Date < julyStart);
        summary.RecentTransactions.Should().BeInDescendingOrder(t => t.Date);
        summary.RecentTransactions.Single(t => t.Amount == -70m).CategoryCount.Should().Be(2);
    }

    private static DateTime Utc(int year, int month, int day, int hour = 0) =>
        new(year, month, day, hour, 0, 0, DateTimeKind.Utc);

    private static Expense NewExpense(
        string userId,
        decimal total,
        DateTime date,
        params (ExpenseCategory Category, decimal Amount)[] items)
    {
        var expense = Expense.Create(userId, total, date, "Dashboard store").Value;
        foreach (var (category, amount) in items)
        {
            expense.AddItem(ExpenseItem.Create(category.Id, amount, null));
        }

        return expense;
    }
}
