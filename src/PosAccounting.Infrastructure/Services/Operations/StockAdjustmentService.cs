using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Operations;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Stock adjustments with their accounting:
/// - Adjustment in:  Dr Inventory, Cr Inventory Adjustments (a gain reduces cost of sales)
/// - Adjustment out / Damaged: Dr Inventory Adjustments, Cr Inventory
/// - Opening stock:  Dr Inventory, Cr Owner's Capital
/// - Transfer: moves quantity between warehouses at average cost; no journal (value is unchanged)
/// </summary>
public class StockAdjustmentService : IStockAdjustmentService
{
    private readonly AppDbContext _db;
    private readonly IInventoryService _inventory;
    private readonly IJournalPostingService _journals;
    private readonly IDocumentNumberService _numbers;

    public StockAdjustmentService(AppDbContext db, IInventoryService inventory, IJournalPostingService journals, IDocumentNumberService numbers)
    {
        _db = db;
        _inventory = inventory;
        _journals = journals;
        _numbers = numbers;
    }

    public async Task<int> CreateAsync(StockAdjustmentRequest r, CancellationToken ct = default)
    {
        var allowed = new[] { StockMovementType.AdjustmentIn, StockMovementType.AdjustmentOut, StockMovementType.Damaged,
                              StockMovementType.OpeningStock, StockMovementType.TransferOut };
        if (!allowed.Contains(r.Type)) throw new BusinessRuleException("Unsupported adjustment type.");
        if (r.Lines.Count == 0 || r.Lines.Any(l => l.Quantity <= 0)) throw new BusinessRuleException("Add at least one product with a quantity above zero.");
        if (r.Lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1)) throw new BusinessRuleException("Each product can appear only once.");
        var isTransfer = r.Type == StockMovementType.TransferOut;
        if (isTransfer && (r.ToWarehouseId is null || r.ToWarehouseId == r.WarehouseId))
            throw new BusinessRuleException("Choose a different destination warehouse for the transfer.");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var adj = new StockAdjustment
        {
            AdjustmentNumber = await _numbers.NextAsync(DocumentKeys.StockAdjustment, ct),
            AdjustmentDate = r.Date,
            Type = r.Type,
            WarehouseId = r.WarehouseId,
            ToWarehouseId = isTransfer ? r.ToWarehouseId : null,
            Reason = r.Reason,
        };
        _db.StockAdjustments.Add(adj);
        await _db.SaveChangesAsync(ct);

        var when = r.Date.ToDateTime(TimeOnly.FromDateTime(DateTime.Now));
        decimal total = 0;
        foreach (var l in r.Lines)
        {
            StockResult res;
            var change = new StockChange(l.ProductId, r.WarehouseId, l.Quantity, l.UnitCost ?? 0, r.Type, when,
                adj.AdjustmentNumber, JournalSourceType.StockAdjustment, adj.Id, r.Reason);
            if (r.Type is StockMovementType.AdjustmentIn or StockMovementType.OpeningStock)
            {
                if (l.UnitCost is null)
                {
                    var avg = await _db.Products.Where(p => p.Id == l.ProductId).Select(p => p.AverageCost).FirstAsync(ct);
                    change = change with { UnitCost = avg };
                }
                res = await _inventory.ReceiveAsync(change, ct);
            }
            else
            {
                res = await _inventory.IssueAsync(change, ct);
                if (isTransfer)
                    await _inventory.ReceiveAsync(change with { WarehouseId = r.ToWarehouseId!.Value, Type = StockMovementType.TransferIn, UnitCost = res.UnitCost }, ct);
            }
            var lineTotal = Math.Round(l.Quantity * res.UnitCost, 2, MidpointRounding.AwayFromZero);
            total += lineTotal;
            adj.Items.Add(new StockAdjustmentItem { ProductId = l.ProductId, Quantity = l.Quantity, UnitCost = res.UnitCost, TotalCost = lineTotal });
        }
        adj.TotalValue = total;
        await _db.SaveChangesAsync(ct);

        if (!isTransfer && total > 0)
        {
            var inventory = await _journals.GetSystemAccountIdAsync(SystemAccounts.Inventory, ct);
            var other = await _journals.GetSystemAccountIdAsync(
                r.Type == StockMovementType.OpeningStock ? SystemAccounts.OwnersCapital : SystemAccounts.InventoryAdjustments, ct);
            var increase = r.Type is StockMovementType.AdjustmentIn or StockMovementType.OpeningStock;
            var entry = await _journals.PostAsync(new JournalEntryRequest(r.Date,
                $"{Describe(r.Type)} {adj.AdjustmentNumber}" + (string.IsNullOrWhiteSpace(r.Reason) ? "" : $": {r.Reason}"),
                new[]
                {
                    new JournalLineRequest(inventory, increase ? total : 0, increase ? 0 : total),
                    new JournalLineRequest(other, increase ? 0 : total, increase ? total : 0),
                }, JournalSourceType.StockAdjustment, adj.Id, adj.AdjustmentNumber), ct);
            adj.JournalEntryId = entry.Id;
            await _db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);
        return adj.Id;
    }

    public static string Describe(StockMovementType t) => t switch
    {
        StockMovementType.AdjustmentIn => "Stock adjustment (in)",
        StockMovementType.AdjustmentOut => "Stock adjustment (out)",
        StockMovementType.Damaged => "Damaged goods write-off",
        StockMovementType.OpeningStock => "Opening stock",
        StockMovementType.TransferOut => "Stock transfer",
        _ => t.ToString()
    };
}
