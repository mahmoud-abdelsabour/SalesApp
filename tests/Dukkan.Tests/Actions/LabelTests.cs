using System.Net;
using System.Text.Json;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>What the labels page asks of the server. The labels themselves are tested in Browser/LabelTests.</summary>
[Collection(nameof(ActionsSite))]
public sealed class LabelTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    [Fact]
    public async Task Products_without_a_barcode_get_store_codes_all_at_once()
    {
        var ids = Enumerable.Range(1, 3).Select(i => AddProduct(Db, "Codeless " + i, 5m)).ToArray();
        var kept = AddProduct(Db, "Has a code", 5m, barcode: "KEEP-ME");
        var deleted = AddProduct(Db, "Codeless deleted", 5m);
        Db.Execute("UPDATE Products SET IsDeleted = 1 WHERE Id = @deleted", new { deleted });
        int without = Db.Value<int>("SELECT COUNT(*) FROM Products WHERE Barcode IS NULL AND IsDeleted = 0");

        // seeing the products isn't enough
        AddUser(Db, "labels-viewer", AddRole(Db, "Labels viewer", "products.view"));
        var viewer = await site.As("labels-viewer");
        Assert.Null((await viewer.Get("/Products/Labels")).Page.QuerySelector("#lbGive"));
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.Post("/Products/GiveStoreCodes")).Status);
        Assert.Equal(without, Db.Value<int>("SELECT COUNT(*) FROM Products WHERE Barcode IS NULL AND IsDeleted = 0"));

        var manager = await site.As("manager");
        Assert.NotNull((await manager.Get("/Products/Labels")).Page.QuerySelector("#lbGive"));
        var reply = await manager.Post("/Products/GiveStoreCodes", ajax: true);
        Assert.True(reply.Success, reply.Message);
        Assert.Equal("Products given a store code: " + without, reply.Message);

        var codes = Db.Rows("SELECT Barcode FROM Products WHERE NameEn LIKE 'Codeless _'").Select(r => (string)r["Barcode"]).ToArray();
        Assert.Equal(3, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches("^200[0-9]{10}$", code));
        Assert.Equal("KEEP-ME", Db.Value<string>("SELECT Barcode FROM Products WHERE Id = @kept", new { kept }));
        Assert.Null(Db.Value<string>("SELECT Barcode FROM Products WHERE Id = @deleted", new { deleted }));
        Assert.Equal(3, Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Update' AND UserName = 'manager' AND Changes LIKE '%Barcode%' AND EntityId IN (@a, @b, @c)", new { a = ids[0], b = ids[1], c = ids[2] }));

        Assert.Equal("Products given a store code: 0", (await manager.Post("/Products/GiveStoreCodes", ajax: true)).Message);
    }

    [Fact]
    public async Task Page_gets_the_bars_of_every_product_on_sale()
    {
        AddProduct(Db, "Label data", 12.5m, stock: 4, barcode: "96385074");
        var none = AddProduct(Db, "Label data none", 5m);
        var deleted = AddProduct(Db, "Label data deleted", 5m, barcode: "DELETED-1");
        Db.Execute("UPDATE Products SET IsDeleted = 1 WHERE Id = @deleted", new { deleted });

        using var data = JsonDocument.Parse((await (await site.As("manager")).GetAjax("/Products/LabelProducts")).Bytes);
        var list = data.RootElement.EnumerateArray().ToDictionary(p => p.GetProperty("NameEn").GetString() + p.GetProperty("Id").GetGuid());
        Assert.Equal(Db.Value<int>("SELECT COUNT(*) FROM Products WHERE IsDeleted = 0"), list.Count);
        Assert.DoesNotContain(list.Keys, name => name.EndsWith(deleted.ToString()));

        var product = list.Single(p => p.Key.StartsWith("Label data") && p.Value.GetProperty("Barcode").GetString() == "96385074").Value;
        Assert.Equal((12.5m, 4, "EAN8"), (product.GetProperty("Price").GetDecimal(), product.GetProperty("Stock").GetInt32(), product.GetProperty("Symbol").GetProperty("Type").GetString()));
        Assert.Equal(JsonValueKind.Null, list["Label data none" + none].GetProperty("Symbol").ValueKind);
    }

    [Fact]
    public async Task Printing_is_in_the_activity_log()
    {
        var manager = await site.As("manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.Post("/Products/LabelsPrinted", new { labels = 24, products = 3 }, ajax: true)).Status);
        Assert.Equal("24|3", Db.Value<string>("SELECT TOP 1 Label FROM AuditLogs WHERE Action = 'Print' AND UserName = 'manager' ORDER BY OccurredOn DESC"));
        Assert.Contains("Barcode labels: 24, products: 3", (await (await site.As("admin")).Get("/Activity")).Page.Body.TextContent);
        Assert.Contains("ملصقات باركود: 24، منتجات: 3", (await (await site.As("admin", "ar")).Get("/Activity")).Page.Body.TextContent);

        int logged = Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Print'");
        foreach (var wrong in new object[] { new { labels = 0, products = 0 }, new { labels = 2, products = 3 }, new { labels = -1, products = 1 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.Post("/Products/LabelsPrinted", wrong, ajax: true)).Status);
        foreach (var unread in new object[] { new { labels = "x", products = 1 }, new { } })   // like any address that isn't filled in right
            Assert.Equal(HttpStatusCode.NotFound, (await manager.Post("/Products/LabelsPrinted", unread, ajax: true)).Status);
        Assert.Equal(logged, Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Print'"));
    }
}
