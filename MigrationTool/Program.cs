using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace Fintrack.DataMigrator;

class Program
{
    // Connection strings from User Secrets
    private const string SourceConnectionString = "Host=@aws-1-us-east-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.eqnfovgzuwqoirgvzuxl;Password=NBveWTG3ZibjQ6Nf;SSL Mode=Require;Trust Server Certificate=true";
    private const string TargetConnectionString = "Host=aws-1-us-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.vguapowjrnqfclnukjlq;Password=hgeyja6qRzDesZYv;SSL Mode=Require;Trust Server Certificate=true";

    // Mapping storage (Old Int ID -> New Guid ID)
    private static readonly Dictionary<int, Guid> GroupMap = new();
    private static readonly Dictionary<int, Guid> ExpenseCategoryMap = new();
    private static readonly Dictionary<int, Guid> IncomeCategoryMap = new();
    private static readonly Dictionary<int, Guid> ExpenseMap = new();
    private static readonly Dictionary<int, Guid> InvoiceMap = new();

    static async Task Main(string[] args)
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("FINTRACK DATA MIGRATOR: INT -> UUID");
        Console.WriteLine("==================================================");

        try
        {
            using var sourceConn = new NpgsqlConnection(SourceConnectionString.Replace("Host=@", "Host=")); // Fix typo found in secrets
            using var targetConn = new NpgsqlConnection(TargetConnectionString);

            await sourceConn.OpenAsync();
            await targetConn.OpenAsync();

            Console.WriteLine("[STEP 1/10] Migrating Identity (Users/Roles)...");
            await MigrateIdentity(sourceConn, targetConn);

            Console.WriteLine("[STEP 2/10] Migrating Expense Category Groups...");
            await MigrateExpenseCategoryGroups(sourceConn, targetConn);

            Console.WriteLine("[STEP 3/10] Migrating Expense Categories...");
            await MigrateExpenseCategories(sourceConn, targetConn);

            Console.WriteLine("[STEP 4/10] Migrating Income Categories...");
            await MigrateIncomeCategories(sourceConn, targetConn);

            Console.WriteLine("[STEP 5/10] Migrating Incomes...");
            await MigrateIncomes(sourceConn, targetConn);

            Console.WriteLine("[STEP 6/10] Migrating Invoices...");
            await MigrateInvoices(sourceConn, targetConn);

            Console.WriteLine("[STEP 7/10] Migrating Expenses...");
            await MigrateExpenses(sourceConn, targetConn);

            Console.WriteLine("[STEP 8/10] Migrating Expense Items...");
            await MigrateExpenseItems(sourceConn, targetConn);

            Console.WriteLine("[STEP 9/10] Migrating Budgets...");
            await MigrateBudgets(sourceConn, targetConn);

            Console.WriteLine("[STEP 10/10] Migrating Savings Goals...");
            await MigrateSavingsGoals(sourceConn, targetConn);

            Console.WriteLine("==================================================");
            Console.WriteLine("MIGRATION COMPLETED SUCCESSFULLY!");
            Console.WriteLine("==================================================");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FATAL ERROR: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }

    private static async Task MigrateIdentity(IDbConnection source, IDbConnection target)
    {
        // AspNetUsers (ID is already string/Guid)
        var users = await source.QueryAsync("SELECT * FROM \"AspNetUsers\"");
        foreach (var user in users)
        {
            // Identity tables were moved to 'identity' schema in target
            await target.ExecuteAsync(
                "INSERT INTO identity.\"AspNetUsers\" (\"Id\", \"Currency\", \"Country\", \"FinancialMonthStart\", \"UserName\", \"NormalizedUserName\", \"Email\", \"NormalizedEmail\", \"EmailConfirmed\", \"PasswordHash\", \"SecurityStamp\", \"ConcurrencyStamp\", \"PhoneNumber\", \"PhoneNumberConfirmed\", \"TwoFactorEnabled\", \"LockoutEnd\", \"LockoutEnabled\", \"AccessFailedCount\") " +
                "VALUES (@Id, @Currency, @Country, @FinancialMonthStart, @UserName, @NormalizedUserName, @Email, @NormalizedEmail, @EmailConfirmed, @PasswordHash, @SecurityStamp, @ConcurrencyStamp, @PhoneNumber, @PhoneNumberConfirmed, @TwoFactorEnabled, @LockoutEnd, @LockoutEnabled, @AccessFailedCount) ON CONFLICT DO NOTHING",
                (object)user);
        }

        var roles = await source.QueryAsync("SELECT * FROM \"AspNetRoles\"");
        foreach (var role in roles)
        {
            await target.ExecuteAsync(
                "INSERT INTO identity.\"AspNetRoles\" (\"Id\", \"Name\", \"NormalizedName\", \"ConcurrencyStamp\") VALUES (@Id, @Name, @NormalizedName, @ConcurrencyStamp) ON CONFLICT DO NOTHING",
                (object)role);
        }

        var userRoles = await source.QueryAsync("SELECT * FROM \"AspNetUserRoles\"");
        foreach (var ur in userRoles)
        {
            await target.ExecuteAsync(
                "INSERT INTO identity.\"AspNetUserRoles\" (\"UserId\", \"RoleId\") VALUES (@UserId, @RoleId) ON CONFLICT DO NOTHING",
                (object)ur);
        }
    }

