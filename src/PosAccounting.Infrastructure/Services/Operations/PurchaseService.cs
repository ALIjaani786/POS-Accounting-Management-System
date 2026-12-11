using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Operations;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using static PosAccounting.Infrastructure.Services.MoneyMath;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Purchase orders, receiving, supplier payments and purchase returns.
///
/// Receipt entry:  Dr Inventory (landed cost)  Dr Sales Tax Recoverable   Cr Accounts Payable (tagged to supplier)
/// Payment entry:  Dr Accounts Payable         Cr Cash / Bank
/// Return entry:   Dr Accounts Payable (credited) and/or Dr Cash / Bank (refund received)
///                 Cr Inventory (landed cost)  Cr Sales Tax Recoverable
/// </summary>
public class PurchaseService : IPurchaseService
{
    private readonly AppDbContext _db;
    private readonly IInventoryService _inventory;
    private readonly IJournalPostingService _journals;
    private readonly IDocumentNumberService _numbers;
    private readonly IPartyBalanceService _balances;

    public PurchaseService(AppDbContext db, IInventoryService inventory, IJournalPostingService journals,
        IDocumentNumberService numbers, IPartyBalanceService balances)
    {
        _db = db;
        _inventory = inventory;
        _journals = journals;
        _numbers = numbers;
        _balances = balances;
    }

    public async Task<int> CreateAsync(CreatePurchaseRequest r, CancellationToken ct = default)
    {
        if (r.Lines.Count == 0) throw new BusinessRuleException("Add at least one product.");
        if (r.Lines.Any(l => l.Quantity <= 0)) throw new BusinessRuleException("Quantities must be greater than zero.");
        if (r.Lines.Any(l => l.UnitCost < 0 || l.DiscountAmount < 0 || l.TaxRate < 0 || l.TaxRate > 100))
            throw new BusinessRuleException("Costs, discounts and tax rates must be valid positive values.");
        if (r.InvoiceDiscount < 0 || r.ShippingCost < 0 || r.PayNow < 0) throw new BusinessRuleException("Amounts cannot be negative.");
        if (r.PayNow > 0 && !r.ReceiveNow) throw new BusinessRuleException("Receive the goods to record a payment at the same time, or pay the supplier later.");

        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == r.SupplierId && s.IsActive, ct) ?? throw new BusinessRuleException("Supplier not found.");
        var ids = r.Lines.Select(l => l.ProductId).Distinct().ToList();
        var known = await _db.Products.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        if (known.Count != ids.Count) throw new BusinessRuleException("One of the products was not found.");

