using Dukkan.Data.Entities;

namespace Dukkan.Services.Helpers
{
    public static class InvoiceStatusText
    {
        /// <summary>The status as shown to the user, in their language.</summary>
        public static string For(string status)
        {
            switch (status)
            {
                case InvoiceStatus.Confirmed: return Resources.Labels.StatusConfirmed;
                case InvoiceStatus.Cancelled: return Resources.Labels.StatusCancelled;
                case InvoiceStatus.Draft: return Resources.Labels.StatusDraft;
                default: return status;
            }
        }
    }
}
