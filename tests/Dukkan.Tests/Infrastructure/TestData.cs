using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Dukkan.Tests.Infrastructure;

/// <summary>
/// A small shop with fixed ids and dates (January to March 2026), so every page always shows the same thing.
/// It includes the awkward cases: deleted records, empty stock, names with quotes and tags, both languages.
/// </summary>
public static class TestData
{
    /// <summary>Every test user's password.</summary>
    public const string Password = "Test@12345";

    public static readonly Guid AdminRole = Id('a', 1), ManagerRole = Id('a', 2), CashierRole = Id('a', 3), DeletedRole = Id('a', 4);
    public static readonly Guid Admin = Id('b', 1), Manager = Id('b', 2), Cashier = Id('b', 3), Former = Id('b', 4), OldPassword = Id('b', 5);
    public static readonly Guid Drinks = Id('c', 1), Food = Id('c', 2), Empty = Id('c', 3), DeletedCategory = Id('c', 4);
    public static readonly Guid Quotes = Id('d', 2), OutOfStock = Id('d', 3), Low = Id('d', 4), DeletedProduct = Id('d', 21), ProductOfDeletedCategory = Id('d', 22);
    public static readonly Guid WalkIn = Id('e', 1), Ahmed = Id('e', 2), DeletedCustomer = Id('e', 19);
    public static readonly Guid ShortShift = Id('5', 1), OverShift = Id('5', 2), ForgottenShift = Id('5', 3);
    public const int InvoiceCount = 45;

    public static readonly string[] ManagerPermissions =
    {
        "dashboard.view", "pos.use", "invoices.create", "invoices.view", "invoices.cancel", "shifts.manage", "customers.view", "customers.manage",
        "products.view", "products.manage", "categories.view", "categories.manage", "reports.overview", "reports.bydate", "reports.byperiod",
        "reports.bycustomer", "reports.byproduct", "reports.bycategory", "reports.profit", "reports.inventory"
    };
    public static readonly string[] CashierPermissions = { "pos.use", "invoices.create", "invoices.view" };

    private static readonly DateTime Start = new(2026, 1, 1, 6, 0, 0);   // UTC, before the first sale
    private static readonly string PasswordHash = Hash(Password);

    /// <summary>A readable, fixed id: kind and number.</summary>
    public static Guid Id(char kind, int number) => new($"{new string(kind, 8)}-0000-4000-8000-{number:D12}");

    public static void Fill(TestDatabase db)
    {
        Roles(db);
        Users(db);
        var products = Catalogue(db);
        Customers(db);
        Shifts(db);
        Invoices(db, products);
        CloseShifts(db);
        foreach (var (key, value, n) in new[] { ("LowStockThreshold", "10", 1), ("ShowLowStockAlerts", "True", 2), ("ShopOpensAt", "09:00", 3), ("ShopClosesAt", "23:00", 4) })
            db.Insert("AppSettings", new { Id = Id('1', n), Key = key, Value = value, CreatedOn = Start, CreatedBy = Admin, IsDeleted = false });
        Activity(db);
    }

    // ---------- helpers the tests use to add their own records ----------

    public static Guid AddUser(TestDatabase db, string username, Guid role, Guid? id = null, string passwordHash = null, bool active = true)
    {
        var user = id ?? Guid.NewGuid();
        db.Insert("Users", new
        {
            Id = user, Username = username, PasswordEncrypted = passwordHash ?? PasswordHash, FullName = char.ToUpper(username[0]) + username[1..] + " Test",
            Email = username + "@dukkan.test", IsActive = active, RoleId = role, CreatedOn = Start, CreatedBy = Admin, IsDeleted = false
        });
        return user;
    }

    /// <summary>An open shift for everyone who can sign in and has none, as on a normal working day.</summary>
    public static void OpenShifts(TestDatabase db)
    {
        foreach (var user in db.Rows("SELECT Id, Username FROM Users u WHERE IsActive = 1 AND NOT EXISTS (SELECT 1 FROM Shifts s WHERE s.UserId = u.Id AND s.ClosedOn IS NULL)"))
            db.Insert("Shifts", new { Id = Guid.NewGuid(), ShiftNumber = "SH-TEST-" + user["Username"], UserId = user["Id"], OpeningCash = 100m, CreatedOn = DateTime.UtcNow, CreatedBy = user["Id"], IsDeleted = false });
    }

    public static Guid AddRole(TestDatabase db, string name, params string[] permissions)
    {
        var role = Guid.NewGuid();
        AddRole(db, role, name, "دور " + name, permissions, null);
        return role;
    }

