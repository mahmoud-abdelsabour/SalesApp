using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Dukkan.Data;
using Dukkan.Data.Auditing;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Dukkan.Services.Auditing;
using Dukkan.Services.Common;
using Dukkan.Services.Helpers;
using Dukkan.Services.Models;

namespace Dukkan.Services
{
    /// <summary>
    /// Reads the audit log for the activity pages: who did what and when, one record's history,
    /// and one person's activity. The log is only read here; it is written by AuditTrail and Audit.
    /// </summary>
    public class ActivityService
    {
        private const int PageSize = 25;

        private readonly AppDbContext db;

        // one request's place in the feed (paging runs over requests, not rows)
        private class RequestKey
        {
            public Guid RequestId { get; set; }
            public DateTime Last { get; set; }
        }

        public ActivityService(AppDbContext db)
        {
            this.db = db;
        }

        /// <summary>The rows the filter allows.</summary>
        public IQueryable<AuditLog> Query(ActivityFilter f)
        {
            IQueryable<AuditLog> q = db.AuditLogs.AsNoTracking();

            // times are stored in UTC; the filter speaks in the shop's calendar days
            if (f.From.HasValue)
            {
                var from = AppTime.ToUtc(f.From.Value.Date);
                q = q.Where(a => a.OccurredOn >= from);
            }
            if (f.To.HasValue)
            {
                var end = AppTime.ToUtc(f.To.Value.Date.AddDays(1));
                q = q.Where(a => a.OccurredOn < end);
            }

            if (f.UserId.HasValue)
            {
                var userId = f.UserId.Value;
                q = q.Where(a => a.UserId == userId);
            }

            var actions = AuditText.Actions(f.Kind);
            if (actions != null)
                q = q.Where(a => actions.Contains(a.Action));

            if (f.Type != null)
            {
                var type = f.Type;
                q = q.Where(a => a.EntityType == type || a.ParentType == type);
            }

            if (f.RecordType != null && f.RecordId.HasValue)
            {
                string recordType = f.RecordType;
                var recordId = f.RecordId.Value;
                q = q.Where(a => (a.EntityType == recordType && a.EntityId == recordId) || (a.ParentType == recordType && a.ParentId == recordId));
            }

            if (f.HideSales)
            {
                var logs = db.AuditLogs;
                q = q.Where(a => !logs.Any(b => b.RequestId == a.RequestId && b.EntityType == "Invoice" &&
                                                (b.Action == AuditActions.Create || b.Action == AuditActions.Cancel)));
            }

            // the record's name or the username (the changed values are JSON, so they aren't searched)
            if (f.Search != null)
            {
                var text = f.Search;
                q = q.Where(a => a.Label.Contains(text) || a.UserName.Contains(text));
            }

            return q;
        }

        /// <summary>One page of the feed, newest first: one item per request, with its other rows inside.</summary>
        public PagedResult<ActivityGroup> GetFeed(ActivityFilter f, int page)
        {
            var filtered = Query(f);

            var requests = filtered
                .GroupBy(a => a.RequestId)
                .Select(g => new RequestKey { RequestId = g.Key, Last = g.Max(a => a.OccurredOn) })
                .OrderByDescending(r => r.Last)
                .ThenByDescending(r => r.RequestId);

            var paged = PagedResult<RequestKey>.Create(requests, page, PageSize, true);
            var ids = paged.Items.Select(r => r.RequestId).ToList();

            // every row of those requests (for the details), and which of them the filter asked for
            var rows = db.AuditLogs.AsNoTracking().Where(a => ids.Contains(a.RequestId)).ToList();
            var matching = new HashSet<Guid>(filtered.Where(a => ids.Contains(a.RequestId)).Select(a => a.Id).ToList());

            return paged.Map(keys => keys
                .Select(k => Group(rows.Where(a => a.RequestId == k.RequestId).ToList(), matching))
                .ToList());
        }

        /// <summary>Every action of the filter (not paged), for the printed log.</summary>
        public ActivityPrintViewModel BuildPrint(ActivityFilter f)
        {
            var filtered = Query(f);
            var requests = filtered.Select(a => a.RequestId);

            var rows = db.AuditLogs.AsNoTracking().Where(a => requests.Contains(a.RequestId)).ToList();
            var matching = new HashSet<Guid>(filtered.Select(a => a.Id).ToList());

            var groups = rows
                .GroupBy(a => a.RequestId)
                .OrderByDescending(g => g.Max(a => a.OccurredOn))
                .ThenByDescending(g => g.Key)
                .Select(g => Group(g.ToList(), matching))
                .ToList();

            return new ActivityPrintViewModel
            {
                Title = LanguageHelper.T("Activity log", "سجل النشاط"),
                Subtitle = Describe(f),
                Groups = groups,
                Entries = rows.Count
            };
        }