        var purchase = new Purchase
        {
            SupplierId = supplier.Id,
            WarehouseId = r.WarehouseId ?? await _db.Warehouses.Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).Select(w => w.Id).FirstAsync(ct),
            OrderDate = r.OrderDate,
            SupplierInvoiceNumber = r.SupplierInvoiceNumber,
            DueDate = r.DueDate ?? (supplier.PaymentTermsDays > 0 ? r.OrderDate.AddDays(supplier.PaymentTermsDays) : null),
            Notes = r.Notes,
            Status = PurchaseStatus.Ordered,
            DiscountAmount = R2(r.InvoiceDiscount),
            ShippingCost = R2(r.ShippingCost),
        };
        foreach (var l in r.Lines)
        {
            var gross = R2(l.Quantity * l.UnitCost);
            if (l.DiscountAmount > gross) throw new BusinessRuleException("A line discount is larger than the line amount.");
            var net = gross - R2(l.DiscountAmount);
            var tax = R2(net * l.TaxRate / 100m);
            purchase.Items.Add(new PurchaseItem
            {
                ProductId = l.ProductId,
                Quantity = l.Quantity,
                UnitCost = l.UnitCost,
                DiscountAmount = R2(l.DiscountAmount),
                TaxRate = l.TaxRate,
                TaxAmount = tax,
                LineTotal = net + tax,
            });
        }
        var nets = purchase.Items.Select(i => i.LineTotal - i.TaxAmount).ToList();
        if (purchase.DiscountAmount > nets.Sum()) throw new BusinessRuleException("The invoice discount is larger than the order.");
        var discountShares = Allocate(purchase.DiscountAmount, nets);
        var shippingShares = Allocate(purchase.ShippingCost, nets);
        var idx = 0;
        foreach (var item in purchase.Items)
        {
            var landed = nets[idx] - discountShares[idx] + shippingShares[idx];
            item.LandedUnitCost = Math.Round(landed / item.Quantity, 4, MidpointRounding.AwayFromZero);
            idx++;
        }
        purchase.SubTotal = purchase.Items.Sum(i => R2(i.Quantity * i.UnitCost));
        purchase.TaxAmount = purchase.Items.Sum(i => i.TaxAmount);
        purchase.GrandTotal = nets.Sum() - purchase.DiscountAmount + purchase.ShippingCost + purchase.TaxAmount;
        if (r.PayNow > purchase.GrandTotal) throw new BusinessRuleException("The payment is more than the purchase total.");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            purchase.PurchaseNumber = await _numbers.NextAsync(DocumentKeys.Purchase, ct);
            _db.Purchases.Add(purchase);
            await _db.SaveChangesAsync(ct);
            if (r.ReceiveNow) await ReceiveAsync(purchase.Id, r.OrderDate, ct);
            if (r.PayNow > 0)
                await PaySupplierAsync(new SupplierPaymentRequest(supplier.Id, r.PayNow,
                    r.PaymentAccountId is null ? PaymentMethod.Cash : PaymentMethod.BankTransfer, r.PaymentAccountId, purchase.Id,
                    Date: r.OrderDate.ToDateTime(TimeOnly.FromDateTime(DateTime.Now))), ct);
            await tx.CommitAsync(ct);
            return purchase.Id;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }
    }

    public Task ReceiveAsync(int purchaseId, DateOnly receivedDate, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var p = await _db.Purchases.Include(x => x.Items).Include(x => x.Supplier).FirstOrDefaultAsync(x => x.Id == purchaseId, ct)
                    ?? throw new BusinessRuleException("Purchase not found.");
            if (p.Status != PurchaseStatus.Ordered) throw new BusinessRuleException($"{p.PurchaseNumber} is {p.Status} and cannot be received.");
            if (receivedDate < p.OrderDate) throw new BusinessRuleException("Goods cannot be received before the order date.");

            var when = receivedDate.ToDateTime(TimeOnly.FromDateTime(DateTime.Now));
            decimal inventoryValue = 0;
            foreach (var item in p.Items)
            {
                await _inventory.ReceiveAsync(new StockChange(item.ProductId, p.WarehouseId, item.Quantity, item.LandedUnitCost,
                    StockMovementType.Purchase, when, p.PurchaseNumber, JournalSourceType.Purchase, p.Id), ct);
                item.ReceivedQuantity = item.Quantity;
                inventoryValue += R2(item.Quantity * item.LandedUnitCost);
                var product = await _db.Products.FirstAsync(x => x.Id == item.ProductId, ct);
                product.PurchasePrice = item.UnitCost;
            }
            // Landed cost rounding can leave a cent; keep the entry balanced against the payable.
            var payable = p.GrandTotal;
            var diff = payable - p.TaxAmount - inventoryValue;
            inventoryValue += diff;

            var lines = new List<JournalLineRequest>();
            if (inventoryValue > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.Inventory, ct), inventoryValue, 0));
            if (p.TaxAmount > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.InputTax, ct), p.TaxAmount, 0));
            if (payable > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsPayable, ct), 0, payable, SupplierId: p.SupplierId));
            if (lines.Count >= 2)
            {
                var entry = await _journals.PostAsync(new JournalEntryRequest(receivedDate,
                    $"Purchase {p.PurchaseNumber} from {p.Supplier!.Name}", lines, JournalSourceType.Purchase, p.Id,
                    p.SupplierInvoiceNumber ?? p.PurchaseNumber), ct);
                p.JournalEntryId = entry.Id;
            }
            p.ReceivedDate = receivedDate;
            p.Status = PurchaseStatus.Received;
            p.PaymentStatus = p.BalanceDue <= 0 ? PaymentStatus.Paid : p.PaidAmount > 0 ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
            await _db.SaveChangesAsync(ct);
        }, ct);

    public async Task CancelAsync(int purchaseId, CancellationToken ct = default)
    {
        var p = await _db.Purchases.FirstOrDefaultAsync(x => x.Id == purchaseId, ct) ?? throw new BusinessRuleException("Purchase not found.");
        if (p.Status != PurchaseStatus.Ordered) throw new BusinessRuleException("Only orders that have not been received can be cancelled.");
        p.Status = PurchaseStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> PaySupplierAsync(SupplierPaymentRequest r, CancellationToken ct = default)
    {
        var id = 0;
        await InTransaction(async () =>
        {
            if (r.Amount <= 0) throw new BusinessRuleException("The amount must be greater than zero.");
            var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == r.SupplierId, ct) ?? throw new BusinessRuleException("Supplier not found.");
            var owed = await _balances.SupplierBalanceAsync(supplier.Id, ct);
            if (R2(r.Amount) > owed) throw new BusinessRuleException($"You only owe {supplier.Name} {owed:N2}.");

            int accountId;
            if (r.AccountId is int a)
            {
                if (!await _db.Accounts.AnyAsync(x => x.Id == a && x.IsCashOrBank && x.IsActive && !x.IsGroup, ct))
                    throw new BusinessRuleException("Choose an active cash or bank account.");
                accountId = a;
            }
            else accountId = await _journals.GetSystemAccountIdAsync(r.Method == PaymentMethod.Cash ? SystemAccounts.Cash : SystemAccounts.Bank, ct);

            var date = r.Date ?? DateTime.Now;
            var payment = new Payment
            {
                PaymentNumber = await _numbers.NextAsync(DocumentKeys.Payment, ct),
                PaymentDate = date,
                Direction = PaymentDirection.Paid,
                Method = r.Method,
                Amount = R2(r.Amount),
                AccountId = accountId,
                SupplierId = supplier.Id,
                PurchaseId = r.PurchaseId,
                Reference = r.Reference,
                Notes = r.Notes,
            };
            _db.Payments.Add(payment);
            await _db.SaveChangesAsync(ct);

            var open = await _db.Purchases.Where(p => p.SupplierId == supplier.Id && p.Status == PurchaseStatus.Received
                                                     && p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount > 0)
                .OrderBy(p => p.Id == r.PurchaseId ? 0 : 1).ThenBy(p => p.OrderDate).ToListAsync(ct);
            var left = payment.Amount;
            foreach (var p in open)
            {
                if (left <= 0) break;
                var apply = Math.Min(left, p.BalanceDue);
                p.PaidAmount += apply;
                left -= apply;
                p.PaymentStatus = p.BalanceDue <= 0 ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;
            }

            var entry = await _journals.PostAsync(new JournalEntryRequest(DateOnly.FromDateTime(date),
                $"Payment {payment.PaymentNumber} to {supplier.Name}",
                new[]
                {
                    new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsPayable, ct), payment.Amount, 0, SupplierId: supplier.Id),
                    new JournalLineRequest(accountId, 0, payment.Amount),
                }, JournalSourceType.SupplierPayment, payment.Id, r.Reference ?? payment.PaymentNumber), ct);
            payment.JournalEntryId = entry.Id;
            await _db.SaveChangesAsync(ct);
            id = payment.Id;
        }, ct);
        return id;
    }

    public async Task<ReturnResult> CreateReturnAsync(PurchaseReturnRequest r, CancellationToken ct = default)
    {
        ReturnResult? result = null;
        await InTransaction(async () =>
        {
            if (r.Lines.Count == 0 || r.Lines.All(l => l.Quantity <= 0)) throw new BusinessRuleException("Choose at least one item to return.");
            if (r.Lines.Any(l => l.Quantity < 0)) throw new BusinessRuleException("Return quantities cannot be negative.");
            if (r.Lines.GroupBy(l => l.PurchaseItemId).Any(g => g.Count() > 1)) throw new BusinessRuleException("Each line can appear only once.");
            var p = await _db.Purchases.Include(x => x.Items).Include(x => x.Supplier).FirstOrDefaultAsync(x => x.Id == r.PurchaseId, ct)
                    ?? throw new BusinessRuleException("Purchase not found.");
            if (p.Status != PurchaseStatus.Received) throw new BusinessRuleException("Only received purchases can be returned.");
            var date = r.ReturnDate ?? DateOnly.FromDateTime(DateTime.Today);
            if (date < p.ReceivedDate) throw new BusinessRuleException("A return cannot be dated before the goods were received.");

            var ret = new PurchaseReturn
            {
                ReturnNumber = await _numbers.NextAsync(DocumentKeys.PurchaseReturn, ct),
                ReturnDate = date,
                PurchaseId = p.Id,
                SupplierId = p.SupplierId,
                Reason = r.Reason,
            };
            foreach (var l in r.Lines.Where(l => l.Quantity > 0))
            {
                var item = p.Items.FirstOrDefault(i => i.Id == l.PurchaseItemId) ?? throw new BusinessRuleException("That item is not on this purchase.");
                if (l.Quantity > item.ReceivedQuantity - item.ReturnedQuantity)
                    throw new BusinessRuleException($"Only {item.ReceivedQuantity - item.ReturnedQuantity:0.###} of that item can still be returned.");
                var tax = R2(item.TaxAmount * l.Quantity / item.Quantity);
                var cost = R2(item.LandedUnitCost * l.Quantity);
                item.ReturnedQuantity += l.Quantity;
                ret.Items.Add(new PurchaseReturnItem
                {
                    PurchaseItemId = item.Id,
                    ProductId = item.ProductId,
                    Quantity = l.Quantity,
                    UnitCost = item.LandedUnitCost,
                    TaxAmount = tax,
                    LineTotal = cost + tax,
                });
            }
            ret.SubTotal = ret.Items.Sum(i => i.LineTotal - i.TaxAmount);
            ret.TaxAmount = ret.Items.Sum(i => i.TaxAmount);
            ret.TotalAmount = ret.SubTotal + ret.TaxAmount;
            ret.CreditedAmount = Math.Min(ret.TotalAmount, Math.Max(0, p.BalanceDue));
            ret.RefundReceived = ret.TotalAmount - ret.CreditedAmount;
            if (ret.RefundReceived > 0)
            {
                ret.RefundAccountId = r.RefundAccountId ?? await _journals.GetSystemAccountIdAsync(SystemAccounts.Cash, ct);
                if (!await _db.Accounts.AnyAsync(x => x.Id == ret.RefundAccountId && x.IsCashOrBank && x.IsActive, ct))
                    throw new BusinessRuleException("Choose an active cash or bank account for the refund.");
            }
            _db.PurchaseReturns.Add(ret);
            await _db.SaveChangesAsync(ct);

            var when = date.ToDateTime(TimeOnly.FromDateTime(DateTime.Now));
            foreach (var i in ret.Items)
                await _inventory.IssueAtCostAsync(new StockChange(i.ProductId, p.WarehouseId, i.Quantity, i.UnitCost,
                    StockMovementType.PurchaseReturn, when, ret.ReturnNumber, JournalSourceType.PurchaseReturn, ret.Id), ct);

            var lines = new List<JournalLineRequest>();
            if (ret.CreditedAmount > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsPayable, ct), ret.CreditedAmount, 0, "Credited by supplier", SupplierId: p.SupplierId));
            if (ret.RefundReceived > 0) lines.Add(new(ret.RefundAccountId!.Value, ret.RefundReceived, 0, "Refund received"));
            if (ret.SubTotal > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.Inventory, ct), 0, ret.SubTotal));
            if (ret.TaxAmount > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.InputTax, ct), 0, ret.TaxAmount));
            var entry = await _journals.PostAsync(new JournalEntryRequest(date,
                $"Purchase return {ret.ReturnNumber} to {p.Supplier!.Name}" + (string.IsNullOrWhiteSpace(r.Reason) ? "" : $": {r.Reason}"),
                lines, JournalSourceType.PurchaseReturn, ret.Id, ret.ReturnNumber), ct);
            ret.JournalEntryId = entry.Id;

            p.ReturnCreditAmount += ret.CreditedAmount;
            p.PaymentStatus = p.BalanceDue <= 0 ? PaymentStatus.Paid : p.PaidAmount > 0 ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
            await _db.SaveChangesAsync(ct);
            result = new ReturnResult(ret.Id, ret.ReturnNumber, ret.TotalAmount, ret.RefundReceived, ret.CreditedAmount);
        }, ct);
        return result!;
    }

    private async Task InTransaction(Func<Task> work, CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is not null)
        {
            await work();
            return;
        }
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            await work();
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }
    }
}
