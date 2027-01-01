using System;
using System.Collections.Generic;
using System.Linq;
using Dukkan.Data;
using Dukkan.Data.Auditing;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Dukkan.Services.Auditing;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    /// <summary>
    /// The activity reports: who does the most, when, and what needs a closer look. One request is one
    /// action, exactly as in the activity log, so the numbers here match the log's counts.
    /// </summary>
    public class ActivityInsightsService
    {
        private const int LatestCount = 10;
        private const int ChartUsers = 6;   // the rest are drawn together as "Others"
        private const int MaxDailyBars = 62; // longer periods are drawn per month

        private readonly AppDbContext db;
        private readonly ActivityService activity;

        public ActivityInsightsService(AppDbContext db)
        {
            this.db = db;
            activity = new ActivityService(db);
        }

        // the few columns the numbers need (never the changed values)
        private class Row
        {
            public Guid RequestId { get; set; }
            public DateTime OccurredOn { get; set; }
            public Guid? UserId { get; set; }
            public string UserName { get; set; }
            public string Action { get; set; }
            public string EntityType { get; set; }
            public string ParentType { get; set; }
        }

        // everything one request did
        private class Request
        {
            public Guid Id;
            public DateTime When;   // Egypt time
            public Guid? UserId;
            public string UserName;
            public bool OutOfHours;
            public List<Row> Rows;
            public List<Change> Changes;

            public int Count(string action) { return Rows.Count(r => r.Action == action); }
            public bool IsSale { get { return Rows.Any(r => r.EntityType == "Invoice" && r.Action == AuditActions.Create); } }
            public bool IsCancellation { get { return Rows.Any(r => r.EntityType == "Invoice" && r.Action == AuditActions.Cancel); } }
        }

        // a record somebody changed on purpose
        private class Change { public string Type; public string Action; }

        // ---------- the page ----------

        public ActivityInsightsViewModel Get(DateTime from, DateTime to)
        {
            var requests = Load(from, to);
            var settings = new SettingsService(db);
            var outside = requests.Where(r => r.OutOfHours).ToList();

            return new ActivityInsightsViewModel
            {
                From = from,
                To = to,
                Opens = SettingsService.HourText(settings.GetOpeningHour()),
                Closes = SettingsService.HourText(settings.GetClosingHour()),
                OpenAllDay = settings.GetOpeningHour() == settings.GetClosingHour(),
                Actions = requests.Count,
                ActiveUsers = requests.Where(r => r.UserId.HasValue && r.UserId != CurrentUser.SystemId).Select(r => r.UserId).Distinct().Count(),
                Deletions = requests.Sum(r => r.Changes.Count(c => c.Action == AuditActions.Delete)),
                Cancellations = requests.Count(r => r.IsCancellation),
                FailedSignIns = requests.Sum(r => r.Count(AuditActions.LoginFailed)),
                RefusedPages = requests.Sum(r => r.Count(AuditActions.AccessDenied)),
                OutOfHours = outside.Count,
                Users = Users(requests),
                Records = Records(requests),
                Trend = Trend(requests, from, to),
                Hours = Enumerable.Range(0, 24).Select(h => requests.Count(r => r.When.Hour == h)).ToList(),
                HoursOpen = Enumerable.Range(0, 24).Select(settings.IsOpen).ToList(),
                LatestOutOfHours = activity.GetGroups(outside.OrderByDescending(r => r.When).Take(LatestCount).Select(r => r.Id).ToList())
            };
        }

        private List<Request> Load(DateTime from, DateTime to)
        {
            // Days and hours are the shop's clock, which SQL can't work out across daylight saving,
            // so the slim rows are counted here.
            var rows = activity.Query(new ActivityFilter { From = from, To = to })
                .Select(a => new Row
                {
                    RequestId = a.RequestId, OccurredOn = a.OccurredOn, UserId = a.UserId, UserName = a.UserName,
                    Action = a.Action, EntityType = a.EntityType, ParentType = a.ParentType
                })
                .ToList();

            var settings = new SettingsService(db);
            var open = Enumerable.Range(0, 24).Select(settings.IsOpen).ToArray();

            return rows.GroupBy(r => r.RequestId).Select(g =>
            {
                var list = g.ToList();
                var who = list.FirstOrDefault(r => r.UserId.HasValue) ?? list[0];
                var request = new Request
                {
                    Id = g.Key,
                    When = AppTime.ToLocal(list.Max(r => r.OccurredOn)),
                    UserId = who.UserId,
                    UserName = who.UserName,
                    Rows = list
                };
                request.OutOfHours = who.UserId != CurrentUser.SystemId && !open[request.When.Hour];
                request.Changes = ChangesOf(request);
                return request;
            }).ToList();
        }

        // Records changed on purpose: the stock a sale moves isn't somebody editing a product. A role
        // whose permissions alone changed has no row of its own, so it counts as one change to the role
        // (not during setup, where every permission is saved separately).
        private static List<Change> ChangesOf(Request r)
        {
            if (r.IsSale || r.IsCancellation)
                return new List<Change>();

            var changes = r.Rows
                .Where(x => x.ParentType == null && AuditText.RecordTypes.Contains(x.EntityType) && AuditText.ChangeActions.Contains(x.Action))
                .Select(x => new Change { Type = x.EntityType, Action = x.Action })
                .ToList();

            if (changes.Count == 0 && r.UserId != CurrentUser.SystemId && r.Rows.Any(x => x.ParentType == "Role"))
                changes.Add(new Change { Type = "Role", Action = AuditActions.Update });

            return changes;
        }

        private static List<UserInsight> Users(List<Request> requests)
        {
            return requests
                .GroupBy(r => r.UserId)
                .Select(g => new UserInsight
                {
                    UserId = g.Key,
                    // the latest name (a rename keeps the same id); sign-ins with unknown names share one line
                    Name = g.Key.HasValue ? g.OrderByDescending(r => r.When).First().UserName : LanguageHelper.T("Unknown names", "أسماء غير معروفة"),
                    Actions = g.Count(),
                    Sales = g.Count(r => r.IsSale),
                    Cancellations = g.Count(r => r.IsCancellation),
                    // opening and closing one's drawer is routine like a sale; correcting a shift is an edit
                    Edits = g.Sum(r => r.Changes.Count(c => c.Action != AuditActions.Delete && (c.Type != "Shift" || c.Action == AuditActions.Update))),
                    Deletions = g.Sum(r => r.Changes.Count(c => c.Action == AuditActions.Delete)),
                    SignIns = g.Sum(r => r.Count(AuditActions.Login)),
                    FailedSignIns = g.Sum(r => r.Count(AuditActions.LoginFailed)),
                    RefusedPages = g.Sum(r => r.Count(AuditActions.AccessDenied)),
                    OutOfHours = g.Count(r => r.OutOfHours),
                    LastSeen = g.Max(r => r.When)
                })
                .OrderByDescending(u => u.Actions).ThenBy(u => u.Name)
                .ToList();
        }

        private static List<RecordInsight> Records(List<Request> requests)
        {
            var changes = requests.SelectMany(r => r.Changes).ToList();
            int sales = requests.Count(r => r.IsSale), cancellations = requests.Count(r => r.IsCancellation);

            return AuditText.RecordTypes.Select(type =>
            {
                var mine = changes.Where(c => c.Type == type).ToList();
                bool invoice = type == "Invoice";
                return new RecordInsight
                {
                    Type = type,
                    Created = mine.Count(c => c.Action == AuditActions.Create) + (invoice ? sales : 0),
                    Changed = mine.Count(c => c.Action == AuditActions.Update || c.Action == AuditActions.Activate || c.Action == AuditActions.Deactivate),
                    Cancelled = invoice ? cancellations : 0,
                    Deleted = mine.Count(c => c.Action == AuditActions.Delete),
                    Restored = mine.Count(c => c.Action == AuditActions.Restore)
                };
            }).ToList();
        }

        // Actions per user, per day (or per month for long periods), for the stacked chart
        private static InsightTrend Trend(List<Request> requests, DateTime from, DateTime to)
        {
            bool monthly = (to - from).TotalDays + 1 > MaxDailyBars;
            var starts = new List<DateTime>();
            for (var d = monthly ? new DateTime(from.Year, from.Month, 1) : from; d <= to; d = monthly ? d.AddMonths(1) : d.AddDays(1))
                starts.Add(d);

            Func<Request, DateTime> bucket = r => monthly ? new DateTime(r.When.Year, r.When.Month, 1) : r.When.Date;
            var people = Users(requests);
            var series = people.Take(ChartUsers).Select(u => Series(u.Name, starts, requests.Where(r => r.UserId == u.UserId).ToLookup(bucket))).ToList();

            var rest = new HashSet<Guid?>(people.Skip(ChartUsers).Select(u => u.UserId));
            if (rest.Any())
                series.Add(Series(LanguageHelper.T("Others", "آخرون"), starts, requests.Where(r => rest.Contains(r.UserId)).ToLookup(bucket)));

            return new InsightTrend
            {
                Monthly = monthly,
                Labels = starts.Select(d => d.ToString(monthly ? "yyyy-MM" : "MM/dd")).ToList(),
                Series = series
            };
        }

        private static InsightSeries Series(string name, List<DateTime> starts, ILookup<DateTime, Request> byStart)
        {
            return new InsightSeries { Label = name, Data = starts.Select(s => byStart[s].Count()).ToList() };
        }

        // ---------- exports ----------

        /// <summary>One report as a table: "users", "daily" (actions per user per day) or "records".</summary>
        public TableReport BuildTable(string report, DateTime from, DateTime to)
        {
            var requests = Load(from, to);
            TableReport table;
            switch (report)
            {
                case "daily": table = DailyTable(requests, from, to); break;
                case "records": table = RecordsTable(requests); break;
                default: table = UsersTable(requests); break;
            }

            table.Subtitle = LanguageHelper.T("From", "من") + " \u200E" + from.ToString("yyyy-MM-dd") + "\u200E " +
                             LanguageHelper.T("to", "إلى") + " \u200E" + to.ToString("yyyy-MM-dd") + "\u200E";
            return table;
        }

        private static TableReport UsersTable(List<Request> requests)
        {
            return new TableReport
            {
                Title = LanguageHelper.T("Activity by user", "النشاط حسب المستخدم"),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("User", "المستخدم")),
                    new ExcelColumn(LanguageHelper.T("Actions", "الإجراءات")),
                    new ExcelColumn(LanguageHelper.T("Sales", "المبيعات")),
                    new ExcelColumn(LanguageHelper.T("Cancellations", "الإلغاءات")),
                    new ExcelColumn(LanguageHelper.T("Edits", "التعديلات")),
                    new ExcelColumn(LanguageHelper.T("Deletions", "الحذف")),
                    new ExcelColumn(LanguageHelper.T("Sign-ins", "مرات الدخول")),
                    new ExcelColumn(LanguageHelper.T("Failed sign-ins", "دخول فاشل")),
                    new ExcelColumn(LanguageHelper.T("Refused pages", "صفحات مرفوضة")),
                    new ExcelColumn(LanguageHelper.T("Out of hours", "خارج الدوام")),
                    new ExcelColumn(LanguageHelper.T("Last action", "آخر إجراء"), ExcelExportHelper.DateTimeFormat)
                },
                Rows = Users(requests).Select(u => new object[]
                {
                    u.Name, u.Actions, u.Sales, u.Cancellations, u.Edits, u.Deletions, u.SignIns, u.FailedSignIns, u.RefusedPages, u.OutOfHours, u.LastSeen
                }).ToList()
            };
        }

        private static TableReport DailyTable(List<Request> requests, DateTime from, DateTime to)
        {
            var people = Users(requests);
            var byDay = requests.ToLookup(r => r.When.Date);

            var columns = new List<ExcelColumn> { new ExcelColumn(LanguageHelper.T("Date", "التاريخ"), ExcelExportHelper.DateFormat) };
            columns.AddRange(people.Select(u => new ExcelColumn(u.Name)));
            columns.Add(new ExcelColumn(LanguageHelper.T("Total", "الإجمالي")));

            var rows = new List<object[]>();
            for (var day = to; day >= from; day = day.AddDays(-1))
            {
                var today = byDay[day].ToList();
                if (today.Count == 0) continue;   // days with nothing recorded are left out
                rows.Add(new object[] { day }
                    .Concat(people.Select(u => (object)today.Count(r => r.UserId == u.UserId)))
                    .Concat(new object[] { today.Count })
                    .ToArray());
            }

            return new TableReport { Title = LanguageHelper.T("Actions per user per day", "الإجراءات لكل مستخدم يومياً"), Columns = columns, Rows = rows };
        }

        private static TableReport RecordsTable(List<Request> requests)
        {
            return new TableReport
            {
                Title = LanguageHelper.T("Changes by record type", "التغييرات حسب نوع السجل"),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Record type", "نوع السجل")),
                    new ExcelColumn(AuditText.ActionName(AuditActions.Create)),
                    new ExcelColumn(AuditText.ActionName(AuditActions.Update)),
                    new ExcelColumn(AuditText.ActionName(AuditActions.Cancel)),
                    new ExcelColumn(AuditText.ActionName(AuditActions.Delete)),
                    new ExcelColumn(AuditText.ActionName(AuditActions.Restore)),
                    new ExcelColumn(LanguageHelper.T("Total", "الإجمالي"))
                },
                Rows = Records(requests).Select(r => new object[]
                {
                    AuditText.TypeName(r.Type), r.Created, r.Changed, r.Cancelled, r.Deleted, r.Restored, r.Total
                }).ToList()
            };
        }
    }
}
