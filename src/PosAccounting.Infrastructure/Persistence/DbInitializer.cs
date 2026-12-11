using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Identity;

namespace PosAccounting.Infrastructure.Persistence;

/// <summary>
/// Applies migrations and seeds reference data on start-up. Every step is idempotent, so it is safe
/// to run on every launch and it never overwrites changes administrators have made.
/// </summary>
public class DbInitializer
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly RoleManager<ApplicationRole> _roles;
    private readonly IConfiguration _config;
    private readonly ILogger<DbInitializer> _log;

    public DbInitializer(AppDbContext db, UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles,
        IConfiguration config, ILogger<DbInitializer> log)
    {
        _db = db;
        _users = users;
        _roles = roles;
        _config = config;
        _log = log;
    }

    public async Task InitializeAsync(bool applyMigrations = true)
    {
        if (applyMigrations) await _db.Database.MigrateAsync();
        await SeedPermissionsAndRolesAsync();
        await SeedAdminAsync();
        await SeedSettingsAsync();
        await SeedSequencesAsync();
        await SeedChartOfAccountsAsync();
        await SeedFiscalYearAsync(DateOnly.FromDateTime(DateTime.Today));
        await SeedReferenceDataAsync();
    }

    private async Task SeedPermissionsAndRolesAsync()
    {
        var existing = await _db.Permissions.Select(p => p.Code).ToListAsync();
        foreach (var p in Permissions.All.Where(p => !existing.Contains(p.Code)))
            _db.Permissions.Add(new Permission { Code = p.Code, Name = p.Name, Module = p.Module });
        await _db.SaveChangesAsync();

        var descriptions = new Dictionary<string, string>
        {
            [AppRoles.Administrator] = "Full access to the system",
            [AppRoles.Manager] = "Operational modules and authorised reports",
            [AppRoles.Cashier] = "Point of sale and permitted sales operations",
            [AppRoles.Accountant] = "Accounting, financial statements, expenses and financial reports",
            [AppRoles.InventoryManager] = "Products, purchases and stock management",
        };
        foreach (var name in AppRoles.All)
        {
            if (await _roles.RoleExistsAsync(name)) continue;
            var role = new ApplicationRole(name, descriptions[name]) { IsSystem = true };
            var result = await _roles.CreateAsync(role);
            if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));

            // Defaults are only applied when the role is first created, so later edits are kept.
            if (Permissions.DefaultRolePermissions.TryGetValue(name, out var codes))
            {
                var ids = await _db.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync();
                _db.RolePermissions.AddRange(ids.Select(id => new RolePermission { RoleId = role.Id, PermissionId = id }));
                await _db.SaveChangesAsync();
            }
        }
    }

    private async Task SeedAdminAsync()
    {
        if (await _users.Users.AnyAsync()) return;
        var email = _config["Seed:AdminEmail"] ?? "admin@pos.local";
        var password = _config["Seed:AdminPassword"] ?? "Admin@12345";
        var admin = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "System Administrator",
            EmailConfirmed = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var result = await _users.CreateAsync(admin, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        await _users.AddToRoleAsync(admin, AppRoles.Administrator);
        _log.LogWarning("Created default administrator {Email}. Change the password after first login.", email);
    }

    private async Task SeedSettingsAsync()
    {
        if (await _db.BusinessSettings.AnyAsync()) return;
        _db.BusinessSettings.Add(new BusinessSettings());
        await _db.SaveChangesAsync();
    }

    private async Task SeedSequencesAsync()
    {
        var keys = new[]
        {
            DocumentKeys.Journal, DocumentKeys.Sale, DocumentKeys.SalesReturn, DocumentKeys.Purchase,
            DocumentKeys.PurchaseReturn, DocumentKeys.Payment, DocumentKeys.Receipt, DocumentKeys.Expense,
            DocumentKeys.Payroll, DocumentKeys.StockAdjustment, DocumentKeys.Customer, DocumentKeys.Supplier,
            DocumentKeys.Employee
        };
        var existing = await _db.DocumentSequences.Select(s => s.Key).ToListAsync();
        foreach (var k in keys.Where(k => !existing.Contains(k)))
            _db.DocumentSequences.Add(new DocumentSequence { Key = k, Prefix = k, NextNumber = 1, Padding = 6 });
        await _db.SaveChangesAsync();
    }

    private record Seed(string Code, string Name, string? Parent, AccountType Type, AccountSubType Sub,
        CashFlowCategory Flow = CashFlowCategory.Operating, bool Group = false, string? Key = null, bool CashOrBank = false);

    /// <summary>Standard chart of accounts for a retail business. Codes can be changed later; keys cannot.</summary>
    private static readonly Seed[] Chart =
    {
        new("1000", "Assets", null, AccountType.Asset, AccountSubType.None, CashFlowCategory.None, true),
        new("1100", "Current Assets", "1000", AccountType.Asset, AccountSubType.CurrentAsset, Group: true),
        new("1110", "Cash in Hand", "1100", AccountType.Asset, AccountSubType.CurrentAsset, CashFlowCategory.None, Key: SystemAccounts.Cash, CashOrBank: true),
        new("1120", "Bank Account", "1100", AccountType.Asset, AccountSubType.CurrentAsset, CashFlowCategory.None, Key: SystemAccounts.Bank, CashOrBank: true),
        new("1130", "Accounts Receivable", "1100", AccountType.Asset, AccountSubType.CurrentAsset, Key: SystemAccounts.AccountsReceivable),
        new("1140", "Inventory", "1100", AccountType.Asset, AccountSubType.CurrentAsset, Key: SystemAccounts.Inventory),
        new("1150", "Sales Tax Recoverable", "1100", AccountType.Asset, AccountSubType.CurrentAsset, Key: SystemAccounts.InputTax),
        new("1160", "Prepaid Expenses", "1100", AccountType.Asset, AccountSubType.CurrentAsset),
        new("1190", "Other Current Assets", "1100", AccountType.Asset, AccountSubType.CurrentAsset),
        new("1200", "Non-Current Assets", "1000", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing, true),
        new("1210", "Furniture and Fixtures", "1200", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing),
        new("1220", "Equipment", "1200", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing),
        new("1230", "Machinery", "1200", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing),
        new("1240", "Vehicles", "1200", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing),
        new("1250", "Buildings", "1200", AccountType.Asset, AccountSubType.NonCurrentAsset, CashFlowCategory.Investing),
        new("1290", "Accumulated Depreciation", "1200", AccountType.Asset, AccountSubType.ContraAsset, CashFlowCategory.Operating),

        new("2000", "Liabilities", null, AccountType.Liability, AccountSubType.None, CashFlowCategory.None, true),
        new("2100", "Current Liabilities", "2000", AccountType.Liability, AccountSubType.CurrentLiability, Group: true),
        new("2110", "Accounts Payable", "2100", AccountType.Liability, AccountSubType.CurrentLiability, Key: SystemAccounts.AccountsPayable),
        new("2120", "Outstanding Salaries", "2100", AccountType.Liability, AccountSubType.CurrentLiability, Key: SystemAccounts.SalariesPayable),
        new("2125", "Payroll Deductions Payable", "2100", AccountType.Liability, AccountSubType.CurrentLiability, Key: SystemAccounts.PayrollDeductionsPayable),
        new("2130", "Sales Tax Payable", "2100", AccountType.Liability, AccountSubType.CurrentLiability, Key: SystemAccounts.SalesTaxPayable),
        new("2140", "Short-Term Loans", "2100", AccountType.Liability, AccountSubType.CurrentLiability, CashFlowCategory.Financing),
        new("2190", "Other Current Liabilities", "2100", AccountType.Liability, AccountSubType.CurrentLiability),
        new("2200", "Non-Current Liabilities", "2000", AccountType.Liability, AccountSubType.NonCurrentLiability, CashFlowCategory.Financing, true),
        new("2210", "Long-Term Bank Loans", "2200", AccountType.Liability, AccountSubType.NonCurrentLiability, CashFlowCategory.Financing),
        new("2290", "Other Long-Term Liabilities", "2200", AccountType.Liability, AccountSubType.NonCurrentLiability, CashFlowCategory.Financing),

        new("3000", "Equity", null, AccountType.Equity, AccountSubType.None, CashFlowCategory.None, true),
        new("3100", "Owner's Capital", "3000", AccountType.Equity, AccountSubType.Capital, CashFlowCategory.Financing, Key: SystemAccounts.OwnersCapital),
        new("3110", "Additional Capital", "3000", AccountType.Equity, AccountSubType.Capital, CashFlowCategory.Financing),
        new("3200", "Retained Earnings", "3000", AccountType.Equity, AccountSubType.RetainedEarnings, CashFlowCategory.None, Key: SystemAccounts.RetainedEarnings),
        new("3300", "Current Year Profit", "3000", AccountType.Equity, AccountSubType.CurrentYearProfit, CashFlowCategory.None, Key: SystemAccounts.CurrentYearProfit),
        new("3400", "Owner's Drawings", "3000", AccountType.Equity, AccountSubType.Drawings, CashFlowCategory.Financing, Key: SystemAccounts.Drawings),

        new("4000", "Revenue", null, AccountType.Revenue, AccountSubType.None, CashFlowCategory.None, true),
        new("4100", "Sales Revenue", "4000", AccountType.Revenue, AccountSubType.OperatingRevenue, Key: SystemAccounts.SalesRevenue),
        new("4110", "Sales Returns", "4000", AccountType.Revenue, AccountSubType.ContraRevenue, Key: SystemAccounts.SalesReturns),
        new("4200", "Service Revenue", "4000", AccountType.Revenue, AccountSubType.OperatingRevenue),
        new("4300", "Other Income", "4000", AccountType.Revenue, AccountSubType.OtherIncome, Key: SystemAccounts.OtherIncome),

        new("5000", "Expenses", null, AccountType.Expense, AccountSubType.None, CashFlowCategory.None, true),
        new("5100", "Cost of Sales", "5000", AccountType.Expense, AccountSubType.CostOfSales, Group: true),
        new("5110", "Cost of Goods Sold", "5100", AccountType.Expense, AccountSubType.CostOfSales, Key: SystemAccounts.CostOfGoodsSold),
        new("5120", "Inventory Adjustments and Damages", "5100", AccountType.Expense, AccountSubType.CostOfSales, Key: SystemAccounts.InventoryAdjustments),
        new("5130", "Direct Costs", "5100", AccountType.Expense, AccountSubType.CostOfSales),
        new("5200", "Operating Expenses", "5000", AccountType.Expense, AccountSubType.OperatingExpense, Group: true),
        new("5210", "Salary Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense, Key: SystemAccounts.SalaryExpense),
        new("5220", "Rent Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5230", "Electricity Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5240", "Transportation Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5250", "Marketing Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5260", "Depreciation Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5290", "Miscellaneous Expense", "5200", AccountType.Expense, AccountSubType.OperatingExpense),
        new("5300", "Other Expenses", "5000", AccountType.Expense, AccountSubType.OtherExpense, Group: true),
        new("5310", "Bank Charges", "5300", AccountType.Expense, AccountSubType.OtherExpense),
        new("5320", "Interest Expense", "5300", AccountType.Expense, AccountSubType.OtherExpense, CashFlowCategory.Operating),
        new("5400", "Income Tax Expense", "5000", AccountType.Expense, AccountSubType.TaxExpense),
    };

    private async Task SeedChartOfAccountsAsync()
    {
        if (await _db.Accounts.AnyAsync())
        {
            await AddMissingSystemAccountsAsync();
            return;
        }
        var byCode = new Dictionary<string, Account>();
        foreach (var s in Chart)
        {
            var a = new Account
            {
                Code = s.Code,
                Name = s.Name,
                Type = s.Type,
                SubType = s.Sub,
                CashFlowCategory = s.Flow,
                IsGroup = s.Group,
                SystemKey = s.Key,
                IsSystem = s.Key is not null || s.Parent is null,
                IsCashOrBank = s.CashOrBank,
                Parent = s.Parent is null ? null : byCode[s.Parent]
            };
            byCode[s.Code] = a;
            _db.Accounts.Add(a);
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Adds system accounts introduced by later versions to an existing chart, under the same
    /// parent as in the standard chart. Codes already in use get the next free number.
    /// </summary>
    private async Task AddMissingSystemAccountsAsync()
    {
        var keys = await _db.Accounts.Where(a => a.SystemKey != null).Select(a => a.SystemKey!).ToListAsync();
        var missing = Chart.Where(s => s.Key is not null && !keys.Contains(s.Key)).ToList();
        if (missing.Count == 0) return;
        var codes = (await _db.Accounts.Select(a => a.Code).ToListAsync()).ToHashSet();
        foreach (var s in missing)
        {
            var parent = s.Parent is null ? null : await _db.Accounts.FirstOrDefaultAsync(a => a.Code == s.Parent);
            var code = s.Code;
            while (codes.Contains(code)) code = (int.Parse(code) + 1).ToString();
            codes.Add(code);
            _db.Accounts.Add(new Account
            {
                Code = code,
                Name = s.Name,
                Type = s.Type,
                SubType = s.Sub,
                CashFlowCategory = s.Flow,
                SystemKey = s.Key,
                IsSystem = true,
                IsCashOrBank = s.CashOrBank,
                ParentId = parent?.Id
            });
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>Makes sure the fiscal year containing <paramref name="today"/> exists, with 12 monthly periods.</summary>
    public async Task SeedFiscalYearAsync(DateOnly today)
    {
        if (await _db.FiscalYears.AnyAsync(f => f.StartDate <= today && f.EndDate >= today)) return;
        var startMonth = await _db.BusinessSettings.Select(s => s.FiscalYearStartMonth).FirstOrDefaultAsync();
        if (startMonth is < 1 or > 12) startMonth = 7;
        var startYear = today.Month >= startMonth ? today.Year : today.Year - 1;
        var start = new DateOnly(startYear, startMonth, 1);
        var end = start.AddYears(1).AddDays(-1);
        var fy = new FiscalYear { Name = startMonth == 1 ? $"FY {startYear}" : $"FY {startYear}-{(startYear + 1) % 100:00}", StartDate = start, EndDate = end };
        for (var m = 0; m < 12; m++)
        {
            var ps = start.AddMonths(m);
            fy.Periods.Add(new AccountingPeriod { Name = ps.ToString("MMM yyyy"), StartDate = ps, EndDate = ps.AddMonths(1).AddDays(-1) });
        }
        _db.FiscalYears.Add(fy);
        await _db.SaveChangesAsync();
    }

    private async Task SeedReferenceDataAsync()
    {
        if (!await _db.Warehouses.AnyAsync())
            _db.Warehouses.Add(new Warehouse { Code = "MAIN", Name = "Main Store", IsDefault = true });

        if (!await _db.Units.AnyAsync())
            _db.Units.AddRange(
                new Unit { Name = "Piece", ShortName = "pc" },
                new Unit { Name = "Kilogram", ShortName = "kg", AllowsFractions = true },
                new Unit { Name = "Litre", ShortName = "L", AllowsFractions = true },
                new Unit { Name = "Metre", ShortName = "m", AllowsFractions = true },
                new Unit { Name = "Box", ShortName = "box" },
                new Unit { Name = "Dozen", ShortName = "dz" },
                new Unit { Name = "Pack", ShortName = "pk" });

        if (!await _db.Categories.AnyAsync())
            _db.Categories.Add(new Category { Name = "General" });

        if (!await _db.Customers.AnyAsync(c => c.IsWalkIn))
            _db.Customers.Add(new Customer { Code = "WALKIN", Name = "Walk-in Customer", IsWalkIn = true });

        if (!await _db.ExpenseCategories.AnyAsync())
        {
            var map = new (string Category, string Code)[]
            {
                ("Rent", "5220"), ("Electricity and Utilities", "5230"), ("Transportation", "5240"),
                ("Marketing and Advertising", "5250"), ("Bank Charges", "5310"), ("Miscellaneous", "5290")
            };
            foreach (var (cat, code) in map)
            {
                var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Code == code);
                if (acc is not null) _db.ExpenseCategories.Add(new ExpenseCategory { Name = cat, AccountId = acc.Id });
            }
        }
        await _db.SaveChangesAsync();
    }
}
