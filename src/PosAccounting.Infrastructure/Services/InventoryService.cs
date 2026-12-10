using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Common;
using PosAccounting.Application.Operations;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

public class InventoryService : IInventoryService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUserService _user;

    public InventoryService(AppDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<StockResult> ReceiveAsync(StockChange c, CancellationToken ct = default)
    {
        var (product, item, totalQty) = await LockAsync(c, ct);
        if (c.UnitCost < 0) throw new BusinessRuleException("Unit cost cannot be negative.");

        // Weighted average: (existing value + incoming value) / (existing qty + incoming qty).
        // Negative stock carries no value, so it is ignored when averaging.
        var existingValue = Math.Max(totalQty, 0) * product.AverageCost;
        var newTotal = Math.Max(totalQty, 0) + c.Quantity;
        product.AverageCost = newTotal > 0
            ? Math.Round((existingValue + c.Quantity * c.UnitCost) / newTotal, 4, MidpointRounding.AwayFromZero)
            : c.UnitCost;

        item.Quantity += c.Quantity;
        AddMovement(c, item, product, c.Quantity, 0, c.UnitCost);
        await _db.SaveChangesAsync(ct);
        return new StockResult(c.UnitCost, item.Quantity, product.AverageCost);
    }

    public async Task<StockResult> IssueAsync(StockChange c, CancellationToken ct = default)
    {
        var (product, item, _) = await LockAsync(c, ct);
        await EnsureAvailableAsync(product, item, c.Quantity, ct);
        var cost = product.AverageCost;
        item.Quantity -= c.Quantity;
        AddMovement(c, item, product, 0, c.Quantity, cost);
        await _db.SaveChangesAsync(ct);
        return new StockResult(cost, item.Quantity, product.AverageCost);
    }

    public async Task<StockResult> IssueAtCostAsync(StockChange c, CancellationToken ct = default)
    {
        var (product, item, totalQty) = await LockAsync(c, ct);
        await EnsureAvailableAsync(product, item, c.Quantity, ct);
        var remaining = totalQty - c.Quantity;
        if (remaining > 0)
        {
            var value = totalQty * product.AverageCost - c.Quantity * c.UnitCost;
            product.AverageCost = Math.Max(0, Math.Round(value / remaining, 4, MidpointRounding.AwayFromZero));
        }
        item.Quantity -= c.Quantity;
        AddMovement(c, item, product, 0, c.Quantity, c.UnitCost);
        await _db.SaveChangesAsync(ct);
        return new StockResult(c.UnitCost, item.Quantity, product.AverageCost);
    }

    public async Task<decimal> QuantityOnHandAsync(int productId, int? warehouseId = null, CancellationToken ct = default)
        => await _db.Inventory.Where(i => i.ProductId == productId && (warehouseId == null || i.WarehouseId == warehouseId))
            .SumAsync(i => (decimal?)i.Quantity, ct) ?? 0;

    // ------------------------------------------------------------------

    /// <summary>
    /// Locks the product's stock rows for the rest of the transaction, so two tills selling the same
    /// item cannot both read the same quantity and average cost.
    /// </summary>
    private async Task<(Product product, InventoryItem item, decimal totalQty)> LockAsync(StockChange c, CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Stock changes must run inside a database transaction.");
        if (c.Quantity <= 0) throw new BusinessRuleException("Quantity must be greater than zero.");

        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT Id FROM Products WITH (UPDLOCK, ROWLOCK) WHERE Id = {c.ProductId}", ct);

        var product = await _db.Products.Include(p => p.Unit).FirstOrDefaultAsync(p => p.Id == c.ProductId, ct)
                      ?? throw new BusinessRuleException($"Product {c.ProductId} was not found.");
        await _db.Entry(product).ReloadAsync(ct);
        if (product.Unit is { AllowsFractions: false } && c.Quantity != Math.Floor(c.Quantity))
            throw new BusinessRuleException($"{product.Name} is sold in whole {product.Unit.Name.ToLowerInvariant()}s only.");

        if (!await _db.Warehouses.AnyAsync(w => w.Id == c.WarehouseId && w.IsActive, ct))
            throw new BusinessRuleException("The warehouse was not found or is inactive.");

        var item = await _db.Inventory.FirstOrDefaultAsync(i => i.ProductId == c.ProductId && i.WarehouseId == c.WarehouseId, ct);
        if (item is null)
        {
            item = new InventoryItem { ProductId = c.ProductId, WarehouseId = c.WarehouseId };
            _db.Inventory.Add(item);
        }
        else
        {
            await _db.Entry(item).ReloadAsync(ct);
        }

        var totalQty = await _db.Inventory.Where(i => i.ProductId == c.ProductId).SumAsync(i => (decimal?)i.Quantity, ct) ?? 0;
        return (product, item, totalQty);
    }

    private async Task EnsureAvailableAsync(Product product, InventoryItem item, decimal qty, CancellationToken ct)
    {
        if (item.Quantity >= qty) return;
        var allowNegative = await _db.BusinessSettings.Select(s => s.AllowNegativeStock).FirstOrDefaultAsync(ct);
        if (!allowNegative)
            throw new BusinessRuleException($"Not enough stock of {product.Name}: {item.Quantity:0.###} available, {qty:0.###} needed.");
    }

    private void AddMovement(StockChange c, InventoryItem item, Product product, decimal qtyIn, decimal qtyOut, decimal unitCost)
    {
        _db.StockMovements.Add(new StockMovement
        {
            MovementDate = c.Date,
            ProductId = c.ProductId,
            WarehouseId = c.WarehouseId,
            Type = c.Type,
            QuantityIn = qtyIn,
            QuantityOut = qtyOut,
            UnitCost = unitCost,
            TotalCost = Math.Round((qtyIn + qtyOut) * unitCost, 2, MidpointRounding.AwayFromZero),
            BalanceQuantity = item.Quantity,
            AverageCostAfter = product.AverageCost,
            Reference = c.Reference,
            SourceType = c.SourceType,
            SourceId = c.SourceId,
            Notes = c.Notes,
            CreatedBy = _user.UserName ?? "system",
        });
    }
}
