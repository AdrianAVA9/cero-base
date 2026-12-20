using Fintrack.Server.Domain.Incomes;
using Fintrack.Server.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Fintrack.Server.Infrastructure.Repositories;

internal sealed class IncomeRepository : IIncomeRepository
{
    private readonly ApplicationDbContext _dbContext;

    public IncomeRepository(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Income?> GetByIdAsync(
        Guid id,
        string userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Incomes
            .FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, cancellationToken);
    }

    public async Task<Income?> GetByIdAsNoTrackingAsync(
        Guid id,
        string userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Incomes
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, cancellationToken);
    }

    public void Add(Income income)
    {
        _dbContext.Incomes.Add(income);
    }

    public void Update(Income income)
    {
        _dbContext.Incomes.Update(income);
    }

    public void Remove(Income income)
    {
        _dbContext.Incomes.Remove(income);
    }
    
    public async Task<decimal> SumAmountForUserInPeriodAsync(
        string userId,
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken = default)
    {
        // SQLite (used by the integration tests) cannot translate Sum on decimal, so the amounts are
        // summed in memory, as RecurringIncomeRepository does. The row set is one user's incomes for
        // one period, so it stays small.
        var amounts = await _dbContext.Incomes
            .AsNoTracking()
            .Where(i => i.UserId == userId && i.Date >= start && i.Date < end)
            .Select(i => i.Amount)
            .ToListAsync(cancellationToken);

        return amounts.Sum();
    }
}
