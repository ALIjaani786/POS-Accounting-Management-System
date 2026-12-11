using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Accounting;

public record JournalEntryRequest(
    DateOnly EntryDate,
    string Description,
    IReadOnlyList<JournalLineRequest> Lines,
    JournalSourceType SourceType = JournalSourceType.Manual,
    int? SourceId = null,
    string? Reference = null);
