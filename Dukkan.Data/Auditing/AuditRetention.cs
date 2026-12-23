using System;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Hosting;
using Dukkan.Data.Entities;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;

namespace Dukkan.Data.Auditing
{
    /// <summary>
    /// Deletes activity older than the limit chosen in Settings (no limit: nothing is ever deleted).
    /// There is no scheduled job: the first action recorded each day starts it. It runs after that
    /// action is saved, in the background, so nobody waits for it and it can't make a sale fail.
    /// </summary>
    public static class AuditRetention
    {
        public const int MinMonths = 3;
        public const int MaxMonths = 120;

        // small enough not to lock the whole table while people are working
        private const int BatchSize = 2000;

        private static int lastDay;   // the day (Egypt time) of the last check

        /// <summary>How many months of activity are kept, or null for all of it.</summary>
        public static int? GetMonths(AppDbContext db)
        {
            return Months(Row(db));
        }

        /// <summary>
        /// Activity before this moment (UTC) may be deleted; null when nothing may. A new limit counts
        /// from the next day, so a mistyped one can still be corrected.
        /// </summary>
        private static DateTime? GetCutoff(AppDbContext db)
        {
            var row = Row(db);
            int? months = Months(row);
            if (!months.HasValue || AppTime.ToLocal(row.ModifiedOn ?? row.CreatedOn).Date >= AppTime.Now.Date)
                return null;

            return AppTime.ToUtc(AppTime.Now.Date.AddMonths(-months.Value));
        }

        private static AppSetting Row(AppDbContext db)
        {
            return db.AppSettings.AsNoTracking().FirstOrDefault(s => s.Key == AppSetting.ActivityMonthsKey && !s.IsDeleted);
        }

        // anything out of range counts as "keep everything": never delete on a damaged value
        private static int? Months(AppSetting row)
        {
            int value;
            return row != null && int.TryParse(row.Value, NumberStyles.None, CultureInfo.InvariantCulture, out value) && IsMonths(value) ? value : (int?)null;
        }

        public static bool IsMonths(int value)
        {
            return value >= MinMonths && value <= MaxMonths;
        }

        /// <summary>Called for every recorded action; only the day's first one goes further.</summary>
        internal static void Check()
        {
            int today = (int)(AppTime.Now.Date.Ticks / TimeSpan.TicksPerDay);
            if (!HostingEnvironment.IsHosted || Interlocked.Exchange(ref lastDay, today) == today)
                return;

            HostingEnvironment.QueueBackgroundWorkItem(token => Clean(token));
        }

        private static async Task Clean(CancellationToken token)
        {
            int deleted = 0;
            DateTime? cutoff = null;
            try
            {
                using (var db = new AppDbContext())
                {
                    cutoff = GetCutoff(db);
                    if (cutoff == null)
                        return;

                    int batch;
                    do
                    {
                        // oldest first, so an interrupted run leaves no gaps (the next one continues)
                        batch = db.Database.ExecuteSqlCommand(
                            "WITH old AS (SELECT TOP (@size) * FROM dbo.AuditLogs WHERE OccurredOn < @cutoff ORDER BY OccurredOn) DELETE FROM old",
                            new SqlParameter("@size", BatchSize), new SqlParameter("@cutoff", cutoff.Value));
                        deleted += batch;

                        if (batch == BatchSize)
                            await Task.Delay(100, token);
                    }
                    while (batch == BatchSize);
                }
            }
            catch (OperationCanceledException)
            {
                // the site is shutting down
            }
            catch (Exception ex)
            {
                Trace.TraceError("Old activity was not fully deleted: " + ex);
            }

            // the clean-up leaves its own trace (see AuditText.Note)
            if (deleted > 0)
                Audit.LogFor(CurrentUser.SystemId, CurrentUser.SystemName, AuditActions.Cleanup,
                    deleted.ToString(CultureInfo.InvariantCulture) + "|" + AppTime.ToLocal(cutoff.Value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }
}
