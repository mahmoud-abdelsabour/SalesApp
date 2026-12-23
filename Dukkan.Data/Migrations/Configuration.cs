namespace Dukkan.Data.Migrations
{
    using System.Data.Entity.Migrations;
    using System.Linq;
    using EntityFramework.DynamicFilters;
    using Dukkan.Data.Entities;
    using Dukkan.Data.Security;

    internal sealed class Configuration : DbMigrationsConfiguration<AppDbContext>
    {
        public Configuration()
        {
            AutomaticMigrationsEnabled = false;

            // the name existing databases recorded their migrations under: it must never change
            ContextKey = "WebApplication2.Migrations.Configuration";
        }

        /// <summary>
        /// Starting data for an empty database: the ready-made roles, the first administrator, the settings
        /// and a small demo catalogue. Runs after every Update-Database, and does nothing once roles exist.
        /// Ids and audit stamps are filled in when saving (the "System" user, as nobody is signed in).
        /// </summary>
        protected override void Seed(AppDbContext context)
        {
            context.InitializeDynamicFilters();

            if (context.Roles.Any())
                return;

            // a system role always has every permission, so it needs no permission rows
            var administrator = AddRole(context, "Administrator", "مدير النظام",
                "Full access to everything, including users, roles and settings.", new string[0]);
            administrator.IsSystem = true;

            AddRole(context, "Store Manager", "مدير المتجر",
                "Sales, catalog and all reports. No users, roles or settings.", Permissions.StoreManagerDefaults.ToArray());

            AddRole(context, "Cashier", "كاشير",
                "Sell at the POS, create and look up invoices.", Permissions.CashierDefaults.ToArray());

            context.Users.Add(new User
            {
                Username = "admin",
                PasswordEncrypted = PasswordHelper.Hash("Admin@123"),
                FullName = "System Administrator",
                Email = "admin@dukkan.local",
                IsActive = true,
                Role = administrator
            });

            context.AppSettings.Add(new AppSetting { Key = AppSetting.LowStockKey, Value = AppSetting.DefaultLowStockThreshold.ToString() });
            context.AppSettings.Add(new AppSetting { Key = AppSetting.ShowLowStockKey, Value = true.ToString() });

            AddDemoCatalogue(context);

            context.SaveChanges();
        }

        private static Role AddRole(AppDbContext context, string nameEn, string nameAr, string description, string[] permissions)
        {
            var role = new Role { NameEn = nameEn, NameAr = nameAr, Description = description };
            foreach (var key in permissions)
                role.Permissions.Add(new RolePermission { Permission = key });

            return context.Roles.Add(role);
        }

        private static void AddDemoCatalogue(AppDbContext context)
        {
            var electronics = context.Categories.Add(new Category { NameEn = "Electronics", NameAr = "إلكترونيات" });
            var groceries = context.Categories.Add(new Category { NameEn = "Groceries", NameAr = "بقالة" });
            var stationery = context.Categories.Add(new Category { NameEn = "Stationery", NameAr = "أدوات مكتبية" });
            var home = context.Categories.Add(new Category { NameEn = "Home", NameAr = "مستلزمات المنزل" });

            AddProduct(context, electronics, "USB-C Charger", "شاحن USB-C", 250m, 170m, 40);
            AddProduct(context, electronics, "Wireless Mouse", "فأرة لاسلكية", 320m, 220m, 25);
            AddProduct(context, electronics, "Earphones", "سماعات أذن", 180m, 110m, 6);
            AddProduct(context, groceries, "Rice 1 kg", "أرز 1 كجم", 38m, 31m, 120);
            AddProduct(context, groceries, "Sugar 1 kg", "سكر 1 كجم", 34m, 28m, 90);
            AddProduct(context, groceries, "Black Tea 250 g", "شاي أسود 250 جم", 75m, 58m, 8);
            AddProduct(context, stationery, "Notebook A4", "دفتر A4", 45m, 28m, 60);
            AddProduct(context, stationery, "Blue Pens (10)", "أقلام زرقاء (10)", 55m, 34m, 35);
            AddProduct(context, home, "Dish Soap", "سائل غسيل الأطباق", 42m, 30m, 50);
            AddProduct(context, home, "LED Bulb", "لمبة ليد", 65m, 44m, 0);

            AddCustomer(context, "Ahmed Hassan", "01000000001", "Cairo");
            AddCustomer(context, "Mona Ali", "01000000002", "Giza");
            AddCustomer(context, "Omar Khaled", "01000000003", "Alexandria");
        }

        private static void AddProduct(AppDbContext context, Category category, string nameEn, string nameAr, decimal price, decimal cost, int stock)
        {
            context.Products.Add(new Product
            {
                NameEn = nameEn,
                NameAr = nameAr,
                Category = category,
                Price = price,
                CostPrice = cost,
                StockQuantity = stock
            });
        }

        private static void AddCustomer(AppDbContext context, string name, string phone, string address)
        {
            context.Customers.Add(new Customer { FullName = name, Phone = phone, Address = address });
        }
    }
}
