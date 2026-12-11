using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PosAccounting.Domain.Entities;
using PosAccounting.Infrastructure.Identity;

namespace PosAccounting.Infrastructure.Persistence;

/// <summary>
/// Fluent configuration for every table: keys, relationships, unique constraints, check constraints,
/// indexes and decimal precision. Financial records never cascade-delete.
/// </summary>
internal static class ModelConfiguration
{
    private const int Qty = 3;     // decimal(18,3) for quantities
    private const int Cost = 4;    // decimal(18,4) for unit costs

    public static void Apply(ModelBuilder b)
    {
        // Every relationship defaults to Restrict; child collections below opt in to Cascade explicitly.
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        ConfigureIdentity(b);
        ConfigureAccounting(b);
        ConfigureCatalog(b);
        ConfigureParties(b);
        ConfigureTransactions(b);
        ConfigureSystem(b);
        ConfigureIntegrityConstraints(b);
    }

    private static void ConfigureIdentity(ModelBuilder b)
    {
        // Friendlier table names than AspNet*
        b.Entity<ApplicationUser>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        });
        b.Entity<ApplicationRole>(e =>
        {
            e.ToTable("Roles");
            e.Property(x => x.Description).HasMaxLength(250);
        });
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<string>>().ToTable("UserRoles");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<string>>().ToTable("UserClaims");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<string>>().ToTable("UserLogins");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>>().ToTable("RoleClaims");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<string>>().ToTable("UserTokens");
    }

    private static void ConfigureAccounting(ModelBuilder b)
    {
        b.Entity<Account>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.SystemKey).HasMaxLength(50);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.SystemKey).IsUnique().HasFilter("[SystemKey] IS NOT NULL");
            e.HasIndex(x => new { x.ParentId, x.Name }).IsUnique();
            e.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsDebitNormal);
        });

        b.Entity<FiscalYear>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_FiscalYears_Dates", "[EndDate] > [StartDate]"));
        });

        b.Entity<AccountingPeriod>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasOne(x => x.FiscalYear).WithMany(x => x.Periods).HasForeignKey(x => x.FiscalYearId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.StartDate, x.EndDate });
            e.ToTable(t => t.HasCheckConstraint("CK_AccountingPeriods_Dates", "[EndDate] >= [StartDate]"));
        });

        b.Entity<JournalEntry>(e =>
        {
            e.Property(x => x.EntryNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.ApprovedBy).HasMaxLength(256);
            e.Property(x => x.PostedBy).HasMaxLength(256);
            e.HasIndex(x => x.EntryNumber).IsUnique();
            e.HasIndex(x => new { x.EntryDate, x.Status });
            e.HasIndex(x => new { x.SourceType, x.SourceId });
            e.HasOne(x => x.ReversalOf).WithMany().HasForeignKey(x => x.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReversedBy).WithMany().HasForeignKey(x => x.ReversedById).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.TotalDebit);
            e.Ignore(x => x.TotalCredit);
            // Tell EF this table has triggers so it does not use OUTPUT clauses that SQL Server rejects.
            e.ToTable(t => t.HasTrigger("trg_JournalEntries_Protect"));
        });

        b.Entity<JournalEntryLine>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasOne(x => x.JournalEntry).WithMany(x => x.Lines).HasForeignKey(x => x.JournalEntryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.AccountId, x.JournalEntryId }).IncludeProperties(x => new { x.Debit, x.Credit });
            e.HasIndex(x => x.CustomerId).HasFilter("[CustomerId] IS NOT NULL");
            e.HasIndex(x => x.SupplierId).HasFilter("[SupplierId] IS NOT NULL");
            e.ToTable(t =>
            {
                t.HasTrigger("trg_JournalEntryLines_Protect");
                t.HasCheckConstraint("CK_JournalEntryLines_DebitOrCredit",
                    "[Debit] >= 0 AND [Credit] >= 0 AND (([Debit] > 0 AND [Credit] = 0) OR ([Credit] > 0 AND [Debit] = 0))");
            });
        });
    }

    private static void ConfigureCatalog(ModelBuilder b)
    {
        b.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Brand>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<Unit>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.Property(x => x.ShortName).HasMaxLength(10).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<Warehouse>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Sku).HasMaxLength(50).IsRequired();
            e.Property(x => x.Barcode).HasMaxLength(50);
            e.Property(x => x.ImagePath).HasMaxLength(300);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.PurchasePrice).HasPrecision(18, Cost);
            e.Property(x => x.AverageCost).HasPrecision(18, Cost);
            e.Property(x => x.TaxRate).HasPrecision(5, 2);
            e.Property(x => x.MinimumStockLevel).HasPrecision(18, Qty);
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL");
            e.HasIndex(x => x.Name);
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId);
            e.HasOne(x => x.Brand).WithMany().HasForeignKey(x => x.BrandId);
            e.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId);
            e.ToTable(t => t.HasCheckConstraint("CK_Products_Prices",
                "[PurchasePrice] >= 0 AND [SellingPrice] >= 0 AND [AverageCost] >= 0 AND [MinimumStockLevel] >= 0"));
        });
        b.Entity<InventoryItem>(e =>
        {
            e.ToTable("Inventory");
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.ProductId, x.WarehouseId }).IsUnique();
            e.HasOne(x => x.Product).WithMany(x => x.Stock).HasForeignKey(x => x.ProductId);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId);
        });
        b.Entity<StockMovement>(e =>
        {
            e.Property(x => x.QuantityIn).HasPrecision(18, Qty);
            e.Property(x => x.QuantityOut).HasPrecision(18, Qty);
            e.Property(x => x.BalanceQuantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.Property(x => x.AverageCostAfter).HasPrecision(18, Cost);
            e.Property(x => x.Reference).HasMaxLength(50);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.CreatedBy).HasMaxLength(256);
            e.HasIndex(x => new { x.ProductId, x.MovementDate });
            e.HasIndex(x => new { x.SourceType, x.SourceId });
            e.ToTable(t => t.HasCheckConstraint("CK_StockMovements_Qty", "[QuantityIn] >= 0 AND [QuantityOut] >= 0"));
        });
        b.Entity<StockAdjustment>(e =>
        {
            e.Property(x => x.AdjustmentNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => x.AdjustmentNumber).IsUnique();
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId);
            e.HasOne(x => x.ToWarehouse).WithMany().HasForeignKey(x => x.ToWarehouseId);
        });
        b.Entity<StockAdjustmentItem>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.HasOne(x => x.StockAdjustment).WithMany(x => x.Items).HasForeignKey(x => x.StockAdjustmentId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureParties(ModelBuilder b)
    {
        b.Entity<Customer>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.TaxNumber).HasMaxLength(50);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.Phone);
            e.ToTable(t => t.HasCheckConstraint("CK_Customers_CreditLimit", "[CreditLimit] >= 0"));
        });
        b.Entity<Supplier>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.ContactPerson).HasMaxLength(150);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.TaxNumber).HasMaxLength(50);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Name);
        });
        b.Entity<Employee>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.NationalId).HasMaxLength(30);
            e.Property(x => x.Designation).HasMaxLength(100);
            e.Property(x => x.Department).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.BankAccountNumber).HasMaxLength(50);
            e.Property(x => x.UserId).HasMaxLength(450);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.NationalId).IsUnique().HasFilter("[NationalId] IS NOT NULL");
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t => t.HasCheckConstraint("CK_Employees_Pay",
                "[BasicSalary] >= 0 AND [Allowances] >= 0 AND [FixedDeductions] >= 0 AND [OvertimeRatePerHour] >= 0"));
        });
        b.Entity<Attendance>(e =>
        {
            e.ToTable("Attendance");
            e.Property(x => x.OvertimeHours).HasPrecision(6, 2);
            e.Property(x => x.Notes).HasMaxLength(300);
            e.HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
        });
    }

    private static void ConfigureTransactions(ModelBuilder b)
    {
        b.Entity<Sale>(e =>
        {
            e.Property(x => x.InvoiceNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.CashierId).HasMaxLength(450);
            e.Property(x => x.CashierName).HasMaxLength(150);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.InvoiceNumber).IsUnique();
            e.HasIndex(x => x.SaleDate);
            e.HasIndex(x => x.CustomerId);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
            e.Ignore(x => x.BalanceDue);
            e.ToTable(t => t.HasCheckConstraint("CK_Sales_Amounts",
                "[GrandTotal] >= 0 AND [PaidAmount] >= 0 AND [InvoiceDiscount] >= 0 AND [TaxAmount] >= 0"));
        });
        b.Entity<SaleItem>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.ReturnedQuantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.Property(x => x.TaxRate).HasPrecision(5, 2);
            e.HasOne(x => x.Sale).WithMany(x => x.Items).HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
            e.ToTable(t => t.HasCheckConstraint("CK_SaleItems_Qty", "[Quantity] > 0 AND [ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]"));
        });
        b.Entity<SalesReturn>(e =>
        {
            e.Property(x => x.ReturnNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => x.ReturnNumber).IsUnique();
            e.HasOne(x => x.Sale).WithMany().HasForeignKey(x => x.SaleId);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
            e.HasOne(x => x.RefundAccount).WithMany().HasForeignKey(x => x.RefundAccountId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
        });
        b.Entity<SalesReturnItem>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.HasOne(x => x.SalesReturn).WithMany(x => x.Items).HasForeignKey(x => x.SalesReturnId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SaleItem).WithMany().HasForeignKey(x => x.SaleItemId);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
        });
        b.Entity<Purchase>(e =>
        {
            e.Property(x => x.PurchaseNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.SupplierInvoiceNumber).HasMaxLength(50);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.PurchaseNumber).IsUnique();
            e.HasIndex(x => x.OrderDate);
            e.HasIndex(x => x.SupplierId);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
            e.Ignore(x => x.BalanceDue);
            e.ToTable(t => t.HasCheckConstraint("CK_Purchases_Amounts", "[GrandTotal] >= 0 AND [PaidAmount] >= 0"));
        });
        b.Entity<PurchaseItem>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.ReceivedQuantity).HasPrecision(18, Qty);
            e.Property(x => x.ReturnedQuantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.Property(x => x.LandedUnitCost).HasPrecision(18, Cost);
            e.Property(x => x.TaxRate).HasPrecision(5, 2);
            e.HasOne(x => x.Purchase).WithMany(x => x.Items).HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
            e.ToTable(t => t.HasCheckConstraint("CK_PurchaseItems_Qty",
                "[Quantity] > 0 AND [ReceivedQuantity] >= 0 AND [ReceivedQuantity] <= [Quantity] AND [ReturnedQuantity] <= [ReceivedQuantity]"));
        });
        b.Entity<PurchaseReturn>(e =>
        {
            e.Property(x => x.ReturnNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => x.ReturnNumber).IsUnique();
            e.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId);
            e.HasOne(x => x.RefundAccount).WithMany().HasForeignKey(x => x.RefundAccountId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
        });
        b.Entity<PurchaseReturnItem>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, Qty);
            e.Property(x => x.UnitCost).HasPrecision(18, Cost);
            e.HasOne(x => x.PurchaseReturn).WithMany(x => x.Items).HasForeignKey(x => x.PurchaseReturnId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.PurchaseItem).WithMany().HasForeignKey(x => x.PurchaseItemId);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
        });
        b.Entity<Payment>(e =>
        {
            e.Property(x => x.PaymentNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.PaymentNumber).IsUnique();
            e.HasIndex(x => x.PaymentDate);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId);
            e.HasOne(x => x.Sale).WithMany(x => x.Payments).HasForeignKey(x => x.SaleId);
            e.HasOne(x => x.Purchase).WithMany(x => x.Payments).HasForeignKey(x => x.PurchaseId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
            e.ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0"));
        });
        b.Entity<ExpenseCategory>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId);
        });
        b.Entity<Expense>(e =>
        {
            e.Property(x => x.ExpenseNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.AttachmentPath).HasMaxLength(300);
            e.HasIndex(x => x.ExpenseNumber).IsUnique();
            e.HasIndex(x => x.ExpenseDate);
            e.HasOne(x => x.ExpenseCategory).WithMany().HasForeignKey(x => x.ExpenseCategoryId);
            e.HasOne(x => x.PaymentAccount).WithMany().HasForeignKey(x => x.PaymentAccountId);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
            e.ToTable(t => t.HasCheckConstraint("CK_Expenses_Amount", "[Amount] > 0"));
        });
        b.Entity<PayrollRun>(e =>
        {
            e.ToTable("Payroll", t => t.HasCheckConstraint("CK_Payroll_Month", "[Month] BETWEEN 1 AND 12"));
            e.Property(x => x.PayrollNumber).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.PayrollNumber).IsUnique();
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryId);
            e.HasOne(x => x.PaymentJournalEntry).WithMany().HasForeignKey(x => x.PaymentJournalEntryId);
            e.HasOne(x => x.PaymentAccount).WithMany().HasForeignKey(x => x.PaymentAccountId);
        });
        b.Entity<PayrollDetail>(e =>
        {
            e.Property(x => x.OvertimeHours).HasPrecision(8, 2);
            e.Property(x => x.Notes).HasMaxLength(300);
            e.HasIndex(x => new { x.PayrollRunId, x.EmployeeId }).IsUnique();
            e.HasOne(x => x.PayrollRun).WithMany(x => x.Details).HasForeignKey(x => x.PayrollRunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
        });
    }

    private static void ConfigureSystem(ModelBuilder b)
    {
        b.Entity<BusinessSettings>(e =>
        {
            e.Property(x => x.BusinessName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.TaxNumber).HasMaxLength(50);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(x => x.CurrencySymbol).HasMaxLength(5).IsRequired();
            e.Property(x => x.DefaultTaxRate).HasPrecision(5, 2);
            e.Property(x => x.ReceiptHeader).HasMaxLength(500);
            e.Property(x => x.ReceiptFooter).HasMaxLength(500);
            e.Property(x => x.LogoPath).HasMaxLength(300);
            e.Property(x => x.UpdatedBy).HasMaxLength(256);
            e.ToTable(t => t.HasCheckConstraint("CK_BusinessSettings_Tax", "[DefaultTaxRate] >= 0 AND [DefaultTaxRate] <= 100"));
        });
        b.Entity<DocumentSequence>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(20).IsRequired();
            e.Property(x => x.Prefix).HasMaxLength(10).IsRequired();
            e.HasIndex(x => x.Key).IsUnique();
        });
        b.Entity<Permission>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Module).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<RolePermission>(e =>
        {
            e.HasKey(x => new { x.RoleId, x.PermissionId });
            e.HasOne<ApplicationRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany(x => x.RolePermissions).HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.UserId).HasMaxLength(450);
            e.Property(x => x.UserName).HasMaxLength(256);
            e.Property(x => x.EntityName).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(100);
            e.Property(x => x.IpAddress).HasMaxLength(50);
            e.HasIndex(x => x.Timestamp);
            e.HasIndex(x => new { x.EntityName, x.EntityId });
        });

        // Audit columns on every BaseEntity
        foreach (var t in b.Model.GetEntityTypes().Where(t => typeof(Domain.Common.BaseEntity).IsAssignableFrom(t.ClrType)))
        {
            b.Entity(t.ClrType).Property(nameof(Domain.Common.BaseEntity.CreatedBy)).HasMaxLength(256);
            b.Entity(t.ClrType).Property(nameof(Domain.Common.BaseEntity.UpdatedBy)).HasMaxLength(256);
        }
    }

    /// <summary>
    /// Extra CHECK constraints so that amounts and quantities stay valid even if a row
    /// is written by a script or a future bug that bypasses the services.
    /// </summary>
    private static void ConfigureIntegrityConstraints(ModelBuilder b)
    {
        b.Entity<Account>().ToTable(t => t.HasCheckConstraint("CK_Accounts_NotOwnParent", "[ParentId] IS NULL OR [ParentId] <> [Id]"));
        b.Entity<Category>().ToTable(t => t.HasCheckConstraint("CK_Categories_NotOwnParent", "[ParentId] IS NULL OR [ParentId] <> [Id]"));
        b.Entity<JournalEntry>().ToTable(t => t.HasCheckConstraint("CK_JournalEntries_NotSelfReversal",
            "([ReversalOfId] IS NULL OR [ReversalOfId] <> [Id]) AND ([ReversedById] IS NULL OR [ReversedById] <> [Id])"));
        b.Entity<Sale>().ToTable(t => t.HasCheckConstraint("CK_Sales_Totals",
            "[SubTotal] >= 0 AND [ItemDiscountTotal] >= 0 AND [ChangeGiven] >= 0 AND [ReturnCreditAmount] >= 0 AND [CostOfGoodsSold] >= 0"));
        b.Entity<SalesReturn>().ToTable(t => t.HasCheckConstraint("CK_SalesReturns_Amounts",
            "[TotalAmount] >= 0 AND [TaxAmount] >= 0 AND [RefundAmount] >= 0 AND [CreditedAmount] >= 0 AND [CostOfGoodsReturned] >= 0"));
        b.Entity<SalesReturnItem>().ToTable(t => t.HasCheckConstraint("CK_SalesReturnItems_Qty", "[Quantity] > 0 AND [UnitPrice] >= 0"));
        b.Entity<Purchase>().ToTable(t => t.HasCheckConstraint("CK_Purchases_Totals",
            "[SubTotal] >= 0 AND [DiscountAmount] >= 0 AND [TaxAmount] >= 0 AND [ShippingCost] >= 0 AND [ReturnCreditAmount] >= 0"));
        b.Entity<PurchaseItem>().ToTable(t => t.HasCheckConstraint("CK_PurchaseItems_Cost", "[UnitCost] >= 0 AND [DiscountAmount] >= 0 AND [TaxRate] >= 0"));
        b.Entity<PurchaseReturn>().ToTable(t => t.HasCheckConstraint("CK_PurchaseReturns_Amounts",
            "[TotalAmount] >= 0 AND [TaxAmount] >= 0 AND [RefundReceived] >= 0 AND [CreditedAmount] >= 0"));
        b.Entity<PurchaseReturnItem>().ToTable(t => t.HasCheckConstraint("CK_PurchaseReturnItems_Qty", "[Quantity] > 0 AND [UnitCost] >= 0"));
        b.Entity<SaleItem>().ToTable(t => t.HasCheckConstraint("CK_SaleItems_Price", "[UnitPrice] >= 0 AND [DiscountAmount] >= 0 AND [TaxRate] >= 0 AND [UnitCost] >= 0"));
        b.Entity<StockAdjustmentItem>().ToTable(t => t.HasCheckConstraint("CK_StockAdjustmentItems_Qty", "[Quantity] > 0 AND [UnitCost] >= 0"));
        b.Entity<StockAdjustment>().ToTable(t => t.HasCheckConstraint("CK_StockAdjustments_Transfer",
            "[ToWarehouseId] IS NULL OR [ToWarehouseId] <> [WarehouseId]"));
        b.Entity<Attendance>().ToTable("Attendance", t => t.HasCheckConstraint("CK_Attendance_Times",
            "[OvertimeHours] >= 0 AND ([CheckIn] IS NULL OR [CheckOut] IS NULL OR [CheckOut] >= [CheckIn])"));
        b.Entity<PayrollRun>().ToTable("Payroll", t => t.HasCheckConstraint("CK_Payroll_Totals",
            "[TotalGross] >= 0 AND [TotalDeductions] >= 0 AND [TotalNet] = [TotalGross] - [TotalDeductions]"));
        b.Entity<PayrollDetail>().ToTable(t => t.HasCheckConstraint("CK_PayrollDetails_Pay",
            "[BasicSalary] >= 0 AND [Allowances] >= 0 AND [OvertimeHours] >= 0 AND [OvertimeAmount] >= 0 AND [Deductions] >= 0 AND [NetPay] = [GrossPay] - [Deductions]"));
    }
}