        /// <summary>The given requests as feed items, newest first.</summary>
        public List<ActivityGroup> GetGroups(List<Guid> requestIds)
        {
            return db.AuditLogs.AsNoTracking().Where(a => requestIds.Contains(a.RequestId)).ToList()
                .GroupBy(a => a.RequestId)
                .OrderByDescending(g => g.Max(a => a.OccurredOn))
                .Select(g => Group(g.ToList(), new HashSet<Guid>(g.Select(a => a.Id))))
                .ToList();
        }

        private static ActivityGroup Group(List<AuditLog> rows, HashSet<Guid> matching)
        {
            // in time order; rows saved together list the record's own lines first, then the rest by type
            var ordered = rows.OrderBy(a => a.OccurredOn).ThenBy(a => a.ParentType == null).ThenBy(a => a.EntityType).ThenBy(a => a.Id).ToList();
            var main = ordered.Where(a => matching.Contains(a.Id)).OrderBy(Rank).FirstOrDefault()
                       ?? ordered.OrderBy(Rank).First();
            var context = ordered.FirstOrDefault(a => a != main && IsSale(a));

            return new ActivityGroup
            {
                Main = Entry(main),
                Related = ordered.Where(a => a != main).Select(Entry).ToList(),
                Context = context == null ? null : Entry(context)
            };
        }

        // Which row tells the story: a sale or cancellation first, then warnings, other events,
        // records, and last the rows that belong to another record (lines, permissions).
        private static int Rank(AuditLog a)
        {
            if (IsSale(a)) return 0;
            if (a.EntityType == null) return AuditText.WarningActions.Contains(a.Action) || a.Action == AuditActions.SessionTakeOver ? 1 : 2;
            return a.ParentType == null ? 3 : 4;
        }

        private static bool IsSale(AuditLog a)
        {
            return a.EntityType == "Invoice" && (a.Action == AuditActions.Create || a.Action == AuditActions.Cancel);
        }

        private static ActivityEntry Entry(AuditLog a)
        {
            if (a == null) return null;

            return new ActivityEntry
            {
                Id = a.Id,
                RequestId = a.RequestId,
                When = AppTime.ToLocal(a.OccurredOn),
                UserId = a.UserId,
                UserName = a.UserName,
                Action = a.Action,
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                ParentType = a.ParentType,
                ParentId = a.ParentId,
                Label = a.Label,
                Changes = AuditText.Parse(a.Changes),
                Ip = a.IpAddress,
                Device = AuditText.Device(a.Browser),
                Url = a.Url
            };
        }

        // ---------- choices for the filter ----------

        /// <summary>Everyone who can appear in the log, plus "System" for changes nobody signed in made.</summary>
        public List<Option> GetUserOptions(Guid? selected)
        {
            var items = db.Users.AsNoTracking()
                .OrderBy(u => u.Username)
                .Select(u => new { u.Id, u.Username, u.FullName })
                .ToList()
                .Select(u => new Option
                {
                    Value = u.Id.ToString(),
                    Text = u.FullName + " (" + u.Username + ")",
                    Selected = selected == u.Id
                })
                .ToList();

            items.Add(new Option
            {
                Value = CurrentUser.SystemId.ToString(),
                Text = LanguageHelper.T("System (automatic)", "النظام (تلقائي)"),
                Selected = selected == CurrentUser.SystemId
            });
            return items;
        }

        /// <summary>The first day anything was logged, in the shop's calendar.</summary>
        public DateTime? FirstDay()
        {
            var first = db.AuditLogs.Min(a => (DateTime?)a.OccurredOn);
            return first.HasValue ? AppTime.ToLocal(first.Value).Date : (DateTime?)null;
        }

        // ---------- one person ----------

