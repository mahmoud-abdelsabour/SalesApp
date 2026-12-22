using System;
using System.Collections.Generic;

namespace WebApplication2.Models.ViewModels
{
    /// <summary>The activity reports page.</summary>
    public class ActivityInsightsViewModel
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }

        // working hours (Settings)
        public string Opens { get; set; }
        public string Closes { get; set; }
        public bool OpenAllDay { get; set; }

        public int Actions { get; set; }
        public int ActiveUsers { get; set; }
        public int Cancellations { get; set; }
        public int Deletions { get; set; }
        public int FailedSignIns { get; set; }
        public int RefusedPages { get; set; }
        public int OutOfHours { get; set; }

        public List<UserInsight> Users { get; set; }
        public List<RecordInsight> Records { get; set; }
        public InsightTrend Trend { get; set; }

        /// <summary>Actions in each hour of the day (0 to 23), and whether the shop is open then.</summary>
        public List<int> Hours { get; set; }
        public List<bool> HoursOpen { get; set; }

        public List<ActivityGroup> LatestOutOfHours { get; set; }

        public string FromText { get { return From.ToString("yyyy-MM-dd"); } }
        public string ToText { get { return To.ToString("yyyy-MM-dd"); } }
    }

    /// <summary>One person's numbers in the period (no id: sign-ins tried with names that don't exist).</summary>
    public class UserInsight
    {
        public Guid? UserId { get; set; }
        public string Name { get; set; }
        public int Actions { get; set; }
        public int Sales { get; set; }
        public int Cancellations { get; set; }
        public int Edits { get; set; }
        public int Deletions { get; set; }
        public int SignIns { get; set; }
        public int FailedSignIns { get; set; }
        public int RefusedPages { get; set; }
        public int OutOfHours { get; set; }
        public DateTime LastSeen { get; set; }
    }

    /// <summary>What happened to one kind of record in the period.</summary>
    public class RecordInsight
    {
        public string Type { get; set; }
        public int Created { get; set; }
        public int Changed { get; set; }
        public int Cancelled { get; set; }
        public int Deleted { get; set; }
        public int Restored { get; set; }
        public int Total { get { return Created + Changed + Cancelled + Deleted + Restored; } }
    }

    /// <summary>Actions per user over time (days, or months for a long period).</summary>
    public class InsightTrend
    {
        public bool Monthly { get; set; }
        public List<string> Labels { get; set; }
        public List<InsightSeries> Series { get; set; }
    }

    public class InsightSeries
    {
        public string Label { get; set; }
        public List<int> Data { get; set; }
    }
}
