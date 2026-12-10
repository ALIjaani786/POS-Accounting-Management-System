using System.Text.Json;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using PosAccounting.Application.Common;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Identity;

namespace PosAccounting.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>
{
    private readonly ICurrentUserService? _currentUser;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUserService? currentUser = null)
        : base(options)
    {
        _currentUser = currentUser;
    }

    // Accounting
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalEntryLine> JournalEntryLines => Set<JournalEntryLine>();

    // Catalog and inventory
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryItem> Inventory => Set<InventoryItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentItem> StockAdjustmentItems => Set<StockAdjustmentItem>();

    // Parties
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Attendance> Attendance => Set<Attendance>();

    // Transactions
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnItem> SalesReturnItems => Set<SalesReturnItem>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnItem> PurchaseReturnItems => Set<PurchaseReturnItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollDetail> PayrollDetails => Set<PayrollDetail>();

    // System
    public DbSet<BusinessSettings> BusinessSettings => Set<BusinessSettings>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Money is always decimal(18,2). Quantities and unit costs override this in the model below.
        builder.Properties<decimal>().HavePrecision(18, 2);
        builder.Properties<Enum>().HaveConversion<int>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        ModelConfiguration.Apply(b);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
        => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardPostedJournals();
        StampAuditColumns();
        var audits = BuildAuditEntries();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);

        if (audits.Count > 0)
        {
            foreach (var (log, entry) in audits)
            {
                // Ids of new rows are only known after the save.
                log.EntityId ??= PrimaryKeyOf(entry);
                if (log.Action == AuditAction.Create) log.NewValues = Serialize(entry, current: true);
            }
            AuditLogs.AddRange(audits.Select(a => a.log));
            await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        }
        return result;
    }

    /// <summary>
    /// Posted journal entries are permanent. Corrections must be made through reversal entries.
    /// The database has triggers that enforce the same rule.
    /// </summary>
    private void GuardPostedJournals()
    {
        foreach (var e in ChangeTracker.Entries<JournalEntry>())
        {
            if (e.State == EntityState.Deleted && IsPosted(e.OriginalStatus()))
                throw new BusinessRuleException($"Journal entry {e.Entity.EntryNumber} is posted and cannot be deleted. Post a reversal instead.");

            if (e.State == EntityState.Modified && IsPosted(e.OriginalStatus()))
            {
                var allowed = new[] { nameof(JournalEntry.Status), nameof(JournalEntry.ReversedById),
                                      nameof(JournalEntry.UpdatedAt), nameof(JournalEntry.UpdatedBy) };
                var changed = e.Properties.Where(p => p.IsModified && !allowed.Contains(p.Metadata.Name)).ToList();
                var statusOk = !e.Property(x => x.Status).IsModified
                               || (e.OriginalStatus() == JournalStatus.Posted && e.Entity.Status == JournalStatus.Reversed);
                if (changed.Count > 0 || !statusOk)
                    throw new BusinessRuleException($"Journal entry {e.Entity.EntryNumber} is posted and cannot be edited. Post a reversal instead.");
            }
        }

        foreach (var l in ChangeTracker.Entries<JournalEntryLine>())
        {
            if (l.State is not (EntityState.Modified or EntityState.Deleted)) continue;
            var parent = JournalEntries.Local.FirstOrDefault(j => j.Id == l.Entity.JournalEntryId);
            var parentStatus = parent is null ? (JournalStatus?)null : Entry(parent).OriginalStatus();
            if (parentStatus is null || IsPosted(parentStatus.Value))
            {
                // Unknown parent: check the database rather than assume.
                var status = parentStatus ?? JournalEntries.AsNoTracking()
                    .Where(j => j.Id == l.Entity.JournalEntryId).Select(j => j.Status).FirstOrDefault();
                if (IsPosted(status))
                    throw new BusinessRuleException("Lines of a posted journal entry cannot be changed. Post a reversal instead.");
            }
        }
    }

    private static bool IsPosted(JournalStatus s) => s is JournalStatus.Posted or JournalStatus.Reversed;

    private void StampAuditColumns()
    {
        var now = DateTime.UtcNow;
        var user = _currentUser?.UserName ?? "system";
        foreach (var e in ChangeTracker.Entries<BaseEntity>())
        {
            if (e.State == EntityState.Added)
            {
                e.Entity.CreatedAt = now;
                e.Entity.CreatedBy ??= user;
            }
            else if (e.State == EntityState.Modified)
            {
                e.Entity.UpdatedAt = now;
                e.Entity.UpdatedBy = user;
            }
        }
    }

    private static readonly HashSet<Type> NotAudited = new()
    {
        typeof(AuditLog), typeof(StockMovement), typeof(DocumentSequence),
        typeof(JournalEntryLine), typeof(SaleItem), typeof(PurchaseItem), typeof(InventoryItem)
    };

    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "RowVersion"
    };

    private List<(AuditLog log, EntityEntry entry)> BuildAuditEntries()
    {
        var list = new List<(AuditLog, EntityEntry)>();
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.State is EntityState.Detached or EntityState.Unchanged) continue;
            if (NotAudited.Contains(e.Entity.GetType())) continue;

            var log = new AuditLog
            {
                Timestamp = DateTime.UtcNow,
                UserId = _currentUser?.UserId,
                UserName = _currentUser?.UserName ?? "system",
                IpAddress = _currentUser?.IpAddress,
                EntityName = e.Metadata.ClrType.Name,
            };
            switch (e.State)
            {
                case EntityState.Added:
                    log.Action = AuditAction.Create;
                    break;
                case EntityState.Modified:
                    log.Action = AuditAction.Update;
                    log.EntityId = PrimaryKeyOf(e);
                    var changed = e.Properties.Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)
                                                          && !SensitiveProperties.Contains(p.Metadata.Name)
                                                          && p.Metadata.Name is not ("UpdatedAt" or "UpdatedBy")).ToList();
                    if (changed.Count == 0) continue;
                    log.OldValues = JsonSerializer.Serialize(changed.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue));
                    log.NewValues = JsonSerializer.Serialize(changed.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue));
                    break;
                case EntityState.Deleted:
                    log.Action = AuditAction.Delete;
                    log.EntityId = PrimaryKeyOf(e);
                    log.OldValues = Serialize(e, current: false);
                    break;
            }
            list.Add((log, e));
        }
        return list;
    }

    private static string? PrimaryKeyOf(EntityEntry e)
    {
        var key = e.Metadata.FindPrimaryKey();
        if (key is null) return null;
        return string.Join(",", key.Properties.Select(p => e.Property(p.Name).CurrentValue?.ToString()));
    }

    private static string Serialize(EntityEntry e, bool current)
        => JsonSerializer.Serialize(e.Properties
            .Where(p => !SensitiveProperties.Contains(p.Metadata.Name))
            .ToDictionary(p => p.Metadata.Name, p => current ? p.CurrentValue : p.OriginalValue));
}

internal static class EntryExtensions
{
    public static JournalStatus OriginalStatus(this EntityEntry<JournalEntry> e)
        => e.Property(x => x.Status).OriginalValue;
}
