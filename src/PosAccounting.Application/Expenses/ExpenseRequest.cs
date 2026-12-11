namespace PosAccounting.Application.Expenses;

public record ExpenseRequest(
    DateOnly ExpenseDate,
    int ExpenseCategoryId,
    string Description,
    decimal Amount,
    int PaymentAccountId,
    string? Reference = null,
    string? AttachmentPath = null);
