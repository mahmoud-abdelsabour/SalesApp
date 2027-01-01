namespace Dukkan.Services.Models
{
    /// <summary>
    /// Everything on the Settings page. To add an option: add a property here, read/save it in
    /// SettingsService, and add its field to Views/Settings/Index.cshtml.
    /// </summary>
    public class SettingsViewModel
    {
        /// <summary>Products with this much stock or less are "low stock" (dashboard alert, inventory report).</summary>
        public int? LowStockThreshold { get; set; }

        /// <summary>Show the low-stock alerts card on the home dashboard.</summary>
        public bool ShowLowStockAlerts { get; set; }

        /// <summary>Nobody sells without opening their shift first.</summary>
        public bool RequireShift { get; set; }

        /// <summary>The shop's working hours (0 to 23; a closing hour of 0 is midnight). Activity outside them is flagged.</summary>
        public int? OpensAt { get; set; }
        public int? ClosesAt { get; set; }

        /// <summary>Activity older than this many months is deleted; empty keeps everything.</summary>
        public int? ActivityMonths { get; set; }
    }
}