    public static Guid AddProduct(TestDatabase db, string name, decimal price, decimal cost = 0, int stock = 100, Guid? category = null, Guid? id = null, string arabic = null, string description = null, bool deleted = false, string barcode = null)
    {
        var product = id ?? Guid.NewGuid();
        db.Insert("Products", new
        {
            Id = product, NameEn = name, NameAr = arabic ?? "منتج " + name, Barcode = barcode, CategoryId = category ?? Drinks, Price = price, CostPrice = cost, StockQuantity = stock,
            Description = description, CreatedOn = Start, CreatedBy = Admin, IsDeleted = deleted,
            DeletedOn = deleted ? Start.AddDays(50) : (DateTime?)null, DeletedBy = deleted ? Manager : (Guid?)null
        });
        return product;
    }

    public static Guid AddCustomer(TestDatabase db, string name, string phone, Guid? id = null, string email = null, string address = null, bool deleted = false)
    {
        var customer = id ?? Guid.NewGuid();
        db.Insert("Customers", new
        {
            Id = customer, FullName = name, Phone = phone, Email = email, Address = address, CreatedOn = Start, CreatedBy = Admin, IsDeleted = deleted,
            DeletedOn = deleted ? Start.AddDays(51) : (DateTime?)null, DeletedBy = deleted ? Admin : (Guid?)null
        });
        return customer;
    }

    public static Guid AddCategory(TestDatabase db, string name, Guid? id = null, string arabic = null, string description = null, bool deleted = false)
    {
        var category = id ?? Guid.NewGuid();
        db.Insert("Categories", new
        {
            Id = category, NameEn = name, NameAr = arabic ?? "فئة " + name, Description = description, CreatedOn = Start, CreatedBy = Admin, IsDeleted = deleted,
            DeletedOn = deleted ? Start.AddDays(52) : (DateTime?)null, DeletedBy = deleted ? Admin : (Guid?)null
        });
        return category;
    }

    // ---------- the shop ----------

    private static void Roles(TestDatabase db)
    {
        db.Insert("Roles", new { Id = AdminRole, NameEn = "Administrator", NameAr = "مدير النظام", Description = "Full access.", IsSystem = true, CreatedOn = Start, CreatedBy = Guid.Empty, IsDeleted = false });
        AddRole(db, ManagerRole, "Store Manager", "مدير المتجر", ManagerPermissions, null, 1);
        AddRole(db, CashierRole, "Cashier", "كاشير", CashierPermissions, null, 2);
        AddRole(db, DeletedRole, "Stock Keeper", "أمين المخزن", new[] { "products.view", "reports.inventory" }, Start.AddDays(53), 3);
    }

    private static void AddRole(TestDatabase db, Guid id, string en, string ar, string[] permissions, DateTime? deletedOn, int minutes = 10)
    {
        var deletedBy = deletedOn.HasValue ? Admin : (Guid?)null;
        db.Insert("Roles", new { Id = id, NameEn = en, NameAr = ar, IsSystem = false, CreatedOn = Start.AddMinutes(minutes), CreatedBy = Admin, IsDeleted = deletedOn.HasValue, DeletedOn = deletedOn, DeletedBy = deletedBy });
        foreach (var permission in permissions)
            db.Insert("RolePermissions", new { Id = Guid.NewGuid(), RoleId = id, Permission = permission, CreatedOn = Start.AddMinutes(minutes), CreatedBy = Admin, IsDeleted = deletedOn.HasValue, DeletedOn = deletedOn, DeletedBy = deletedBy });
    }

    private static void Users(TestDatabase db)
    {
        AddUser(db, "admin", AdminRole, Admin);
        AddUser(db, "manager", ManagerRole, Manager);
        AddUser(db, "cashier", CashierRole, Cashier);
        AddUser(db, "former", CashierRole, Former, active: false);
        AddUser(db, "oldpassword", CashierRole, OldPassword, OldStyleHash(Password));
    }

    private sealed record Item(Guid Id, string Name, decimal Price, decimal Cost);

