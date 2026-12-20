using Fintrack.Server.Application.Dashboard.Queries;
using Fintrack.Server.Domain.Budgets;
using Fintrack.Server.Domain.Enums;
using Fintrack.Server.Domain.ExpenseCategories;
using Fintrack.Server.Domain.IncomeCategories;
using Fintrack.Server.Domain.Incomes;
using Fintrack.Server.Domain.Expenses;
using Fintrack.Server.Infrastructure.Data;
using Fintrack.Tests.Infrastructure.Repositories;
using FluentAssertions;

namespace Fintrack.Tests.Application.Dashboard.Queries;

public sealed class GetDashboardSummaryQueryHandlerTests : RepositoryTestBase
{
    private const string UserId = "user-1";

    private static readonly DateTimeOffset June20 = new(2024, 6, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_Should_SetTotalBalance_AsCurrentMonthNet_ExcludingPriorMonths()
    {
        using var context = CreateContext();
        var userId = "user-1";
        var incomeCat = IncomeCategory.Create("Cat", "i", "#fff", userId: null, isEditable: false).Value;
        context.IncomeCategories.Add(incomeCat);
        await context.SaveChangesAsync();

        var june2024 = new DateTime(2024, 6, 15, 0, 0, 0, DateTimeKind.Utc);
        var may2024 = new DateTime(2024, 5, 10, 0, 0, 0, DateTimeKind.Utc);

        var incomeJune = Income.Create(userId, "job", 500m, incomeCat.Id, june2024, null).Value;
        var incomeMay = Income.Create(userId, "old", 10_000m, incomeCat.Id, may2024, null).Value;
        var expenseJune = Expense.Create(userId, 200m, june2024, "store", status: ExpenseStatus.Completed).Value;
        var expenseMay = Expense.Create(userId, 50m, may2024, "old", status: ExpenseStatus.Completed).Value;

        context.Incomes.AddRange(incomeJune, incomeMay);
        context.Expenses.AddRange(expenseJune, expenseMay);
        await context.SaveChangesAsync();

        var handler = new GetDashboardSummaryQueryHandler(context);
        var refDate = new DateTimeOffset(2024, 6, 20, 10, 0, 0, TimeSpan.Zero);
        var result = await handler.Handle(new GetDashboardSummaryQuery(userId, refDate), CancellationToken.None);

        result.MonthlyIncome.Should().Be(500m);
        result.MonthlyExpenses.Should().Be(200m);
        result.TotalBalance.Should().Be(300m);
    }

    [Fact]
    public async Task Handle_Should_ExcludeLaterMonths_FromMonthTotals()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.AddRange(
            NewIncome(incomeCategory, 500m, Utc(2024, 6, 15)),
            NewIncome(incomeCategory, 900m, Utc(2024, 7, 1)));
        context.Expenses.AddRange(
            NewExpense(200m, Utc(2024, 6, 15)),
            NewExpense(70m, Utc(2024, 7, 3)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.MonthlyIncome.Should().Be(500m);
        result.MonthlyExpenses.Should().Be(200m);
    }

    [Fact]
    public async Task Handle_Should_CountEntriesWithTimeOnLastDayOfPreviousMonth_InChange()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.AddRange(
            NewIncome(incomeCategory, 1_000m, new DateTime(2024, 5, 31, 18, 30, 0, DateTimeKind.Utc)),
            NewIncome(incomeCategory, 1_250m, Utc(2024, 6, 15)));
        context.Expenses.AddRange(
            NewExpense(400m, new DateTime(2024, 5, 31, 21, 0, 0, DateTimeKind.Utc)),
            NewExpense(300m, Utc(2024, 6, 15)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.IncomeChangePercentage.Should().BeApproximately(25, 0.001);
        result.ExpenseChangePercentage.Should().BeApproximately(-25, 0.001);
    }

    [Fact]
    public async Task Handle_Should_ReturnNullChange_When_PreviousMonthHasNoData()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.Add(NewIncome(incomeCategory, 500m, Utc(2024, 6, 15)));
        context.Expenses.Add(NewExpense(200m, Utc(2024, 6, 15)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.IncomeChangePercentage.Should().BeNull();
        result.ExpenseChangePercentage.Should().BeNull();
    }

    [Fact]
    public async Task Handle_Should_CompareJanuary_AgainstDecemberOfPreviousYear()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.AddRange(
            NewIncome(incomeCategory, 1_000m, Utc(2023, 12, 20)),
            NewIncome(incomeCategory, 1_500m, Utc(2024, 1, 10)));
        context.Expenses.AddRange(
            NewExpense(200m, Utc(2023, 12, 20)),
            NewExpense(100m, Utc(2024, 1, 10)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, new DateTimeOffset(2024, 1, 15, 10, 0, 0, TimeSpan.Zero));

        // Assert
        result.IncomeChangePercentage.Should().BeApproximately(50, 0.001);
        result.ExpenseChangePercentage.Should().BeApproximately(-50, 0.001);
    }

    [Fact]
    public async Task Handle_Should_ReturnTwelveMonthsOfReferenceYear_InMonthlyData()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.AddRange(
            NewIncome(incomeCategory, 100m, Utc(2023, 12, 31)),
            NewIncome(incomeCategory, 300m, Utc(2024, 1, 5)),
            NewIncome(incomeCategory, 500m, Utc(2024, 6, 15)),
            NewIncome(incomeCategory, 700m, new DateTime(2024, 12, 31, 23, 0, 0, DateTimeKind.Utc)));
        context.Expenses.AddRange(
            NewExpense(40m, Utc(2024, 1, 5)),
            NewExpense(60m, Utc(2024, 6, 15)),
            NewExpense(80m, Utc(2025, 1, 1)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.MonthlyData.Should().HaveCount(12);
        result.MonthlyData.Select(m => m.Month).Should().StartWith("Jan").And.EndWith("Dec");
        result.MonthlyData[0].Should().Be(new MonthlyDataDto("Jan", 300m, 40m));
        result.MonthlyData[5].Should().Be(new MonthlyDataDto("Jun", 500m, 60m));
        result.MonthlyData[11].Should().Be(new MonthlyDataDto("Dec", 700m, 0m));
        result.MonthlyData.Sum(m => m.Income).Should().Be(1_500m);
        result.MonthlyData.Sum(m => m.Expense).Should().Be(100m);
    }

    [Fact]
    public async Task Handle_Should_ReturnEveryBudgetMostUsedFirst_AndUnbudgetedSpending()
    {
        // Arrange
        using var context = CreateContext();
        var groceries = await AddExpenseCategoryAsync(context, "Groceries");
        var dining = await AddExpenseCategoryAsync(context, "Dining");
        var pets = await AddExpenseCategoryAsync(context, "Pets");
        var gifts = await AddExpenseCategoryAsync(context, "Gifts");

        context.Budgets.AddRange(
            Budget.Create(UserId, groceries.Id, 1_000m, false, 6, 2024).Value,
            Budget.Create(UserId, dining.Id, 100m, false, 6, 2024).Value,
            Budget.Create(UserId, pets.Id, 999m, false, 5, 2024).Value);
        context.Expenses.AddRange(
            NewExpense(500m, Utc(2024, 6, 3), (groceries, 500m)),
            NewExpense(120m, Utc(2024, 6, 4), (dining, 120m)),
            NewExpense(70m, Utc(2024, 6, 5), (pets, 30m), (gifts, 40m)),
            NewExpense(900m, Utc(2024, 7, 1), (gifts, 900m)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.TopBudgets.Select(b => b.CategoryName).Should().Equal("Dining", "Groceries");
        result.TopBudgets[0].SpentAmount.Should().Be(120m);
        result.TopBudgets[0].RemainingAmount.Should().Be(-20m);
        result.TopBudgets[0].Percentage.Should().BeApproximately(120, 0.001);
        result.TopBudgets[1].Percentage.Should().BeApproximately(50, 0.001);
        result.UnbudgetedSpending.Should().Be(new UnbudgetedSpendingDto(70m, 2));
    }

    [Fact]
    public async Task Handle_Should_ReturnTopThreeSpendingCategories_WithShareOfMonthExpenses()
    {
        // Arrange
        using var context = CreateContext();
        var a = await AddExpenseCategoryAsync(context, "A");
        var b = await AddExpenseCategoryAsync(context, "B");
        var c = await AddExpenseCategoryAsync(context, "C");
        var d = await AddExpenseCategoryAsync(context, "D");
        context.Expenses.AddRange(
            NewExpense(400m, Utc(2024, 6, 3), (a, 400m)),
            NewExpense(300m, Utc(2024, 6, 4), (b, 300m)),
            NewExpense(200m, Utc(2024, 6, 5), (c, 200m)),
            NewExpense(100m, Utc(2024, 6, 6), (d, 100m)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.TopSpendingCategories.Select(x => x.CategoryName).Should().Equal("A", "B", "C");
        result.TopSpendingCategories[0].Amount.Should().Be(400m);
        result.TopSpendingCategories[0].Percentage.Should().BeApproximately(40, 0.001);
    }

    [Fact]
    public async Task Handle_Should_ReportCategoryCount_ForSplitExpenses()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        var dining = await AddExpenseCategoryAsync(context, "Dining");
        var groceries = await AddExpenseCategoryAsync(context, "Groceries");
        context.Incomes.Add(NewIncome(incomeCategory, 500m, Utc(2024, 6, 1)));
        context.Expenses.AddRange(
            NewExpense(90m, Utc(2024, 6, 10), (dining, 50m), (groceries, 30m), (dining, 10m)),
            NewExpense(20m, Utc(2024, 6, 9)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.RecentTransactions.Should().HaveCount(3);
        var split = result.RecentTransactions[0];
        split.Type.Should().Be("Expense");
        split.Amount.Should().Be(-90m);
        split.CategoryCount.Should().Be(2);
        result.RecentTransactions[1].CategoryCount.Should().Be(1);
        result.RecentTransactions[2].Type.Should().Be("Income");
        result.RecentTransactions[2].CategoryCount.Should().Be(1);
    }

    [Fact]
    public async Task Handle_Should_ExcludeLaterMonths_FromRecentTransactions()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.Add(NewIncome(incomeCategory, 900m, Utc(2024, 7, 1)));
        context.Expenses.AddRange(
            NewExpense(20m, Utc(2024, 5, 28)),
            NewExpense(30m, Utc(2024, 6, 9)),
            NewExpense(40m, Utc(2024, 7, 2)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.RecentTransactions.Select(t => t.Amount).Should().Equal(-30m, -20m);
    }

    [Fact]
    public async Task Handle_Should_ReturnEmptySummary_When_UserHasNoData()
    {
        // Arrange
        using var context = CreateContext();
        context.Expenses.Add(Expense.Create("someone-else", 200m, Utc(2024, 6, 15), "store").Value);
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, June20);

        // Assert
        result.TotalBalance.Should().Be(0m);
        result.MonthlyData.Should().HaveCount(12).And.OnlyContain(m => m.Income == 0m && m.Expense == 0m);
        result.TopBudgets.Should().BeEmpty();
        result.TopSpendingCategories.Should().BeEmpty();
        result.RecentTransactions.Should().BeEmpty();
        result.UnbudgetedSpending.Should().Be(new UnbudgetedSpendingDto(0m, 0));
    }

    private static Task<DashboardSummaryDto> Handle(ApplicationDbContext context, DateTimeOffset referenceDate) =>
        new GetDashboardSummaryQueryHandler(context)
            .Handle(new GetDashboardSummaryQuery(UserId, referenceDate), CancellationToken.None);

    private static DateTime Utc(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<IncomeCategory> AddIncomeCategoryAsync(ApplicationDbContext context)
    {
        var category = IncomeCategory.Create("Salary", "payments", "#fff", userId: null, isEditable: false).Value;
        context.IncomeCategories.Add(category);
        await context.SaveChangesAsync();
        return category;
    }

    private static async Task<ExpenseCategory> AddExpenseCategoryAsync(ApplicationDbContext context, string name)
    {
        var category = ExpenseCategory.Create(name, null, null, null, groupId: null, userId: null, isEditable: false).Value;
        context.ExpenseCategories.Add(category);
        await context.SaveChangesAsync();
        return category;
    }

    private static Income NewIncome(IncomeCategory category, decimal amount, DateTime date) =>
        Income.Create(UserId, "job", amount, category.Id, date, null).Value;

    private static Expense NewExpense(decimal total, DateTime date, params (ExpenseCategory Category, decimal Amount)[] items)
    {
        var expense = Expense.Create(UserId, total, date, "store").Value;
        foreach (var (category, amount) in items)
        {
            expense.AddItem(ExpenseItem.Create(category.Id, amount, null));
        }

        return expense;
    }
}
