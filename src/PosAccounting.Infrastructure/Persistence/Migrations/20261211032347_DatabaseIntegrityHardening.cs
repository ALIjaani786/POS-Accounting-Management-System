using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PosAccounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIntegrityHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_StockAdjustments_Transfer",
                table: "StockAdjustments",
                sql: "[ToWarehouseId] IS NULL OR [ToWarehouseId] <> [WarehouseId]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockAdjustmentItems_Qty",
                table: "StockAdjustmentItems",
                sql: "[Quantity] > 0 AND [UnitCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturns_Amounts",
                table: "SalesReturns",
                sql: "[TotalAmount] >= 0 AND [TaxAmount] >= 0 AND [RefundAmount] >= 0 AND [CreditedAmount] >= 0 AND [CostOfGoodsReturned] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturnItems_Qty",
                table: "SalesReturnItems",
                sql: "[Quantity] > 0 AND [UnitPrice] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sales_Totals",
                table: "Sales",
                sql: "[SubTotal] >= 0 AND [ItemDiscountTotal] >= 0 AND [ChangeGiven] >= 0 AND [ReturnCreditAmount] >= 0 AND [CostOfGoodsSold] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleItems_Price",
                table: "SaleItems",
                sql: "[UnitPrice] >= 0 AND [DiscountAmount] >= 0 AND [TaxRate] >= 0 AND [UnitCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Purchases_Totals",
                table: "Purchases",
                sql: "[SubTotal] >= 0 AND [DiscountAmount] >= 0 AND [TaxAmount] >= 0 AND [ShippingCost] >= 0 AND [ReturnCreditAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturns_Amounts",
                table: "PurchaseReturns",
                sql: "[TotalAmount] >= 0 AND [TaxAmount] >= 0 AND [RefundReceived] >= 0 AND [CreditedAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturnItems_Qty",
                table: "PurchaseReturnItems",
                sql: "[Quantity] > 0 AND [UnitCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseItems_Cost",
                table: "PurchaseItems",
                sql: "[UnitCost] >= 0 AND [DiscountAmount] >= 0 AND [TaxRate] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PayrollDetails_Pay",
                table: "PayrollDetails",
                sql: "[BasicSalary] >= 0 AND [Allowances] >= 0 AND [OvertimeHours] >= 0 AND [OvertimeAmount] >= 0 AND [Deductions] >= 0 AND [NetPay] = [GrossPay] - [Deductions]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payroll_Totals",
                table: "Payroll",
                sql: "[TotalGross] >= 0 AND [TotalDeductions] >= 0 AND [TotalNet] = [TotalGross] - [TotalDeductions]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JournalEntries_NotSelfReversal",
                table: "JournalEntries",
                sql: "([ReversalOfId] IS NULL OR [ReversalOfId] <> [Id]) AND ([ReversedById] IS NULL OR [ReversedById] <> [Id])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Categories_NotOwnParent",
                table: "Categories",
                sql: "[ParentId] IS NULL OR [ParentId] <> [Id]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Attendance_Times",
                table: "Attendance",
                sql: "[OvertimeHours] >= 0 AND ([CheckIn] IS NULL OR [CheckOut] IS NULL OR [CheckOut] >= [CheckIn])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Accounts_NotOwnParent",
                table: "Accounts",
                sql: "[ParentId] IS NULL OR [ParentId] <> [Id]");

            // Closed periods are also enforced in the database, not only in JournalPostingService.
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[trg_JournalEntries_Protect] ON [dbo].[JournalEntries]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM deleted d
               WHERE d.[Status] IN (3, 4)
                 AND NOT EXISTS (SELECT 1 FROM inserted i WHERE i.[Id] = d.[Id]))
    BEGIN
        ;THROW 50001, 'Posted journal entries cannot be deleted. Post a reversal entry instead.', 1;
    END

    IF EXISTS (SELECT 1 FROM deleted d JOIN inserted i ON i.[Id] = d.[Id]
               WHERE d.[Status] IN (3, 4) AND (
                     i.[EntryNumber] <> d.[EntryNumber]
                  OR i.[EntryDate] <> d.[EntryDate]
                  OR i.[Description] <> d.[Description]
                  OR ISNULL(i.[Reference], N'') <> ISNULL(d.[Reference], N'')
                  OR i.[SourceType] <> d.[SourceType]
                  OR ISNULL(i.[SourceId], -1) <> ISNULL(d.[SourceId], -1)
                  OR NOT (i.[Status] = d.[Status] OR (d.[Status] = 3 AND i.[Status] = 4))))
    BEGIN
        ;THROW 50002, 'Posted journal entries cannot be edited. Post a reversal entry instead.', 1;
    END

    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.[Id] = i.[Id]
               WHERE i.[Status] = 3 AND d.[Status] <> 3
                 AND (  (SELECT COUNT(*) FROM [dbo].[JournalEntryLines] l WHERE l.[JournalEntryId] = i.[Id]) < 2
                     OR (SELECT SUM(l.[Debit]) - SUM(l.[Credit]) FROM [dbo].[JournalEntryLines] l WHERE l.[JournalEntryId] = i.[Id]) <> 0))
    BEGIN
        ;THROW 50003, 'A journal entry can only be posted when it has at least two lines and total debits equal total credits.', 1;
    END

    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.[Id] = i.[Id]
               WHERE i.[Status] = 3 AND d.[Status] <> 3
                 AND NOT EXISTS (SELECT 1 FROM [dbo].[AccountingPeriods] p
                                 JOIN [dbo].[FiscalYears] y ON y.[Id] = p.[FiscalYearId]
                                 WHERE i.[EntryDate] BETWEEN p.[StartDate] AND p.[EndDate]
                                   AND p.[IsClosed] = 0 AND y.[IsClosed] = 0))
    BEGIN
        ;THROW 50005, 'A journal entry can only be posted on a date that falls in an open accounting period of an open fiscal year.', 1;
    END
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER [dbo].[trg_JournalEntries_Protect] ON [dbo].[JournalEntries]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM deleted d
               WHERE d.[Status] IN (3, 4)
                 AND NOT EXISTS (SELECT 1 FROM inserted i WHERE i.[Id] = d.[Id]))
    BEGIN
        ;THROW 50001, 'Posted journal entries cannot be deleted. Post a reversal entry instead.', 1;
    END

    IF EXISTS (SELECT 1 FROM deleted d JOIN inserted i ON i.[Id] = d.[Id]
               WHERE d.[Status] IN (3, 4) AND (
                     i.[EntryNumber] <> d.[EntryNumber]
                  OR i.[EntryDate] <> d.[EntryDate]
                  OR i.[Description] <> d.[Description]
                  OR ISNULL(i.[Reference], N'') <> ISNULL(d.[Reference], N'')
                  OR i.[SourceType] <> d.[SourceType]
                  OR ISNULL(i.[SourceId], -1) <> ISNULL(d.[SourceId], -1)
                  OR NOT (i.[Status] = d.[Status] OR (d.[Status] = 3 AND i.[Status] = 4))))
    BEGIN
        ;THROW 50002, 'Posted journal entries cannot be edited. Post a reversal entry instead.', 1;
    END

    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.[Id] = i.[Id]
               WHERE i.[Status] = 3 AND d.[Status] <> 3
                 AND (  (SELECT COUNT(*) FROM [dbo].[JournalEntryLines] l WHERE l.[JournalEntryId] = i.[Id]) < 2
                     OR (SELECT SUM(l.[Debit]) - SUM(l.[Credit]) FROM [dbo].[JournalEntryLines] l WHERE l.[JournalEntryId] = i.[Id]) <> 0))
    BEGIN
        ;THROW 50003, 'A journal entry can only be posted when it has at least two lines and total debits equal total credits.', 1;
    END
END");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockAdjustments_Transfer",
                table: "StockAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockAdjustmentItems_Qty",
                table: "StockAdjustmentItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturns_Amounts",
                table: "SalesReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturnItems_Qty",
                table: "SalesReturnItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Sales_Totals",
                table: "Sales");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleItems_Price",
                table: "SaleItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Purchases_Totals",
                table: "Purchases");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturns_Amounts",
                table: "PurchaseReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturnItems_Qty",
                table: "PurchaseReturnItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseItems_Cost",
                table: "PurchaseItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PayrollDetails_Pay",
                table: "PayrollDetails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payroll_Totals",
                table: "Payroll");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JournalEntries_NotSelfReversal",
                table: "JournalEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Categories_NotOwnParent",
                table: "Categories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Attendance_Times",
                table: "Attendance");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Accounts_NotOwnParent",
                table: "Accounts");
        }
    }
}
