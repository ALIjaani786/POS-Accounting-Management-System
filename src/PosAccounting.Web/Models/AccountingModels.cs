using System.ComponentModel.DataAnnotations;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Web.Models;

public class AccountTreeRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public AccountSubType SubType { get; set; }
    public int? ParentId { get; set; }
    public int Depth { get; set; }
    public bool IsGroup { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; }
    public bool IsCashOrBank { get; set; }
    public string? SystemKey { get; set; }
    /// <summary>Balance in the account's normal direction, including children for group accounts.</summary>
    public decimal Balance { get; set; }
}

public class AccountEditViewModel
{
    public int? Id { get; set; }
    [Required, StringLength(20), RegularExpression(@"^[0-9A-Za-z\-\.]+$", ErrorMessage = "Use letters, digits, dots or dashes only.")]
    public string Code { get; set; } = "";
    [Required, StringLength(150)] public string Name { get; set; } = "";
    [Display(Name = "Parent account")] public int? ParentId { get; set; }
    public AccountType Type { get; set; } = AccountType.Asset;
    [Display(Name = "Classification")] public AccountSubType SubType { get; set; }
    [Display(Name = "Cash flow section")] public CashFlowCategory CashFlowCategory { get; set; } = CashFlowCategory.Operating;
    [Display(Name = "Group (header) account")] public bool IsGroup { get; set; }
    [Display(Name = "Cash or bank account")] public bool IsCashOrBank { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
    [StringLength(500)] public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public bool HasPostings { get; set; }
    public List<(int Id, string Label, AccountType Type)> ParentOptions { get; set; } = new();
}

public class SettingsViewModel
{
    [Required, StringLength(150), Display(Name = "Business name")] public string BusinessName { get; set; } = "";
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [StringLength(50), Display(Name = "Tax registration number (NTN/STRN)")] public string? TaxNumber { get; set; }
    [Required, StringLength(3), Display(Name = "Currency code")] public string CurrencyCode { get; set; } = "PKR";
    [Required, StringLength(5), Display(Name = "Currency symbol")] public string CurrencySymbol { get; set; } = "Rs";
    [Range(0, 100), Display(Name = "Default sales tax (GST) %")] public decimal DefaultTaxRate { get; set; }
    [Display(Name = "Selling prices include tax")] public bool PricesIncludeTax { get; set; }
    [StringLength(500), Display(Name = "Receipt header")] public string? ReceiptHeader { get; set; }
    [StringLength(500), Display(Name = "Receipt footer")] public string? ReceiptFooter { get; set; }
    [Display(Name = "Manual journals need approval before posting")] public bool RequireJournalApproval { get; set; }
    [Display(Name = "Allow selling below zero stock")] public bool AllowNegativeStock { get; set; }
    [Range(1, 12), Display(Name = "Fiscal year starts in month")] public int FiscalYearStartMonth { get; set; } = 7;
}

public record JournalListItem(int Id, string EntryNumber, DateOnly EntryDate, string Description, string? Reference,
    PosAccounting.Domain.Enums.JournalSourceType SourceType, PosAccounting.Domain.Enums.JournalStatus Status, decimal Amount, string? CreatedBy);

public record JournalFormLine(int AccountId, decimal Debit, decimal Credit, string? Description, int? CustomerId, int? SupplierId, int? EmployeeId);

public class JournalForm
{
    public int? Id { get; set; }
    public string? EntryNumber { get; set; }
    public DateOnly EntryDate { get; set; }
    public string? Description { get; set; }
    public string? Reference { get; set; }
    public List<JournalFormLine> Lines { get; set; } = new();
    /// <summary>draft, submit or post.</summary>
    public string Action { get; set; } = "draft";
}

public record AccountOption(int Id, string Code, string Name, bool IsGroup);

public class ExpenseForm
{
    public int? Id { get; set; }
    [System.ComponentModel.DataAnnotations.Display(Name = "Date")] public DateOnly ExpenseDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [System.ComponentModel.DataAnnotations.Display(Name = "Category")] public int ExpenseCategoryId { get; set; }
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500)] public string Description { get; set; } = "";
    [System.ComponentModel.DataAnnotations.Range(0.01, 999999999)] public decimal Amount { get; set; }
    [System.ComponentModel.DataAnnotations.Display(Name = "Paid from")] public int PaymentAccountId { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(100)] public string? Reference { get; set; }
    [System.ComponentModel.DataAnnotations.Display(Name = "Receipt or bill (optional)")] public IFormFile? Attachment { get; set; }
    public string? AttachmentPath { get; set; }
    public bool PostNow { get; set; } = true;
}
