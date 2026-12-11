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
/// Completes sales, returns and customer payments. Each operation is one database transaction that
/// saves the documents, moves stock, records payments and posts one balanced journal entry.
///
/// Sale entry:   Dr Cash / Bank (paid)     Dr Accounts Receivable (unpaid, tagged to customer)
///               Cr Sales Revenue (net)    Cr Sales Tax Payable
///               Dr Cost of Goods Sold     Cr Inventory (at weighted average cost)
/// Return entry: Dr Sales Returns (net)    Dr Sales Tax Payable
///               Cr Accounts Receivable (credited to invoice) and/or Cr Cash / Bank (refunded)
///               Dr Inventory              Cr Cost of Goods Sold (restocked items only)
/// </summary>
public class SalesService : ISalesService
{
    private readonly AppDbContext _db;
    private readonly IInventoryService _inventory;
    private readonly IJournalPostingService _journals;
    private readonly IDocumentNumberService _numbers;
    private readonly IPartyBalanceService _balances;
    private readonly ICurrentUserService _user;

    public SalesService(AppDbContext db, IInventoryService inventory, IJournalPostingService journals,
        IDocumentNumberService numbers, IPartyBalanceService balances, ICurrentUserService user)
    {
        _db = db;
        _inventory = inventory;
        _journals = journals;
        _numbers = numbers;
        _balances = balances;
        _user = user;
    }

    public async Task<SaleResult> CreateSaleAsync(CreateSaleRequest r, CancellationToken ct = default)
    {
        if (r.Lines.Count == 0) throw new BusinessRuleException("The cart is empty.");
        if (r.Lines.Any(l => l.Quantity <= 0)) throw new BusinessRuleException("Quantities must be greater than zero.");
        if (r.Lines.Any(l => l.DiscountAmount < 0) || r.InvoiceDiscount < 0) throw new BusinessRuleException("Discounts cannot be negative.");
        if (r.Payments.Any(p => p.Amount < 0)) throw new BusinessRuleException("Payment amounts cannot be negative.");

        var settings = await _db.BusinessSettings.AsNoTracking().FirstAsync(ct);
        var warehouseId = r.WarehouseId ?? await DefaultWarehouseAsync(ct);
        var customer = r.CustomerId is int cid
            ? await _db.Customers.FirstOrDefaultAsync(c => c.Id == cid && c.IsActive, ct) ?? throw new BusinessRuleException("Customer not found.")
            : null;

        var productIds = r.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        // ---- Price the lines -------------------------------------------------------------
        var priced = new List<(SaleLineRequest Req, Product P, decimal Gross, decimal Net, decimal Rate)>();
        foreach (var l in r.Lines)
        {
            if (!products.TryGetValue(l.ProductId, out var p)) throw new BusinessRuleException($"Product {l.ProductId} was not found.");
            if (p.Status != ProductStatus.Active) throw new BusinessRuleException($"{p.Name} is not available for sale.");
            var price = l.UnitPrice ?? p.SellingPrice;
            if (price < 0) throw new BusinessRuleException("Prices cannot be negative.");
            var gross = R2(l.Quantity * price);
            if (l.DiscountAmount > gross) throw new BusinessRuleException($"The discount on {p.Name} is larger than the line amount.");
            priced.Add((l with { UnitPrice = price }, p, gross, gross - R2(l.DiscountAmount), p.TaxRate ?? settings.DefaultTaxRate));
        }
        var netBeforeInvoiceDiscount = priced.Sum(x => x.Net);
        if (r.InvoiceDiscount > netBeforeInvoiceDiscount) throw new BusinessRuleException("The invoice discount is larger than the invoice.");
        var shares = Allocate(R2(r.InvoiceDiscount), priced.Select(x => x.Net).ToList());

        var sale = new Sale
        {
            SaleDate = r.SaleDate ?? DateTime.Now,
            CustomerId = customer?.Id,
            WarehouseId = warehouseId,
            InvoiceDiscount = R2(r.InvoiceDiscount),
            CashierId = _user.UserId,
            CashierName = _user.UserName,
            Notes = r.Notes,
        };
        decimal revenue = 0;
        for (var i = 0; i < priced.Count; i++)
        {
            var (req, p, gross, net, rate) = priced[i];
            var taxable = net - shares[i];
            decimal tax, lineRevenue;
            if (settings.PricesIncludeTax)
            {
                lineRevenue = R2(taxable / (1 + rate / 100m));
                tax = taxable - lineRevenue;
            }
            else
            {
                lineRevenue = taxable;
                tax = R2(taxable * rate / 100m);
            }
            revenue += lineRevenue;
            sale.Items.Add(new SaleItem
            {
                ProductId = p.Id,
                ProductName = p.Name,
                Quantity = req.Quantity,
                UnitPrice = req.UnitPrice!.Value,
                DiscountAmount = R2(req.DiscountAmount),
                InvoiceDiscountShare = shares[i],
                TaxRate = rate,
                TaxAmount = tax,
                LineTotal = lineRevenue + tax,
            });
        }
        sale.SubTotal = priced.Sum(x => x.Gross);
        sale.ItemDiscountTotal = sale.Items.Sum(i => i.DiscountAmount);
        sale.TaxAmount = sale.Items.Sum(i => i.TaxAmount);
        sale.GrandTotal = sale.Items.Sum(i => i.LineTotal);

        // ---- Payments ----------------------------------------------------------------------
        var nonCash = r.Payments.Where(p => p.Method != PaymentMethod.Cash && p.Amount > 0).ToList();
        var cashTendered = r.Payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount);
        var nonCashTotal = nonCash.Sum(p => p.Amount);
        if (nonCashTotal > sale.GrandTotal) throw new BusinessRuleException("Card and bank payments cannot be more than the invoice total.");
        var cashApplied = Math.Min(cashTendered, sale.GrandTotal - nonCashTotal);
        sale.ChangeGiven = cashTendered - cashApplied;
        sale.PaidAmount = nonCashTotal + cashApplied;
        var due = sale.GrandTotal - sale.PaidAmount;

