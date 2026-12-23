using System.Web.Mvc;
using Dukkan.Data.Security;
using Dukkan.Services;
using Dukkan.Services.Security;
using Dukkan.Web.Filters;
using Dukkan.Web.Security;

namespace Dukkan.Web.Controllers
{
    public class HomeController : AppController
    {
        private readonly DashboardService dashboard;

        public HomeController()
        {
            dashboard = new DashboardService(Db);
        }

        public ActionResult Index()
        {
            var access = UserAccess.Current;
            if (!access.Has(Permissions.Dashboard))
            {
                // The site's front door sends people to their own start page; asking for the dashboard is refused
                if (Request.AppRelativeCurrentExecutionFilePath == "~/" && access.LandingUrl != null)
                    return Redirect(access.LandingUrl);

                return AccessDenied.Result(HttpContext);
            }

            var summary = dashboard.GetSummary();

            ViewBag.TotalCategories = summary.Categories;
            ViewBag.TotalProducts = summary.Products;
            ViewBag.TotalCustomers = summary.Customers;
            ViewBag.TotalInvoices = summary.Invoices;
            ViewBag.TotalRevenue = summary.Revenue;

            ViewBag.ShowLowStock = new SettingsService(Db).GetShowLowStockAlerts();

            return View(dashboard.GetLowStock());
        }

        // AJAX: Sales over last 30 days
        [Permission(Permissions.Dashboard)]
        public JsonResult GetSalesChart()
        {
            return ChartJson(dashboard.GetSalesChart());
        }

        // AJAX: Top 5 products by quantity sold
        [Permission(Permissions.Dashboard)]
        public JsonResult GetTopProducts()
        {
            return ChartJson(dashboard.GetTopProducts());
        }

        // AJAX: Revenue by category
        [Permission(Permissions.Dashboard)]
        public JsonResult GetRevenueByCategory()
        {
            return ChartJson(dashboard.GetRevenueByCategory());
        }

        private JsonResult ChartJson(ChartSeries series)
        {
            return Json(new { labels = series.Labels, values = series.Values }, JsonRequestBehavior.AllowGet);
        }
    }
}
