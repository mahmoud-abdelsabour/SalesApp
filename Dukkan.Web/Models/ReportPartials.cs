using System;
using Dukkan.Services.Models;
using Microsoft.AspNetCore.Routing;

namespace Dukkan.Web.Models
{
    /// <summary>Date-range filter used by the overview and every report page.</summary>
    public class ReportRangeModel
    {
        /// <summary>The controller the filter submits to (Reports unless said otherwise).</summary>
        public string Controller { get; set; } = "Reports";

        /// <summary>The line under the dates; the sales reports' own note when empty.</summary>
        public string Note { get; set; }

        public string Action { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }

        /// <summary>Extra values the filter form keeps when it is submitted (e.g. granularity).</summary>
        public RouteValueDictionary Extra { get; set; }

        /// <summary>Quick buttons for month / year based ranges instead of day based ones.</summary>
        public bool PeriodChips { get; set; }
    }

    public class ReportPagerModel
    {
        public string Action { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public TableReport Table { get; set; }

        /// <summary>Route values for pages that aren't date based (From/To are then ignored).</summary>
        public RouteValueDictionary Route { get; set; }
    }
}
