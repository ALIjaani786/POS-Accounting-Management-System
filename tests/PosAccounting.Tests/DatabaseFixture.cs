using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Common;
using PosAccounting.Infrastructure;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

/// <summary>
/// Creates a throw-away SQL Server database, applies the real migrations (including the ledger
/// triggers) and runs the seeder. Set POS_TEST_SQL to point at your server, without a database name.
/// </summary>
public class DatabaseFixture : IAsyncLifetime
{
    public const string DefaultServer = @"Server=localhost;Trusted_Connection=True;TrustServerCertificate=True";
    public string ConnectionString { get; }
    public IServiceProvider Services { get; private set; } = default!;
    private readonly string _dbName = "PosAccountingTest_" + Guid.NewGuid().ToString("N")[..10];

    public DatabaseFixture()
    {
        var b = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQL") ?? DefaultServer)
        {
            InitialCatalog = _dbName
        };
        ConnectionString = b.ConnectionString;
    }

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = ConnectionString,
            ["Seed:AdminEmail"] = "admin@test.local",
            ["Seed:AdminPassword"] = "Admin@12345",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<ICurrentUserService, TestUser>();
        services.AddInfrastructure(config);
        Services = services.BuildServiceProvider();

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>A fresh scope, like a separate web request.</summary>
    public AsyncServiceScope NewScope() => Services.CreateAsyncScope();

    private sealed class TestUser : ICurrentUserService
    {
        public string? UserId => null;
        public string? UserName => "tester";
        public string? IpAddress => "127.0.0.1";
    }
}

[CollectionDefinition("db")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture> { }

/// <summary>
/// A separate database for the operations tests, so their ledger-wide reconciliation checks only
/// see entries created through the real sales, purchase and stock services.
/// </summary>
public class OperationsDatabaseFixture : DatabaseFixture { }

[CollectionDefinition("ops")]
public class OperationsCollection : ICollectionFixture<OperationsDatabaseFixture> { }

/// <summary>A separate database for statements, expenses, payroll and year-end tests.</summary>
public class AccountingDatabaseFixture : DatabaseFixture { }

[CollectionDefinition("acct")]
public class AccountingCollection : ICollectionFixture<AccountingDatabaseFixture> { }
