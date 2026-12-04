using System;
using System.Web;

namespace WebApplication2.Security
{
    /// <summary>Who is making the current change, for the CreatedBy / ModifiedBy / DeletedBy stamps.</summary>
    public static class CurrentUser
    {
        /// <summary>Stands in when no signed-in person is behind a change (seeding, sign-in itself).</summary>
        public static readonly Guid SystemId = new Guid("00000000-0000-0000-0000-000000000001");

        private const string ItemKey = "CurrentUserId";

        public static Guid Id
        {
            get
            {
                var context = HttpContext.Current;
                return context != null && context.Items[ItemKey] is Guid ? (Guid)context.Items[ItemKey] : SystemId;
            }
        }

        /// <summary>Remembers the signed-in user for the rest of this request.</summary>
        public static void Set(Guid userId)
        {
            if (HttpContext.Current != null)
                HttpContext.Current.Items[ItemKey] = userId;
        }
    }
}
