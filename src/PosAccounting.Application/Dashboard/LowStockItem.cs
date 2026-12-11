namespace PosAccounting.Application.Dashboard;

public record LowStockItem(int ProductId, string Name, string Sku, decimal Quantity, decimal MinimumLevel);
