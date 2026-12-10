using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PosAccounting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Database-level protection for the general ledger, independent of the application code:
    /// 1. An entry can only become Posted if it has at least two lines and debits equal credits.
    /// 2. Posted or reversed entries cannot be deleted, and only the Posted to Reversed change is allowed.
    /// 3. Lines of posted or reversed entries cannot be inserted, changed or deleted.
    /// Status values: 1 Draft, 2 PendingApproval, 3 Posted, 4 Reversed, 5 Rejected.
    /// </summary>
    public partial class JournalIntegrityTriggers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TRIGGER [dbo].[trg_JournalEntries_Protect] ON [dbo].[JournalEntries]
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

            migrationBuilder.Sql(@"
CREATE TRIGGER [dbo].[trg_JournalEntryLines_Protect] ON [dbo].[JournalEntryLines]
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT [JournalEntryId] FROM inserted UNION SELECT [JournalEntryId] FROM deleted) x
               JOIN [dbo].[JournalEntries] j ON j.[Id] = x.[JournalEntryId]
               WHERE j.[Status] IN (3, 4))
    BEGIN
        ;THROW 50004, 'Lines of a posted journal entry cannot be added, changed or deleted. Post a reversal entry instead.', 1;
    END
END");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[trg_JournalEntryLines_Protect];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[trg_JournalEntries_Protect];");
        }
    }
}
