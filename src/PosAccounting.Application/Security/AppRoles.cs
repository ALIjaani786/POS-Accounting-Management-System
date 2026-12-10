namespace PosAccounting.Application.Security;

public static class AppRoles
{
    public const string Administrator = "Administrator";
    public const string Manager = "Manager";
    public const string Cashier = "Cashier";
    public const string Accountant = "Accountant";
    public const string InventoryManager = "Inventory Manager";

    public static readonly string[] All = { Administrator, Manager, Cashier, Accountant, InventoryManager };
}
