using System;

namespace Dukkan.Data.Security
{
    /// <summary>Who is making the current change, for the CreatedBy / ModifiedBy / DeletedBy stamps.</summary>
    public static class CurrentUser
    {
        /// <summary>Stands in when no signed-in person is behind a change (seeding, sign-in itself).</summary>
        public static readonly Guid SystemId = new Guid("00000000-0000-0000-0000-000000000001");

        public const string SystemName = "System";

        private const string ItemKey = "CurrentUserId";
        private const string NameKey = "CurrentUserName";

        public static Guid Id
        {
            get
            {
                var request = AppHost.Request;
                return request != null && request[ItemKey] is Guid ? (Guid)request[ItemKey] : SystemId;
            }
        }

        /// <summary>The username behind <see cref="Id"/>.</summary>
        public static string Name
        {
            get
            {
                var request = AppHost.Request;
                return (request == null ? null : request[NameKey] as string) ?? SystemName;
            }
        }

        /// <summary>Remembers the signed-in user for the rest of this request.</summary>
        public static void Set(Guid userId, string userName)
        {
            var request = AppHost.Request;
            if (request != null)
            {
                request[ItemKey] = userId;
                request[NameKey] = userName;
            }
        }
    }
}
