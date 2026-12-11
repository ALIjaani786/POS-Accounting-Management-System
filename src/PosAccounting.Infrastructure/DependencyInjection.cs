using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Dashboard;
using PosAccounting.Application.Expenses;
using PosAccounting.Application.HR;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Reports;
using PosAccounting.Infrastructure.Identity;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Infrastructure.Services;

namespace PosAccounting.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("DefaultConnection")
                 ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(cs, sql =>
        {
            sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            sql.CommandTimeout(60);
        }));

        services.AddIdentity<ApplicationUser, ApplicationRole>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireNonAlphanumeric = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddScoped<IDocumentNumberService, DocumentNumberService>();
        services.AddScoped<IJournalPostingService, JournalPostingService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IStockAdjustmentService, StockAdjustmentService>();
        services.AddScoped<IPartyBalanceService, PartyBalanceService>();
        services.AddScoped<ISalesService, SalesService>();
        services.AddScoped<IPurchaseService, PurchaseService>();
        services.AddScoped<IFinancialStatementService, FinancialStatementService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IPayrollService, PayrollService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<DbInitializer>();
        return services;
    }
}
