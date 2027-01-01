using System.Text.RegularExpressions;
using Dukkan.Data;
using Dukkan.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dukkan.Tests.Pages;

/// <summary>A restored copy of the shop's year of data. The backup and its approved pages stay outside Git.</summary>
public sealed class YearSite() : Site("Year")
{
    public string Backup { get; } = Paths.YearBackup();
    public string ApprovedFolder => Path.Combine(Path.GetDirectoryName(Backup), "approved-pages");
    protected override bool CanRun => Backup != null;

    protected override void Fill(TestDatabase db)
    {
        db.Restore(Backup);
        AddNewerTables(db);
        // a user of our own, so nobody's real password is needed
        TestData.AddUser(db, "tester", db.Value<Guid>("SELECT Id FROM Roles WHERE IsSystem = 1"), TestData.Id('b', 99));
    }

    // Changes made to the tables since the backup are added, as Update-Database would.
    // A backup from before .NET 10 has no list of migrations: it matches the first one.
    // The app's class only writes the script here, it doesn't open a database.
    private static void AddNewerTables(TestDatabase db)
    {
        db.Execute("IF OBJECT_ID('__EFMigrationsHistory') IS NULL CREATE TABLE __EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL)");
        using var app = new AppDbContext();
        var last = db.Value<string>("SELECT MAX(MigrationId) FROM __EFMigrationsHistory") ?? app.Database.GetMigrations().First();
        db.RunScript(app.GetService<IMigrator>().GenerateScript(last, options: MigrationsSqlGenerationOptions.NoTransactions));   // each part has its own connection
    }

    public Guid Find(string sql) => Db.Value<Guid>(sql);
}

[CollectionDefinition(nameof(YearSite))]
public sealed class YearCollection : ICollectionFixture<YearSite>;

/// <summary>The same comparison on 5,000 invoices: totals, paging, sorting and exports at real size.</summary>
[Collection(nameof(YearSite))]
public sealed partial class YearTests(YearSite site)
{
    private const string Year = "from=2025-12-01&to=2026-12-22", Busy = "from=2026-03-01&to=2026-04-30", Week = "from=2026-10-26&to=2026-11-04";

    // {product} and the like are looked up in the data
    private static readonly Dictionary<string, string> Addresses = new()
    {
        ["top-products"] = "/Home/GetTopProducts", ["categories-chart"] = "/Home/GetRevenueByCategory", ["pos-catalog"] = "/Pos/Catalog",
        ["invoices-page-3"] = "/Invoices/Index?page=3&dateTo=2026-12-22", ["invoices-last-page"] = "/Invoices/Index?page=9999", ["invoices-cancelled"] = "/Invoices/Index?status=Cancelled",
        ["invoices-customer"] = "/Invoices/Index?customerId={customer}", ["invoice"] = "/Invoices/Details/{invoice}", ["invoice-print"] = "/Invoices/Print/{invoice}", ["invoice-excel"] = "/Invoices/ExportDetails/{invoice}",
        ["invoices-excel"] = "/Invoices/Export?dateTo=2026-12-22", ["invoices-pdf"] = "/Invoices/ExportPdf?dateFrom=2026-03-01&dateTo=2026-03-31",
        ["invoices-card"] = "/Invoices/Index?payment=Card&dateTo=2026-12-22",
        ["shifts"] = "/Shifts?to=2026-12-22", ["shifts-page-9"] = "/Shifts?page=9&to=2026-12-22", ["shifts-short"] = "/Shifts?state=short&" + Busy, ["shifts-excel"] = "/Shifts/Export?" + Year, ["shifts-pdf"] = "/Shifts/ExportPdf?" + Week,
        ["shift"] = "/Shifts/Details/{shift}", ["shift-print"] = "/Shifts/Print/{shift}",
        ["products"] = "/Products/Index", ["products-page-3"] = "/Products/Index?page=3", ["products-excel"] = "/Products/Export", ["product-labels-data"] = "/Products/LabelProducts", ["categories"] = "/Categories/Index",
        ["customers"] = "/Customers/Index", ["customers-page-5"] = "/Customers/Index?page=5", ["customers-search"] = "/Customers/Index?search=ahmed", ["customers-excel"] = "/Customers/Export",
        ["overview"] = "/Reports/Index?" + Year, ["overview-busy"] = "/Reports/Index?" + Busy,
        ["date"] = "/Reports/ByDate?" + Busy, ["date-excel"] = "/Reports/Export?type=date&" + Year,
        ["period-hour"] = "/Reports/ByPeriod?granularity=hour&" + Year, ["period-day"] = "/Reports/ByPeriod?granularity=day&" + Year, ["period-week"] = "/Reports/ByPeriod?granularity=week&" + Year,
        ["period-month"] = "/Reports/ByPeriod?granularity=month&" + Year, ["period-year"] = "/Reports/ByPeriod?granularity=year&" + Year, ["period-week-excel"] = "/Reports/ExportPeriod?granularity=week&" + Year,
        ["customer"] = "/Reports/ByCustomer?" + Year, ["customer-excel"] = "/Reports/Export?type=customer&" + Year,
        ["product"] = "/Reports/ByProduct?" + Year, ["product-excel"] = "/Reports/Export?type=product&" + Year,
        ["category"] = "/Reports/ByCategory?" + Year, ["category-excel"] = "/Reports/Export?type=category&" + Year,
        ["profit"] = "/Reports/Profit?" + Year, ["profit-category"] = "/Reports/Profit?groupBy=category&" + Year, ["profit-excel"] = "/Reports/ExportProfit?" + Year,
        ["inventory"] = "/Reports/Inventory", ["inventory-excel"] = "/Reports/ExportInventory?lowOnly=true",
        ["users"] = "/Users/Index", ["roles"] = "/Roles/Index", ["recycle-bin"] = "/RecycleBin",
        ["activity"] = "/Activity?" + Week, ["activity-page-9"] = "/Activity?page=9&" + Week, ["activity-labels"] = "/Activity?from=2026-03-05&to=2026-03-05&kind=Print", ["activity-labels-excel"] = "/Activity/Export?from=2026-03-05&to=2026-03-05&kind=Print", ["activity-labels-pdf"] = "/Activity/ExportPdf?from=2026-03-05&to=2026-03-05&kind=Print", ["activity-security"] = "/Activity?kind=@security&" + Busy, ["activity-user"] = "/Activity/ByUser/{cashier}?" + Week,
        ["activity-product"] = "/Activity/Record/{product}?type=Product", ["activity-insights"] = "/Activity/Insights?" + Year, ["activity-excel"] = "/Activity/Export?" + Week, ["activity-pdf"] = "/Activity/ExportPdf?" + Week,
        ["activity-insights-excel"] = "/Activity/ExportInsights?report=users&" + Year
    };