    private static async Task MigrateExpenseCategoryGroups(IDbConnection source, IDbConnection target)
    {
        var groups = await source.QueryAsync("SELECT * FROM \"ExpenseCategoryGroups\"");
        foreach (var group in groups)
        {
            Guid newId = Guid.NewGuid();
            
            // Check if group with same name already exists (from seeder)
            var existing = await target.QueryFirstOrDefaultAsync<Guid?>(
                "SELECT \"Id\" FROM app.\"ExpenseCategoryGroups\" WHERE \"Name\" = @Name AND \"UserId\" IS NOT DISTINCT FROM @UserId", 
                new { Name = group.Name, UserId = group.UserId });

            if (existing.HasValue)
            {
                GroupMap[group.Id] = existing.Value;
                continue;
            }

            await target.ExecuteAsync(
                "INSERT INTO app.\"ExpenseCategoryGroups\" (\"Id\", \"UserId\", \"Name\", \"Description\", \"IsEditable\", \"CreatedAt\", \"UpdatedAt\") VALUES (@Id, @UserId, @Name, @Description, @IsEditable, @CreatedAt, @UpdatedAt)",
                new { 
                    Id = newId, 
                    UserId = group.UserId, 
                    Name = group.Name, 
                    Description = group.Description, 
                    IsEditable = group.IsEditable,
                    CreatedAt = group.CreatedAt,
                    UpdatedAt = group.UpdatedAt
                });
            
            GroupMap[group.Id] = newId;
        }
    }

    private static async Task MigrateExpenseCategories(IDbConnection source, IDbConnection target)
    {
        var categories = await source.QueryAsync("SELECT * FROM \"ExpenseCategories\"");
        foreach (var cat in categories)
        {
            Guid newId = Guid.NewGuid();

            // Match by name and groupId for system/user categories
            Guid? newGroupId = null;
            if (cat.GroupId != null) newGroupId = GroupMap[(int)cat.GroupId];

            var existing = await target.QueryFirstOrDefaultAsync<Guid?>(
                "SELECT \"Id\" FROM app.\"ExpenseCategories\" WHERE \"Name\" = @Name AND \"UserId\" IS NOT DISTINCT FROM @UserId",
                new { Name = cat.Name, UserId = cat.UserId });

            if (existing.HasValue)
            {
                ExpenseCategoryMap[cat.Id] = existing.Value;
                continue;
            }

            await target.ExecuteAsync(
                "INSERT INTO app.\"ExpenseCategories\" (\"Id\", \"UserId\", \"Name\", \"Color\", \"Icon\", \"Description\", \"GroupId\", \"IsEditable\", \"CreatedAt\", \"UpdatedAt\") VALUES (@Id, @UserId, @Name, @Color, @Icon, @Description, @GroupId, @IsEditable, @CreatedAt, @UpdatedAt)",
                new {
                    Id = newId,
                    UserId = cat.UserId,
                    Name = cat.Name,
                    Color = cat.Color,
                    Icon = cat.Icon,
                    Description = cat.Description,
                    GroupId = newGroupId,
                    IsEditable = cat.IsEditable,
                    CreatedAt = cat.CreatedAt,
                    UpdatedAt = cat.UpdatedAt
                });

            ExpenseCategoryMap[cat.Id] = newId;
        }
    }