    private static List<Item> Catalogue(TestDatabase db)
    {
        AddCategory(db, "Drinks", Drinks, "مشروبات", "Hot & cold");
        AddCategory(db, "Food", Food, "مأكولات");
        AddCategory(db, "Empty shelf", Empty, "رف فارغ");
        AddCategory(db, "Toys", DeletedCategory, "ألعاب", deleted: true);

        var items = new List<Item>();
        void Add(int n, string en, string ar, decimal price, decimal cost, int stock, string description = null)
        {
            var id = Id('d', n);
            AddProduct(db, en, price, cost, stock, n % 3 == 0 ? Food : Drinks, id, ar, description, barcode: n == 3 ? null : $"622{n:D10}");   // the bread has none
            items.Add(new Item(id, en, price, cost));
        }

        Add(1, "Tea 250 g", "شاي 250 جم", 75.50m, 58m, 80, "Black tea");
        Add(2, "Tom & Jerry's \"Best\" <b>Cola</b>", "كولا \"توم\" و<b>جيري</b>", 12.25m, 9.10m, 60, "Quotes \" ' & <tags>");
        Add(3, "Baladi bread", "عيش بلدي", 5m, 3.5m, 0);
        Add(4, "Orange juice", "عصير برتقال", 33.33m, 21m, 7);
        Add(5, "Mineral water", "مياه معدنية", 8m, 5m, 10);
        Add(6, "Rice 1 kg", "أرز 1 كجم", 38m, 31m, 120);
        for (int n = 7; n <= 20; n++)
            Add(n, $"Item {n:D2}", $"صنف {n:D2}", 10m + n * 1.15m, n % 5 == 0 ? 0m : 7m + n * 0.85m, 20 + n);

        AddProduct(db, "Old lemonade", 15m, 10m, 4, Drinks, DeletedProduct, "ليمونادة قديمة", deleted: true);
        AddProduct(db, "Toy car", 90m, 60m, 3, DeletedCategory, ProductOfDeletedCategory, "سيارة لعبة", deleted: true);
        items.Add(new Item(DeletedProduct, "Old lemonade", 15m, 10m));   // sold before it was deleted
        return items;
    }

    private static void Customers(TestDatabase db)
    {
        AddCustomer(db, "Walk-in customer", "0000000000", WalkIn);
        AddCustomer(db, "Ahmed Hassan", "01000000001", Ahmed, "ahmed@example.com", "12 Tahrir St., Cairo");
        AddCustomer(db, "منى علي", "01000000002", Id('e', 3), null, "الجيزة");
        AddCustomer(db, "O'Brien & Sons <Ltd>", "01000000003", Id('e', 4), "sales@example.com");
        for (int n = 5; n <= 18; n++)
            AddCustomer(db, $"Customer {n:D2}", $"0110000{n:D4}", Id('e', n));
        AddCustomer(db, "Deleted customer", "01299999999", DeletedCustomer, deleted: true);
    }

    // Three closed shifts (a shortage, a surplus, one a manager closed and corrected) and one that the administrator left open
    private static void Shifts(TestDatabase db)
    {
        void Add(Guid id, string day, int hour, Guid user, decimal opening) => db.Insert("Shifts", new
        {
            Id = id, ShiftNumber = $"SH-{day.Replace("-", "")}-0001", UserId = user, OpeningCash = opening, CreatedOn = DateTime.Parse(day).AddHours(hour),
            ClosedOn = user == Admin ? (DateTime?)null : DateTime.Parse(day).AddHours(hour), IsDeleted = false, CreatedBy = user   // the rest of the closing comes after the sales
        });
        Add(ShortShift, "2026-01-06", 7, Cashier, 300m);
        Add(OverShift, "2026-01-20", 8, Manager, 250.50m);
        Add(ForgottenShift, "2026-02-10", 7, Cashier, 200m);
        Add(Id('5', 4), "2026-03-01", 7, Admin, 500m);
    }

    private static void CloseShifts(TestDatabase db)
    {
        void Move(int n, Guid shift, string type, decimal amount, string reason, DateTime on, Guid? invoice = null) => db.Insert("CashMovements", new
        {
            Id = Id('6', n), ShiftId = shift, Type = type, Amount = amount, Reason = reason, InvoiceId = invoice, CreatedOn = on, CreatedBy = Cashier, IsDeleted = false
        });
        Move(1, ShortShift, "In", 100m, "More change from the safe", new DateTime(2026, 1, 6, 8, 0, 0));
        Move(2, ShortShift, "Out", 45.25m, "دفع للمورد & \"receipt\" <b>12</b>", new DateTime(2026, 1, 6, 10, 0, 0));
        var cancelled = Id('f', 11);
        Move(3, ForgottenShift, "Refund", db.Value<decimal>("SELECT TotalAmount FROM Invoices WHERE Id = @cancelled", new { cancelled }), null, new DateTime(2026, 2, 10, 9, 0, 0), cancelled);

        void Close(Guid shift, int hours, decimal difference, Guid by, string note, string correction = null) => db.Execute("""
            UPDATE s SET ClosedOn = DATEADD(hour, @hours, CreatedOn), ClosedBy = @by, ClosingNote = @note, CorrectionNote = @correction, ExpectedCash = e.Cash, CountedCash = e.Cash + @difference
            FROM Shifts s CROSS APPLY (SELECT s.OpeningCash + (SELECT ISNULL(SUM(TotalAmount), 0) FROM Invoices WHERE ShiftId = s.Id AND PaymentMethod = 'Cash')
                + (SELECT ISNULL(SUM(CASE Type WHEN 'In' THEN Amount ELSE -Amount END), 0) FROM CashMovements WHERE ShiftId = s.Id) Cash) e WHERE s.Id = @shift
            """, new { shift, hours, difference, by, note, correction });
        Close(ShortShift, 8, -20.25m, Cashier, null);
        Close(OverShift, 9, 5m, Manager, "Five more than expected");
        Close(ForgottenShift, 26, 0m, Manager, "Left open overnight", "The opening cash was typed twice");
    }

