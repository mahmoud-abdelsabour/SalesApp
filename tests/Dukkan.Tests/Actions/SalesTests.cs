using System.Net;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Selling at the cashier and with the invoice form, cancelling, and what happens to stock and money.</summary>
[Collection(nameof(ActionsSite))]
public sealed class SalesTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private static Dictionary<string, string> Sale(params (Guid product, int quantity, string discount)[] lines)
    {
        var form = new Dictionary<string, string> { ["CustomerId"] = "", ["InvoiceDiscountPct"] = "0", ["AmountPaid"] = "" };
        for (int i = 0; i < lines.Length; i++)
        {
            form[$"Items[{i}].ProductId"] = lines[i].product.ToString();
            form[$"Items[{i}].Quantity"] = lines[i].quantity.ToString();
            form[$"Items[{i}].DiscountPct"] = lines[i].discount;
        }
        return form;
    }

    private static Dictionary<string, string> With(Dictionary<string, string> form, string field, string value)
    {
        form[field] = value;
        return form;
    }

    private int Stock(Guid product) => Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product });
    private int Invoices() => Db.Value<int>("SELECT COUNT(*) FROM Invoices");
    private Dictionary<string, object> Invoice(Guid id) => Db.Row("SELECT * FROM Invoices WHERE Id = @id", new { id });

    // ---------- the cashier ----------

    // Decimals are sent the same way in Arabic, where the written separator can differ
    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Sale_is_saved_with_the_right_amounts(string language)
    {
        var a = AddProduct(Db, "Sale A " + language, 10.05m, 6.40m, 20);
        var b = AddProduct(Db, "Sale B " + language, 3.33m, 1.11m, 20);
        var cashier = await site.As("cashier", language);
        var form = Sale((a, 1, "50"), (b, 3, "12.5"));
        form["InvoiceDiscountPct"] = "7.5";
        form["AmountPaid"] = "20.50";

        var reply = await cashier.Post("/Pos/Checkout", form, ajax: true);

        // 10.05 - 5.03 (half a piastre rounds up) = 5.02; 9.99 - 1.25 = 8.74; 13.76 - 1.03 = 12.73
        Assert.True(reply.Success, reply.Text);
        Assert.Equal(12.73m, reply.Json.GetProperty("total").GetDecimal());
        Assert.Equal(20.50m, reply.Json.GetProperty("paid").GetDecimal());
        Assert.Equal(7.77m, reply.Json.GetProperty("change").GetDecimal());

        var id = reply.Json.GetProperty("id").GetGuid();
        var invoice = Invoice(id);
        Assert.Equal(13.76m, invoice["SubTotal"]);
        Assert.Equal(7.50m, invoice["InvoiceDiscountPct"]);
        Assert.Equal(1.03m, invoice["InvoiceDiscountAmt"]);
        Assert.Equal(12.73m, invoice["TotalAmount"]);
        Assert.Equal(20.50m, invoice["AmountPaid"]);
        Assert.Equal("Confirmed", invoice["Status"]);
        Assert.Equal(WalkIn, invoice["CustomerId"]);
        Assert.Equal(Cashier, invoice["CreatedBy"]);
        Assert.Equal(reply.Json.GetProperty("number").GetString(), invoice["InvoiceNumber"]);
        Assert.InRange((DateTime)invoice["InvoiceDate"], Readable.EgyptNow.AddMinutes(-2), Readable.EgyptNow.AddMinutes(1));   // Egypt time
        Assert.InRange((DateTime)invoice["CreatedOn"], DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));            // UTC

        var lines = Db.Rows("SELECT * FROM InvoiceItems WHERE InvoiceId = @id ORDER BY UnitPrice DESC", new { id });
        Assert.Equal(new object[] { "Sale A " + language, 10.05m, 6.40m, 1, 50m, 5.03m, 5.02m }, Line(lines[0]));
        Assert.Equal(new object[] { "Sale B " + language, 3.33m, 1.11m, 3, 12.50m, 1.25m, 8.74m }, Line(lines[1]));

        Assert.Equal(19, Stock(a));
        Assert.Equal(17, Stock(b));
    }

    private static object[] Line(Dictionary<string, object> r) =>
        new[] { r["ProductName"], r["UnitPrice"], r["UnitCost"], r["Quantity"], r["DiscountPct"], r["DiscountAmt"], r["LineTotal"] };

    [Fact]
    public async Task Nothing_typed_as_paid_means_the_exact_amount()
    {
        var product = AddProduct(Db, "Exact", 19.99m);
        var reply = await (await site.As("cashier")).Post("/Pos/Checkout", Sale((product, 2, "0")));

        Assert.Equal(39.98m, reply.Json.GetProperty("paid").GetDecimal());
        Assert.Equal(0m, reply.Json.GetProperty("change").GetDecimal());
        Assert.Equal(39.98m, Invoice(reply.Json.GetProperty("id").GetGuid())["AmountPaid"]);
    }

    [Fact]
    public async Task Sale_to_a_chosen_customer_is_theirs()
    {
        var product = AddProduct(Db, "For Ahmed", 5m);
        var reply = await (await site.As("cashier")).Post("/Pos/Checkout", With(Sale((product, 1, "0")), "CustomerId", Ahmed.ToString()));
        Assert.Equal(Ahmed, Invoice(reply.Json.GetProperty("id").GetGuid())["CustomerId"]);
    }

    public static TheoryData<string, string> RefusedSales => new()
    {
        { "InvoiceDiscountPct=101", "invoice discount over 100" },
        { "InvoiceDiscountPct=-1", "negative invoice discount" },
        { "Items[0].DiscountPct=100.5", "line discount over 100" },
        { "Items[0].Quantity=0", "no quantity" },
        { "Items[0].Quantity=-2", "negative quantity" },
        { "Items[0].Quantity=6", "more than the stock" },
        { "Items[0].ProductId=11111111-1111-1111-1111-111111111111", "unknown product" },
        { "Items[0].ProductId=dddddddd-0000-4000-8000-000000000021", "deleted product" },
        { "CustomerId=11111111-1111-1111-1111-111111111111", "unknown customer" },
        { "CustomerId=eeeeeeee-0000-4000-8000-000000000019", "deleted customer" },
        { "AmountPaid=99.99", "paid too little" },
        { "AmountPaid=-5", "negative payment" },
        { "AmountPaid=10000000", "payment over the limit" },
        { "AmountPaid=abc", "payment that isn't a number" }
    };

    [Theory, MemberData(nameof(RefusedSales))]
    public async Task Wrong_sale_is_refused_and_nothing_is_saved(string change, string why)
    {
        var product = AddProduct(Db, "Refused: " + why, 100m, stock: 5);
        int before = Invoices();
        var parts = change.Split('=');
        var messages = new List<string>();
        foreach (var language in new[] { "en", "ar" })
        {
            var reply = await (await site.As("cashier", language)).Post("/Pos/Checkout", With(Sale((product, 1, "0")), parts[0], parts[1]));
            Assert.False(reply.Success);
            messages.Add(reply.Message);
        }
        Approved.Check("Actions", "refused-sale-" + why.Replace(' ', '-').Replace("'", ""), string.Join("\n", messages));
        Assert.Equal(before, Invoices());
        Assert.Equal(5, Stock(product));
    }

    [Fact]
    public async Task Empty_sale_is_refused()
    {
        var reply = await (await site.As("cashier")).Post("/Pos/Checkout", Sale());
        Assert.False(reply.Success);
        Assert.Equal("Invoice must have at least one product", reply.Message);
    }

    [Fact]
    public async Task Same_product_on_two_lines_counts_together_against_the_stock()
    {
        var product = AddProduct(Db, "Twice", 10m, stock: 5);
        var cashier = await site.As("cashier");
        Assert.False((await cashier.Post("/Pos/Checkout", Sale((product, 3, "0"), (product, 3, "10")))).Success);
        Assert.Equal(5, Stock(product));
        Assert.True((await cashier.Post("/Pos/Checkout", Sale((product, 3, "0"), (product, 2, "10")))).Success);
        Assert.Equal(0, Stock(product));
    }

    [Fact]
    public async Task Numbers_follow_each_other_and_are_never_reused()
    {
        var product = AddProduct(Db, "Numbers", 1m);
        var cashier = await site.As("cashier");
        async Task<int> Next()
        {
            var number = (await cashier.Post("/Pos/Checkout", Sale((product, 1, "0")))).Json.GetProperty("number").GetString();
            Assert.StartsWith($"INV-{Readable.EgyptNow:yyyyMMdd}-", number);
            return int.Parse(number[^4..]);
        }

        int first = await Next();
        Assert.Equal(first + 1, await Next());
        Db.Execute("UPDATE Invoices SET IsDeleted = 1 WHERE InvoiceNumber = (SELECT MAX(InvoiceNumber) FROM Invoices)");
        Assert.Equal(first + 2, await Next());
    }

    [Fact]
    public async Task Last_items_are_never_sold_twice_by_cashiers_selling_at_once()
    {
        var product = AddProduct(Db, "Last five", 10m, stock: 5);
        int before = Invoices();
        var cashiers = await Task.WhenAll("bcdefghi".Select(c => site.As("seller" + c)));
        foreach (var cashier in cashiers) await cashier.Post("/Auth/KeepAlive");   // everyone is ready before the race starts

        var replies = await Task.WhenAll(cashiers.Select(c => c.Post("/Pos/Checkout", Sale((product, 1, "0")))));

        int sold = replies.Count(r => r.Success);
        Assert.InRange(sold, 1, 5);
        Assert.Equal(5 - sold, Stock(product));
        Assert.Equal(before + sold, Invoices());
        Assert.Equal(sold, replies.Where(r => r.Success).Select(r => r.Json.GetProperty("number").GetString()).Distinct().Count());
    }

    // ---------- the invoice form ----------

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Invoice_form_saves_and_opens_the_invoice(string language)
    {
        var product = AddProduct(Db, "Form " + language, 12.5m, stock: 9);
        var form = Sale((product, 2, "10.5"));
        form["CustomerId"] = Ahmed.ToString();
        form["Notes"] = "ملاحظة & \"note\"";
        form["AmountPaid"] = "500";   // this form has no such box: it must be ignored

        var reply = await (await site.As("cashier", language)).Post("/Invoices/Create", form);

        Assert.Equal(HttpStatusCode.Redirect, reply.Status);
        Assert.Matches("^/Invoices/Details/[0-9a-f-]{36}\\?print=True$", reply.Location);
        var invoice = Invoice(Guid.Parse(reply.Location.Split('/', '?')[3]));
        Assert.Equal(22.37m, invoice["TotalAmount"]);   // 25 - 2.63
        Assert.Equal("ملاحظة & \"note\"", invoice["Notes"]);
        Assert.Null(invoice["AmountPaid"]);
        Assert.Equal(7, Stock(product));
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Invoice_form_shows_what_is_wrong(string language)
    {
        var product = AddProduct(Db, "Wrong form", 10m, stock: 3);
        var cashier = await site.As("cashier", language);
        async Task<string> Errors(Dictionary<string, string> form)
        {
            var reply = await cashier.Post("/Invoices/Create", form);
            Assert.Equal(HttpStatusCode.OK, reply.Status);
            return string.Join(" + ", reply.Errors);
        }

        Approved.Check("Actions", "invoice-form-errors." + language, string.Join("\n",
            "no customer: " + await Errors(Sale((product, 1, "0"))),
            "no items: " + await Errors(With(Sale(), "CustomerId", Ahmed.ToString())),
            "too many: " + await Errors(With(Sale((product, 4, "0")), "CustomerId", Ahmed.ToString())),
            "bad discount: " + await Errors(With(Sale((product, 1, "200")), "CustomerId", Ahmed.ToString()))));
        Assert.Equal(3, Stock(product));
    }

    // ---------- cancelling ----------

    [Fact]
    public async Task Cancelling_returns_the_stock_once_even_for_a_deleted_product()
    {
        var product = AddProduct(Db, "Cancelled", 10m, stock: 8);
        var manager = await site.As("manager");
        var id = (await manager.Post("/Pos/Checkout", Sale((product, 3, "0")))).Json.GetProperty("id").GetGuid();
        Assert.Equal(5, Stock(product));
        Assert.True((await manager.Post($"/Products/Delete/{product}")).Success);

        var first = await manager.Post($"/Invoices/Cancel/{id}");
        var second = await manager.Post($"/Invoices/Cancel/{id}");
        var unknown = await manager.Post($"/Invoices/Cancel/{Guid.NewGuid()}");

        Assert.Equal((true, "Invoice cancelled successfully."), (first.Success, first.Message));
        Assert.Equal((false, "Invoice is already cancelled."), (second.Success, second.Message));
        Assert.Equal((false, "Invoice not found."), (unknown.Success, unknown.Message));
        Assert.Equal(8, Stock(product));
        Assert.Equal("Cancelled", Invoice(id)["Status"]);
    }

    [Fact]
    public async Task Cancelled_sale_leaves_the_totals()
    {
        var product = AddProduct(Db, "Totals", 1000m, 400m);
        var manager = await site.As("manager");
        var today = Readable.EgyptNow.ToString("yyyy-MM-dd");
        async Task<string> Totals() => Readable.Of(await manager.Get($"/Reports/ExportProfit?from={today}&to={today}")) + (await manager.Get("/Home/GetSalesChart")).Text;

        var before = await Totals();
        var id = (await manager.Post("/Pos/Checkout", Sale((product, 1, "0")))).Json.GetProperty("id").GetGuid();
        Assert.NotEqual(before, await Totals());
        await manager.Post($"/Invoices/Cancel/{id}");
        Assert.Equal(before, await Totals());
    }

    // ---------- the dashboard follows today, so it is checked against the database instead of an approved page ----------

    [Fact]
    public async Task Dashboard_shows_the_last_30_days()
    {
        var product = AddProduct(Db, "Dashboard", 123.45m);
        var manager = await site.As("manager");
        await manager.Post("/Pos/Checkout", Sale((product, 1, "0")));

        var chart = (await manager.Get("/Home/GetSalesChart")).Json;
        var expected = Db.Rows("SELECT FORMAT(CAST(InvoiceDate AS date), 'MM/dd') AS Day, SUM(TotalAmount) AS Total FROM Invoices WHERE IsDeleted = 0 AND Status = 'Confirmed' AND InvoiceDate >= @from GROUP BY CAST(InvoiceDate AS date) ORDER BY CAST(InvoiceDate AS date)",
            new { from = Readable.EgyptNow.AddDays(-30) });

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Select(r => (string)r["Day"]), chart.GetProperty("labels").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(expected.Select(r => (decimal)r["Total"]), chart.GetProperty("values").EnumerateArray().Select(e => e.GetDecimal()));
    }

    [Fact]
    public async Task Overview_compares_this_month_with_the_last_one()
    {
        var month = new DateTime(Readable.EgyptNow.Year, Readable.EgyptNow.Month, 1);
        AddSale(month.AddMonths(-1), 100m);               // the first and last minute of last month count
        AddSale(month.AddMinutes(-1), 60.40m);
        AddSale(month.AddMinutes(-2), 5000m, "Cancelled");   // these two don't
        AddSale(month.AddMonths(-1).AddMinutes(-1), 7000m);
        AddSale(month, 33.35m);
        Assert.Equal(160.40m, Sold(month.AddMonths(-1), month));

        decimal now = Sold(month, month.AddMonths(1)), growth = Math.Round((now - 160.40m) * 100 / 160.40m, 2);
        var card = (await (await site.As("manager")).Get("/Reports/Index?from=2026-01-01&to=2026-01-31")).Page.QuerySelector(".is-hero .k-meta");

        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(now.ToString("N2", invariant), card.QuerySelector(".num").TextContent.Trim());
        Assert.Equal((growth > 0 ? "+" : "") + growth.ToString("N2", invariant) + "%", card.QuerySelector(".trend").TextContent.Trim());
    }

    private decimal Sold(DateTime from, DateTime before) =>
        Db.Value<decimal>("SELECT SUM(TotalAmount) FROM Invoices WHERE IsDeleted = 0 AND Status = 'Confirmed' AND InvoiceDate >= @from AND InvoiceDate < @before", new { from, before });

    private void AddSale(DateTime date, decimal total, string status = "Confirmed") =>
        Db.Insert("Invoices", new
        {
            Id = Guid.NewGuid(), InvoiceNumber = $"INV-{date:yyyyMMdd}-{date:HHmm}", CustomerId = WalkIn, InvoiceDate = date, SubTotal = total, InvoiceDiscountPct = 0m, InvoiceDiscountAmt = 0m,
            TotalAmount = total, Status = status, CreatedOn = date.AddHours(-2), CreatedBy = Manager, IsDeleted = false
        });
}
