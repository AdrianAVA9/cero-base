using MediatR;
using Fintrack.Server.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Fintrack.Server.Application.Transactions.Queries
{
    public record TransactionDto(
        string Id,
        string Description,
        string CategoryName,
        string? CategoryIcon,
        string? CategoryColor,
        DateTime Date,
        decimal Amount,
        string Type // "Income" or "Expense"
    );

    public record GetTransactionsQuery(
        string UserId,
        int Year,
        int Month,
        string? Type = "All"
    ) : IRequest<List<TransactionDto>>;

    public class GetTransactionsQueryHandler : IRequestHandler<GetTransactionsQuery, List<TransactionDto>>
    {
        private readonly ApplicationDbContext _dbContext;

        public GetTransactionsQueryHandler(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<TransactionDto>> Handle(GetTransactionsQuery request, CancellationToken cancellationToken)
        {
            // Half-open window [monthStart, nextMonthStart): entries carrying a time of day on the
            // month's last day stay in the month.
            var monthStart = new DateTime(request.Year, request.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var nextMonthStart = monthStart.AddMonths(1);

            var transactions = new List<(TransactionDto Transaction, DateTimeOffset CreatedAt)>();

            // 1. Fetch Incomes if Type is "All" or "Income"
            if (request.Type == "All" || request.Type == "Income")
            {
                var incomes = await _dbContext.Incomes
                    .Include(i => i.Category)
                    .Where(i => i.UserId == request.UserId && i.Date >= monthStart && i.Date < nextMonthStart)
                    .ToListAsync(cancellationToken);

                transactions.AddRange(incomes.Select(i => (
                    new TransactionDto(
                        "inc_" + i.Id,
                        i.Source,
                        i.Category?.Name ?? "General",
                        i.Category?.Icon,
                        i.Category?.Color,
                        i.Date,
                        i.Amount,
                        "Income"),
                    i.CreatedAt)));
            }

            // 2. Fetch Expenses if Type is "All" or "Expense"
            if (request.Type == "All" || request.Type == "Expense")
            {
                var expenses = await _dbContext.Expenses
                    .Include(e => e.Items)
                        .ThenInclude(ei => ei.Category)
                    .Where(e => e.UserId == request.UserId && e.Date >= monthStart && e.Date < nextMonthStart)
                    .ToListAsync(cancellationToken);

                transactions.AddRange(expenses.Select(e =>
                {
                    var firstCategory = e.Items.FirstOrDefault()?.Category;
                    return (
                        new TransactionDto(
                            "exp_" + e.Id,
                            e.Merchant ?? "Gasto",
                            firstCategory?.Name ?? "General",
                            firstCategory?.Icon ?? "receipt_long",
                            firstCategory?.Color,
                            e.Date,
                            -e.TotalAmount,
                            "Expense"),
                        e.CreatedAt);
                }));
            }

            // 3. Newest first. Most entries only carry a calendar date, so within a day the one
            // registered last goes on top.
            return transactions
                .OrderByDescending(t => t.Transaction.Date)
                .ThenByDescending(t => t.CreatedAt)
                .Select(t => t.Transaction)
                .ToList();
        }
    }
}
