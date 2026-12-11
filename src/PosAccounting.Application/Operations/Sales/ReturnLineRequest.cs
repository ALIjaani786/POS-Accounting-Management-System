using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record ReturnLineRequest(int SaleItemId, decimal Quantity, bool Restock = true);
