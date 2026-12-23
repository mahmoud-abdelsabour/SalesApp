using System;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Dukkan.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace Dukkan.Web.Controllers
{
    public class ReportsController : AppController
    {
        private readonly ReportService reports;

        public ReportsController()
        {
            reports = new ReportService(Db);
        }

        // Export / ExportPdf serve four reports: check the one that was asked for
        private static bool CanExport(string type)
        {
            switch ((type ?? "").ToLowerInvariant())
            {
                case "customer": return UserAccess.Current.Has(Permissions.ReportsByCustomer);
                case "product": return UserAccess.Current.Has(Permissions.ReportsByProduct);
                case "category": return UserAccess.Current.Has(Permissions.ReportsByCategory);
                default: return UserAccess.Current.Has(Permissions.ReportsByDate);
            }
        }

        // GET: Reports  (overview: summary cards + a card per report)
        [Permission(Permissions.ReportsOverview)]
        public ActionResult Index(string from = null, string to = null)
        {
            return View(reports.GetOverview(from, to));
        }

        // GET: Reports/ByDate?from=..&to=..&page=1
        [Permission(Permissions.ReportsByDate)]
        public ActionResult ByDate(string from = null, string to = null, int page = 1)
        {
            return View("ReportPage", reports.GetByDate(from, to, page));
        }

        // GET: Reports/ByPeriod?granularity=week|month|year&from=..&to=..&page=1
        [Permission(Permissions.ReportsByPeriod)]
        public ActionResult ByPeriod(string granularity = "month", string from = null, string to = null, int page = 1)
        {
            return View("PeriodReport", reports.GetByPeriod(granularity, from, to, page));
        }

        // GET: Reports/ExportPeriod  (Excel, all periods)
        [Permission(Permissions.ReportsByPeriod)]
        public ActionResult ExportPeriod(string granularity = "month", string from = null, string to = null)
        {
            return ExcelFile(reports.BuildPeriodTable(granularity, from, to), "Report_period");
        }

        // GET: Reports/ExportPeriodPdf  (printable, all periods; use the browser's "Save as PDF")
        [Permission(Permissions.ReportsByPeriod)]
        public ActionResult ExportPeriodPdf(string granularity = "month", string from = null, string to = null)
        {
            return PrintableReport(reports.BuildPeriodTable(granularity, from, to));
        }

        // GET: Reports/Profit?groupBy=product|category&from=..&to=..&page=1
        [Permission(Permissions.ReportsProfit)]
        public ActionResult Profit(string groupBy = "product", string from = null, string to = null, int page = 1)
        {
            return View("ProfitReport", reports.GetProfit(groupBy, from, to, page));
        }

        // GET: Reports/ExportProfit  (Excel, all rows)
        [Permission(Permissions.ReportsProfit)]
        public ActionResult ExportProfit(string groupBy = "product", string from = null, string to = null)
        {
            return ExcelFile(reports.BuildProfitTable(groupBy, from, to), "Report_profit");
        }

        // GET: Reports/ExportProfitPdf  (printable, all rows; use the browser's "Save as PDF")
        [Permission(Permissions.ReportsProfit)]
        public ActionResult ExportProfitPdf(string groupBy = "product", string from = null, string to = null)
        {
            return PrintableReport(reports.BuildProfitTable(groupBy, from, to));
        }

        // GET: Reports/ByCustomer?from=..&to=..&page=1
        [Permission(Permissions.ReportsByCustomer)]
        public ActionResult ByCustomer(string from = null, string to = null, int page = 1)
        {
            return View("ReportPage", reports.GetByCustomer(from, to, page));
        }

        // GET: Reports/ByProduct?from=..&to=..&page=1
        [Permission(Permissions.ReportsByProduct)]
        public ActionResult ByProduct(string from = null, string to = null, int page = 1)
        {
            return View("ReportPage", reports.GetByProduct(from, to, page));
        }

        // GET: Reports/ByCategory?from=..&to=..&page=1
        [Permission(Permissions.ReportsByCategory)]
        public ActionResult ByCategory(string from = null, string to = null, int page = 1)
        {
            return View("ReportPage", reports.GetByCategory(from, to, page));
        }

        // GET: Reports/Inventory?threshold=10&categoryId=..&lowOnly=true&page=1
        [Permission(Permissions.ReportsInventory)]
        public ActionResult Inventory(int? threshold = null, Guid? categoryId = null, bool lowOnly = false, int page = 1)
        {
            return View("InventoryReport", reports.GetInventory(threshold, categoryId, lowOnly, page));
        }

        // GET: Reports/ExportInventory  (Excel, all rows)
        [Permission(Permissions.ReportsInventory)]
        public ActionResult ExportInventory(int? threshold = null, Guid? categoryId = null, bool lowOnly = false)
        {
            return ExcelFile(reports.BuildInventoryTable(threshold, categoryId, lowOnly), "Report_inventory");
        }

        // GET: Reports/ExportInventoryPdf  (printable, all rows; use the browser's "Save as PDF")
        [Permission(Permissions.ReportsInventory)]
        public ActionResult ExportInventoryPdf(int? threshold = null, Guid? categoryId = null, bool lowOnly = false)
        {
            return PrintableReport(reports.BuildInventoryTable(threshold, categoryId, lowOnly));
        }

        // GET: Reports/Export?type=date|customer|product|category&from=..&to=..   (Excel, all rows)
        [Permission(Permissions.ReportsByDate, Permissions.ReportsByCustomer, Permissions.ReportsByProduct, Permissions.ReportsByCategory)]
        public ActionResult Export(string type = "date", string from = null, string to = null)
        {
            if (!CanExport(type))
                return AccessDenied.Result(HttpContext);

            return ExcelFile(reports.BuildTable(type, from, to), "Report_" + (type ?? "date"));
        }

        // GET: Reports/ExportPdf?type=..  (printable, all rows; use the browser's "Save as PDF")
        [Permission(Permissions.ReportsByDate, Permissions.ReportsByCustomer, Permissions.ReportsByProduct, Permissions.ReportsByCategory)]
        public ActionResult ExportPdf(string type = "date", string from = null, string to = null)
        {
            if (!CanExport(type))
                return AccessDenied.Result(HttpContext);

            return PrintableReport(reports.BuildTable(type, from, to));
        }
    }
}
