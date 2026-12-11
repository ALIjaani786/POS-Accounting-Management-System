using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Expense : BaseEntity
{
    public string ExpenseNumber { get; set; } = "";
    public DateOnly ExpenseDate { get; set; }
    public int ExpenseCategoryId { get; set; }
    public ExpenseCategory? ExpenseCategory { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    /// <summary>Cash or bank account the expense was paid from.</summary>
    public int PaymentAccountId { get; set; }
    public Account? PaymentAccount { get; set; }
    public string? Reference { get; set; }
    public string? AttachmentPath { get; set; }
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Draft;
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
}
