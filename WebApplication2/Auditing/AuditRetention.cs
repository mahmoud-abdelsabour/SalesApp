using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Hosting;
using WebApplication2.Models.Data;
using WebApplication2.Security;
using WebApplication2.Services;

namespace WebApplication2.Auditing
{
    /// <summary>
    /// Deletes activity older than the limit chosen in Settings (no limit: nothing is ever deleted).
    /// There is no scheduled job: the first action recorded each day starts it. It runs after that
    /// action is saved, in the background, so nobody waits for it and it can't make a sale fail.
    /// </summary>
    public static class AuditRetention
    {
        // small enough not to lock the whole table while people are working
        private const int BatchSize = 2000;

        private static int lastDay;   // the day (Egypt time) of the last check

        /// <summary>Called for every recorded action; only the day's first one goes further.</summary>
        internal static void Check()
        {
            int today = (int)(Helpers.AppTime.Now.Date.Ticks / TimeSpan.TicksPerDay);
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
                    cutoff = new SettingsService(db).GetActivityCutoff();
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
                    deleted.ToString(CultureInfo.InvariantCulture) + "|" + Helpers.AppTime.ToLocal(cutoff.Value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }
}
