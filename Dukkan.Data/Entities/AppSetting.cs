using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dukkan.Data.Entities
{
    /// <summary>A named application setting (e.g. the low-stock threshold) stored in the database.</summary>
    [Table("AppSettings")]
    public class AppSetting : BaseModel
    {
        // the values of Key
        public const string LowStockKey = "LowStockThreshold";
        public const string ShowLowStockKey = "ShowLowStockAlerts";
        public const string OpensAtKey = "ShopOpensAt";
        public const string ClosesAtKey = "ShopClosesAt";
        public const string RequireShiftKey = "RequireShift";
        public const string ActivityMonthsKey = "ActivityMonths";

        public const int DefaultLowStockThreshold = 10;

        [Required]
        [MaxLength(100)]
        public string Key { get; set; }

        [MaxLength(500)]
        public string Value { get; set; }
    }
}
