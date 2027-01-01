using System.Collections.Generic;
using System.Linq;

namespace Dukkan.Data.Security
{
    /// <summary>One thing a role can be allowed to do (open a page or perform a sensitive action).</summary>
    public class PermissionInfo
    {
        public string Key { get; set; }
        public string Group { get; set; }
        public string NameEn { get; set; }
        public string NameAr { get; set; }
    }

    /// <summary>
    /// Every permission in the app. Permissions live in code (each one needs code that enforces it);
    /// roles in the database are just a chosen set of these keys. To add one: add a constant,
    /// list it in <see cref="All"/>, then protect the action with it.
    /// </summary>
    public static class Permissions
    {
        // Sales
        public const string Dashboard = "dashboard.view";
        public const string Pos = "pos.use";
        public const string InvoicesCreate = "invoices.create";
        public const string InvoicesView = "invoices.view";
        public const string InvoicesCancel = "invoices.cancel";
        public const string ShiftsManage = "shifts.manage";   // one's own shift needs no permission: whoever may sell or cancel has a drawer

        // Catalog
        public const string CustomersView = "customers.view";
        public const string CustomersManage = "customers.manage";
        public const string ProductsView = "products.view";
        public const string ProductsManage = "products.manage";
        public const string CategoriesView = "categories.view";
        public const string CategoriesManage = "categories.manage";

        // Reports
        public const string ReportsOverview = "reports.overview";
        public const string ReportsByDate = "reports.bydate";
        public const string ReportsByPeriod = "reports.byperiod";
        public const string ReportsByCustomer = "reports.bycustomer";
        public const string ReportsByProduct = "reports.byproduct";
        public const string ReportsByCategory = "reports.bycategory";
        public const string ReportsProfit = "reports.profit";
        public const string ReportsInventory = "reports.inventory";

        // Administration
        public const string UsersManage = "users.manage";
        public const string RolesManage = "roles.manage";
        public const string SettingsManage = "settings.manage";
        public const string ActivityView = "activity.view";
        public const string RecycleBin = "recyclebin.restore";

        public const string GroupSales = "sales", GroupCatalog = "catalog", GroupReports = "reports", GroupAdmin = "admin";

        public static readonly IReadOnlyList<PermissionInfo> All = new List<PermissionInfo>
        {
            P(Dashboard, GroupSales, "Dashboard", "لوحة التحكم"),
            P(Pos, GroupSales, "Cashier (POS)", "الكاشير"),
            P(InvoicesCreate, GroupSales, "Create invoices", "إنشاء الفواتير"),
            P(InvoicesView, GroupSales, "View, print and export invoices", "عرض وطباعة وتصدير الفواتير"),
            P(InvoicesCancel, GroupSales, "Cancel invoices", "إلغاء الفواتير"),
            P(ShiftsManage, GroupSales, "View, close and correct everyone's shifts", "عرض وإغلاق وتصحيح ورديات الجميع"),

            P(CustomersView, GroupCatalog, "View customers", "عرض العملاء"),
            P(CustomersManage, GroupCatalog, "Add, edit and delete customers", "إضافة وتعديل وحذف العملاء"),
            P(ProductsView, GroupCatalog, "View products", "عرض المنتجات"),
            P(ProductsManage, GroupCatalog, "Add, edit and delete products", "إضافة وتعديل وحذف المنتجات"),
            P(CategoriesView, GroupCatalog, "View categories", "عرض الفئات"),
            P(CategoriesManage, GroupCatalog, "Add, edit and delete categories", "إضافة وتعديل وحذف الفئات"),

            P(ReportsOverview, GroupReports, "Reports overview", "نظرة عامة على التقارير"),
            P(ReportsByDate, GroupReports, "Sales by date", "المبيعات حسب التاريخ"),
            P(ReportsByPeriod, GroupReports, "Sales by period", "المبيعات حسب الفترة"),
            P(ReportsByCustomer, GroupReports, "Sales by customer", "المبيعات حسب العميل"),
            P(ReportsByProduct, GroupReports, "Sales by product", "المبيعات حسب المنتج"),
            P(ReportsByCategory, GroupReports, "Sales by category", "المبيعات حسب الفئة"),
            P(ReportsProfit, GroupReports, "Profit & margin", "الربح والهامش"),
            P(ReportsInventory, GroupReports, "Inventory & low stock", "المخزون والمخزون المنخفض"),

            P(UsersManage, GroupAdmin, "Manage users", "إدارة المستخدمين"),
            P(RolesManage, GroupAdmin, "Manage roles", "إدارة الأدوار"),
            P(SettingsManage, GroupAdmin, "Settings", "الإعدادات"),
            P(ActivityView, GroupAdmin, "View the activity log (who did what, and when)", "عرض سجل النشاط (من فعل ماذا ومتى)"),
            P(RecycleBin, GroupAdmin, "Recycle bin (restore deleted records)", "سلة المحذوفات (استعادة السجلات المحذوفة)")
        };

        /// <summary>Ready-made Store Manager: everything except administration.</summary>
        public static IEnumerable<string> StoreManagerDefaults
        {
            get { return All.Where(p => p.Group != GroupAdmin).Select(p => p.Key); }
        }

        /// <summary>Ready-made Cashier: sell and look up invoices.</summary>
        public static readonly IReadOnlyList<string> CashierDefaults = new[] { Pos, InvoicesCreate, InvoicesView };

        /// <summary>Permissions that bring another one with them: being allowed to change includes seeing.</summary>
        public static readonly IReadOnlyDictionary<string, string> Implies = new Dictionary<string, string>
        {
            { CustomersManage, CustomersView },
            { ProductsManage, ProductsView },
            { CategoriesManage, CategoriesView },
            { InvoicesCancel, InvoicesView }
        };

        public static bool IsKnown(string key)
        {
            return All.Any(p => p.Key == key);
        }

        private static PermissionInfo P(string key, string group, string en, string ar)
        {
            return new PermissionInfo { Key = key, Group = group, NameEn = en, NameAr = ar };
        }
    }
}