    private static async Task MigrateIncomeCategories(IDbConnection source, IDbConnection target)
    {
        var categories = await source.QueryAsync("SELECT * FROM \"IncomeCategories\"");
        foreach (var cat in categories)
        {
            Guid newId = Guid.NewGuid();

            var existing = await target.QueryFirstOrDefaultAsync<Guid?>(
                "SELECT \"Id\" FROM app.\"IncomeCategories\" WHERE \"Name\" = @Name AND \"UserId\" IS NOT DISTINCT FROM @UserId",
                new { Name = cat.Name, UserId = cat.UserId });

            if (existing.HasValue)
            {
                IncomeCategoryMap[cat.Id] = existing.Value;
                continue;
            }

            await target.ExecuteAsync(
                "INSERT INTO app.\"IncomeCategories\" (\"Id\", \"UserId\", \"Name\", \"Icon\", \"Color\", \"CreatedAt\", \"UpdatedAt\") VALUES (@Id, @UserId, @Name, @Icon, @Color, @CreatedAt, @UpdatedAt)",
                new {
                    Id = newId,
                    UserId = cat.UserId,
                    Name = cat.Name,
                    Icon = cat.Icon,
                    Color = cat.Color,
                    CreatedAt = cat.CreatedAt,
                    UpdatedAt = cat.UpdatedAt
                });

            IncomeCategoryMap[cat.Id] = newId;
        }
    }

    private static async Task MigrateIncomes(IDbConnection source, IDbConnection target)
    {
        var incomes = await source.QueryAsync("SELECT * FROM \"Incomes\"");
        foreach (var income in incomes)
        {
            await target.ExecuteAsync(
                "INSERT INTO app.\"Incomes\" (\"Id\", \"UserId\", \"Source\", \"Amount\", \"CategoryId\", \"Date\", \"Notes\", \"CreatedAt\", \"UpdatedAt\") VALUES (@Id, @UserId, @Source, @Amount, @CategoryId, @Date, @Notes, @CreatedAt, @UpdatedAt)",
                new {
                    Id = Guid.NewGuid(),
                    UserId = income.UserId,
                    Source = income.Source,
                    Amount = income.Amount,
                    CategoryId = IncomeCategoryMap[(int)income.CategoryId],
                    Date = income.Date,
                    Notes = income.Notes,
                    CreatedAt = income.CreatedAt,
                    UpdatedAt = income.UpdatedAt
                });
        }
    }

    private static async Task MigrateInvoices(IDbConnection source, IDbConnection target)
    {
        var invoices = await source.QueryAsync("SELECT * FROM \"Invoices\"");
        foreach (var invoice in invoices)
        {
            Guid newId = Guid.NewGuid();
            await target.ExecuteAsync(
                "INSERT INTO app.\"Invoices\" (\"Id\", \"UserId\", \"ImageUrl\", \"MerchantName\", \"Date\", \"TotalAmount\", \"Status\", \"ErrorMessage\") VALUES (@Id, @UserId, @ImageUrl, @MerchantName, @Date, @TotalAmount, @Status, @ErrorMessage)",
                new {
                    Id = newId,
                    UserId = invoice.UserId,
                    ImageUrl = invoice.ImageUrl,
                    MerchantName = invoice.MerchantName,
                    Date = invoice.Date,
                    TotalAmount = invoice.TotalAmount,
                    Status = invoice.Status,
                    ErrorMessage = invoice.ErrorMessage
                });
            InvoiceMap[invoice.Id] = newId;
        }
    }