    // Sales on 45 different times over three months; the amounts follow the app's own rounding rules
    private static void Invoices(TestDatabase db, List<Item> items)
    {
        var perDay = new Dictionary<DateTime, int>();
        int line = 0;
        for (int n = 1; n <= InvoiceCount; n++)
        {
            var date = new DateTime(2026, 1, 3, 9, 5, 0).AddDays(n * 7 / 4).AddHours(n * 5 % 13).AddMinutes(n);
            int number = perDay[date.Date] = perDay.GetValueOrDefault(date.Date) + 1;
            var id = Id('f', n);
            var lines = Enumerable.Range(0, 1 + n % 4).Select(i =>
            {
                var item = items[(n * 3 + i * 7) % items.Count];
                int quantity = 1 + (n + i * 2) % 5;
                decimal percent = (n + i) % 4 == 0 ? 12.5m : 0m, discount = Money(item.Price * quantity * percent / 100);
                return new { item, quantity, percent, discount, total = item.Price * quantity - discount };
            }).ToList();
            decimal sub = lines.Sum(l => l.total), pct = n % 6 == 0 ? 7.5m : 0m, amount = Money(sub * pct / 100), total = sub - amount;
            var by = n % 9 == 0 ? Guid.Empty : n % 2 == 0 ? Cashier : Manager;   // an empty id is "System"
            var stamp = date.AddHours(-2);

            db.Insert("Invoices", new
            {
                Id = id, InvoiceNumber = $"INV-{date:yyyyMMdd}-{number:D4}", CustomerId = n % 3 == 0 ? WalkIn : n == 7 ? DeletedCustomer : Id('e', 2 + n % 12), InvoiceDate = date,
                SubTotal = sub, InvoiceDiscountPct = pct, InvoiceDiscountAmt = amount, TotalAmount = total, Notes = n % 10 == 0 ? "Deliver before 5 & call \"first\"\nملاحظة" : null,
                Status = n % 11 == 0 ? "Cancelled" : "Confirmed", AmountPaid = n % 4 == 0 ? null : n % 4 == 1 ? total : (decimal?)(Math.Ceiling(total / 50) * 50),
                PaymentMethod = n % 4 == 0 ? null : n % 4 == 1 ? "Card" : "Cash",   // the first kind is from before payments were recorded
                ShiftId = n is >= 2 and <= 7 ? ShortShift : n is >= 9 and <= 11 ? OverShift : n is >= 21 and <= 23 ? ForgottenShift : (Guid?)null,
                CreatedOn = stamp, CreatedBy = by, IsDeleted = false
            });
            foreach (var l in lines)
                db.Insert("InvoiceItems", new
                {
                    Id = Id('9', ++line), InvoiceId = id, ProductId = l.item.Id, ProductName = l.item.Name, UnitPrice = l.item.Price, UnitCost = l.item.Cost, Quantity = l.quantity,
                    DiscountPct = l.percent, DiscountAmt = l.discount, LineTotal = l.total, CreatedOn = stamp, CreatedBy = by, IsDeleted = false
                });
        }
    }

