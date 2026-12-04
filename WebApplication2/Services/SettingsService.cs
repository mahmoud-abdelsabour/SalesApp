using System;
using System.Globalization;
using System.Linq;
using WebApplication2.Helpers;
using WebApplication2.Models.Data;
using WebApplication2.Models.Entities;
using WebApplication2.Models.ViewModels;
using WebApplication2.Services.Common;

namespace WebApplication2.Services
{
    /// <summary>Reads and saves application settings kept in the AppSettings table.</summary>
    public class SettingsService
    {
        public const string LowStockKey = "LowStockThreshold";
        public const string ShowLowStockKey = "ShowLowStockAlerts";
        public const int DefaultLowStockThreshold = 10;
        public const int MaxLowStockThreshold = 100000;

        private readonly AppDbContext db;

        public SettingsService(AppDbContext db)
        {
            this.db = db;
        }

        /// <summary>Products with this much stock or less count as "low stock".</summary>
        public int GetLowStockThreshold()
        {
            var row = db.AppSettings.AsNoTracking().FirstOrDefault(s => s.Key == LowStockKey && !s.IsDeleted);

            int value;
            if (row != null && int.TryParse(row.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0)
                return value;

            return DefaultLowStockThreshold;
        }

        /// <summary>Whether the dashboard shows the low-stock alerts card (shown unless switched off).</summary>
        public bool GetShowLowStockAlerts()
        {
            var row = db.AppSettings.AsNoTracking().FirstOrDefault(s => s.Key == ShowLowStockKey && !s.IsDeleted);

            bool value;
            return row == null || !bool.TryParse(row.Value, out value) || value;
        }

        /// <summary>Current value of every option, for the Settings page.</summary>
        public SettingsViewModel GetAll()
        {
            return new SettingsViewModel
            {
                LowStockThreshold = GetLowStockThreshold(),
                ShowLowStockAlerts = GetShowLowStockAlerts()
            };
        }

        /// <summary>Validates and saves every option on the Settings page.</summary>
        public ServiceResult Save(SettingsViewModel model)
        {
            var result = SetLowStockThreshold(model.LowStockThreshold);
            if (!result.Success)
                return result;

            SetValue(ShowLowStockKey, model.ShowLowStockAlerts.ToString());

            return ServiceResult.Ok(LanguageHelper.T("Settings saved.", "تم حفظ الإعدادات."));
        }

        public ServiceResult SetLowStockThreshold(int? threshold)
        {
            if (!threshold.HasValue || threshold < 0 || threshold > MaxLowStockThreshold)
                return ServiceResult.Fail(LanguageHelper.T(
                    "Enter a whole number from 0 to " + MaxLowStockThreshold + ".",
                    "أدخل رقماً صحيحاً من 0 إلى " + MaxLowStockThreshold + "."), "LowStockThreshold");

            var text = threshold.Value.ToString(CultureInfo.InvariantCulture);
            SetValue(LowStockKey, text);

            return ServiceResult.Ok(LanguageHelper.T(
                "Low-stock level saved: " + text + " units or fewer.",
                "تم حفظ حد المخزون المنخفض: " + text + " وحدة أو أقل."));
        }

        private void SetValue(string key, string value)
        {
            var row = db.AppSettings.FirstOrDefault(s => s.Key == key && !s.IsDeleted);
            if (row == null)
                db.AppSettings.Add(new AppSetting { Key = key, Value = value });
            else
                row.Value = value;
            db.SaveChanges();
        }
    }
}
