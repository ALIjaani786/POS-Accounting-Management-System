using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Operations;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

/// <summary>
/// End-to-end checks that sales, purchases, returns, payments and stock adjustments keep stock,
/// weighted average cost and the general ledger in step.
/// </summary>
[Collection("ops")]
public class OperationsTests
{
    private readonly OperationsDatabaseFixture _fx;
    public OperationsTests(OperationsDatabaseFixture fx) => _fx = fx;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private sealed class Ctx : IAsyncDisposable
    {
        public required AsyncServiceScope Scope;
        public AppDbContext Db => Scope.ServiceProvider.GetRequiredService<AppDbContext>();
        public ISalesService Sales => Scope.ServiceProvider.GetRequiredService<ISalesService>();
        public IPurchaseService Purchases => Scope.ServiceProvider.GetRequiredService<IPurchaseService>();
        public IInventoryService Inventory => Scope.ServiceProvider.GetRequiredService<IInventoryService>();
        public IStockAdjustmentService Adjustments => Scope.ServiceProvider.GetRequiredService<IStockAdjustmentService>();
        public IPartyBalanceService Balances => Scope.ServiceProvider.GetRequiredService<IPartyBalanceService>();
        public IJournalPostingService Journals => Scope.ServiceProvider.GetRequiredService<IJournalPostingService>();
        public ValueTask DisposeAsync() => Scope.DisposeAsync();

        public async Task<decimal> AccountBalance(string key)
            => await Db.JournalEntryLines.Where(l => l.Account!.SystemKey == key && (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed))
                .SumAsync(l => (decimal?)(l.Debit - l.Credit)) ?? 0;
    }

    private Ctx New() => new() { Scope = _fx.NewScope() };

    private static async Task<Product> NewProduct(Ctx c, decimal price, decimal? taxRate = 0)
    {
        var p = new Product
        {
            Name = "Item " + Guid.NewGuid().ToString("N")[..6],
            Sku = "SKU-" + Guid.NewGuid().ToString("N")[..8],
            CategoryId = await c.Db.Categories.Select(x => x.Id).FirstAsync(),
            UnitId = await c.Db.Units.Where(u => u.Name == "Piece").Select(u => u.Id).FirstAsync(),
            SellingPrice = price,
            TaxRate = taxRate,
            MinimumStockLevel = 2,
        };
        c.Db.Products.Add(p);
        await c.Db.SaveChangesAsync();
        return p;
    }

    private static async Task<Supplier> NewSupplier(Ctx c)
    {
        var s = new Supplier { Code = "S" + Guid.NewGuid().ToString("N")[..8], Name = "Supplier " + Guid.NewGuid().ToString("N")[..4] };
        c.Db.Suppliers.Add(s);
        await c.Db.SaveChangesAsync();
        return s;
    }

    private static async Task<Customer> NewCustomer(Ctx c, decimal creditLimit)
    {
        var cu = new Customer { Code = "C" + Guid.NewGuid().ToString("N")[..8], Name = "Customer " + Guid.NewGuid().ToString("N")[..4], CreditLimit = creditLimit };
        c.Db.Customers.Add(cu);
        await c.Db.SaveChangesAsync();
        return cu;
    }

    private static async Task<int> Buy(Ctx c, Supplier s, Product p, decimal qty, decimal cost, decimal taxRate = 0, bool receive = true, decimal payNow = 0)
        => await c.Purchases.CreateAsync(new CreatePurchaseRequest(s.Id, new[] { new PurchaseLineRequest(p.Id, qty, cost, 0, taxRate) },
            Today, ReceiveNow: receive, PayNow: payNow));

    private static async Task AssertLedgerBalances(Ctx c)
    {
        var totals = await c.Db.JournalEntryLines.Where(l => l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed).GroupBy(_ => 1).Select(g => new { D = g.Sum(l => l.Debit), C = g.Sum(l => l.Credit) }).FirstAsync();
        Assert.Equal(totals.D, totals.C);
    }