    private static async Task MigrateExpenses(IDbConnection source, IDbConnection target)
    {
        var expenses = await source.QueryAsync("SELECT * FROM \"Expenses\"");
        foreach (var exp in expenses)
        {
            Guid newId = Guid.NewGuid();
            Guid? newCategoryId = null;
            if (exp.ExpenseCategoryId != null) newCategoryId = ExpenseCategoryMap[(int)exp.ExpenseCategoryId];
            
            Guid? newInvoiceId = null;
            if (exp.InvoiceId != null) newInvoiceId = InvoiceMap[(int)exp.InvoiceId];

            await target.ExecuteAsync(
                "INSERT INTO app.\"Expenses\" (\"Id\", \"UserId\", \"TotalAmount\", \"Date\", \"Merchant\", \"InvoiceNumber\", \"InvoiceImageUrl\", \"AiExtractionStatus\", \"Status\", \"InvoiceId\", \"ExpenseCategoryId\", \"CreatedAt\", \"CreatedBy\", \"UpdatedAt\", \"LastModifiedBy\") VALUES (@Id, @UserId, @TotalAmount, @Date, @Merchant, @InvoiceNumber, @InvoiceImageUrl, @AiExtractionStatus, @Status, @InvoiceId, @ExpenseCategoryId, @CreatedAt, @CreatedBy, @UpdatedAt, @LastModifiedBy)",
                new {
                    Id = newId,
                    UserId = exp.UserId,
                    TotalAmount = exp.TotalAmount,
                    Date = exp.Date,
                    Merchant = exp.Merchant,
                    InvoiceNumber = exp.InvoiceNumber,
                    InvoiceImageUrl = exp.InvoiceImageUrl,
                    AiExtractionStatus = exp.AiExtractionStatus,
                    Status = exp.Status,
                    InvoiceId = newInvoiceId,
                    ExpenseCategoryId = newCategoryId,
                    CreatedAt = exp.CreatedAt,
                    CreatedBy = exp.CreatedBy,
                    UpdatedAt = exp.UpdatedAt,
                    LastModifiedBy = exp.LastModifiedBy
                });
            ExpenseMap[exp.Id] = newId;
        }
    }

    private static async Task MigrateExpenseItems(IDbConnection source, IDbConnection target)
    {
        var items = await source.QueryAsync("SELECT * FROM \"ExpenseItems\"");
        foreach (var item in items)
        {
            await target.ExecuteAsync(
                "INSERT INTO app.\"ExpenseItems\" (\"Id\", \"ExpenseId\", \"CategoryId\", \"ItemAmount\", \"Description\", \"CreatedAt\", \"CreatedBy\", \"UpdatedAt\", \"LastModifiedBy\") VALUES (@Id, @ExpenseId, @CategoryId, @ItemAmount, @Description, @CreatedAt, @CreatedBy, @UpdatedAt, @LastModifiedBy)",
                new {
                    Id = Guid.NewGuid(),
                    ExpenseId = ExpenseMap[(int)item.ExpenseId],
                    CategoryId = ExpenseCategoryMap[(int)item.CategoryId],
                    ItemAmount = item.ItemAmount,
                    Description = item.Description,
                    CreatedAt = item.CreatedAt,
                    CreatedBy = item.CreatedBy,
                    UpdatedAt = item.UpdatedAt,
                    LastModifiedBy = item.LastModifiedBy
                });
        }
    }

    private static async Task MigrateBudgets(IDbConnection source, IDbConnection target)
    {
        var budgets = await source.QueryAsync("SELECT * FROM \"Budgets\"");
        foreach (var budget in budgets)
        {
            await target.ExecuteAsync(
                "INSERT INTO app.\"Budgets\" (\"Id\", \"UserId\", \"CategoryId\", \"Amount\", \"Month\", \"Year\") VALUES (@Id, @UserId, @CategoryId, @Amount, @Month, @Year)",
                new {
                    Id = Guid.NewGuid(),
                    UserId = budget.UserId,
                    CategoryId = ExpenseCategoryMap[(int)budget.CategoryId],
                    Amount = budget.Amount,
                    Month = budget.Month,
                    Year = budget.Year
                });
        }
    }

    private static async Task MigrateSavingsGoals(IDbConnection source, IDbConnection target)
    {
        var goals = await source.QueryAsync("SELECT * FROM \"SavingsGoals\"");
        foreach (var goal in goals)
        {
            await target.ExecuteAsync(
                "INSERT INTO app.\"SavingsGoals\" (\"Id\", \"UserId\", \"Name\", \"TargetAmount\", \"CurrentAmount\", \"TargetDate\", \"IsCompleted\") VALUES (@Id, @UserId, @Name, @TargetAmount, @CurrentAmount, @TargetDate, @IsCompleted)",
                new {
                    Id = Guid.NewGuid(),
                    UserId = goal.UserId,
                    Name = goal.Name,
                    TargetAmount = goal.TargetAmount,
                    CurrentAmount = goal.CurrentAmount,
                    TargetDate = goal.TargetDate,
                    IsCompleted = goal.IsCompleted
                });
        }
    }
}
