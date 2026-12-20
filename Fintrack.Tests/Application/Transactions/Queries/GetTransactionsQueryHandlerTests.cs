using Fintrack.Server.Application.Transactions.Queries;
using Fintrack.Server.Domain.ExpenseCategories;
using Fintrack.Server.Domain.Expenses;
using Fintrack.Server.Domain.IncomeCategories;
using Fintrack.Server.Domain.Incomes;
using Fintrack.Server.Infrastructure.Data;
using Fintrack.Tests.Infrastructure.Repositories;
using FluentAssertions;

namespace Fintrack.Tests.Application.Transactions.Queries;

public sealed class GetTransactionsQueryHandlerTests : RepositoryTestBase
{
    private const string UserId = "user-1";

    [Fact]
    public async Task Handle_Should_ReturnOnlyTransactionsOfRequestedMonth_IncludingLastDayWithTime()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.AddRange(
            NewIncome(incomeCategory, "May", 100m, Utc(2024, 5, 31)),
            NewIncome(incomeCategory, "June first", 200m, Utc(2024, 6, 1)),
            NewIncome(incomeCategory, "June last evening", 300m, new DateTime(2024, 6, 30, 20, 15, 0, DateTimeKind.Utc)),
            NewIncome(incomeCategory, "July", 400m, Utc(2024, 7, 1)));
        context.Expenses.AddRange(
            NewExpense("June last night", 50m, new DateTime(2024, 6, 30, 23, 59, 0, DateTimeKind.Utc)),
            NewExpense("July", 60m, Utc(2024, 7, 1)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, 2024, 6);

        // Assert
        result.Select(t => t.Description).Should().Equal("June last night", "June last evening", "June first");
    }

    [Fact]
    public async Task Handle_Should_OrderNewestFirst_AndWithinADayByRegistrationTime()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        var day10 = Utc(2024, 6, 10);

        var registeredFirst = NewExpense("Registered first", 10m, day10);
        var registeredSecond = NewIncome(incomeCategory, "Registered second", 20m, day10);
        var registeredThird = NewExpense("Registered third", 30m, day10);
        var earlierDay = NewExpense("Earlier day", 40m, Utc(2024, 6, 9));
        var laterDay = NewExpense("Later day", 50m, Utc(2024, 6, 11));
        context.Expenses.AddRange(registeredThird, earlierDay, registeredFirst, laterDay);
        context.Incomes.Add(registeredSecond);
        await context.SaveChangesAsync();

        // Saving stamps CreatedAt with the current time; pin the order the entries were registered in.
        var morning = new DateTimeOffset(2024, 6, 10, 8, 0, 0, TimeSpan.Zero);
        registeredFirst.CreatedAt = morning;
        registeredSecond.CreatedAt = morning.AddHours(1);
        registeredThird.CreatedAt = morning.AddHours(2);
        earlierDay.CreatedAt = morning.AddDays(5);
        laterDay.CreatedAt = morning.AddDays(-5);
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, 2024, 6);

        // Assert
        result.Select(t => t.Description).Should().Equal(
            "Later day",
            "Registered third",
            "Registered second",
            "Registered first",
            "Earlier day");
    }

    [Theory]
    [InlineData("Income", new[] { "Salary" })]
    [InlineData("Expense", new[] { "Market" })]
    [InlineData("All", new[] { "Market", "Salary" })]
    public async Task Handle_Should_FilterByType(string type, string[] expected)
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        context.Incomes.Add(NewIncome(incomeCategory, "Salary", 500m, Utc(2024, 6, 1)));
        context.Expenses.Add(NewExpense("Market", 80m, Utc(2024, 6, 2)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, 2024, 6, type);

        // Assert
        result.Select(t => t.Description).Should().Equal(expected);
    }

    [Fact]
    public async Task Handle_Should_MapAmountsSignsAndCategory_AndIgnoreOtherUsers()
    {
        // Arrange
        using var context = CreateContext();
        var incomeCategory = await AddIncomeCategoryAsync(context);
        var groceries = ExpenseCategory.Create("Groceries", null, "shopping_cart", "#0f0", groupId: null, userId: null, isEditable: false).Value;
        context.ExpenseCategories.Add(groceries);
        await context.SaveChangesAsync();

        var expense = NewExpense("Market", 80m, Utc(2024, 6, 2));
        expense.AddItem(ExpenseItem.Create(groceries.Id, 80m, null));
        context.Expenses.AddRange(expense, Expense.Create("someone-else", 999m, Utc(2024, 6, 2), "Not mine").Value);
        context.Incomes.Add(NewIncome(incomeCategory, "Salary", 500m, Utc(2024, 6, 1)));
        await context.SaveChangesAsync();

        // Act
        var result = await Handle(context, 2024, 6);

        // Assert
        result.Should().HaveCount(2);
        result[0].Should().BeEquivalentTo(new TransactionDto(
            "exp_" + expense.Id, "Market", "Groceries", "shopping_cart", "#0f0", Utc(2024, 6, 2), -80m, "Expense"));
        result[1].Amount.Should().Be(500m);
        result[1].Type.Should().Be("Income");
        result[1].CategoryName.Should().Be("Salary");
    }

    private static Task<List<TransactionDto>> Handle(ApplicationDbContext context, int year, int month, string type = "All") =>
        new GetTransactionsQueryHandler(context)
            .Handle(new GetTransactionsQuery(UserId, year, month, type), CancellationToken.None);

    private static DateTime Utc(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<IncomeCategory> AddIncomeCategoryAsync(ApplicationDbContext context)
    {
        var category = IncomeCategory.Create("Salary", "payments", "#fff", userId: null, isEditable: false).Value;
        context.IncomeCategories.Add(category);
        await context.SaveChangesAsync();
        return category;
    }

    private static Income NewIncome(IncomeCategory category, string source, decimal amount, DateTime date) =>
        Income.Create(UserId, source, amount, category.Id, date, null).Value;

    private static Expense NewExpense(string merchant, decimal total, DateTime date) =>
        Expense.Create(UserId, total, date, merchant).Value;
}
