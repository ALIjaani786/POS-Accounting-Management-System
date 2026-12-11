namespace PosAccounting.Application.Operations;

public record PartyLedgerLine(DateOnly Date, string EntryNumber, int JournalEntryId, string Description, string? Reference, decimal Debit, decimal Credit, decimal Balance);
