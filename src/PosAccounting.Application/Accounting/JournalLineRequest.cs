using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Accounting;

public record JournalLineRequest(
    int AccountId,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    int? CustomerId = null,
    int? SupplierId = null,
    int? EmployeeId = null);
