using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Identity;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

[Collection("db")]
public class SeedDataTests
{
    private readonly DatabaseFixture _fx;
    public SeedDataTests(DatabaseFixture fx) => _fx = fx;

    [Fact]
    public async Task Every_system_account_exists_once_and_is_postable()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var keys = typeof(SystemAccounts).GetFields().Select(f => (string)f.GetValue(null)!).ToList();
        foreach (var key in keys)
        {
            var acc = await db.Accounts.SingleAsync(a => a.SystemKey == key);
            Assert.False(acc.IsGroup);
            Assert.True(acc.IsActive);
            Assert.NotNull(acc.ParentId);
        }
    }

    [Fact]
    public async Task Chart_of_accounts_children_share_their_parents_type()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bad = await db.Accounts.Where(a => a.Parent != null && a.Parent.Type != a.Type).Select(a => a.Code).ToListAsync();
        Assert.Empty(bad);
        Assert.Equal(5, await db.Accounts.CountAsync(a => a.ParentId == null));
    }

    [Fact]
    public async Task Five_roles_exist_with_default_permissions()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        foreach (var r in AppRoles.All) Assert.True(await roles.RoleExistsAsync(r), r);

        var cashier = await roles.FindByNameAsync(AppRoles.Cashier);
        var cashierPerms = await db.RolePermissions.Where(rp => rp.RoleId == cashier!.Id).Select(rp => rp.Permission!.Code).ToListAsync();
        Assert.Contains(Permissions.PosAccess, cashierPerms);
        Assert.DoesNotContain(Permissions.AccountsView, cashierPerms);
        Assert.DoesNotContain(Permissions.UsersManage, cashierPerms);
    }

    [Fact]
    public async Task Seeder_is_idempotent()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = await db.Accounts.CountAsync();
        await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();
        Assert.Equal(before, await db.Accounts.CountAsync());
        Assert.Equal(1, await db.BusinessSettings.CountAsync());
    }

    [Fact]
    public async Task Current_fiscal_year_has_twelve_open_periods()
    {
        await using var scope = _fx.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var fy = await db.FiscalYears.Include(f => f.Periods).SingleAsync(f => f.StartDate <= today && f.EndDate >= today);
        Assert.Equal(12, fy.Periods.Count);
        Assert.Equal(7, fy.StartDate.Month);
    }
}
