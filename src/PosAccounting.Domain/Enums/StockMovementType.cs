namespace PosAccounting.Domain.Enums;

public enum StockMovementType
{
    OpeningStock = 1,
    Purchase = 2,
    Sale = 3,
    SaleReturn = 4,
    PurchaseReturn = 5,
    AdjustmentIn = 6,
    AdjustmentOut = 7,
    TransferIn = 8,
    TransferOut = 9,
    Damaged = 10
}