    [Fact]
    public async Task Receiving_a_purchase_adds_stock_at_weighted_average_cost_and_posts_payable()
    {
        await using var c = New();
        var p = await NewProduct(c, 150);
        var s = await NewSupplier(c);
        var apBefore = await c.AccountBalance(SystemAccounts.AccountsPayable);

        await Buy(c, s, p, 10, 100);               // 10 @ 100
        await Buy(c, s, p, 30, 120, taxRate: 18);   // 30 @ 120 + 18% input tax

        var product = await c.Db.Products.AsNoTracking().SingleAsync(x => x.Id == p.Id);
        Assert.Equal(115m, product.AverageCost);   // (1000 + 3600) / 40
        Assert.Equal(40m, await c.Inventory.QuantityOnHandAsync(p.Id));
        Assert.Equal(1000m + 3600m + 648m, await c.Balances.SupplierBalanceAsync(s.Id));
        Assert.Equal(-(1000m + 3600m + 648m), await c.AccountBalance(SystemAccounts.AccountsPayable) - apBefore);
        Assert.Equal(2, await c.Db.StockMovements.CountAsync(m => m.ProductId == p.Id && m.Type == StockMovementType.Purchase));
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Invoice_discount_and_shipping_are_spread_into_landed_cost()
    {
        await using var c = New();
        var a = await NewProduct(c, 100);
        var b = await NewProduct(c, 100);
        var s = await NewSupplier(c);
        var id = await c.Purchases.CreateAsync(new CreatePurchaseRequest(s.Id,
            new[] { new PurchaseLineRequest(a.Id, 10, 30), new PurchaseLineRequest(b.Id, 10, 70) },
            Today, InvoiceDiscount: 100, ShippingCost: 50, ReceiveNow: true));
        var purchase = await c.Db.Purchases.AsNoTracking().Include(x => x.Items).SingleAsync(x => x.Id == id);
        Assert.Equal(950m, purchase.GrandTotal);                         // 1000 - 100 + 50
        Assert.Equal(28.5m, purchase.Items.Single(i => i.ProductId == a.Id).LandedUnitCost);  // (300 - 30 + 15) / 10
        Assert.Equal(66.5m, purchase.Items.Single(i => i.ProductId == b.Id).LandedUnitCost);  // (700 - 70 + 35) / 10
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Cash_sale_deducts_stock_posts_revenue_tax_and_cost_and_gives_change()
    {
        await using var c = New();
        var p = await NewProduct(c, 200, taxRate: 18);
        await Buy(c, await NewSupplier(c), p, 10, 120);
        var cashBefore = await c.AccountBalance(SystemAccounts.Cash);
        var salesBefore = await c.AccountBalance(SystemAccounts.SalesRevenue);

        var result = await c.Sales.CreateSaleAsync(new CreateSaleRequest(
            new[] { new SaleLineRequest(p.Id, 3, DiscountAmount: 50) },          // 600 - 50 = 550, +18% = 649
            new[] { new TenderRequest(PaymentMethod.Cash, 1000) }));

        Assert.Equal(649m, result.GrandTotal);
        Assert.Equal(351m, result.Change);
        Assert.Equal(0m, result.BalanceDue);
        Assert.Equal(7m, await c.Inventory.QuantityOnHandAsync(p.Id));
        Assert.Equal(649m, await c.AccountBalance(SystemAccounts.Cash) - cashBefore);
        Assert.Equal(-550m, await c.AccountBalance(SystemAccounts.SalesRevenue) - salesBefore);

        var sale = await c.Db.Sales.AsNoTracking().Include(s => s.JournalEntry).ThenInclude(j => j!.Lines).SingleAsync(s => s.Id == result.SaleId);
        Assert.Equal(360m, sale.CostOfGoodsSold);
        Assert.Equal(JournalStatus.Posted, sale.JournalEntry!.Status);
        Assert.Equal(sale.JournalEntry.Lines.Sum(l => l.Debit), sale.JournalEntry.Lines.Sum(l => l.Credit));
        Assert.Single(await c.Db.Payments.Where(x => x.SaleId == sale.Id).ToListAsync());
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Prices_including_tax_are_split_correctly()
    {
        await using var c = New();
        var settings = await c.Db.BusinessSettings.FirstAsync();
        settings.PricesIncludeTax = true;
        await c.Db.SaveChangesAsync();
        try
        {
            var p = await NewProduct(c, 118, taxRate: 18);
            await Buy(c, await NewSupplier(c), p, 5, 50);
            var r = await c.Sales.CreateSaleAsync(new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 1) },
                new[] { new TenderRequest(PaymentMethod.Card, 118) }));
            var sale = await c.Db.Sales.AsNoTracking().SingleAsync(s => s.Id == r.SaleId);
            Assert.Equal(118m, sale.GrandTotal);
            Assert.Equal(18m, sale.TaxAmount);
        }
        finally
        {
            settings.PricesIncludeTax = false;
            await c.Db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Split_payment_and_credit_balance_go_to_the_right_accounts()
    {
        await using var c = New();
        var p = await NewProduct(c, 1000);
        await Buy(c, await NewSupplier(c), p, 5, 600);
        var customer = await NewCustomer(c, creditLimit: 5000);
        var bankBefore = await c.AccountBalance(SystemAccounts.Bank);

        var r = await c.Sales.CreateSaleAsync(new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 2) },
            new[] { new TenderRequest(PaymentMethod.Cash, 500), new TenderRequest(PaymentMethod.Card, 700) }, customer.Id));