        /// <summary>Who the person is and what they did in the filter's period, or null when there is no such account.</summary>
        public UserActivityInfo GetUser(Guid id, ActivityFilter f)
        {
            var info = new UserActivityInfo { Id = id };

            if (id == CurrentUser.SystemId)
            {
                info.Username = CurrentUser.SystemName;
                info.FullName = LanguageHelper.T("System", "النظام");
                info.RoleName = LanguageHelper.T("Automatic changes (setup and seeding)", "تغييرات تلقائية (الإعداد الأولي)");
                info.IsActive = true;
                info.IsSystem = true;
            }
            else
            {
                bool ar = LanguageHelper.IsArabic();
                var user = db.Users.AsNoTracking()
                    .Where(u => u.Id == id)
                    .Select(u => new { u.Username, u.FullName, u.IsActive, RoleEn = u.Role.NameEn, RoleAr = u.Role.NameAr })
                    .FirstOrDefault();
                if (user == null)
                    return null;

                info.Username = user.Username;
                info.FullName = user.FullName;
                info.RoleName = ar ? user.RoleAr : user.RoleEn;
                info.IsActive = user.IsActive;
            }

            var mine = db.AuditLogs.AsNoTracking().Where(a => a.UserId == id);
            var lastSignIn = mine.Where(a => a.Action == AuditActions.Login).Max(a => (DateTime?)a.OccurredOn);
            var last = mine.OrderByDescending(a => a.OccurredOn).Select(a => new { a.OccurredOn, a.IpAddress, a.Browser }).FirstOrDefault();

            info.LastSignIn = lastSignIn.HasValue ? AppTime.ToLocal(lastSignIn.Value) : (DateTime?)null;
            if (last != null)
            {
                info.LastSeen = AppTime.ToLocal(last.OccurredOn);
                info.LastIp = last.IpAddress;
                info.LastDevice = AuditText.Device(last.Browser);
            }

            // the period only (the other filters narrow the list, not these numbers)
            var period = Query(new ActivityFilter { From = f.From, To = f.To, UserId = id });
            var warnings = AuditText.WarningActions;
            info.Actions = period.Select(a => a.RequestId).Distinct().Count();
            info.InvoicesCreated = period.Count(a => a.EntityType == "Invoice" && a.Action == AuditActions.Create);
            info.SignIns = period.Count(a => a.Action == AuditActions.Login);
            info.Warnings = period.Count(a => warnings.Contains(a.Action));

            return info;
        }

        // ---------- one record ----------

