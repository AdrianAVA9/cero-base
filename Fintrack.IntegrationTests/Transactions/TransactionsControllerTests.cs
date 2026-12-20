using System.Net;
using System.Net.Http.Json;
using Fintrack.IntegrationTests.Infrastructure;
using Fintrack.Server.Application.Transactions.Queries;
using Fintrack.Server.Domain.Expenses;
using Fintrack.Server.Domain.Incomes;
using Fintrack.Server.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fintrack.IntegrationTests.Transactions;

/// <summary>
/// The transactions endpoint is read-only, so there are no create, update or delete cases to cover.
/// </summary>
public sealed class TransactionsControllerTests : BaseIntegrationTest
{
    private const string JuneUrl = "/api/v1/transactions?year=2024&month=6";

    private static readonly string[] TransactionPermissions =
    {
        Permissions.ExpensesRead,
        Permissions.IncomesRead
    };

    public TransactionsControllerTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Get_Should_ReturnUnauthorized_When_NotAuthenticated()
    {
        RemoveAuthentication();

        var response = await GetAsync(JuneUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_Should_ReturnForbidden_When_UserLacksExpenseReadPermission()
    {
        AuthenticateAs(
            userId: "no-expenses-user",
            permissions: null,
            roles: new[] { Roles.IntegrationTestNoExpenses });

        var response = await GetAsync(JuneUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_Should_ReturnEmptyList_When_MonthHasNoTransactions()
    {
        // Arrange
        AuthenticateAs(Guid.NewGuid().ToString(), TransactionPermissions);

        // Act
        var response = await GetAsync(JuneUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var transactions = await response.Content.ReadFromJsonAsync<List<TransactionDto>>();
        transactions.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_Should_ReturnMonthNewestFirst_KeepingLastDayAndOrderingSameDayByRegistration()
    {
        // Arrange
        var userId = Guid.NewGuid().ToString();
        AuthenticateAs(userId, TransactionPermissions);
        var incomeCategoryId = await DbContext.IncomeCategories.Select(c => c.Id).FirstAsync();
        var day10 = Utc(2024, 6, 10);

        // Saved one at a time, so each is registered after the previous one.
        await AddAsync(Expense.Create(userId, 10m, day10, "Day 10, registered first").Value);
        await AddAsync(Income.Create(userId, "Day 10, registered second", 20m, incomeCategoryId, day10, null).Value);
        await AddAsync(Expense.Create(userId, 30m, day10, "Day 10, registered third").Value);
        await AddAsync(Expense.Create(userId, 40m, Utc(2024, 5, 31, 22), "May").Value);
        await AddAsync(Expense.Create(userId, 50m, Utc(2024, 6, 30, 22), "Last evening of June").Value);
        await AddAsync(Income.Create(userId, "July", 60m, incomeCategoryId, Utc(2024, 7, 1), null).Value);
        await AddAsync(Expense.Create("another-user", 70m, day10, "Not mine").Value);

        // Act
        var response = await GetAsync(JuneUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var transactions = await response.Content.ReadFromJsonAsync<List<TransactionDto>>();
        transactions!.Select(t => t.Description).Should().Equal(
            "Last evening of June",
            "Day 10, registered third",
            "Day 10, registered second",
            "Day 10, registered first");
        transactions[0].Amount.Should().Be(-50m);
        transactions[2].Amount.Should().Be(20m);
    }

    [Fact]
    public async Task Get_Should_ReturnOnlyIncomes_When_TypeIsIncome()
    {
        // Arrange
        var userId = Guid.NewGuid().ToString();
        AuthenticateAs(userId, TransactionPermissions);
        var incomeCategoryId = await DbContext.IncomeCategories.Select(c => c.Id).FirstAsync();
        await AddAsync(Expense.Create(userId, 10m, Utc(2024, 6, 10), "Market").Value);
        await AddAsync(Income.Create(userId, "Salary", 20m, incomeCategoryId, Utc(2024, 6, 11), null).Value);

        // Act
        var response = await GetAsync(JuneUrl + "&type=Income");

        // Assert
        var transactions = await response.Content.ReadFromJsonAsync<List<TransactionDto>>();
        transactions!.Select(t => t.Description).Should().Equal("Salary");
    }

    private static DateTime Utc(int year, int month, int day, int hour = 0) =>
        new(year, month, day, hour, 0, 0, DateTimeKind.Utc);
}
