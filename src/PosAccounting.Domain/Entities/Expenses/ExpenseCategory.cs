using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class ExpenseCategory : BaseEntity
{
    public string Name { get; set; } = "";
    /// <summary>The expense account this category posts to.</summary>
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public bool IsActive { get; set; } = true;
}