        /// <summary>The record as it is now (deleted ones too) with its first and latest change, or null when there is nothing to show.</summary>
        public RecordInfo GetRecord(string type, Guid id)
        {
            if (!AuditText.RecordTypes.Contains(type))
                return null;

            bool ar = LanguageHelper.IsArabic();
            var info = new RecordInfo { Type = type, Id = id };

            using (db.IncludeDeleted())
            {
                switch (type)
                {
                    case "Invoice":
                        var invoice = db.Invoices.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.InvoiceNumber, x.Status, x.IsDeleted }).FirstOrDefault();
                        if (invoice != null) { info.Exists = true; info.Name = invoice.InvoiceNumber; info.Status = invoice.Status; info.IsDeleted = invoice.IsDeleted; }
                        break;
                    case "Shift":
                        var shift = db.Shifts.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.ShiftNumber, x.User.FullName, x.IsDeleted }).FirstOrDefault();
                        if (shift != null) { info.Exists = true; info.Name = shift.ShiftNumber; info.Sub = shift.FullName; info.IsDeleted = shift.IsDeleted; }
                        break;
                    case "Product":
                        var product = db.Products.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.NameEn, x.NameAr, x.IsDeleted }).FirstOrDefault();
                        if (product != null) { info.Exists = true; info.Name = ar ? product.NameAr : product.NameEn; info.IsDeleted = product.IsDeleted; }
                        break;
                    case "Category":
                        var category = db.Categories.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.NameEn, x.NameAr, x.IsDeleted }).FirstOrDefault();
                        if (category != null) { info.Exists = true; info.Name = ar ? category.NameAr : category.NameEn; info.IsDeleted = category.IsDeleted; }
                        break;
                    case "Customer":
                        var customer = db.Customers.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.FullName, x.Phone, x.IsDeleted }).FirstOrDefault();
                        if (customer != null) { info.Exists = true; info.Name = customer.FullName; info.Sub = customer.Phone; info.IsDeleted = customer.IsDeleted; }
                        break;
                    case "User":
                        var user = db.Users.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Username, x.FullName, x.IsActive, x.IsDeleted }).FirstOrDefault();
                        if (user != null) { info.Exists = true; info.Name = user.Username; info.Sub = user.FullName; info.IsInactive = !user.IsActive; info.IsDeleted = user.IsDeleted; }
                        break;
                    case "Role":
                        var role = db.Roles.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.NameEn, x.NameAr, x.IsSystem, x.IsDeleted }).FirstOrDefault();
                        if (role != null) { info.Exists = true; info.Name = ar ? role.NameAr : role.NameEn; info.IsSystem = role.IsSystem; info.IsDeleted = role.IsDeleted; }
                        break;
                    case "AppSetting":
                        var setting = db.AppSettings.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Key, x.IsDeleted }).FirstOrDefault();
                        if (setting != null) { info.Exists = true; info.Name = AuditText.Setting(setting.Key); info.IsDeleted = setting.IsDeleted; }
                        break;
                }
            }

            var own = db.AuditLogs.AsNoTracking().Where(a => a.EntityType == type && a.EntityId == id);
            var changes = AuditText.ChangeActions;
            info.Created = Entry(own.OrderBy(a => a.OccurredOn).ThenBy(a => a.Id).FirstOrDefault());
            info.LastChange = Entry(own.Where(a => changes.Contains(a.Action)).OrderByDescending(a => a.OccurredOn).ThenByDescending(a => a.Id).FirstOrDefault());

            if (!info.Exists)
            {
                // only the log remembers it
                if (info.Created == null)
                    return null;
                info.Name = info.LastChange != null ? info.LastChange.DisplayLabel : info.Created.DisplayLabel;
            }

            return info;
        }

        // ---------- export ----------

        /// <summary>Every row the filter allows (not grouped), for the Excel / PDF exports.</summary>
        public TableReport BuildTable(ActivityFilter f)
        {
            var rows = Query(f)
                .OrderByDescending(a => a.OccurredOn)
                .ThenByDescending(a => a.Id)
                .ToList()
                .Select(Entry)
                .ToList();

            return new TableReport
            {
                Title = LanguageHelper.T("Activity log", "سجل النشاط"),
                Subtitle = Describe(f),
                Columns = new List<ExcelColumn>
                {
                    new ExcelColumn(LanguageHelper.T("Time", "الوقت"), ExcelExportHelper.DateTimeFormat),
                    new ExcelColumn(LanguageHelper.T("User", "المستخدم")),
                    new ExcelColumn(LanguageHelper.T("Action", "الإجراء")),
                    new ExcelColumn(LanguageHelper.T("Record type", "نوع السجل")),
                    new ExcelColumn(LanguageHelper.T("Record", "السجل")),
                    new ExcelColumn(LanguageHelper.T("Details", "التفاصيل")),
                    new ExcelColumn(LanguageHelper.T("IP address", "عنوان IP")),
                    new ExcelColumn(LanguageHelper.T("Device", "الجهاز")),
                    new ExcelColumn(LanguageHelper.T("Page", "الصفحة"))
                },
                Rows = rows.Select(e => new object[]
                {
                    e.When,
                    e.UserName,
                    AuditText.ActionName(e.Action),
                    AuditText.TypeName(e.EntityType),
                    e.EntityType == null && (e.Label ?? "").Contains('|') ? null : e.DisplayLabel,   // "a|b" is written out in the note
                    Details(e),
                    e.Ip,
                    e.Device,
                    e.Url
                }).ToList()
            };
        }

        private static string Details(ActivityEntry e)
        {
            if (e.Changes.Count > 0)
                return string.Join("; ", e.Changes.Select(AuditText.ChangeText));

            var note = AuditText.Note(e.Action, e.Label, e.UserId.HasValue);
            return note == e.Label ? null : note;   // the record column already shows the label
        }

        // The filter in words, under the export's title
        private string Describe(ActivityFilter f)
        {
            var parts = new List<string>();
            if (f.From.HasValue && f.To.HasValue)
                parts.Add(LanguageHelper.T("From", "من") + " ‎" + f.FromText + "‎ " + LanguageHelper.T("to", "إلى") + " ‎" + f.ToText + "‎");
            if (f.UserId.HasValue)
            {
                var id = f.UserId.Value;
                var name = id == CurrentUser.SystemId ? CurrentUser.SystemName : db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Username).FirstOrDefault();
                parts.Add(LanguageHelper.T("User", "المستخدم") + ": " + (name ?? "?"));
            }
            if (f.Kind != null)
                parts.Add(LanguageHelper.T("Action", "الإجراء") + ": " + AuditText.GroupName(f.Kind));
            if (f.Type != null)
                parts.Add(LanguageHelper.T("Record", "السجل") + ": " + AuditText.TypeName(f.Type));
            if (f.Search != null)
                parts.Add(LanguageHelper.T("Search", "بحث") + ": " + f.Search);
            return string.Join("  |  ", parts);
        }
    }
}
