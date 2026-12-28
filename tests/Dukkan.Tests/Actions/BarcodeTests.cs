using System.Net;
using ClosedXML.Excel;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Barcodes on the product form, in the recycle bin and in the exported list. Scanning is in Browser/ScannerTests.</summary>
[Collection(nameof(ActionsSite))]
public sealed class BarcodeTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private static object Product(string name, string barcode) =>
        new { NameEn = name, NameAr = "منتج", Barcode = barcode, CategoryId = Drinks, Price = "5", CostPrice = "3", StockQuantity = "9" };

    private string BarcodeOf(string name) => Db.Value<string>("SELECT Barcode FROM Products WHERE NameEn = @name", new { name });

    [Theory]
    [InlineData("Zero first", "0012345678905", "0012345678905")]
    [InlineData("Spaces around", "  6223000000019 ", "6223000000019")]
    [InlineData("Arabic digits", "٦٢٢٣٠٠٠٠٠٠٠٢٦", "6223000000026")]
    [InlineData("Letters", "Ab-12/3.4", "Ab-12/3.4")]
    public async Task Barcode_is_saved_as_it_was_scanned(string name, string typed, string saved)
    {
        var reply = await (await site.As("manager")).Post("/Products/Create", Product(name, typed));
        Assert.True(reply.Status == HttpStatusCode.Redirect, string.Join(" + ", reply.Errors));
        Assert.Equal(saved, BarcodeOf(name));
    }

    [Fact]
    public async Task Product_without_a_barcode_gets_one_of_the_shops_own()
    {
        var manager = await site.As("manager");
        await manager.Post("/Products/Create", Product("Loose nuts", ""));
        Assert.Matches("^200[0-9]{10}$", BarcodeOf("Loose nuts"));

        // one from before barcodes: at its next change; and it is kept after that
        var old = AddProduct(Db, "From before", 5m);
        AddProduct(Db, "From before too", 5m);   // several may have none
        Assert.Equal("", (await manager.Get($"/Products/Edit/{old}")).Page.QuerySelector("#Barcode").GetAttribute("value") ?? "");
        await manager.Post($"/Products/Edit/{old}", Product("From before", ""));
        var made = BarcodeOf("From before");
        Assert.Matches("^200[0-9]{10}$", made);
        Assert.Equal(made, (await manager.Get($"/Products/Edit/{old}")).Page.QuerySelector("#Barcode").GetAttribute("value"));
        await manager.Post($"/Products/Edit/{old}", Product("From before", made));
        Assert.Equal(made, BarcodeOf("From before"));
    }

    [Theory]
    [InlineData("en", "Another product has this barcode: Has it en.", "A barcode has 4 to 50 English letters, digits or the signs - . _ / + $ % :")]
    [InlineData("ar", "منتج آخر له هذا الباركود: منتج Has it ar.", "يتكون الباركود من 4 إلى 50 حرفاً إنجليزياً أو رقماً أو العلامات - . _ / + $ % :")]
    public async Task Wrong_barcode_is_refused(string language, string taken, string invalid)
    {
        var manager = await site.As("manager", language);
        AddProduct(Db, "Has it " + language, 5m, barcode: "Taken-" + language);
        var other = AddProduct(Db, "Wants it " + language, 5m, barcode: "Own-" + language);

        foreach (var address in new[] { "/Products/Create", $"/Products/Edit/{other}" })
        {
            async Task Refused(string barcode, string message)
            {
                var reply = await manager.Post(address, Product("Wants it now " + language, barcode));
                Assert.Equal((HttpStatusCode.OK, message), (reply.Status, Assert.Single(reply.Errors)));
                Assert.Equal(barcode, reply.Page.QuerySelector("#Barcode").GetAttribute("value"));   // still there, to correct it
            }
            await Refused("taken-" + language, taken);   // capitals make no difference
            await Refused("123", invalid);
            await Refused(new string('1', 51), invalid);
            await Refused("باركود", invalid);
        }
        Assert.Equal("Own-" + language, BarcodeOf("Wants it " + language));
    }

    [Fact]
    public async Task Deleted_products_barcode_is_free_and_can_block_its_return()
    {
        var admin = await site.As("admin");
        var first = AddProduct(Db, "First owner", 5m, barcode: "6224000000017");
        Assert.True((await admin.Post($"/Products/Delete/{first}")).Success);
        await admin.Post("/Products/Create", Product("Second owner", "6224000000017"));
        Assert.Equal("6224000000017", BarcodeOf("Second owner"));

        var reply = await admin.Post($"/RecycleBin/Restore/{first}", new { type = "Product" });
        Assert.Equal((false, "Another product has the same barcode: Second owner."), (reply.Success, reply.Message));
        Db.Execute("UPDATE Products SET Barcode = NULL WHERE NameEn = 'Second owner'");
        Assert.True((await admin.Post($"/RecycleBin/Restore/{first}", new { type = "Product" })).Success);

        // two without a barcode don't stand in each other's way
        var none = AddProduct(Db, "Deleted without", 5m, deleted: true);
        Assert.True((await admin.Post($"/RecycleBin/Restore/{none}", new { type = "Product" })).Success);
    }

    [Fact]
    public async Task Same_code_with_12_or_13_digits_is_one_code()
    {
        var admin = await site.As("admin");
        var deleted = AddProduct(Db, "Thirteen, deleted", 5m, barcode: "0812345678903", deleted: true);
        AddProduct(Db, "Twelve", 5m, barcode: "812345678903");
        Assert.Equal("Another product has this barcode: Twelve.", Assert.Single((await admin.Post("/Products/Create", Product("Thirteen", "0812345678903"))).Errors));
        Assert.Equal("Another product has the same barcode: Twelve.", (await admin.Post($"/RecycleBin/Restore/{deleted}", new { type = "Product" })).Message);
    }

    [Fact]
    public async Task Excel_keeps_the_zeros_and_the_history_shows_the_change()
    {
        var admin = await site.As("admin");
        var product = AddProduct(Db, "Exported", 5m, barcode: "0000000012345");
        using (var book = new XLWorkbook(new MemoryStream((await admin.Get("/Products/Export")).Bytes)))
        {
            var cell = book.Worksheets.First().CellsUsed(c => c.GetString() == "0000000012345").Single();
            Assert.Equal(XLDataType.Text, cell.DataType);
        }

        await admin.Post($"/Products/Edit/{product}", Product("Exported", "0000000099999"));
        var history = (await admin.Get($"/Activity/Record/{product}?type=Product")).Page.Body.TextContent;
        Assert.Contains("Barcode", history);
        Assert.Contains("0000000099999", history);
    }
}
