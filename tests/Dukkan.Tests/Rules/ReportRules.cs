using Dukkan.Services;

namespace Dukkan.Tests.Rules;

[Collection(nameof(Shop))]
public sealed class ReportRules(Shop shop)
{
    [Fact]
    public void Weeks_run_from_Sunday_to_Saturday()
    {
        var product = shop.Product("Weekly", 10m);
        shop.Sell("2021-03-06 23:59:59", 0, (product, 1, 0));   // Saturday
        shop.Sell("2021-03-07 00:00:00", 0, (product, 2, 0));   // Sunday
        shop.Sell("2021-03-13 12:00:00", 0, (product, 3, 0));   // the Saturday after

        var report = shop.Use(db => new ReportService(db).GetByPeriod("week", "2021-03-05", "2021-03-08", 1));
        Assert.Equal((new DateTime(2021, 2, 28), new DateTime(2021, 3, 13)), (report.From, report.To));   // widened to whole weeks
        Assert.Equal(new[] { ("02/28", 10m), ("03/07", 50m) }, report.Chart.Select(c => (c.Label, c.Value)));
        Assert.Equal((60m, 30m, 400m), (report.TotalSales, report.AveragePerPeriod, report.LatestChangePercent));
    }

    [Fact]
    public void Months_are_compared_with_the_one_before()
    {
        var product = shop.Product("Monthly", 100m);
        shop.Sell("2020-01-31 23:59:59", 0, (product, 4, 0));
        shop.Sell("2020-02-01 00:00:00", 0, (product, 3, 0));
        shop.Sell("2020-04-15 10:00:00", 0, (product, 1, 0));

        var report = shop.Use(db => new ReportService(db).GetByPeriod("month", "2020-01-10", "2020-05-02", 1));
        // period, invoices, sales, average, change, change %
        Assert.Equal(new[]
        {
            new object[] { "2020-01", 1, 400m, 400m, null, null },      // nothing before it to compare with
            new object[] { "2020-02", 1, 300m, 300m, -100m, -25m },
            new object[] { "2020-03", 0, 0m, 0m, -300m, -100m },        // a month without sales is still listed
            new object[] { "2020-04", 1, 100m, 100m, 100m, null },      // no percentage of nothing
            new object[] { "2020-05", 0, 0m, 0m, -100m, -100m }
        }, report.Table.Rows);
        Assert.Equal(("2020-01", 400m), (report.BestPeriod, report.BestPeriodSales));
    }

    [Fact]
    public void Day_runs_from_midnight_to_midnight_and_only_confirmed_sales_count()
    {
        var product = shop.Product("Daily", 7m);
        foreach (var time in new[] { "2019-08-09 23:59:59", "2019-08-10 00:00:00", "2019-08-10 23:59:59", "2019-08-11 00:00:00" })
            shop.Sell(time, 0, (product, 1, 0));
        var cancelled = shop.Sell("2019-08-10 12:00:00", 0, (product, 5, 0));
        Assert.True(shop.Use(db => new InvoiceService(db).Cancel(cancelled)).Success);
        var draft = shop.Sell("2019-08-10 13:00:00", 0, (product, 5, 0));
        shop.Db.Execute("UPDATE Invoices SET Status = 'Draft' WHERE Id = @draft", new { draft });

        var report = shop.Use(db => new ReportService(db).GetOverview("2019-08-10", "2019-08-10"));
        Assert.Equal((2, 14m, 7m, 2), (report.InvoiceCount, report.TotalRevenue, report.AverageInvoice, report.ItemsSold));
    }

    [Fact]
    public void Profit_is_what_was_paid_minus_what_the_goods_cost_when_sold()
    {
        var second = Infrastructure.TestData.AddCategory(shop.Db, "Rules second");
        var tea = shop.Product("Profit tea", 100m, 60m);
        var cup = shop.Product("Profit cup", 50m, 45m, category: second);
        shop.Sell("2018-05-05 10:00:00", 10, (tea, 2, 0), (cup, 2, 20));   // 200 + 80 = 280, less 10% = 252
        shop.Db.Execute("UPDATE Products SET CostPrice = 1 WHERE Id IN (@tea, @cup)", new { tea, cup });   // too late to matter

        var report = shop.Use(db => new ReportService(db).GetProfit("product", "2018-05-05", "2018-05-05", 1));
        Assert.Equal((252m, 210m, 42m, 16.67m, 0), (report.Revenue, report.Cost, report.Profit, report.MarginPercent, report.UncostedLines));
        // name, quantity, revenue, cost, profit, margin %: the invoice's 10% is taken from each line
        Assert.Equal(new[] { new object[] { "Profit tea", 2, 180m, 120m, 60m, 33.33m }, new object[] { "Profit cup", 2, 72m, 90m, -18m, -25m } }, report.Table.Rows);

        var byCategory = shop.Use(db => new ReportService(db).GetProfit("category", "2018-05-05", "2018-05-05", 1));
        Assert.Equal(new[] { ("Rules", 60m), ("Rules second", -18m) }, byCategory.Chart.Select(c => (c.Label, c.Value)));
    }

    [Fact]
    public void Profit_without_sales_has_no_margin_and_goods_without_a_cost_are_counted()
    {
        var none = shop.Use(db => new ReportService(db).GetProfit("product", "2017-01-01", "2017-01-31", 1));
        Assert.Equal((0m, 0m, null), (none.Revenue, none.Profit, none.MarginPercent));

        var product = shop.Product("No cost", 10m);
        shop.Sell("2017-02-01 09:00:00", 0, (product, 1, 0));
        var report = shop.Use(db => new ReportService(db).GetProfit("product", "2017-02-01", "2017-02-01", 1));
        Assert.Equal((10m, 100m, 1), (report.Profit, report.MarginPercent, report.UncostedLines));
    }

    [Fact]
    public void Profit_revenue_equals_the_invoices_total_whatever_the_discounts()
    {
        var random = new Random(7);
        var products = Enumerable.Range(1, 5).Select(n => shop.Product($"Match {n}", random.Next(100, 9000) / 100m, 1m)).ToArray();
        for (int i = 0; i < 15; i++)
            shop.Sell($"2016-06-{i + 1:D2} 10:00:00", random.Next(0, 50), products.Select(p => (p, random.Next(1, 5), (decimal)random.Next(0, 50))).ToArray());

        var total = shop.Db.Value<decimal>("SELECT SUM(TotalAmount) FROM Invoices WHERE InvoiceDate >= '2016-06-01' AND InvoiceDate < '2016-07-01'");
        var report = shop.Use(db => new ReportService(db).GetProfit("product", "2016-06-01", "2016-06-30", 1));
        Assert.True(Math.Abs(total - report.Revenue) < 0.10m, $"{total} on the invoices, {report.Revenue} in the report");   // less than a piastre per invoice
    }
}
