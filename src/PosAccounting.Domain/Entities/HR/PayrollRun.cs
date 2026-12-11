using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class PayrollRun : BaseEntity
{
    public string PayrollNumber { get; set; } = "";
    public int Year { get; set; }
    public int Month { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public PayrollStatus Status { get; set; } = PayrollStatus.Draft;
    public decimal TotalGross { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNet { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int? PaymentJournalEntryId { get; set; }
    public JournalEntry? PaymentJournalEntry { get; set; }
    public int? PaymentAccountId { get; set; }
    public Account? PaymentAccount { get; set; }
    public DateOnly? PaidDate { get; set; }
    public ICollection<PayrollDetail> Details { get; set; } = new List<PayrollDetail>();
}
