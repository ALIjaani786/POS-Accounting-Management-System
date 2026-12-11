using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Reports;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// The business reports. Each one reads the source documents (sales, purchases, stock movements,
/// expenses, payroll) and returns a <see cref="ReportTable"/>, which the web layer shows and exports.
/// Void sales and cancelled purchases or expenses are always left out.
/// </summary>
public class ReportService : IReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db) => _db = db;

    private static readonly ReportDefinition[] Defs =
    {
        new("daily-sales", "Daily sales summary", "Sales", "Invoices, discounts, tax, cost and gross profit for each day."),
        new("sales-by-product", "Sales by product", "Sales", "Quantity sold and returned, net revenue, cost and margin per product."),
        new("sales-by-category", "Sales by category", "Sales", "Net revenue, cost and margin per product category."),
        new("sales-by-customer", "Sales by customer", "Sales", "Invoices and totals per customer, with what each still owes."),
        new("sales-by-cashier", "Sales by cashier", "Sales", "Invoices, totals and average sale per cashier."),
        new("sales-returns", "Sales returns", "Sales", "Every return with its refund and the amount credited to the customer."),
        new("purchase-register", "Purchase register", "Purchases", "Every purchase with its status, total, payments and balance."),
        new("purchases-by-supplier", "Purchases by supplier", "Purchases", "Purchases, payments, returns and balance owed per supplier."),
        new("stock-valuation", "Stock valuation", "Inventory", "Quantity on hand, weighted average cost and value per product.", UsesDateRange: false),
        new("low-stock", "Low stock and reorder", "Inventory", "Products at or below their minimum level, with a suggested order.", UsesDateRange: false),
        new("stock-movements", "Stock movements", "Inventory", "Every stock change in the period: purchases, sales, returns, adjustments and transfers."),
        new("receivables-aging", "Customer receivables aging", "Customers and suppliers", "Unpaid customer invoices by age at the end date.", UsesDateRange: false, UsesAsOfDate: true),
        new("payables-aging", "Supplier payables aging", "Customers and suppliers", "Unpaid supplier invoices by age at the end date.", UsesDateRange: false, UsesAsOfDate: true),
        new("expenses-by-category", "Expenses by category", "Expenses and payroll", "Posted expenses per category with their share of the total."),
        new("payroll-summary", "Payroll summary", "Expenses and payroll", "Gross pay, deductions and net pay per employee for payrolls in the period."),
        new("tax-summary", "Sales tax summary", "Tax", "Output tax on sales, input tax on purchases and the net payable, by month."),
    };

    public IReadOnlyList<ReportDefinition> Definitions => Defs;

    public Task<ReportTable> RunAsync(string key, ReportFilter f, CancellationToken ct = default)
    {
        if (f.To < f.From) throw new BusinessRuleException("The end date must be on or after the start date.");
        return key switch
        {
            "daily-sales" => DailySales(f, ct),
            "sales-by-product" => SalesByProduct(f, ct, byCategory: false),
            "sales-by-category" => SalesByProduct(f, ct, byCategory: true),
            "sales-by-customer" => SalesByCustomer(f, ct),
            "sales-by-cashier" => SalesByCashier(f, ct),
            "sales-returns" => SalesReturns(f, ct),
            "purchase-register" => PurchaseRegister(f, ct),
            "purchases-by-supplier" => PurchasesBySupplier(f, ct),
            "stock-valuation" => StockValuation(f, ct),
            "low-stock" => LowStock(f, ct),
            "stock-movements" => StockMovements(f, ct),
            "receivables-aging" => ReceivablesAging(f, ct),
            "payables-aging" => PayablesAging(f, ct),
            "expenses-by-category" => ExpensesByCategory(f, ct),
            "payroll-summary" => PayrollSummary(f, ct),
            "tax-summary" => TaxSummary(f, ct),
            _ => throw new BusinessRuleException("Unknown report.")
        };
    }

    private static string Period(ReportFilter f) => $"{f.From:dd MMM yyyy} to {f.To:dd MMM yyyy}";
    private static DateTime Start(ReportFilter f) => f.From.ToDateTime(TimeOnly.MinValue);
    private static DateTime End(ReportFilter f) => f.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
    private static decimal Pct(decimal part, decimal whole) => whole == 0 ? 0 : Math.Round(part / whole * 100, 1);
    private static ReportDefinition Def(string key) => Defs.First(d => d.Key == key);

    private IQueryable<Domain.Entities.Sale> Sales(ReportFilter f)
    {
        var q = _db.Sales.AsNoTracking().Where(s => s.Status != SaleStatus.Void && s.SaleDate >= Start(f) && s.SaleDate < End(f));
        if (f.WarehouseId is int w) q = q.Where(s => s.WarehouseId == w);
        return q;
    }

    // ------------------------------------------------------------------ Sales

    private async Task<ReportTable> DailySales(ReportFilter f, CancellationToken ct)
    {
        var rows = await Sales(f).GroupBy(s => s.SaleDate.Date)
            .Select(g => new
            {
                Day = g.Key,
                Count = g.Count(),
                Gross = g.Sum(s => s.SubTotal),
                Discount = g.Sum(s => s.ItemDiscountTotal + s.InvoiceDiscount),
                Tax = g.Sum(s => s.TaxAmount),
                Total = g.Sum(s => s.GrandTotal),
                Cost = g.Sum(s => s.CostOfGoodsSold)
            }).OrderBy(x => x.Day).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("daily-sales").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Date", ColumnFormat.Date), new("Invoices", ColumnFormat.Integer, true), new("Gross sales", ColumnFormat.Money, true),
                new("Discounts", ColumnFormat.Money, true), new("Net sales", ColumnFormat.Money, true), new("Sales tax", ColumnFormat.Money, true),
                new("Invoice total", ColumnFormat.Money, true), new("Cost of goods", ColumnFormat.Money, true), new("Gross profit", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows)
        {
            var net = r.Total - r.Tax;
            t.Add(DateOnly.FromDateTime(r.Day), r.Count, r.Gross, r.Discount, net, r.Tax, r.Total, r.Cost, net - r.Cost);
        }
        t.Notes.Add("Net sales exclude sales tax. Returns are shown in the Sales returns report.");
        return t;
    }

    private async Task<ReportTable> SalesByProduct(ReportFilter f, CancellationToken ct, bool byCategory)
    {
        var sold = await _db.SaleItems.AsNoTracking()
            .Where(i => i.Sale!.Status != SaleStatus.Void && i.Sale.SaleDate >= Start(f) && i.Sale.SaleDate < End(f)
                        && (f.WarehouseId == null || i.Sale.WarehouseId == f.WarehouseId)
                        && (f.CategoryId == null || i.Product!.CategoryId == f.CategoryId))
            .Select(i => new { i.ProductId, i.Product!.Name, i.Product.Sku, Category = i.Product.Category!.Name, i.Quantity, Revenue = i.LineTotal - i.TaxAmount, Cost = i.UnitCost * i.Quantity })
            .ToListAsync(ct);
        var returned = await _db.SalesReturnItems.AsNoTracking()
            .Where(i => i.SalesReturn!.ReturnDate >= Start(f) && i.SalesReturn.ReturnDate < End(f)
                        && (f.WarehouseId == null || i.SalesReturn.Sale!.WarehouseId == f.WarehouseId)
                        && (f.CategoryId == null || i.Product!.CategoryId == f.CategoryId))
            .Select(i => new { i.ProductId, i.Product!.Name, i.Product.Sku, Category = i.Product.Category!.Name, i.Quantity, Revenue = i.LineTotal - i.TaxAmount, Cost = i.UnitCost * i.Quantity })
            .ToListAsync(ct);

        var all = sold.Select(x => (x.ProductId, x.Name, x.Sku, x.Category, Qty: x.Quantity, RetQty: 0m, x.Revenue, x.Cost))
            .Concat(returned.Select(x => (x.ProductId, x.Name, x.Sku, x.Category, Qty: 0m, RetQty: x.Quantity, Revenue: -x.Revenue, Cost: -x.Cost)));

        if (byCategory)
        {
            var t = new ReportTable
            {
                Title = Def("sales-by-category").Name,
                Subtitle = Period(f),
                Columns = new ReportColumn[]
                {
                    new("Category"), new("Qty sold", ColumnFormat.Quantity, true), new("Qty returned", ColumnFormat.Quantity, true),
                    new("Net revenue", ColumnFormat.Money, true), new("Cost", ColumnFormat.Money, true), new("Gross profit", ColumnFormat.Money, true), new("Margin", ColumnFormat.Percent)
                }
            };
            foreach (var g in all.GroupBy(x => x.Category).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty), Ret = g.Sum(x => x.RetQty), Rev = g.Sum(x => x.Revenue), Cost = g.Sum(x => x.Cost) }).OrderByDescending(x => x.Rev))
                t.Add(g.Key, g.Qty, g.Ret, g.Rev, Math.Round(g.Cost, 2), Math.Round(g.Rev - g.Cost, 2), Pct(g.Rev - g.Cost, g.Rev));
            return t;
        }
        var p = new ReportTable
        {
            Title = Def("sales-by-product").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Product"), new("SKU"), new("Category"), new("Qty sold", ColumnFormat.Quantity, true), new("Qty returned", ColumnFormat.Quantity, true),
                new("Net revenue", ColumnFormat.Money, true), new("Cost", ColumnFormat.Money, true), new("Gross profit", ColumnFormat.Money, true), new("Margin", ColumnFormat.Percent)
            }
        };
        foreach (var g in all.GroupBy(x => (x.ProductId, x.Name, x.Sku, x.Category))
                     .Select(g => new { g.Key, Qty = g.Sum(x => x.Qty), Ret = g.Sum(x => x.RetQty), Rev = g.Sum(x => x.Revenue), Cost = g.Sum(x => x.Cost) })
                     .OrderByDescending(x => x.Rev))
            p.Add(g.Key.Name, g.Key.Sku, g.Key.Category, g.Qty, g.Ret, g.Rev, Math.Round(g.Cost, 2), Math.Round(g.Rev - g.Cost, 2), Pct(g.Rev - g.Cost, g.Rev));
        p.Notes.Add("Net revenue excludes sales tax and is reduced by returns made in the period.");
        return p;
    }

    private async Task<ReportTable> SalesByCustomer(ReportFilter f, CancellationToken ct)
    {
        var rows = await Sales(f)
            .GroupBy(s => new { s.CustomerId, Name = s.Customer == null || s.Customer.IsWalkIn ? "Walk-in customers" : s.Customer.Name })
            .Select(g => new
            {
                g.Key.Name,
                Count = g.Count(),
                Total = g.Sum(s => s.GrandTotal),
                Paid = g.Sum(s => s.PaidAmount),
                Credited = g.Sum(s => s.ReturnCreditAmount),
                Profit = g.Sum(s => s.GrandTotal - s.TaxAmount - s.CostOfGoodsSold)
            }).OrderByDescending(x => x.Total).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("sales-by-customer").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Customer"), new("Invoices", ColumnFormat.Integer, true), new("Sales total", ColumnFormat.Money, true), new("Paid", ColumnFormat.Money, true),
                new("Credited by returns", ColumnFormat.Money, true), new("Still owed", ColumnFormat.Money, true), new("Gross profit", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.Name, r.Count, r.Total, r.Paid, r.Credited, r.Total - r.Paid - r.Credited, r.Profit);
        t.Notes.Add("Still owed is for invoices dated in this period. The customer list shows each customer's full balance.");
        return t;
    }

    private async Task<ReportTable> SalesByCashier(ReportFilter f, CancellationToken ct)
    {
        var rows = await Sales(f).GroupBy(s => s.CashierName ?? "Unknown")
            .Select(g => new { Name = g.Key, Count = g.Count(), Total = g.Sum(s => s.GrandTotal), Discount = g.Sum(s => s.ItemDiscountTotal + s.InvoiceDiscount), Paid = g.Sum(s => s.PaidAmount) })
            .OrderByDescending(x => x.Total).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("sales-by-cashier").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Cashier"), new("Invoices", ColumnFormat.Integer, true), new("Sales total", ColumnFormat.Money, true),
                new("Discounts given", ColumnFormat.Money, true), new("Collected", ColumnFormat.Money, true), new("Average sale", ColumnFormat.Money)
            }
        };
        foreach (var r in rows) t.Add(r.Name, r.Count, r.Total, r.Discount, r.Paid, r.Count == 0 ? 0m : Math.Round(r.Total / r.Count, 2));
        return t;
    }

    private async Task<ReportTable> SalesReturns(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.SalesReturns.AsNoTracking()
            .Where(r => r.ReturnDate >= Start(f) && r.ReturnDate < End(f) && (f.WarehouseId == null || r.Sale!.WarehouseId == f.WarehouseId))
            .OrderBy(r => r.ReturnDate)
            .Select(r => new { r.ReturnNumber, r.ReturnDate, r.Sale!.InvoiceNumber, Customer = r.Customer == null ? "Walk-in" : r.Customer.Name, r.Reason, r.SubTotal, r.TaxAmount, r.TotalAmount, r.RefundAmount, r.CreditedAmount })
            .ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("sales-returns").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Return"), new("Date", ColumnFormat.Date), new("Invoice"), new("Customer"), new("Reason"), new("Net", ColumnFormat.Money, true),
                new("Tax", ColumnFormat.Money, true), new("Total", ColumnFormat.Money, true), new("Refunded", ColumnFormat.Money, true), new("Credited", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.ReturnNumber, r.ReturnDate, r.InvoiceNumber, r.Customer, r.Reason, r.SubTotal, r.TaxAmount, r.TotalAmount, r.RefundAmount, r.CreditedAmount);
        return t;
    }

    // ------------------------------------------------------------------ Purchases

    private async Task<ReportTable> PurchaseRegister(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.Purchases.AsNoTracking()
            .Where(p => p.Status != PurchaseStatus.Cancelled && p.OrderDate >= f.From && p.OrderDate <= f.To && (f.WarehouseId == null || p.WarehouseId == f.WarehouseId))
            .OrderBy(p => p.OrderDate).ThenBy(p => p.Id)
            .Select(p => new { p.PurchaseNumber, p.OrderDate, p.ReceivedDate, Supplier = p.Supplier!.Name, p.SupplierInvoiceNumber, p.Status, p.SubTotal, p.TaxAmount, p.GrandTotal, p.PaidAmount, p.ReturnCreditAmount })
            .ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("purchase-register").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Purchase"), new("Ordered", ColumnFormat.Date), new("Received", ColumnFormat.Date), new("Supplier"), new("Supplier invoice"), new("Status"),
                new("Tax", ColumnFormat.Money, true), new("Total", ColumnFormat.Money, true), new("Paid", ColumnFormat.Money, true), new("Balance", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.PurchaseNumber, r.OrderDate, r.ReceivedDate, r.Supplier, r.SupplierInvoiceNumber, r.Status.ToString(), r.TaxAmount, r.GrandTotal, r.PaidAmount, r.GrandTotal - r.PaidAmount - r.ReturnCreditAmount);
        return t;
    }

    private async Task<ReportTable> PurchasesBySupplier(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.Purchases.AsNoTracking()
            .Where(p => p.Status != PurchaseStatus.Cancelled && p.OrderDate >= f.From && p.OrderDate <= f.To && (f.WarehouseId == null || p.WarehouseId == f.WarehouseId))
            .GroupBy(p => p.Supplier!.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), Total = g.Sum(p => p.GrandTotal), Paid = g.Sum(p => p.PaidAmount), Returns = g.Sum(p => p.ReturnCreditAmount) })
            .OrderByDescending(x => x.Total).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("purchases-by-supplier").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Supplier"), new("Purchases", ColumnFormat.Integer, true), new("Total", ColumnFormat.Money, true), new("Paid", ColumnFormat.Money, true),
                new("Credited by returns", ColumnFormat.Money, true), new("Still owed", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.Name, r.Count, r.Total, r.Paid, r.Returns, r.Total - r.Paid - r.Returns);
        return t;
    }

    // ------------------------------------------------------------------ Inventory

    private async Task<ReportTable> StockValuation(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.Inventory.AsNoTracking()
            .Where(i => (f.WarehouseId == null || i.WarehouseId == f.WarehouseId) && (f.CategoryId == null || i.Product!.CategoryId == f.CategoryId))
            .GroupBy(i => new { i.ProductId, i.Product!.Name, i.Product.Sku, Category = i.Product.Category!.Name, i.Product.AverageCost, i.Product.SellingPrice })
            .Select(g => new { g.Key, Qty = g.Sum(x => x.Quantity) })
            .Where(x => x.Qty != 0)
            .OrderBy(x => x.Key.Name).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("stock-valuation").Name,
            Subtitle = "As at " + DateTime.Now.ToString("dd MMM yyyy HH:mm"),
            Columns = new ReportColumn[]
            {
                new("Product"), new("SKU"), new("Category"), new("On hand", ColumnFormat.Quantity, true), new("Average cost", ColumnFormat.Money),
                new("Stock value", ColumnFormat.Money, true), new("Selling price", ColumnFormat.Money), new("Retail value", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.Key.Name, r.Key.Sku, r.Key.Category, r.Qty, r.Key.AverageCost, Math.Round(r.Qty * r.Key.AverageCost, 2), r.Key.SellingPrice, Math.Round(r.Qty * r.Key.SellingPrice, 2));
        t.Notes.Add("Stock value uses the weighted average cost and matches the Inventory account (within rounding).");
        return t;
    }

    private async Task<ReportTable> LowStock(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.Products.AsNoTracking()
            .Where(p => p.Status == ProductStatus.Active && (f.CategoryId == null || p.CategoryId == f.CategoryId))
            .Select(p => new
            {
                p.Name,
                p.Sku,
                Category = p.Category!.Name,
                p.MinimumStockLevel,
                p.PurchasePrice,
                p.AverageCost,
                Qty = p.Stock.Where(s => f.WarehouseId == null || s.WarehouseId == f.WarehouseId).Sum(s => (decimal?)s.Quantity) ?? 0
            })
            .Where(p => p.Qty <= p.MinimumStockLevel)
            .OrderBy(p => p.Qty - p.MinimumStockLevel).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("low-stock").Name,
            Subtitle = "As at " + DateTime.Now.ToString("dd MMM yyyy HH:mm"),
            Columns = new ReportColumn[]
            {
                new("Product"), new("SKU"), new("Category"), new("On hand", ColumnFormat.Quantity), new("Minimum level", ColumnFormat.Quantity),
                new("Suggested order", ColumnFormat.Quantity, true), new("Unit cost", ColumnFormat.Money), new("Order value", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows)
        {
            // Suggest topping up to twice the minimum level.
            var order = Math.Max(0, r.MinimumStockLevel * 2 - r.Qty);
            var cost = r.PurchasePrice > 0 ? r.PurchasePrice : r.AverageCost;
            t.Add(r.Name, r.Sku, r.Category, r.Qty, r.MinimumStockLevel, order, cost, Math.Round(order * cost, 2));
        }
        t.Notes.Add("The suggested order brings stock up to twice the minimum level.");
        return t;
    }

    private async Task<ReportTable> StockMovements(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.StockMovements.AsNoTracking()
            .Where(m => m.MovementDate >= Start(f) && m.MovementDate < End(f) && (f.WarehouseId == null || m.WarehouseId == f.WarehouseId)
                        && (f.CategoryId == null || m.Product!.CategoryId == f.CategoryId))
            .OrderBy(m => m.MovementDate).ThenBy(m => m.Id).Take(5000)
            .Select(m => new { m.MovementDate, Product = m.Product!.Name, Warehouse = m.Warehouse!.Name, m.Type, m.Reference, m.QuantityIn, m.QuantityOut, m.UnitCost, m.TotalCost, m.BalanceQuantity })
            .ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("stock-movements").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Date", ColumnFormat.Date), new("Product"), new("Warehouse"), new("Movement"), new("Reference"), new("In", ColumnFormat.Quantity, true),
                new("Out", ColumnFormat.Quantity, true), new("Unit cost", ColumnFormat.Money), new("Value", ColumnFormat.Money), new("Balance", ColumnFormat.Quantity)
            }
        };
        foreach (var r in rows) t.Add(r.MovementDate, r.Product, r.Warehouse, r.Type.ToString(), r.Reference, r.QuantityIn == 0 ? null : r.QuantityIn, r.QuantityOut == 0 ? null : r.QuantityOut, r.UnitCost, r.TotalCost, r.BalanceQuantity);
        if (rows.Count == 5000) t.Notes.Add("Only the first 5,000 movements are shown. Narrow the dates to see the rest.");
        return t;
    }

    // ------------------------------------------------------------------ Aging

    private static readonly string[] Buckets = { "0-30 days", "31-60 days", "61-90 days", "Over 90 days" };

    private static int Bucket(int days) => days <= 30 ? 0 : days <= 60 ? 1 : days <= 90 ? 2 : 3;

    private static ReportTable AgingTable(string title, string partyHeader, DateOnly asOf, IEnumerable<(string Party, DateOnly Date, decimal Due)> items)
    {
        var cols = new List<ReportColumn> { new(partyHeader), new("Invoices", ColumnFormat.Integer, true) };
        cols.AddRange(Buckets.Select(b => new ReportColumn(b, ColumnFormat.Money, true)));
        cols.Add(new ReportColumn("Total due", ColumnFormat.Money, true));
        var t = new ReportTable { Title = title, Subtitle = "As at " + asOf.ToString("dd MMM yyyy"), Columns = cols };
        foreach (var g in items.GroupBy(i => i.Party).OrderByDescending(g => g.Sum(x => x.Due)))
        {
            var b = new decimal[4];
            foreach (var i in g) b[Bucket(asOf.DayNumber - i.Date.DayNumber)] += i.Due;
            t.Add(g.Key, g.Count(), b[0], b[1], b[2], b[3], b.Sum());
        }
        t.Notes.Add("Age is counted from the invoice date. Payments made after the date shown are not taken into account.");
        return t;
    }

    private async Task<ReportTable> ReceivablesAging(ReportFilter f, CancellationToken ct)
    {
        var asOf = f.To;
        var end = asOf.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var sales = await _db.Sales.AsNoTracking()
            .Where(s => s.Status != SaleStatus.Void && s.SaleDate < end && s.CustomerId != null && s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount > 0)
            .Select(s => new { s.Customer!.Name, s.SaleDate, Due = s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount })
            .ToListAsync(ct);
        return AgingTable(Def("receivables-aging").Name, "Customer", asOf, sales.Select(s => (s.Name, DateOnly.FromDateTime(s.SaleDate), s.Due)));
    }

    private async Task<ReportTable> PayablesAging(ReportFilter f, CancellationToken ct)
    {
        var asOf = f.To;
        var purchases = await _db.Purchases.AsNoTracking()
            .Where(p => (p.Status == PurchaseStatus.Received || p.Status == PurchaseStatus.PartiallyReceived)
                        && (p.ReceivedDate ?? p.OrderDate) <= asOf && p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount > 0)
            .Select(p => new { p.Supplier!.Name, Date = p.ReceivedDate ?? p.OrderDate, Due = p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount })
            .ToListAsync(ct);
        return AgingTable(Def("payables-aging").Name, "Supplier", asOf, purchases.Select(p => (p.Name, p.Date, p.Due)));
    }

    // ------------------------------------------------------------------ Expenses, payroll, tax

    private async Task<ReportTable> ExpensesByCategory(ReportFilter f, CancellationToken ct)
    {
        var rows = await _db.Expenses.AsNoTracking()
            .Where(e => e.Status == ExpenseStatus.Posted && e.ExpenseDate >= f.From && e.ExpenseDate <= f.To)
            .GroupBy(e => e.ExpenseCategory!.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), Amount = g.Sum(e => e.Amount) })
            .OrderByDescending(x => x.Amount).ToListAsync(ct);
        var total = rows.Sum(r => r.Amount);
        var t = new ReportTable
        {
            Title = Def("expenses-by-category").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[] { new("Category"), new("Expenses", ColumnFormat.Integer, true), new("Amount", ColumnFormat.Money, true), new("Share", ColumnFormat.Percent) }
        };
        foreach (var r in rows) t.Add(r.Name, r.Count, r.Amount, Pct(r.Amount, total));
        t.Notes.Add("Only posted expenses are included. Salaries are in the Payroll summary.");
        return t;
    }

    private async Task<ReportTable> PayrollSummary(ReportFilter f, CancellationToken ct)
    {
        int Key(int y, int m) => y * 12 + m;
        var from = Key(f.From.Year, f.From.Month);
        var to = Key(f.To.Year, f.To.Month);
        var rows = await _db.Set<Domain.Entities.PayrollDetail>().AsNoTracking()
            .Where(d => d.PayrollRun!.Year * 12 + d.PayrollRun.Month >= from && d.PayrollRun.Year * 12 + d.PayrollRun.Month <= to)
            .GroupBy(d => new { d.EmployeeId, d.Employee!.FullName, d.Employee.Code, d.Employee.Designation })
            .Select(g => new
            {
                g.Key.FullName,
                g.Key.Code,
                g.Key.Designation,
                Months = g.Count(),
                Basic = g.Sum(x => x.BasicSalary),
                Allow = g.Sum(x => x.Allowances),
                Ot = g.Sum(x => x.OvertimeAmount),
                Gross = g.Sum(x => x.GrossPay),
                Ded = g.Sum(x => x.Deductions),
                Net = g.Sum(x => x.NetPay)
            })
            .OrderBy(x => x.FullName).ToListAsync(ct);
        var t = new ReportTable
        {
            Title = Def("payroll-summary").Name,
            Subtitle = $"Payrolls for {f.From:MMMM yyyy} to {f.To:MMMM yyyy}",
            Columns = new ReportColumn[]
            {
                new("Employee"), new("Code"), new("Designation"), new("Months", ColumnFormat.Integer), new("Basic", ColumnFormat.Money, true),
                new("Allowances", ColumnFormat.Money, true), new("Overtime", ColumnFormat.Money, true), new("Gross", ColumnFormat.Money, true),
                new("Deductions", ColumnFormat.Money, true), new("Net pay", ColumnFormat.Money, true)
            }
        };
        foreach (var r in rows) t.Add(r.FullName, r.Code, r.Designation, r.Months, r.Basic, r.Allow, r.Ot, r.Gross, r.Ded, r.Net);
        t.Notes.Add("Includes draft payrolls. Only processed payrolls are posted to the ledger.");
        return t;
    }

    private async Task<ReportTable> TaxSummary(ReportFilter f, CancellationToken ct)
    {
        var sales = await Sales(f).GroupBy(s => new { s.SaleDate.Year, s.SaleDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Net = g.Sum(s => s.GrandTotal - s.TaxAmount), Tax = g.Sum(s => s.TaxAmount) }).ToListAsync(ct);
        var returns = await _db.SalesReturns.AsNoTracking().Where(r => r.ReturnDate >= Start(f) && r.ReturnDate < End(f))
            .GroupBy(r => new { r.ReturnDate.Year, r.ReturnDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Tax = g.Sum(r => r.TaxAmount) }).ToListAsync(ct);
        var purchases = await _db.Purchases.AsNoTracking()
            .Where(p => (p.Status == PurchaseStatus.Received || p.Status == PurchaseStatus.PartiallyReceived) && p.ReceivedDate >= f.From && p.ReceivedDate <= f.To)
            .Select(p => new { p.ReceivedDate, p.TaxAmount }).ToListAsync(ct);
        var preturns = await _db.PurchaseReturns.AsNoTracking().Where(r => r.ReturnDate >= f.From && r.ReturnDate <= f.To)
            .Select(r => new { r.ReturnDate, r.TaxAmount }).ToListAsync(ct);

        var months = new SortedSet<(int, int)>(sales.Select(s => (s.Year, s.Month)).Concat(returns.Select(r => (r.Year, r.Month)))
            .Concat(purchases.Select(p => (p.ReceivedDate!.Value.Year, p.ReceivedDate.Value.Month))).Concat(preturns.Select(p => (p.ReturnDate.Year, p.ReturnDate.Month))));
        var t = new ReportTable
        {
            Title = Def("tax-summary").Name,
            Subtitle = Period(f),
            Columns = new ReportColumn[]
            {
                new("Month"), new("Taxable sales", ColumnFormat.Money, true), new("Output tax", ColumnFormat.Money, true), new("Tax on returns", ColumnFormat.Money, true),
                new("Input tax on purchases", ColumnFormat.Money, true), new("Input tax reversed on returns", ColumnFormat.Money, true), new("Net tax payable", ColumnFormat.Money, true)
            }
        };
        foreach (var (y, m) in months)
        {
            var s = sales.Where(x => x.Year == y && x.Month == m).ToList();
            var outTax = s.Sum(x => x.Tax);
            var retTax = returns.Where(x => x.Year == y && x.Month == m).Sum(x => x.Tax);
            var inTax = purchases.Where(x => x.ReceivedDate!.Value.Year == y && x.ReceivedDate.Value.Month == m).Sum(x => x.TaxAmount);
            var inRev = preturns.Where(x => x.ReturnDate.Year == y && x.ReturnDate.Month == m).Sum(x => x.TaxAmount);
            t.Add(new DateTime(y, m, 1).ToString("MMMM yyyy"), s.Sum(x => x.Net), outTax, retTax, inTax, inRev, outTax - retTax - inTax + inRev);
        }
        t.Notes.Add("Net tax payable = output tax − tax on returns − input tax + input tax reversed. A negative figure is a refund or carry-forward.");
        return t;
    }
}