    // One of every kind of recorded action, spread over March 2026
    private static void Activity(TestDatabase db)
    {
        int n = 0;
        void Log(int hours, string action, Guid? user, string name, string type = null, Guid? id = null, string label = null, object[] changes = null, string parent = null, Guid? parentId = null, int request = 0) =>
            db.Insert("AuditLogs", new
            {
                Id = Id('2', ++n), OccurredOn = new DateTime(2026, 3, 1, 7, 0, 0).AddHours(hours).AddSeconds(n), RequestId = Id('3', request == 0 ? 1000 + n : request),
                UserId = user, UserName = name, Action = action, EntityType = type, EntityId = id, ParentType = parent, ParentId = parentId, Label = label,
                Changes = changes == null ? null : JsonSerializer.Serialize(changes, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
                IpAddress = "127.0.0.1", Browser = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36", Url = "/test/" + n
            });
        object Was(string field, string old, string @new) => new { field, old, @new };

        for (int day = 0; day < 12; day++)
        {
            Log(day * 24, "Login", Cashier, "cashier");
            Log(day * 24 + 9, "Logout", Cashier, "cashier");
        }
        Log(1, "Login", Manager, "manager");
        Log(2, "LoginFailed", Cashier, "cashier");
        Log(2, "LoginFailed", null, "nobody");
        Log(3, "LoginBlocked", Cashier, "cashier", label: "Already signed in elsewhere");
        Log(3, "SessionTakeOver", Cashier, "cashier", label: "Ended the session signed in elsewhere");
        Log(4, "AccessDenied", Cashier, "cashier", label: "/Settings");
        Log(26, "Create", Manager, "manager", "Product", Low, "Orange juice", new[] { Was("NameEn", null, "Orange juice"), Was("NameAr", null, "عصير برتقال"), Was("Price", null, "30.00"), Was("StockQuantity", null, "9") });
        Log(27, "Update", Manager, "manager", "Product", Low, "Orange juice", new[] { Was("Price", "30.00", "33.33"), Was("CategoryId", Food.ToString(), Drinks.ToString()) });
        Log(50, "Delete", Manager, "manager", "Product", DeletedProduct, "Old lemonade");
        Log(51, "Delete", Admin, "admin", "Customer", DeletedCustomer, "Deleted customer");
        Log(52, "Restore", Admin, "admin", "Category", Empty, "Empty shelf");
        Log(53, "Update", Admin, "admin", "AppSetting", Id('1', 1), "LowStockThreshold", new[] { Was("Value", "15", "10") });
        Log(54, "Deactivate", Admin, "admin", "User", Former, "former", new[] { Was("IsActive", "true", "false") });
        Log(55, "Create", Admin, "admin", "RolePermission", Id('4', 1), "Cashier · invoices.view", new[] { Was("Permission", null, "invoices.view") }, "Role", CashierRole);
        // one sale: the invoice, its line and the stock change belong to the same request
        Log(74, "Create", Cashier, "cashier", "Invoice", Id('f', 40), "INV-20260314-0001", new[] { Was("TotalAmount", null, "148.50") }, request: 1);
        Log(74, "Create", Cashier, "cashier", "InvoiceItem", Id('9', 90), "INV-20260314-0001 · Orange juice", new[] { Was("Quantity", null, "2") }, "Invoice", Id('f', 40), 1);
        Log(74, "Update", Cashier, "cashier", "Product", Low, "Orange juice", new[] { Was("StockQuantity", "9", "7") }, request: 1);
        Log(75, "Cancel", Manager, "manager", "Invoice", Id('f', 44), "INV-20260321-0001", new[] { Was("Status", "Confirmed", "Cancelled") });
        Log(76, "Close", Cashier, "cashier", "Shift", ShortShift, "SH-20260106-0001", new[] { Was("ClosedOn", null, "2026-01-06 15:00:00"), Was("ExpectedCash", null, "820.25"), Was("CountedCash", null, "800.00") });
        Log(76, "Create", Cashier, "cashier", "CashMovement", Id('6', 1), "SH-20260106-0001 · More change from the safe", new[] { Was("Type", null, "In"), Was("Amount", null, "100.00") }, "Shift", ShortShift);
        Log(76, "Print", Cashier, "cashier", "Invoice", Id('f', 40), "INV-20260314-0001");
        Log(77, "ExportExcel", Manager, "manager", label: "Reports/ExportProfit?groupBy=product");
        Log(78, "ExportPdf", Manager, "manager", label: "Invoices/ExportPdf");
    }

    private static decimal Money(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    // ---------- passwords, in the formats the app stores ----------

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return $"PBKDF2$100000${Convert.ToBase64String(salt)}${Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 100000, HashAlgorithmName.SHA256, 32))}";
    }

    /// <summary>How the first versions stored a password: still accepted, and upgraded at the next sign-in.</summary>
    private static string OldStyleHash(string password)
    {
        using var des = TripleDES.Create();
        des.Key = Encoding.UTF8.GetBytes(SiteHost.OldPasswordKey.PadRight(24)[..24]);
        return Convert.ToBase64String(des.EncryptEcb(Encoding.UTF8.GetBytes(password), PaddingMode.PKCS7));
    }
}
