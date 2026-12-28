using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>What the activity log records about each action.</summary>
[Collection(nameof(ActionsSite))]
public sealed class AuditTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private void Check(string name) => Approved.Check("Actions", "audit-" + name, site.AuditSinceMark(Admin));

    [Fact]
    public async Task Record_changes_are_logged_field_by_field()
    {
        var admin = await site.As("admin");
        await admin.Get("/");
        site.MarkAudit();

        await admin.Post("/Categories/Create", new { NameEn = "Logged", NameAr = "مسجل", Description = "x" });
        var category = Db.Value<Guid>("SELECT Id FROM Categories WHERE NameEn = 'Logged'");
        await admin.Post("/Products/Create", new { NameEn = "Logged product", NameAr = "منتج", Barcode = "6220000009999", CategoryId = category, Price = "10", CostPrice = "5.5", StockQuantity = "3" });
        var product = Db.Value<Guid>("SELECT Id FROM Products WHERE NameEn = 'Logged product'");
        await admin.Post($"/Products/Edit/{product}", new { NameEn = "Logged product", NameAr = "منتج", Barcode = "6220000009999", CategoryId = category, Price = "12.75", CostPrice = "5.5", StockQuantity = "3", Description = "new" });
        await admin.Post($"/Products/Edit/{product}", new { NameEn = "Logged product", NameAr = "منتج", Barcode = "6220000009999", CategoryId = category, Price = "12.75", CostPrice = "5.5", StockQuantity = "3", Description = "new" });   // nothing changed
        await admin.Post($"/Products/Delete/{product}");
        await admin.Post($"/RecycleBin/Restore/{product}", new { type = "Product" });
        await admin.Post("/Customers/Create", new { FullName = "Logged customer", Phone = "01777000001", Email = "l@example.com" });
        Check("records");
    }

    [Fact]
    public async Task Sales_are_logged_with_their_lines_and_stock()
    {
        var admin = await site.As("admin");
        var product = AddProduct(Db, "Logged sale", 20m, 12m, 10);
        await admin.Post("/Auth/KeepAlive");
        site.MarkAudit();

        var form = new Dictionary<string, string>
        {
            ["CustomerId"] = Ahmed.ToString(), ["InvoiceDiscountPct"] = "10", ["AmountPaid"] = "50", ["Items[0].ProductId"] = product.ToString(), ["Items[0].Quantity"] = "2", ["Items[0].DiscountPct"] = "5"
        };
        var id = (await admin.Post("/Pos/Checkout", form)).Json.GetProperty("id").GetGuid();
        await admin.Get($"/Invoices/Print/{id}");
        await admin.Get($"/Invoices/ExportDetails/{id}");
        await admin.Post($"/Invoices/Cancel/{id}");
        Check("sales");

        var requests = Db.Value<int>("SELECT COUNT(DISTINCT RequestId) FROM AuditLogs WHERE Action = 'Create' AND (EntityId = @id OR ParentId = @id)", new { id });
        Assert.Equal(1, requests);   // one sale is one entry in the log
    }

    [Fact]
    public async Task User_role_and_setting_changes_are_logged_without_passwords()
    {
        var admin = await site.As("admin");
        await admin.Post("/Auth/KeepAlive");
        site.MarkAudit();

        await admin.Post("/Users/Create", new { Username = "logged", FullName = "Logged User", Email = "", Password = "Secret@999", RoleId = CashierRole });
        var user = Db.Value<Guid>("SELECT Id FROM Users WHERE Username = 'logged'");
        await admin.Post($"/Users/Edit/{user}", new { Username = "logged", FullName = "Logged User", Email = "", RoleId = ManagerRole });
        await admin.Post($"/Users/ToggleActive/{user}");
        await admin.Post($"/Users/ToggleActive/{user}");
        await admin.Post("/Roles/Create", new Dictionary<string, string> { ["NameEn"] = "Logged role", ["NameAr"] = "دور مسجل", ["Selected[0]"] = "pos.use" });
        var role = Db.Value<Guid>("SELECT Id FROM Roles WHERE NameEn = 'Logged role'");
        await admin.Post($"/Roles/Edit/{role}", new Dictionary<string, string> { ["NameEn"] = "Logged role", ["NameAr"] = "دور مسجل", ["Selected[0]"] = "invoices.view" });
        await admin.Post("/Settings", new { LowStockThreshold = "11", ShowLowStockAlerts = "true", OpensAt = "9", ClosesAt = "23", ActivityMonths = "24" });
        await admin.Post("/Settings", new { LowStockThreshold = "10", ShowLowStockAlerts = "true", OpensAt = "9", ClosesAt = "23", ActivityMonths = "24" });

        var text = site.AuditSinceMark(Admin);
        Assert.DoesNotContain("Secret@999", text);
        Assert.DoesNotContain("PBKDF2", text);
        Check("administration");
    }

    [Fact]
    public async Task Exports_and_refused_pages_are_logged()
    {
        var user = AddUser(Db, "watched", AddRole(Db, "Watched", "products.view"));
        using var visitor = site.Stranger();
        site.MarkAudit();
        await visitor.SignIn("watched", "wrong");
        await visitor.SignIn("watched");
        await visitor.Get($"/Products/Export?categoryId={Food}");
        await visitor.Get("/Products/ExportPdf");
        await visitor.Get("/Settings");
        await visitor.Get("/Products");   // looking at a page isn't logged
        await visitor.Get("/Auth/Logout");
        Approved.Check("Actions", "audit-security", site.AuditSinceMark(user));
    }

    [Fact]
    public async Task Old_activity_is_deleted_once_a_day_when_a_limit_is_set()
    {
        await (await site.As("admin")).Get("/");   // the first recorded action of the day (a sign-in) started it
        string[] Left() => Db.Rows("SELECT UserName FROM AuditLogs WHERE UserName LIKE '%months ago'").Select(r => (string)r["UserName"]).ToArray();
        for (int i = 0; i < 40 && Left().Length > 1; i++) await Task.Delay(250, TestContext.Current.CancellationToken);   // it runs in the background

        Assert.Equal(new[] { "23 months ago" }, Left());
        Assert.Equal(1, Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Cleanup'"));
        var cleanup = Db.Row("SELECT UserName, IpAddress, Browser, Url FROM AuditLogs WHERE Action = 'Cleanup'");
        Assert.Equal(("System", null, null, null), ((string)cleanup["UserName"], cleanup["IpAddress"], cleanup["Browser"], cleanup["Url"]));   // nobody's request
        Assert.True(Db.Value<int>("SELECT COUNT(*) FROM Invoices") >= InvoiceCount);
    }
}
