using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Pages;

/// <summary>Every page, report and export worth comparing, by a short name.</summary>
public static class ShopPages
{
    private const string Quarter = "from=2026-01-01&to=2026-03-31";

    /// <summary>Pages that show their data for fixed dates.</summary>
    public static readonly Dictionary<string, string> Fixed = new()
    {
        ["dashboard"] = "/Home/Index",
        ["dashboard-top-products"] = "/Home/GetTopProducts",
        ["dashboard-categories"] = "/Home/GetRevenueByCategory",
        ["pos"] = "/Pos",
        ["pos-catalog"] = "/Pos/Catalog",

        ["invoices"] = "/Invoices/Index",
        ["invoices-page-2"] = "/Invoices/Index?page=2",
        ["invoices-page-99"] = "/Invoices/Index?page=99",
        ["invoices-dates"] = "/Invoices/Index?dateFrom=2026-02-01&dateTo=2026-02-10",
        ["invoices-cancelled"] = "/Invoices/Index?status=Cancelled",
        ["invoices-customer"] = $"/Invoices/Index?customerId={Ahmed}",
        ["invoices-none"] = "/Invoices/Index?dateFrom=2020-01-01&dateTo=2020-01-02",
        ["invoice-new"] = "/Invoices/Create",
        ["invoice-products"] = "/Invoices/GetProducts",
        ["invoice-products-category"] = $"/Invoices/GetProducts?categoryId={Food}",
        ["invoice-paid-exactly"] = $"/Invoices/Details/{Id('f', 5)}",
        ["invoice-with-change"] = $"/Invoices/Details/{Id('f', 6)}",
        ["invoice-with-notes"] = $"/Invoices/Details/{Id('f', 10)}",
        ["invoice-cancelled"] = $"/Invoices/Details/{Id('f', 11)}",
        ["invoice-by-system"] = $"/Invoices/Details/{Id('f', 9)}",
        ["invoice-print"] = $"/Invoices/Print/{Id('f', 30)}",
        ["invoice-print-no-payment"] = $"/Invoices/Print/{Id('f', 12)}",
        ["invoice-excel"] = $"/Invoices/ExportDetails/{Id('f', 30)}",
        ["invoices-excel"] = "/Invoices/Export",
        ["invoices-excel-filtered"] = "/Invoices/Export?dateFrom=2026-02-01&dateTo=2026-02-28&status=Confirmed",
        ["invoices-pdf"] = "/Invoices/ExportPdf?dateFrom=2026-02-01&dateTo=2026-02-28&status=Confirmed",

        ["products"] = "/Products/Index",
        ["products-page-2"] = "/Products/Index?page=2",
        ["products-category"] = $"/Products/Index?categoryId={Food}",
        ["products-none"] = $"/Products/Index?categoryId={Empty}",
        ["product-new"] = "/Products/Create",
        ["product-edit"] = $"/Products/Edit/{Quotes}",
        ["products-excel"] = "/Products/Export",
        ["products-pdf"] = $"/Products/ExportPdf?categoryId={Food}",
        ["categories"] = "/Categories/Index",
        ["category-new"] = "/Categories/Create",
        ["category-edit"] = $"/Categories/Edit/{Drinks}",
        ["customers"] = "/Customers/Index",
        ["customers-page-2"] = "/Customers/Index?page=2",
        ["customers-search"] = "/Customers/Index?search=AHMED",
        ["customers-search-arabic"] = "/Customers/Index?search=%D9%85%D9%86%D9%89",
        ["customers-search-phone"] = "/Customers/Index?search=0110000001",
        ["customers-search-none"] = "/Customers/Index?search=nobody",
        ["customer-new"] = "/Customers/Create",
        ["customer-edit"] = $"/Customers/Edit/{Id('e', 4)}",
        ["customers-excel"] = "/Customers/Export",
        ["customers-pdf"] = "/Customers/ExportPdf?search=customer",
        ["customers-lookup"] = "/Customers/Search?term=hass",
        ["customers-lookup-percent"] = "/Customers/Search?term=%25",

        ["report-overview"] = $"/Reports/Index?{Quarter}",
        ["report-overview-empty"] = "/Reports/Index?from=2020-01-01&to=2020-01-31",
        ["report-date"] = $"/Reports/ByDate?{Quarter}",
        ["report-date-page-2"] = $"/Reports/ByDate?{Quarter}&page=2",
        ["report-date-swapped"] = "/Reports/ByDate?from=2026-02-20&to=2026-02-01",
        ["report-period-month"] = $"/Reports/ByPeriod?{Quarter}",
        ["report-period-year"] = $"/Reports/ByPeriod?granularity=year&{Quarter}",
        ["report-period-week"] = $"/Reports/ByPeriod?granularity=week&{Quarter}",
        ["report-period-day"] = $"/Reports/ByPeriod?granularity=day&{Quarter}",
        ["report-period-hour"] = $"/Reports/ByPeriod?granularity=hour&{Quarter}",
        ["report-customer"] = $"/Reports/ByCustomer?{Quarter}",
        ["report-product"] = $"/Reports/ByProduct?{Quarter}",
        ["report-category"] = $"/Reports/ByCategory?{Quarter}",
        ["report-profit-product"] = $"/Reports/Profit?{Quarter}",
        ["report-profit-category"] = $"/Reports/Profit?groupBy=category&{Quarter}",
        ["report-inventory"] = "/Reports/Inventory",
        ["report-inventory-low"] = $"/Reports/Inventory?threshold=30&categoryId={Food}&lowOnly=true",
        ["report-date-excel"] = $"/Reports/Export?type=date&{Quarter}",
        ["report-customer-excel"] = $"/Reports/Export?type=customer&{Quarter}",
        ["report-product-excel"] = $"/Reports/Export?type=product&{Quarter}",
        ["report-category-excel"] = $"/Reports/Export?type=category&{Quarter}",
        ["report-period-excel"] = $"/Reports/ExportPeriod?granularity=week&{Quarter}",
        ["report-profit-excel"] = $"/Reports/ExportProfit?{Quarter}",
        ["report-inventory-excel"] = "/Reports/ExportInventory",
        ["report-date-pdf"] = $"/Reports/ExportPdf?type=date&{Quarter}",
        ["report-period-pdf"] = $"/Reports/ExportPeriodPdf?{Quarter}",
        ["report-profit-pdf"] = $"/Reports/ExportProfitPdf?groupBy=category&{Quarter}",
        ["report-inventory-pdf"] = "/Reports/ExportInventoryPdf?lowOnly=true",

        ["users"] = "/Users/Index",
        ["user-new"] = "/Users/Create",
        ["user-edit"] = $"/Users/Edit/{Manager}",
        ["user-edit-self"] = $"/Users/Edit/{Admin}",
        ["user-password"] = $"/Users/ResetPassword/{Admin}",
        ["user-password-other"] = $"/Users/ResetPassword/{Manager}",
        ["roles"] = "/Roles/Index",
        ["role-new"] = "/Roles/Create",
        ["role-edit"] = $"/Roles/Edit/{CashierRole}",
        ["role-edit-system"] = $"/Roles/Edit/{AdminRole}",
        ["settings"] = "/Settings",
        ["recycle-bin"] = "/RecycleBin",
        ["recycle-bin-products"] = "/RecycleBin?type=Product",
        ["recycle-bin-search"] = "/RecycleBin?q=LEMON",

        ["activity"] = "/Activity?from=2026-03-01&to=2026-03-31",
        ["activity-page-2"] = "/Activity?from=2026-03-01&to=2026-03-31&page=2",
        ["activity-changes"] = "/Activity?from=2026-03-01&to=2026-03-31&kind=@changes",
        ["activity-security"] = $"/Activity?from=2026-03-01&to=2026-03-31&kind=@security&userId={Cashier}",
        ["activity-products"] = "/Activity?from=2026-03-01&to=2026-03-31&type=Product&q=orange",
        ["activity-user"] = $"/Activity/ByUser/{Former}?from=2026-03-01&to=2026-03-31",
        ["activity-record"] = $"/Activity/Record/{Low}?type=Product",
        ["activity-record-no-sales"] = $"/Activity/Record/{Low}?type=Product&hideSales=true",
        ["activity-record-invoice"] = $"/Activity/Record/{Id('f', 40)}?type=Invoice",
        ["activity-insights"] = "/Activity/Insights?from=2026-03-01&to=2026-03-31",
        ["activity-excel"] = "/Activity/Export?from=2026-03-01&to=2026-03-31",
        ["activity-pdf"] = "/Activity/ExportPdf?from=2026-03-01&to=2026-03-31",
        ["activity-insights-excel"] = "/Activity/ExportInsights?report=users&from=2026-03-01&to=2026-03-31",
        ["activity-insights-pdf"] = "/Activity/ExportInsightsPdf?report=users&from=2026-03-01&to=2026-03-31",

        ["not-found-page"] = "/Nothing/Here",
        ["not-found-record"] = $"/Products/Edit/{Id('d', 999)}",
        ["not-found-bad-id"] = "/Products/Edit/12",
        ["not-found-deleted"] = $"/Products/Edit/{DeletedProduct}"
    };

    /// <summary>Pages opened without dates: the default range follows today.</summary>
    public static readonly Dictionary<string, string> Relative = new()
    {
        ["default-dates-overview"] = "/Reports/Index",
        ["default-dates-date"] = "/Reports/ByDate",
        ["default-dates-profit"] = "/Reports/Profit",
        ["dashboard-sales-chart"] = "/Home/GetSalesChart"
    };
}
