namespace WebApplication2.Models.Entities
{
    /// <summary>Invoice status values as stored in the database.</summary>
    public static class InvoiceStatus
    {
        public const string Draft = "Draft";
        public const string Confirmed = "Confirmed";
        public const string Cancelled = "Cancelled";

        /// <summary>The status as shown to the user, in their language.</summary>
        public static string Text(string status)
        {
            switch (status)
            {
                case Confirmed: return Resources.Labels.StatusConfirmed;
                case Cancelled: return Resources.Labels.StatusCancelled;
                case Draft: return Resources.Labels.StatusDraft;
                default: return status;
            }
        }
    }
}
