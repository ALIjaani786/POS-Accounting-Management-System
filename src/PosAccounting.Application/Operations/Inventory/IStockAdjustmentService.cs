using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public interface IStockAdjustmentService
{
    /// <summary>
    /// Posts an adjustment in, adjustment out, damaged goods write-off, opening stock or transfer,
    /// with its accounting entry, in one transaction.
    /// </summary>
    Task<int> CreateAsync(StockAdjustmentRequest request, CancellationToken ct = default);
}
