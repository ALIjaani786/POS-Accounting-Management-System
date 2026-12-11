using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Accounting;

public record TrialBalanceRow(int AccountId, string Code, string Name, AccountType Type, decimal Debit, decimal Credit);
