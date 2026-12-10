namespace PosAccounting.Application.Security;

/// <summary>
/// Every permission in the system. Administrators always have all of them; other roles get the
/// defaults below on first run and can then be changed on the Roles and Permissions screen.
/// </summary>
public static class Permissions
{
    public const string DashboardView = "Dashboard.View";
    public const string PosAccess = "Pos.Access";
    public const string SalesView = "Sales.View";
    public const string SalesReturn = "Sales.Return";
    public const string SalesVoid = "Sales.Void";
    public const string PurchasesView = "Purchases.View";
    public const string PurchasesManage = "Purchases.Manage";
    public const string ProductsView = "Products.View";
    public const string ProductsManage = "Products.Manage";
    public const string InventoryView = "Inventory.View";
    public const string InventoryManage = "Inventory.Manage";
    public const string CustomersView = "Customers.View";
    public const string CustomersManage = "Customers.Manage";
    public const string SuppliersView = "Suppliers.View";
    public const string SuppliersManage = "Suppliers.Manage";
    public const string EmployeesView = "Employees.View";
    public const string EmployeesManage = "Employees.Manage";
    public const string PayrollManage = "Payroll.Manage";
    public const string ExpensesView = "Expenses.View";
    public const string ExpensesManage = "Expenses.Manage";
    public const string AccountsView = "Accounts.View";
    public const string AccountsManage = "Accounts.Manage";
    public const string JournalsCreate = "Journals.Create";
    public const string JournalsApprove = "Journals.Approve";
    public const string FinancialStatementsView = "FinancialStatements.View";
    public const string ReportsView = "Reports.View";
    public const string UsersManage = "Users.Manage";
    public const string RolesManage = "Roles.Manage";
    public const string SettingsManage = "Settings.Manage";
    public const string AuditLogView = "AuditLog.View";

    public record Definition(string Code, string Name, string Module);

    public static readonly Definition[] All =
    {
        new(DashboardView, "View dashboard", "Dashboard"),
        new(PosAccess, "Use point of sale", "Sales"),
        new(SalesView, "View sales and invoices", "Sales"),
        new(SalesReturn, "Process sales returns and refunds", "Sales"),
        new(SalesVoid, "Void sales", "Sales"),
        new(PurchasesView, "View purchases", "Purchases"),
        new(PurchasesManage, "Create and receive purchases", "Purchases"),
        new(ProductsView, "View products and categories", "Inventory"),
        new(ProductsManage, "Manage products and categories", "Inventory"),
        new(InventoryView, "View stock and movements", "Inventory"),
        new(InventoryManage, "Adjust and transfer stock", "Inventory"),
        new(CustomersView, "View customers", "Parties"),
        new(CustomersManage, "Manage customers", "Parties"),
        new(SuppliersView, "View suppliers", "Parties"),
        new(SuppliersManage, "Manage suppliers", "Parties"),
        new(EmployeesView, "View employees", "HR"),
        new(EmployeesManage, "Manage employees and attendance", "HR"),
        new(PayrollManage, "Process payroll", "HR"),
        new(ExpensesView, "View expenses", "Accounting"),
        new(ExpensesManage, "Record expenses", "Accounting"),
        new(AccountsView, "View chart of accounts and ledger", "Accounting"),
        new(AccountsManage, "Manage chart of accounts", "Accounting"),
        new(JournalsCreate, "Create journal entries", "Accounting"),
        new(JournalsApprove, "Approve, post and reverse journal entries", "Accounting"),
        new(FinancialStatementsView, "View financial statements", "Accounting"),
        new(ReportsView, "View reports", "Reports"),
        new(UsersManage, "Manage users", "Administration"),
        new(RolesManage, "Manage roles and permissions", "Administration"),
        new(SettingsManage, "Manage business settings", "Administration"),
        new(AuditLogView, "View audit log", "Administration"),
    };

    public static readonly IReadOnlyDictionary<string, string[]> DefaultRolePermissions = new Dictionary<string, string[]>
    {
        [AppRoles.Manager] = All.Select(p => p.Code)
            .Where(c => c is not (UsersManage or RolesManage or SettingsManage or JournalsApprove or AccountsManage))
            .ToArray(),
        [AppRoles.Cashier] = new[] { DashboardView, PosAccess, SalesView, CustomersView, CustomersManage, ProductsView },
        [AppRoles.Accountant] = new[]
        {
            DashboardView, SalesView, PurchasesView, CustomersView, SuppliersView, InventoryView, ProductsView,
            ExpensesView, ExpensesManage, AccountsView, AccountsManage, JournalsCreate, JournalsApprove,
            FinancialStatementsView, ReportsView, PayrollManage, EmployeesView
        },
        [AppRoles.InventoryManager] = new[]
        {
            DashboardView, ProductsView, ProductsManage, InventoryView, InventoryManage,
            PurchasesView, PurchasesManage, SuppliersView, SuppliersManage, ReportsView
        },
    };
}
