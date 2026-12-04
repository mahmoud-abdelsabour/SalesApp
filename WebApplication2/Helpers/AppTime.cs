using System;

namespace WebApplication2.Helpers
{
    /// <summary>Times are stored in UTC and shown (and filtered by day) in Egypt time.</summary>
    public static class AppTime
    {
        public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");

        public static DateTime UtcNow
        {
            get { return DateTime.UtcNow; }
        }

        /// <summary>The current date and time in Egypt.</summary>
        public static DateTime Now
        {
            get { return ToLocal(DateTime.UtcNow); }
        }

        /// <summary>A stored (UTC) value as Egypt time.</summary>
        public static DateTime ToLocal(DateTime utc)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
        }

        /// <summary>An Egypt date / time (e.g. a report filter) as UTC, for querying.</summary>
        public static DateTime ToUtc(DateTime local)
        {
            var value = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

            // the hour skipped when daylight saving starts doesn't exist: use the next valid one
            if (Zone.IsInvalidTime(value))
                value = value.AddHours(1);

            return TimeZoneInfo.ConvertTimeToUtc(value, Zone);
        }
    }
}
