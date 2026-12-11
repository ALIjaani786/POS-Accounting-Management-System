using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

/// <summary>
/// Checks the database itself: connectivity, migrations, tables, relationships and the
/// constraints that protect the books even when the application is bypassed.
/// </summary>
[Collection("db")]
public class DatabaseSchemaTests
{
    private readonly DatabaseFixture _fx;
    public DatabaseSchemaTests(DatabaseFixture fx) => _fx = fx;

    private static readonly string[] ExpectedTables =
    {
        // Security
        "Users", "Roles", "UserRoles", "UserClaims", "UserLogins", "UserTokens", "RoleClaims", "Permissions", "RolePermissions",
        // Accounting
        "Accounts", "FiscalYears", "AccountingPeriods", "JournalEntries", "JournalEntryLines",
        // Catalog and inventory
        "Categories", "Brands", "Units", "Warehouses", "Products", "Inventory", "StockMovements", "StockAdjustments", "StockAdjustmentItems",
        // Parties and HR
        "Customers", "Suppliers", "Employees", "Attendance",
        // Transactions
        "Sales", "SaleItems", "SalesReturns", "SalesReturnItems", "Purchases", "PurchaseItems", "PurchaseReturns", "PurchaseReturnItems",
        "Payments", "ExpenseCategories", "Expenses", "Payroll", "PayrollDetails",
        // System
        "BusinessSettings", "DocumentSequences", "AuditLogs",
    };

    [Fact]
    public async Task Database_is_reachable_and_fully_migrated()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Equal(db.Database.GetMigrations(), applied);
    }

    [Fact]
    public async Task Every_expected_table_exists()
    {
        var tables = await Query<string>("SELECT name FROM sys.tables");
        var missing = ExpectedTables.Except(tables, StringComparer.OrdinalIgnoreCase).ToList();
        Assert.True(missing.Count == 0, "Missing tables: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task Every_table_has_a_primary_key()
    {
        var withoutPk = await Query<string>(@"SELECT t.name FROM sys.tables t
            WHERE NOT EXISTS (SELECT 1 FROM sys.key_constraints k WHERE k.parent_object_id = t.object_id AND k.type = 'PK')");
        Assert.Empty(withoutPk);
    }

    [Theory]
    [InlineData("JournalEntryLines", "JournalEntries")]
    [InlineData("JournalEntryLines", "Accounts")]
    [InlineData("JournalEntryLines", "Customers")]
    [InlineData("JournalEntryLines", "Suppliers")]
    [InlineData("JournalEntryLines", "Employees")]
    [InlineData("AccountingPeriods", "FiscalYears")]
    [InlineData("Accounts", "Accounts")]
    [InlineData("Sales", "JournalEntries")]
    [InlineData("SaleItems", "Sales")]
    [InlineData("SaleItems", "Products")]
    [InlineData("Purchases", "Suppliers")]
    [InlineData("PurchaseItems", "Purchases")]
    [InlineData("Payments", "Accounts")]
    [InlineData("Expenses", "ExpenseCategories")]
    [InlineData("Expenses", "JournalEntries")]
    [InlineData("PayrollDetails", "Payroll")]
    [InlineData("PayrollDetails", "Employees")]
    [InlineData("Inventory", "Products")]
    [InlineData("Inventory", "Warehouses")]
    [InlineData("StockMovements", "Products")]
    public async Task Foreign_key_exists(string child, string parent)
    {
        var count = await Query<int>($@"SELECT COUNT(*) FROM sys.foreign_keys
            WHERE parent_object_id = OBJECT_ID('{child}') AND referenced_object_id = OBJECT_ID('{parent}')");
        Assert.True(count.Single() > 0, $"{child} has no foreign key to {parent}");
    }

    [Fact]
    public async Task Money_is_never_stored_as_floating_point()
    {
        var floats = await Query<string>(@"SELECT OBJECT_NAME(c.object_id) + '.' + c.name FROM sys.columns c
            JOIN sys.tables t ON t.object_id = c.object_id WHERE TYPE_NAME(c.user_type_id) IN ('float', 'real', 'money', 'smallmoney')");
        Assert.Empty(floats);
    }

    [Fact]
    public async Task Database_refuses_posting_into_a_closed_period()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var period = await db.AccountingPeriods.OrderByDescending(p => p.StartDate).FirstAsync(p => !p.IsClosed);
        var cash = await db.Accounts.Where(a => a.SystemKey == SystemAccounts.Cash).Select(a => a.Id).SingleAsync();
        var sales = await db.Accounts.Where(a => a.SystemKey == SystemAccounts.SalesRevenue).Select(a => a.Id).SingleAsync();

        await using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = conn.BeginTransaction();
        async Task Exec(string sql) { await using var c = new SqlCommand(sql, conn, tx); await c.ExecuteNonQueryAsync(); }

        // Close the period and write a balanced draft straight into the tables, bypassing the service.
        await Exec($"UPDATE AccountingPeriods SET IsClosed = 1 WHERE Id = {period.Id}");
        await Exec($@"INSERT INTO JournalEntries (EntryNumber, EntryDate, Description, SourceType, Status, CreatedAt)
                      VALUES ('TEST-CLOSED', '{period.StartDate:yyyy-MM-dd}', 'Closed period test', 1, 1, SYSUTCDATETIME())");
        await Exec($@"DECLARE @id int = (SELECT Id FROM JournalEntries WHERE EntryNumber = 'TEST-CLOSED');
                      INSERT INTO JournalEntryLines (JournalEntryId, LineOrder, AccountId, Debit, Credit) VALUES (@id, 1, {cash}, 10, 0), (@id, 2, {sales}, 0, 10);");

        var ex = await Assert.ThrowsAsync<SqlException>(() => Exec("UPDATE JournalEntries SET Status = 3 WHERE EntryNumber = 'TEST-CLOSED'"));
        Assert.Equal(50005, ex.Number);
        // The failed statement dooms the transaction; nothing above is kept.
        if (tx.Connection is not null) await tx.RollbackAsync();
    }

    [Theory]
    [InlineData("UPDATE TOP (1) BusinessSettings SET DefaultTaxRate = 150", "CK_BusinessSettings_Tax")]
    [InlineData("UPDATE TOP (1) Customers SET CreditLimit = -5", "CK_Customers_CreditLimit")]
    [InlineData("UPDATE TOP (1) Accounts SET ParentId = Id", "CK_Accounts_NotOwnParent")]
    public async Task Check_constraints_reject_invalid_rows(string sql, string constraint)
    {
        await using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var tx = conn.BeginTransaction();
        await using var cmd = new SqlCommand(sql, conn, tx);
        var ex = await Assert.ThrowsAsync<SqlException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Contains(constraint, ex.Message);
    }

    private async Task<List<T>> Query<T>(string sql)
    {
        await using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await r.ReadAsync()) list.Add(r.GetFieldValue<T>(0));
        return list;
    }
}