        Assert.Equal(800m, r.BalanceDue);
        Assert.Equal(800m, await c.Balances.CustomerBalanceAsync(customer.Id));
        Assert.Equal(700m, await c.AccountBalance(SystemAccounts.Bank) - bankBefore);
        var sale = await c.Db.Sales.AsNoTracking().SingleAsync(s => s.Id == r.SaleId);
        Assert.Equal(PaymentStatus.PartiallyPaid, sale.PaymentStatus);

        // Pay off the balance later.
        await c.Sales.ReceivePaymentAsync(new CustomerPaymentRequest(customer.Id, 800, PaymentMethod.Cash));
        Assert.Equal(0m, await c.Balances.CustomerBalanceAsync(customer.Id));
        Assert.Equal(PaymentStatus.Paid, (await c.Db.Sales.AsNoTracking().SingleAsync(s => s.Id == r.SaleId)).PaymentStatus);
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Credit_rules_are_enforced()
    {
        await using var c = New();
        var p = await NewProduct(c, 1000);
        await Buy(c, await NewSupplier(c), p, 10, 500);
        var customer = await NewCustomer(c, creditLimit: 1500);

        // Walk-in (no customer) cannot leave a balance.
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => c.Sales.CreateSaleAsync(
            new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 1) }, new[] { new TenderRequest(PaymentMethod.Cash, 400) })));
        Assert.Contains("unpaid", ex.Message);

        // Over the credit limit.
        var ex2 = await Assert.ThrowsAsync<BusinessRuleException>(() => c.Sales.CreateSaleAsync(
            new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 2) }, Array.Empty<TenderRequest>(), customer.Id)));
        Assert.Contains("credit limit", ex2.Message);

        // Nothing was saved by the failed attempts.
        Assert.Equal(10m, await c.Inventory.QuantityOnHandAsync(p.Id));
    }

    [Fact]
    public async Task Selling_more_than_in_stock_is_refused_and_rolled_back()
    {
        await using var c = New();
        var p = await NewProduct(c, 50);
        await Buy(c, await NewSupplier(c), p, 2, 20);
        var salesBefore = await c.Db.Sales.CountAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => c.Sales.CreateSaleAsync(
            new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 3) }, new[] { new TenderRequest(PaymentMethod.Cash, 1000) })));
        Assert.Contains("Not enough stock", ex.Message);
        Assert.Equal(salesBefore, await c.Db.Sales.CountAsync());
        Assert.Equal(2m, await c.Inventory.QuantityOnHandAsync(p.Id));
    }

    [Fact]
    public async Task Sales_return_restocks_refunds_and_reverses_cost()
    {
        await using var c = New();
        var p = await NewProduct(c, 100, taxRate: 10);
        await Buy(c, await NewSupplier(c), p, 10, 60);
        var r = await c.Sales.CreateSaleAsync(new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 4) },
            new[] { new TenderRequest(PaymentMethod.Cash, 440) }));
        var item = await c.Db.SaleItems.AsNoTracking().SingleAsync(i => i.SaleId == r.SaleId);
        var cashBefore = await c.AccountBalance(SystemAccounts.Cash);
        var cogsBefore = await c.AccountBalance(SystemAccounts.CostOfGoodsSold);

        var ret = await c.Sales.CreateReturnAsync(new SalesReturnRequest(r.SaleId, new[] { new ReturnLineRequest(item.Id, 1) }, "Faulty"));

        Assert.Equal(110m, ret.Total);
        Assert.Equal(110m, ret.Refunded);
        Assert.Equal(7m, await c.Inventory.QuantityOnHandAsync(p.Id));
        Assert.Equal(-110m, await c.AccountBalance(SystemAccounts.Cash) - cashBefore);
        Assert.Equal(-60m, await c.AccountBalance(SystemAccounts.CostOfGoodsSold) - cogsBefore);
        Assert.Equal(SaleStatus.PartiallyReturned, (await c.Db.Sales.AsNoTracking().SingleAsync(s => s.Id == r.SaleId)).Status);

        // Cannot return more than was sold.
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            c.Sales.CreateReturnAsync(new SalesReturnRequest(r.SaleId, new[] { new ReturnLineRequest(item.Id, 4) }, null)));
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Return_on_a_credit_sale_reduces_the_customer_balance_before_refunding()
    {
        await using var c = New();
        var p = await NewProduct(c, 500);
        await Buy(c, await NewSupplier(c), p, 5, 300);
        var customer = await NewCustomer(c, creditLimit: 10000);
        var r = await c.Sales.CreateSaleAsync(new CreateSaleRequest(new[] { new SaleLineRequest(p.Id, 3) },
            new[] { new TenderRequest(PaymentMethod.Cash, 1200) }, customer.Id));   // 1500 total, 300 owed
        var item = await c.Db.SaleItems.AsNoTracking().SingleAsync(i => i.SaleId == r.SaleId);

        var ret = await c.Sales.CreateReturnAsync(new SalesReturnRequest(r.SaleId, new[] { new ReturnLineRequest(item.Id, 1) }, null));

        Assert.Equal(300m, ret.Credited);
        Assert.Equal(200m, ret.Refunded);
        Assert.Equal(0m, await c.Balances.CustomerBalanceAsync(customer.Id));
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Supplier_payment_and_purchase_return_settle_the_payable()
    {
        await using var c = New();
        var p = await NewProduct(c, 100);
        var s = await NewSupplier(c);
        var id = await Buy(c, s, p, 10, 50, payNow: 200);           // 500 owed, 200 paid now
        Assert.Equal(300m, await c.Balances.SupplierBalanceAsync(s.Id));

        var item = await c.Db.PurchaseItems.AsNoTracking().SingleAsync(i => i.PurchaseId == id);
        var ret = await c.Purchases.CreateReturnAsync(new PurchaseReturnRequest(id, new[] { new PurchaseReturnLineRequest(item.Id, 2) }, "Damaged in transit"));
        Assert.Equal(100m, ret.Credited);
        Assert.Equal(200m, await c.Balances.SupplierBalanceAsync(s.Id));
        Assert.Equal(8m, await c.Inventory.QuantityOnHandAsync(p.Id));

        await Assert.ThrowsAsync<BusinessRuleException>(() => c.Purchases.PaySupplierAsync(new SupplierPaymentRequest(s.Id, 250, PaymentMethod.Cash)));
        await c.Purchases.PaySupplierAsync(new SupplierPaymentRequest(s.Id, 200, PaymentMethod.BankTransfer));
        Assert.Equal(0m, await c.Balances.SupplierBalanceAsync(s.Id));
        Assert.Equal(PaymentStatus.Paid, (await c.Db.Purchases.AsNoTracking().SingleAsync(x => x.Id == id)).PaymentStatus);
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Purchase_order_does_not_touch_stock_until_received_and_can_be_cancelled()
    {
        await using var c = New();
        var p = await NewProduct(c, 100);
        var s = await NewSupplier(c);
        var order = await Buy(c, s, p, 5, 40, receive: false);
        Assert.Equal(0m, await c.Inventory.QuantityOnHandAsync(p.Id));
        Assert.Equal(0m, await c.Balances.SupplierBalanceAsync(s.Id));

        await c.Purchases.ReceiveAsync(order, Today);
        Assert.Equal(5m, await c.Inventory.QuantityOnHandAsync(p.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => c.Purchases.ReceiveAsync(order, Today));
        await Assert.ThrowsAsync<BusinessRuleException>(() => c.Purchases.CancelAsync(order));

        var other = await Buy(c, s, p, 5, 40, receive: false);
        await c.Purchases.CancelAsync(other);
        Assert.Equal(PurchaseStatus.Cancelled, (await c.Db.Purchases.AsNoTracking().SingleAsync(x => x.Id == other)).Status);
    }

    [Fact]
    public async Task Adjustments_damages_and_transfers_update_stock_and_ledger()
    {
        await using var c = New();
        var p = await NewProduct(c, 100);
        var main = await c.Db.Warehouses.Where(w => w.IsDefault).Select(w => w.Id).FirstAsync();
        var second = new Warehouse { Code = "W" + Guid.NewGuid().ToString("N")[..6], Name = "Branch" };
        c.Db.Warehouses.Add(second);
        await c.Db.SaveChangesAsync();
        var invBefore = await c.AccountBalance(SystemAccounts.Inventory);

        await c.Adjustments.CreateAsync(new StockAdjustmentRequest(Today, StockMovementType.OpeningStock, main, new[] { new AdjustmentLine(p.Id, 20, 50) }, "Opening"));
        await c.Adjustments.CreateAsync(new StockAdjustmentRequest(Today, StockMovementType.Damaged, main, new[] { new AdjustmentLine(p.Id, 2) }, "Broken"));
        await c.Adjustments.CreateAsync(new StockAdjustmentRequest(Today, StockMovementType.TransferOut, main, new[] { new AdjustmentLine(p.Id, 5) }, "To branch", second.Id));

        Assert.Equal(13m, await c.Inventory.QuantityOnHandAsync(p.Id, main));
        Assert.Equal(5m, await c.Inventory.QuantityOnHandAsync(p.Id, second.Id));
        Assert.Equal(900m, await c.AccountBalance(SystemAccounts.Inventory) - invBefore);   // 1000 opening - 100 damaged; transfer has no value change
        Assert.Equal(50m, (await c.Db.Products.AsNoTracking().SingleAsync(x => x.Id == p.Id)).AverageCost);
        await AssertLedgerBalances(c);
    }

    [Fact]
    public async Task Inventory_account_matches_stock_valuation()
    {
        await using var c = New();
        // Everything posted by the tests so far must agree: the ledger's Inventory balance equals
        // quantity on hand x average cost, within rounding of a few cents per product.
        var ledger = await c.AccountBalance(SystemAccounts.Inventory);
        var stock = await c.Db.Inventory.SumAsync(i => i.Quantity * i.Product!.AverageCost);
        var products = await c.Db.Products.CountAsync();
        Assert.InRange(Math.Abs(ledger - stock), 0, 0.05m * Math.Max(products, 1));
    }

    [Fact]
    public async Task Customer_and_supplier_balances_reconcile_to_control_accounts()
    {
        await using var c = New();
        var ar = await c.AccountBalance(SystemAccounts.AccountsReceivable);
        var ap = -await c.AccountBalance(SystemAccounts.AccountsPayable);
        Assert.Equal(ar, (await c.Balances.CustomerBalancesAsync()).Values.Sum());
        Assert.Equal(ap, (await c.Balances.SupplierBalancesAsync()).Values.Sum());
    }
}
