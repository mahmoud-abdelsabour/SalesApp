using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Mvc;
using WebApplication2.Auditing;
using WebApplication2.Helpers;
using WebApplication2.Services.Common;

namespace WebApplication2.Models.ViewModels
{
    /// <summary>
    /// What the activity pages show. Dates are the shop's (Egypt) calendar days, both included;
    /// no dates means all time (a record's history).
    /// </summary>
    public class ActivityFilter
    {
        private const string DateFormat = "yyyy-MM-dd";

        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public Guid? UserId { get; set; }

        /// <summary>One action, or a group of them (see <see cref="AuditText.Actions"/>).</summary>
        public string Kind { get; set; }

        /// <summary>A record type: its rows and its children's rows (an invoice with its lines).</summary>
        public string Type { get; set; }

        /// <summary>Text in the record's name or the username.</summary>
        public string Search { get; set; }

        // one record's history
        public string RecordType { get; set; }
        public Guid? RecordId { get; set; }

        /// <summary>Leave out a product's stock changes made by sales and cancellations.</summary>
        public bool HideSales { get; set; }

        public string FromText { get { return From.HasValue ? From.Value.ToString(DateFormat, CultureInfo.InvariantCulture) : null; } }
        public string ToText { get { return To.HasValue ? To.Value.ToString(DateFormat, CultureInfo.InvariantCulture) : null; } }

        /// <summary>The filter from the address bar: unknown values are ignored, and the range defaults to the last 7 days.</summary>
        public static ActivityFilter FromQuery(string from, string to, Guid? userId, string kind, string type, string search)
        {
            DateTime f, t;
            if (!DateTime.TryParseExact(to, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                t = AppTime.Now.Date;
            if (!DateTime.TryParseExact(from, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out f))
                f = t.AddDays(-6);
            if (f > t)
            {
                var swap = f; f = t; t = swap;
            }

            search = (search ?? "").Trim();
            return new ActivityFilter
            {
                From = f,
                To = t,
                UserId = userId,
                Kind = AuditText.Actions(kind) == null ? null : kind,
                Type = AuditText.RecordTypes.Contains(type) ? type : null,
                Search = search.Length == 0 ? null : search.Substring(0, Math.Min(100, search.Length))
            };
        }

        /// <summary>The query-string values that keep this filter (paging and export links).</summary>
        public object RouteValues()
        {
            return new { from = FromText, to = ToText, userId = UserId, kind = Kind, type = Type, q = Search };
        }

        /// <summary>The same, for a page that already names its user in the address (Activity/ByUser/5).</summary>
        public object RouteValues(Guid id)
        {
            return new { id, from = FromText, to = ToText, kind = Kind, type = Type, q = Search };
        }

        public bool IsNarrowed
        {
            get { return UserId.HasValue || Kind != null || Type != null || Search != null; }
        }
    }

    /// <summary>One audit row, ready to show (times are Egypt time).</summary>
    public class ActivityEntry
    {
        public Guid Id { get; set; }
        public Guid RequestId { get; set; }
        public DateTime When { get; set; }
        public Guid? UserId { get; set; }
        public string UserName { get; set; }
        public string Action { get; set; }
        public string EntityType { get; set; }
        public Guid? EntityId { get; set; }
        public string ParentType { get; set; }
        public Guid? ParentId { get; set; }
        public string Label { get; set; }
        public List<AuditChange> Changes { get; set; }
        public string Ip { get; set; }
        public string Device { get; set; }
        public string Url { get; set; }

        /// <summary>The record whose history this row belongs to (an invoice line belongs to its invoice).</summary>
        public string HistoryType
        {
            get
            {
                if (ParentType != null && ParentId.HasValue) return ParentType;
                return EntityId.HasValue && AuditText.RecordTypes.Contains(EntityType) ? EntityType : null;
            }
        }

        public Guid? HistoryId
        {
            get { return ParentType != null && ParentId.HasValue ? ParentId : EntityId; }
        }

        /// <summary>The record's name as shown.</summary>
        public string DisplayLabel
        {
            get { return AuditText.Label(EntityType, Label); }
        }
    }

    /// <summary>
    /// One thing somebody did: everything saved by one request (a sale writes the invoice, its lines
    /// and the stock changes). <see cref="Main"/> is the row that describes it best.
    /// </summary>
    public class ActivityGroup
    {
        public ActivityEntry Main { get; set; }
        public List<ActivityEntry> Related { get; set; }

        /// <summary>The sale or cancellation the main row was part of, when that isn't the main row itself.</summary>
        public ActivityEntry Context { get; set; }
    }

    /// <summary>The activity log, and one person's activity (<see cref="Person"/> set).</summary>
    public class ActivityPageViewModel
    {
        public ActivityFilter Filter { get; set; }
        public PagedResult<ActivityGroup> Feed { get; set; }
        public List<SelectListItem> Users { get; set; }

        /// <summary>The first day anything was logged (the "All time" range).</summary>
        public DateTime? FirstDay { get; set; }

        public UserActivityInfo Person { get; set; }
    }

    /// <summary>Who a person is and what they did in the chosen period.</summary>
    public class UserActivityInfo
    {
        public Guid Id { get; set; }
        public string Username { get; set; }
        public string FullName { get; set; }
        public string RoleName { get; set; }
        public bool IsActive { get; set; }

        /// <summary>The "System" stand-in for changes nobody signed in made (seeding).</summary>
        public bool IsSystem { get; set; }

        public DateTime? LastSignIn { get; set; }
        public DateTime? LastSeen { get; set; }
        public string LastIp { get; set; }
        public string LastDevice { get; set; }

        // in the chosen period
        public int Actions { get; set; }
        public int InvoicesCreated { get; set; }
        public int SignIns { get; set; }
        public int Warnings { get; set; }
    }

    /// <summary>The printed activity log: every action of the filter, newest first.</summary>
    public class ActivityPrintViewModel
    {
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public List<ActivityGroup> Groups { get; set; }

        /// <summary>Rows behind the actions (a sale is one action but several rows).</summary>
        public int Entries { get; set; }
    }

    /// <summary>One record's history page.</summary>
    public class RecordHistoryViewModel
    {
        public RecordInfo Record { get; set; }
        public ActivityFilter Filter { get; set; }
        public PagedResult<ActivityGroup> Feed { get; set; }
    }

    /// <summary>The record a history page is about, as it is now (deleted ones too).</summary>
    public class RecordInfo
    {
        public string Type { get; set; }
        public Guid Id { get; set; }
        public string Name { get; set; }

        /// <summary>A second line (a user's full name).</summary>
        public string Sub { get; set; }

        /// <summary>An invoice's status.</summary>
        public string Status { get; set; }

        public bool Exists { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsInactive { get; set; }
        public bool IsSystem { get; set; }

        public ActivityEntry Created { get; set; }
        public ActivityEntry LastChange { get; set; }
    }
}
