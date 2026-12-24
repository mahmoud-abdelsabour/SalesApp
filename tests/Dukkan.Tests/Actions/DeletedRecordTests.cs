using System.Text;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>A sale stays in every invoice page, report and total after its product, category and customer are deleted.</summary>
[Collection(nameof(ActionsSite))]
public sealed class DeletedRecordTests(ActionsSite site)
{
    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Sales_of_deleted_records_are_still_shown(string language)
    {
        var admin = await site.As("admin", language);
        var category = AddCategory(site.Db, "Gone category " + language);
        var product = AddProduct(site.Db, "Gone product " + language, 20m, 12m, category: category);
        var customer = AddCustomer(site.Db, "Gone customer " + language, "0155" + language);
        var reply = await admin.Post("/Pos/Checkout", new Dictionary<string, string>
        {
            ["CustomerId"] = customer.ToString(), ["InvoiceDiscountPct"] = "0", ["AmountPaid"] = "",
            ["Items[0].ProductId"] = product.ToString(), ["Items[0].Quantity"] = "3", ["Items[0].DiscountPct"] = "0"
        });
        var invoice = reply.Json.GetProperty("id").GetGuid();

        // a month of its own, so that the reports hold this sale only
        var day = language == "en" ? "2019-05-10" : "2019-06-11";
        site.Db.Execute($"UPDATE Invoices SET InvoiceDate = '{day}T10:30:00', InvoiceNumber = 'INV-{day.Replace("-", "")}-0001' WHERE Id = '{invoice}'");

        var range = $"from={day}&to={day}";
        string[] pages =
        {
            $"/Invoices/Details/{invoice}", $"/Invoices/Print/{invoice}", $"/Invoices/Index?dateFrom={day}&dateTo={day}", $"/Invoices/Export?dateFrom={day}&dateTo={day}",
            $"/Reports/ByDate?{range}", $"/Reports/ByPeriod?granularity=day&{range}", $"/Reports/ByCustomer?{range}", $"/Reports/ByProduct?{range}",
            $"/Reports/ByCategory?{range}", $"/Reports/Profit?{range}", $"/Reports/Profit?groupBy=category&{range}", $"/Reports/Export?type=category&{range}",
            $"/Reports/Index?{range}", "/Home/GetTopProducts", "/Home/GetRevenueByCategory"
        };
        async Task<string[]> Read()
        {
            var texts = new List<string>();
            foreach (var page in pages) texts.Add(Readable.Of(await admin.Get(page)));
            return texts.ToArray();
        }

        await admin.Get("/Customers/Index");   // shows (and so uses up) a "saved" message another test may have left
        var before = await Read();
        Assert.True((await admin.Post($"/Products/Delete/{product}")).Success);
        Assert.True((await admin.Post($"/Categories/Delete/{category}")).Success);
        Assert.True((await admin.Post($"/Customers/Delete/{customer}")).Success);
        var after = await Read();

        Assert.Equal(3, site.Db.Value<int>("SELECT (SELECT COUNT(*) FROM Products WHERE Id = @product AND IsDeleted = 1) + (SELECT COUNT(*) FROM Categories WHERE Id = @category AND IsDeleted = 1) + (SELECT COUNT(*) FROM Customers WHERE Id = @customer AND IsDeleted = 1)", new { product, category, customer }));
        for (int i = 0; i < pages.Length; i++) Assert.True(before[i] == after[i], $"{pages[i]} changed after the records were deleted.\n--- before\n{before[i]}\n--- after\n{after[i]}");

        var text = new StringBuilder();
        for (int i = 0; i < pages.Length - 3; i++) text.AppendLine("===== " + pages[i]).AppendLine(after[i]);   // the last three also show the other tests' sales
        Approved.Check("Actions", "deleted-records." + language, text.ToString().Replace(invoice.ToString(), "{invoice}"));
    }
}