        if (due > 0)
        {
            if (customer is null || customer.IsWalkIn)
                throw new BusinessRuleException($"{due:N2} is still unpaid. Select a registered customer to sell on credit, or take full payment.");
            var outstanding = await _balances.CustomerBalanceAsync(customer.Id, ct);
            if (outstanding + due > customer.CreditLimit)
                throw new BusinessRuleException($"This would take {customer.Name} to {outstanding + due:N2}, over their credit limit of {customer.CreditLimit:N2}.");
        }
        sale.PaymentStatus = due == 0 ? PaymentStatus.Paid : sale.PaidAmount > 0 ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
        sale.Status = due == 0 ? SaleStatus.Completed : sale.PaidAmount > 0 ? SaleStatus.PartiallyPaid : SaleStatus.Unpaid;

        // ---- Save everything in one transaction ------------------------------------------
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            sale.InvoiceNumber = await _numbers.NextAsync(DocumentKeys.Sale, ct);
            _db.Sales.Add(sale);
            await _db.SaveChangesAsync(ct);

            decimal cogs = 0;
            foreach (var item in sale.Items)
            {
                var res = await _inventory.IssueAsync(new StockChange(item.ProductId, warehouseId, item.Quantity, 0,
                    StockMovementType.Sale, sale.SaleDate, sale.InvoiceNumber, JournalSourceType.Sale, sale.Id), ct);
                item.UnitCost = res.UnitCost;
                cogs += R2(item.Quantity * res.UnitCost);
            }
            sale.CostOfGoodsSold = cogs;

