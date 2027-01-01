namespace Dukkan.Data.Auditing
{
    /// <summary>The values of AuditLog.Action.</summary>
    public static class AuditActions
    {
        // changes to records (captured automatically when saving)
        public const string Create = "Create";
        public const string Update = "Update";
        public const string Delete = "Delete";
        public const string Restore = "Restore";
        public const string Cancel = "Cancel";
        public const string Activate = "Activate";
        public const string Deactivate = "Deactivate";
        public const string Close = "Close";   // a shift

        // events (recorded with Audit.Log)
        public const string Login = "Login";
        public const string LoginFailed = "LoginFailed";
        public const string LoginBlocked = "LoginBlocked";
        public const string SessionTakeOver = "SessionTakeOver";
        public const string Logout = "Logout";
        public const string AccessDenied = "AccessDenied";
        public const string ExportExcel = "ExportExcel";
        public const string ExportPdf = "ExportPdf";
        public const string Print = "Print";
        public const string Cleanup = "Cleanup";   // old activity deleted (see AuditRetention)
    }
}
