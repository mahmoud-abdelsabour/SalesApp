using System;
using System.Web.Mvc;
using WebApplication2.Filters;
using WebApplication2.Models.ViewModels;
using WebApplication2.Security;
using WebApplication2.Services;

namespace WebApplication2.Controllers
{
    /// <summary>
    /// The activity log: who did what and when, one record's history and one person's activity.
    /// Read-only; opening these pages isn't logged, exporting them is.
    /// </summary>
    [Permission(Permissions.ActivityView)]
    public class ActivityController : AppController
    {
        private readonly ActivityService activity;
        private readonly ActivityInsightsService insights;

        public ActivityController()
        {
            activity = new ActivityService(Db);
            insights = new ActivityInsightsService(Db);
        }

        // GET: Activity?from=..&to=..&userId=..&kind=..&type=..&q=..&page=1
        // (the action filter is called "kind": MVC keeps "action" for the route)
        public ActionResult Index(string from = null, string to = null, Guid? userId = null, string kind = null, string type = null, string q = null, int page = 1)
        {
            var filter = ActivityFilter.FromQuery(from, to, userId, kind, type, q);
            var model = new ActivityPageViewModel
            {
                Filter = filter,
                Feed = activity.GetFeed(filter, page),
                Users = activity.GetUserOptions(filter.UserId),
                FirstDay = activity.FirstDay()
            };

            SetPaging(model.Feed, filter.RouteValues());
            return View(model);
        }

        // GET: Activity/ByUser/5  (what one person did)
        public ActionResult ByUser(Guid id, string from = null, string to = null, string kind = null, string type = null, string q = null, int page = 1)
        {
            var filter = ActivityFilter.FromQuery(from, to, id, kind, type, q);
            var person = activity.GetUser(id, filter);
            if (person == null)
                return HttpNotFound();

            var model = new ActivityPageViewModel
            {
                Filter = filter,
                Person = person,
                Feed = activity.GetFeed(filter, page),
                FirstDay = activity.FirstDay()
            };

            SetPaging(model.Feed, filter.RouteValues(id));
            return View(model);
        }

        // GET: Activity/Record/5?type=Invoice  (everything that happened to one record, all time)
        public ActionResult Record(Guid id, string type, bool hideSales = false, int page = 1)
        {
            var record = activity.GetRecord(type, id);
            if (record == null)
                return HttpNotFound();

            var filter = new ActivityFilter { RecordType = record.Type, RecordId = id, HideSales = hideSales && record.Type == "Product" };
            var model = new RecordHistoryViewModel
            {
                Record = record,
                Filter = filter,
                Feed = activity.GetFeed(filter, page)
            };

            SetPaging(model.Feed, new { id, type = record.Type, hideSales = filter.HideSales ? (bool?)true : null });
            return View(model);
        }

        // GET: Activity/Insights?from=..&to=..  (reports on the log; the last 30 days by default)
        public ActionResult Insights(string from = null, string to = null)
        {
            var range = InsightsRange(from, to);
            return View(insights.Get(range.From.Value, range.To.Value));
        }

        // GET: Activity/ExportInsights?report=users|daily|records  (Excel)
        public ActionResult ExportInsights(string report = "users", string from = null, string to = null)
        {
            var range = InsightsRange(from, to);
            return ExcelFile(insights.BuildTable(report, range.From.Value, range.To.Value), "Activity_report");
        }

        // GET: Activity/ExportInsightsPdf?report=users|daily|records  (printable)
        public ActionResult ExportInsightsPdf(string report = "users", string from = null, string to = null)
        {
            var range = InsightsRange(from, to);
            return PrintableReport(insights.BuildTable(report, range.From.Value, range.To.Value));
        }

        private static ActivityFilter InsightsRange(string from, string to)
        {
            var range = ActivityFilter.FromQuery(from, to, null, null, null, null);
            if (string.IsNullOrEmpty(from))
                range.From = range.To.Value.AddDays(-29);
            return range;
        }

        // GET: Activity/Export  (Excel, every row of the filter)
        public ActionResult Export(string from = null, string to = null, Guid? userId = null, string kind = null, string type = null, string q = null)
        {
            return ExcelFile(activity.BuildTable(ActivityFilter.FromQuery(from, to, userId, kind, type, q)), "Activity");
        }

        // GET: Activity/ExportPdf  (printable, one line per action; use the browser's "Save as PDF")
        public ActionResult ExportPdf(string from = null, string to = null, Guid? userId = null, string kind = null, string type = null, string q = null)
        {
            return PrintablePage("Print", activity.BuildPrint(ActivityFilter.FromQuery(from, to, userId, kind, type, q)));
        }
    }
}
