using System;
using System.Diagnostics;
using System.Web;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Security;

namespace WebApplication2.Auditing
{
    /// <summary>
    /// Records events that change no data (sign-ins, refused access, exports, printing).
    /// Changes to records need no call: they are captured when saved (see AuditTrail).
    /// </summary>
    public static class Audit
    {
        private const string RequestKey = "AuditRequestId";

        /// <summary>
        /// Writes one event for the current user, or for the given one (sign-in and sign-out happen
        /// outside a signed-in request). A failure is traced and never breaks what the user is doing.
        /// </summary>
        public static void Log(string action, string label = null, string entityType = null, Guid? entityId = null)
        {
            Write(action, CurrentUser.Id, CurrentUser.Name, label, entityType, entityId);
        }

        public static void LogFor(Guid? userId, string userName, string action, string label = null)
        {
            Write(action, userId, userName, label, null, null);
        }

        private static void Write(string action, Guid? userId, string userName, string label, string entityType, Guid? entityId)
        {
            try
            {
                var entry = New(action);
                entry.UserId = userId;
                entry.UserName = Cut(userName, AuditLog.NameLength);
                entry.Label = Cut(label, AuditLog.LabelLength);
                entry.EntityType = entityType;
                entry.EntityId = entityId;

                // its own context: this must not save (or fail with) the request's pending changes
                using (var db = new AppDbContext())
                    db.WriteEvent(entry);
            }
            catch (Exception ex)
            {
                Trace.TraceError("Audit event '" + action + "' was not recorded: " + ex);
            }
        }

        /// <summary>A new row stamped with the time and where the request came from.</summary>
        internal static AuditLog New(string action)
        {
            var entry = new AuditLog { Action = action, OccurredOn = Helpers.AppTime.UtcNow, RequestId = RequestId() };

            var context = HttpContext.Current;   // none when seeding from Visual Studio
            if (context != null)
            {
                entry.IpAddress = Cut(context.Request.UserHostAddress, AuditLog.IpLength);
                entry.Browser = Cut(context.Request.UserAgent, AuditLog.BrowserLength);
                entry.Url = Cut(context.Request.RawUrl, AuditLog.UrlLength);
            }

            return entry;
        }

        internal static string Cut(string text, int length)
        {
            return text == null || text.Length <= length ? text : text.Substring(0, length);
        }

        private static Guid RequestId()
        {
            var context = HttpContext.Current;
            if (context == null)
                return Guid.NewGuid();

            if (!(context.Items[RequestKey] is Guid))
                context.Items[RequestKey] = Guid.NewGuid();

            return (Guid)context.Items[RequestKey];
        }
    }
}
