using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Accounting;

public record LedgerLine(
    DateOnly Date,
    int JournalEntryId,
    string EntryNumber,
    JournalSourceType Source,
    string Description,
    string? Reference,
    string? Party,
    decimal Debit,
    decimal Credit,
    decimal Balance);
