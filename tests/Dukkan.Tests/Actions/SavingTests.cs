using System.Net;
using System.Text;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>
/// What the database library does by itself when something is saved: too long texts, extra decimals, two people
/// saving at the same moment. Recorded with Entity Framework 6, so another version can't change it unnoticed.
/// </summary>
[Collection(nameof(ActionsSite))]
public sealed class SavingTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private static Dictionary<string, string> Sale(params Guid[] products)
    {
        var form = new Dictionary<string, string> { ["CustomerId"] = "", ["InvoiceDiscountPct"] = "0", ["AmountPaid"] = "" };
        for (int i = 0; i < products.Length; i++)
        {
            form[$"Items[{i}].ProductId"] = products[i].ToString();
            form[$"Items[{i}].Quantity"] = "1";
            form[$"Items[{i}].DiscountPct"] = "0";
        }
        return form;
    }

    private int Stock(Guid product) => Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product });

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Too_long_texts_are_refused(string language)
    {
        var admin = await site.As("admin", language);
        var product = AddProduct(Db, "Long notes " + language, 5m);
        string x(int length) => new('x', length);
        var notes = Sale(product);
        notes["Notes"] = x(1001);
        var formNotes = new Dictionary<string, string>(notes) { ["CustomerId"] = Ahmed.ToString() };

        var text = new StringBuilder();
        async Task Try(string what, string path, object form)
        {
            var reply = await admin.Post(path, form);
            var answer = reply.ContentType == "application/json" ? reply.Message : string.Join(" + ", reply.Errors);
            text.AppendLine($"{what}: {(int)reply.Status} {answer}");
        }
        await Try("sale notes", "/Pos/Checkout", notes);
        await Try("invoice notes", "/Invoices/Create", formNotes);
        await Try("category description", "/Categories/Create", new { NameEn = "Long", NameAr = "طويل", Description = x(501) });
        await Try("product description", "/Products/Create", new { NameEn = "Long", NameAr = "طويل", CategoryId = Drinks, Price = "1", CostPrice = "1", StockQuantity = "1", Description = x(501) });
        await Try("customer address", "/Customers/Create", new { FullName = "Long", Phone = "0199", Address = x(501) });
        await Try("role name", "/Roles/Create", new Dictionary<string, string> { ["NameEn"] = x(101), ["NameAr"] = "طويل", ["Selected[0]"] = "pos.use" });
        await Try("role description", "/Roles/Create", new Dictionary<string, string> { ["NameEn"] = "Long", ["NameAr"] = "طويل", ["Description"] = x(301), ["Selected[0]"] = "pos.use" });
        await Try("username", "/Users/Create", new { Username = x(101), FullName = "Long", Email = "", Password, RoleId = CashierRole });
        Approved.Check("Actions", "too-long." + language, text.ToString());
        Assert.Equal(100, Stock(product));
    }

    [Fact]
    public async Task Extra_decimals_are_cut_off()
    {
        var admin = await site.As("admin");
        await admin.Post("/Products/Create", new { NameEn = "Decimals", NameAr = "كسور", CategoryId = Drinks, Price = "10.999", CostPrice = "5.559", StockQuantity = "50" });
        var product = Db.Row("SELECT Id, Price, CostPrice FROM Products WHERE NameEn = 'Decimals'");
        Assert.Equal((10.99m, 5.55m), ((decimal)product["Price"], (decimal)product["CostPrice"]));

        var form = Sale((Guid)product["Id"]);
        form["InvoiceDiscountPct"] = "1.999";
        form["Items[0].DiscountPct"] = "2.555";
        form["AmountPaid"] = "100.996";
        var id = (await admin.Post("/Pos/Checkout", form)).Json.GetProperty("id").GetGuid();
        var row = Db.Row("SELECT i.*, l.DiscountPct, l.DiscountAmt, l.LineTotal FROM Invoices i JOIN InvoiceItems l ON l.InvoiceId = i.Id WHERE i.Id = @id", new { id });
        Approved.Check("Actions", "decimals", string.Join("\n", new[] { "SubTotal", "InvoiceDiscountPct", "InvoiceDiscountAmt", "TotalAmount", "AmountPaid", "DiscountPct", "DiscountAmt", "LineTotal" }
            .Select(c => FormattableString.Invariant($"{c}: {row[c]}"))));
    }

    [Fact]
    public async Task Lines_keep_their_order_in_the_invoice_and_in_the_log()
    {
        var admin = await site.As("admin");
        var names = new[] { "Zebra", "Apple", "Mango", "Berry" };
        var id = (await admin.Post("/Pos/Checkout", Sale(names.Select(n => AddProduct(Db, "Order " + n, 3m)).ToArray()))).Json.GetProperty("id").GetGuid();

        var log = Db.Rows("SELECT Action, EntityType, Label FROM AuditLogs WHERE RequestId = (SELECT RequestId FROM AuditLogs WHERE EntityId = @id) ORDER BY Id", new { id })
            .Select(r => $"{r["Action"]} {r["EntityType"]} {((string)r["Label"]).Split(' ')[^1]}");
        Assert.Equal(names.Select(n => "Create InvoiceItem " + n).Concat(names.Select(n => "Update Product " + n)), log.Skip(1));

        var shown = (await admin.Get($"/Invoices/Details/{id}")).Page.QuerySelectorAll("td").Select(td => td.TextContent.Trim()).Where(t => t.StartsWith("Order "));
        Assert.Equal(names.Select(n => "Order " + n), shown);
    }

    [Fact]
    public async Task Permission_can_be_taken_away_and_given_back()
    {
        var admin = await site.As("admin");
        var role = AddRole(Db, "Back and forth", "customers.view", "pos.use");
        AddUser(Db, "backforth", role);
        using var visitor = site.Stranger();
        await visitor.SignIn("backforth");
        async Task Give(params string[] permissions)
        {
            var form = new Dictionary<string, string> { ["NameEn"] = "Back and forth", ["NameAr"] = "دور Back and forth" };
            for (int i = 0; i < permissions.Length; i++) form[$"Selected[{i}]"] = permissions[i];
            Assert.Equal("/Roles", (await admin.Post($"/Roles/Edit/{role}", form)).Location);
        }

        Assert.Equal(HttpStatusCode.OK, (await visitor.Get("/Customers")).Status);
        await Give("pos.use");
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.Get("/Customers")).Status);
        await Give("pos.use", "customers.view");
        Assert.Equal(HttpStatusCode.OK, (await visitor.Get("/Customers")).Status);
        await Give("pos.use");
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.Get("/Customers")).Status);

        // every change is kept: the one taken away twice, and the one that never changed
        var rows = Db.Rows("SELECT Permission, IsDeleted FROM RolePermissions WHERE RoleId = @role ORDER BY Permission, IsDeleted", new { role });
        Assert.Equal(new[] { "customers.view True", "customers.view True", "pos.use False" }, rows.Select(r => $"{r["Permission"]} {r["IsDeleted"]}"));
    }

    // ---------- two people at the same moment ----------

    [Fact]
    public async Task Restore_is_refused_when_the_name_is_taken_at_that_moment()
    {
        var admin = await site.As("admin");
        var category = AddCategory(Db, "Race category", deleted: true);
        using var other = Db.Begin("INSERT Categories (Id, NameEn, NameAr, CreatedOn, CreatedBy, IsDeleted) VALUES (NEWID(), 'Race category', 'x', GETUTCDATE(), NEWID(), 0)");
        var restore = admin.Post($"/RecycleBin/Restore/{category}", new { type = "Category" });
        await other.CommitWhenAwaited();

        var reply = await restore;
        Assert.Equal((false, "Another record now uses the same name, phone or barcode."), (reply.Success, reply.Message));
        Assert.True(Db.Value<bool>("SELECT IsDeleted FROM Categories WHERE Id = @category", new { category }));
    }

    [Fact]
    public async Task Barcode_is_refused_when_it_is_taken_at_that_moment()
    {
        var admin = await site.As("admin");
        using var other = Db.Begin("INSERT Products (Id, NameEn, NameAr, Barcode, CategoryId, Price, CostPrice, StockQuantity, CreatedOn, CreatedBy, IsDeleted) VALUES (NEWID(), 'Race barcode', 'x', '7000000000001', @Drinks, 1, 1, 1, GETUTCDATE(), NEWID(), 0)", new { Drinks });
        var save = admin.Post("/Products/Create", new { NameEn = "Second", NameAr = "ثان", Barcode = "7000000000001", CategoryId = Drinks, Price = "1", CostPrice = "1", StockQuantity = "1" });
        await other.CommitWhenAwaited();

        Assert.Contains("Another product has this barcode.", (await save).Errors);
        Assert.Equal(1, Db.Value<int>("SELECT COUNT(*) FROM Products WHERE Barcode = '7000000000001'"));
    }

    [Fact]
    public async Task Sale_gets_the_next_number_when_another_took_it_at_that_moment()
    {
        var admin = await site.As("admin");
        var product = AddProduct(Db, "Race number", 5m);
        var first = (await admin.Post("/Pos/Checkout", Sale(product))).Json.GetProperty("number").GetString();
        string Number(int after) => first[..^4] + (int.Parse(first[^4..]) + after).ToString("D4");

        using var other = Db.Begin("INSERT Invoices (Id, InvoiceNumber, CustomerId, InvoiceDate, SubTotal, InvoiceDiscountPct, InvoiceDiscountAmt, TotalAmount, Status, CreatedOn, CreatedBy, IsDeleted) " +
            "VALUES (NEWID(), @number, @WalkIn, '2026-01-01', 0, 0, 0, 0, 'Draft', GETUTCDATE(), NEWID(), 0)", new { number = Number(1), WalkIn });
        var sale = admin.Post("/Pos/Checkout", Sale(product));
        await other.CommitWhenAwaited();

        var reply = await sale;
        Assert.True(reply.Success, reply.Text);
        Assert.Equal(Number(2), reply.Json.GetProperty("number").GetString());
        Assert.Equal(98, Stock(product));
        var id = reply.Json.GetProperty("id").GetGuid();
        Assert.Equal(Number(2), Db.Rows("SELECT Label FROM AuditLogs WHERE EntityId = @id AND Action = 'Create'", new { id }).Single()["Label"]);   // logged once, with its real number
    }

    [Fact]
    public async Task Sale_is_refused_when_the_stock_changes_at_that_moment()
    {
        var admin = await site.As("admin");
        var product = AddProduct(Db, "Race stock", 5m, stock: 10);
        int invoices = Db.Value<int>("SELECT COUNT(*) FROM Invoices"), log = Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'Invoice'");
        using var other = Db.Begin("UPDATE Products SET StockQuantity = 4 WHERE Id = @product", new { product });
        var sale = admin.Post("/Pos/Checkout", Sale(product));
        await other.CommitWhenAwaited();

        var reply = await sale;
        Assert.Equal((false, "Stock was changed by another transaction. Please review quantities and try again."), (reply.Success, reply.Message));
        Assert.Equal((4, invoices, log), (Stock(product), Db.Value<int>("SELECT COUNT(*) FROM Invoices"), Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'Invoice'")));
    }
}