            var lines = new List<JournalLineRequest>();
            var payments = new List<Payment>();
            if (cashApplied > 0)
                payments.Add(await NewReceiptAsync(PaymentMethod.Cash, cashApplied, await _journals.GetSystemAccountIdAsync(SystemAccounts.Cash, ct), null, sale, ct));
            foreach (var p in nonCash)
                payments.Add(await NewReceiptAsync(p.Method, p.Amount, await ResolveAccountAsync(p.Method, p.AccountId, ct), p.Reference, sale, ct));
            foreach (var g in payments.GroupBy(p => p.AccountId))
                lines.Add(new JournalLineRequest(g.Key, g.Sum(p => p.Amount), 0, "Payment received"));
            if (due > 0)
                lines.Add(new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsReceivable, ct), due, 0, "Sold on credit", CustomerId: customer!.Id));
            if (revenue > 0)
                lines.Add(new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.SalesRevenue, ct), 0, revenue));
            if (sale.TaxAmount > 0)
                lines.Add(new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.SalesTaxPayable, ct), 0, sale.TaxAmount));
            if (cogs > 0)
            {
                lines.Add(new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.CostOfGoodsSold, ct), cogs, 0));
                lines.Add(new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.Inventory, ct), 0, cogs));
            }

            if (lines.Count >= 2)
            {
                var entry = await _journals.PostAsync(new JournalEntryRequest(DateOnly.FromDateTime(sale.SaleDate),
                    $"Sale {sale.InvoiceNumber}" + (customer is { IsWalkIn: false } ? $" to {customer.Name}" : ""),
                    lines, JournalSourceType.Sale, sale.Id, sale.InvoiceNumber), ct);
                sale.JournalEntryId = entry.Id;
                foreach (var p in payments) p.JournalEntryId = entry.Id;
            }
            _db.Payments.AddRange(payments);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }
        return new SaleResult(sale.Id, sale.InvoiceNumber, sale.GrandTotal, sale.PaidAmount, sale.ChangeGiven, due);
    }

    public async Task<ReturnResult> CreateReturnAsync(SalesReturnRequest r, CancellationToken ct = default)
    {
        if (r.Lines.Count == 0 || r.Lines.All(l => l.Quantity <= 0)) throw new BusinessRuleException("Choose at least one item to return.");
        if (r.Lines.Any(l => l.Quantity < 0)) throw new BusinessRuleException("Return quantities cannot be negative.");
        if (r.Lines.GroupBy(l => l.SaleItemId).Any(g => g.Count() > 1)) throw new BusinessRuleException("Each invoice line can appear only once.");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var sale = await _db.Sales.Include(s => s.Items).Include(s => s.Customer).FirstOrDefaultAsync(s => s.Id == r.SaleId, ct)
                       ?? throw new BusinessRuleException("Sale not found.");
            if (sale.Status == SaleStatus.Void) throw new BusinessRuleException("This sale was voided.");
            var date = r.ReturnDate ?? DateTime.Now;
            if (date < sale.SaleDate.Date) throw new BusinessRuleException("A return cannot be dated before the sale.");

            var ret = new SalesReturn
            {
                ReturnNumber = await _numbers.NextAsync(DocumentKeys.SalesReturn, ct),
                ReturnDate = date,
                SaleId = sale.Id,
                CustomerId = sale.CustomerId,
                Reason = r.Reason,
            };
            foreach (var l in r.Lines.Where(l => l.Quantity > 0))
            {
                var item = sale.Items.FirstOrDefault(i => i.Id == l.SaleItemId) ?? throw new BusinessRuleException("That item is not on this invoice.");
                if (l.Quantity > item.Quantity - item.ReturnedQuantity)
                    throw new BusinessRuleException($"Only {item.Quantity - item.ReturnedQuantity:0.###} of {item.ProductName} can still be returned.");
                // Refund exactly what was charged for those units, including their share of discounts and tax.
                var isAll = l.Quantity == item.Quantity - item.ReturnedQuantity;
                var lineTotal = isAll ? item.LineTotal - AlreadyReturned(item, i => i.LineTotal) : R2(item.LineTotal * l.Quantity / item.Quantity);
                var tax = isAll ? item.TaxAmount - AlreadyReturned(item, i => i.TaxAmount) : R2(item.TaxAmount * l.Quantity / item.Quantity);
                item.ReturnedQuantity += l.Quantity;
                ret.Items.Add(new SalesReturnItem
                {
                    SaleItemId = item.Id,
                    SaleItem = item,
                    ProductId = item.ProductId,
                    Quantity = l.Quantity,
                    UnitPrice = item.UnitPrice,
                    TaxAmount = tax,
                    LineTotal = lineTotal,
                    UnitCost = item.UnitCost,
                    Restock = l.Restock,
                });
            }
            ret.TotalAmount = ret.Items.Sum(i => i.LineTotal);
            ret.TaxAmount = ret.Items.Sum(i => i.TaxAmount);
            ret.SubTotal = ret.TotalAmount - ret.TaxAmount;
            ret.CostOfGoodsReturned = ret.Items.Where(i => i.Restock).Sum(i => R2(i.Quantity * i.UnitCost));

            // Reduce what the customer still owes first; refund only the rest.
            ret.CreditedAmount = Math.Min(ret.TotalAmount, Math.Max(0, sale.BalanceDue));
            ret.RefundAmount = ret.TotalAmount - ret.CreditedAmount;
            if (ret.RefundAmount > 0)
            {
                ret.RefundAccountId = r.RefundAccountId ?? await _journals.GetSystemAccountIdAsync(SystemAccounts.Cash, ct);
                await EnsureCashOrBankAsync(ret.RefundAccountId.Value, ct);
            }
            _db.SalesReturns.Add(ret);
            await _db.SaveChangesAsync(ct);

            foreach (var i in ret.Items.Where(i => i.Restock))
                await _inventory.ReceiveAsync(new StockChange(i.ProductId, sale.WarehouseId, i.Quantity, i.UnitCost,
                    StockMovementType.SaleReturn, date, ret.ReturnNumber, JournalSourceType.SaleReturn, ret.Id), ct);

            var lines = new List<JournalLineRequest>();
            if (ret.SubTotal > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.SalesReturns, ct), ret.SubTotal, 0));
            if (ret.TaxAmount > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.SalesTaxPayable, ct), ret.TaxAmount, 0));
            if (ret.CreditedAmount > 0) lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsReceivable, ct), 0, ret.CreditedAmount, "Credited to invoice", CustomerId: sale.CustomerId));
            if (ret.RefundAmount > 0) lines.Add(new(ret.RefundAccountId!.Value, 0, ret.RefundAmount, "Refund paid"));
            if (ret.CostOfGoodsReturned > 0)
            {
                lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.Inventory, ct), ret.CostOfGoodsReturned, 0));
                lines.Add(new(await _journals.GetSystemAccountIdAsync(SystemAccounts.CostOfGoodsSold, ct), 0, ret.CostOfGoodsReturned));
            }
            if (lines.Count >= 2)
            {
                var entry = await _journals.PostAsync(new JournalEntryRequest(DateOnly.FromDateTime(date),
                    $"Return {ret.ReturnNumber} on {sale.InvoiceNumber}" + (string.IsNullOrWhiteSpace(r.Reason) ? "" : $": {r.Reason}"),
                    lines, JournalSourceType.SaleReturn, ret.Id, ret.ReturnNumber), ct);
                ret.JournalEntryId = entry.Id;
            }

            sale.ReturnCreditAmount += ret.CreditedAmount;
            var allReturned = sale.Items.All(i => i.ReturnedQuantity >= i.Quantity);
            sale.Status = allReturned ? SaleStatus.Returned : SaleStatus.PartiallyReturned;
            sale.PaymentStatus = sale.BalanceDue <= 0 ? PaymentStatus.Paid : sale.PaidAmount > 0 ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new ReturnResult(ret.Id, ret.ReturnNumber, ret.TotalAmount, ret.RefundAmount, ret.CreditedAmount);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }

        decimal AlreadyReturned(SaleItem item, Func<SalesReturnItem, decimal> f)
            => _db.SalesReturnItems.Where(x => x.SaleItemId == item.Id).AsEnumerable().Sum(f);
    }

    public async Task<int> ReceivePaymentAsync(CustomerPaymentRequest r, CancellationToken ct = default)
    {
        if (r.Amount <= 0) throw new BusinessRuleException("The amount must be greater than zero.");
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == r.CustomerId, ct) ?? throw new BusinessRuleException("Customer not found.");
        var balance = await _balances.CustomerBalanceAsync(customer.Id, ct);
        if (r.Amount > balance) throw new BusinessRuleException($"{customer.Name} only owes {balance:N2}.");
        var accountId = await ResolveAccountAsync(r.Method, r.AccountId, ct);
        var date = r.Date ?? DateTime.Now;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var payment = new Payment
            {
                PaymentNumber = await _numbers.NextAsync(DocumentKeys.Receipt, ct),
                PaymentDate = date,
                Direction = PaymentDirection.Received,
                Method = r.Method,
                Amount = R2(r.Amount),
                AccountId = accountId,
                CustomerId = customer.Id,
                SaleId = r.SaleId,
                Reference = r.Reference,
                Notes = r.Notes,
            };
            _db.Payments.Add(payment);
            await _db.SaveChangesAsync(ct);

            // Apply to the chosen invoice first, then to the oldest unpaid invoices.
            var open = await _db.Sales.Where(s => s.CustomerId == customer.Id && s.Status != SaleStatus.Void
                                                 && s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount > 0)
                .OrderBy(s => s.Id == r.SaleId ? 0 : 1).ThenBy(s => s.SaleDate).ToListAsync(ct);
            var left = payment.Amount;
            foreach (var s in open)
            {
                if (left <= 0) break;
                var apply = Math.Min(left, s.BalanceDue);
                s.PaidAmount += apply;
                left -= apply;
                s.PaymentStatus = s.BalanceDue <= 0 ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;
                if (s.Status is SaleStatus.Unpaid or SaleStatus.PartiallyPaid)
                    s.Status = s.BalanceDue <= 0 ? SaleStatus.Completed : SaleStatus.PartiallyPaid;
            }

            var entry = await _journals.PostAsync(new JournalEntryRequest(DateOnly.FromDateTime(date),
                $"Payment {payment.PaymentNumber} from {customer.Name}",
                new[]
                {
                    new JournalLineRequest(accountId, payment.Amount, 0),
                    new JournalLineRequest(await _journals.GetSystemAccountIdAsync(SystemAccounts.AccountsReceivable, ct), 0, payment.Amount, CustomerId: customer.Id),
                }, JournalSourceType.CustomerPayment, payment.Id, r.Reference ?? payment.PaymentNumber), ct);
            payment.JournalEntryId = entry.Id;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return payment.Id;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }
    }

    // ------------------------------------------------------------------

    private async Task<Payment> NewReceiptAsync(PaymentMethod method, decimal amount, int accountId, string? reference, Sale sale, CancellationToken ct)
        => new()
        {
            PaymentNumber = await _numbers.NextAsync(DocumentKeys.Receipt, ct),
            PaymentDate = sale.SaleDate,
            Direction = PaymentDirection.Received,
            Method = method,
            Amount = amount,
            AccountId = accountId,
            CustomerId = sale.CustomerId,
            SaleId = sale.Id,
            Reference = reference,
        };

    /// <summary>Cash goes to the cash drawer; card, transfer and cheque go to the chosen bank account, or the default bank.</summary>
    internal async Task<int> ResolveAccountAsync(PaymentMethod method, int? accountId, CancellationToken ct)
    {
        if (accountId is int id)
        {
            await EnsureCashOrBankAsync(id, ct);
            return id;
        }
        return await _journals.GetSystemAccountIdAsync(method == PaymentMethod.Cash ? SystemAccounts.Cash : SystemAccounts.Bank, ct);
    }

    private async Task EnsureCashOrBankAsync(int accountId, CancellationToken ct)
    {
        if (!await _db.Accounts.AnyAsync(a => a.Id == accountId && a.IsCashOrBank && a.IsActive && !a.IsGroup, ct))
            throw new BusinessRuleException("Choose an active cash or bank account.");
    }

    private async Task<int> DefaultWarehouseAsync(CancellationToken ct)
        => await _db.Warehouses.Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Id).Select(w => (int?)w.Id).FirstOrDefaultAsync(ct)
           ?? throw new BusinessRuleException("No active warehouse is set up.");
}
