namespace PosAccounting.Domain.Enums;

public enum PayrollStatus
{
    Draft = 1,
    Processed = 2,   // salary expense and liability posted
    Paid = 3         // liability settled from cash or bank
}
