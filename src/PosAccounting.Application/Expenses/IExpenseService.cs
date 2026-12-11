namespace PosAccounting.Application.Expenses;

/// <summary>
/// Records business expenses. A draft can be edited; posting it debits the category's expense
/// account and credits the cash or bank account it was paid from. A posted expense is cancelled
/// with a reversal entry, never deleted.
/// </summary>
public interface IExpenseService
{
    Task<int> CreateAsync(ExpenseRequest request, bool post, CancellationToken ct = default);
    Task UpdateAsync(int expenseId, ExpenseRequest request, CancellationToken ct = default);
    Task PostAsync(int expenseId, CancellationToken ct = default);
    Task CancelAsync(int expenseId, string reason, CancellationToken ct = default);
}
