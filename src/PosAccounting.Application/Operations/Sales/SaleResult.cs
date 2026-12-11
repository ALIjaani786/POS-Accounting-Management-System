using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record SaleResult(int SaleId, string InvoiceNumber, decimal GrandTotal, decimal Paid, decimal Change, decimal BalanceDue);