    public static IEnumerable<TheoryDataRow<string, string>> Pages =>
        from name in Addresses.Keys from language in new[] { "en", "ar" } select new TheoryDataRow<string, string>(name, language);

    [Theory, MemberData(nameof(Pages))]
    public async Task Page_is_unchanged(string name, string language)
    {
        Assert.SkipWhen(site.Backup == null, "The year's backup isn't on this computer (see tests/README.md).");
        var address = Addresses[name]
            .Replace("{customer}", site.Find("SELECT TOP 1 CustomerId FROM Invoices i JOIN Customers c ON c.Id = i.CustomerId WHERE c.Phone <> '0000000000' GROUP BY CustomerId ORDER BY COUNT(*) DESC, CustomerId").ToString())
            .Replace("{invoice}", site.Find("SELECT TOP 1 i.Id FROM Invoices i JOIN InvoiceItems x ON x.InvoiceId = i.Id WHERE i.InvoiceDiscountPct > 0 GROUP BY i.Id, i.InvoiceDate ORDER BY COUNT(*) DESC, i.InvoiceDate").ToString())
            .Replace("{product}", site.Find("SELECT TOP 1 EntityId FROM AuditLogs WHERE EntityType = 'Product' GROUP BY EntityId ORDER BY COUNT(*) DESC, EntityId").ToString())
            .Replace("{shift}", site.Find("SELECT TOP 1 s.Id FROM Shifts s JOIN CashMovements m ON m.ShiftId = s.Id GROUP BY s.Id, s.ShiftNumber ORDER BY COUNT(DISTINCT m.Type) DESC, COUNT(*) DESC, s.ShiftNumber").ToString())
            .Replace("{cashier}", site.Find("SELECT TOP 1 CreatedBy FROM Invoices GROUP BY CreatedBy ORDER BY COUNT(*) DESC, CreatedBy").ToString());

        var tester = await site.As("tester", language);
        var text = Readable.Of(await tester.Get(address)).Replace("\r\n", "\n");
        Approved.Check("Year", $"{name}.{language}", ThisMonth().Replace(text, "$1{this month and the last one}\n"), site.ApprovedFolder);
    }

    // The overview compares today's month with the one before, whatever dates are asked for; SalesTests checks those amounts
    [GeneratedRegex(@"( +)\| (?:This month|هذا الشهر)\n +b class=""num""\n(?:.*\n)*?(?= *div class=""kpi""\n)")]
    private static partial Regex ThisMonth();

    [Fact]
    public async Task Every_invoice_adds_up()
    {
        Assert.SkipWhen(site.Backup == null, "The year's backup isn't on this computer (see tests/README.md).");
        var wrong = site.Db.Value<int>(@"SELECT COUNT(*) FROM Invoices i CROSS APPLY (SELECT SUM(LineTotal) AS Lines FROM InvoiceItems x WHERE x.InvoiceId = i.Id) l
            WHERE l.Lines <> i.SubTotal OR i.SubTotal - i.InvoiceDiscountAmt <> i.TotalAmount");
        Assert.Equal(0, wrong);

        // the profit report's grand total against a plain sum of the lines and discounts
        var tester = await site.As("tester");
        var total = site.Db.Value<decimal>("SELECT SUM(TotalAmount) FROM Invoices WHERE IsDeleted = 0 AND Status = 'Confirmed' AND InvoiceDate >= '2025-12-01' AND InvoiceDate < '2026-12-23'");
        Assert.Contains(total.ToString("N2", System.Globalization.CultureInfo.InvariantCulture), (await tester.Get("/Reports/Index?" + Year)).Page.Body.TextContent);
    }
}
