using System;
using System.Collections.Generic;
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
        public const string OpensAtKey = "ShopOpensAt";
        public const string ClosesAtKey = "ShopClosesAt";
        public const string ActivityMonthsKey = "ActivityMonths";
        public const int MinActivityMonths = 3;
        public const int MaxActivityMonths = 120;
        public const int DefaultOpeningHour = 8;
        public const int DefaultClosingHour = 0;   // midnight
        public const int DefaultLowStockThreshold = 10;
        public const int MaxLowStockThreshold = 100000;

        private readonly AppDbContext db;
        private readonly Dictionary<string, string> hours = new Dictionary<string, string>();   // read once per request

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

        /// <summary>The hour the shop opens (0 to 23).</summary>
        public int GetOpeningHour()
        {
            return GetHour(OpensAtKey, DefaultOpeningHour);
        }

        /// <summary>The hour the shop closes (0 to 23; 0 is midnight).</summary>
        public int GetClosingHour()
        {
            return GetHour(ClosesAtKey, DefaultClosingHour);
        }

        /// <summary>
        /// Is the shop open during this hour? Closing may be after midnight (opens 10, closes 2);
        /// the same hour twice means open all day.
        /// </summary>
        public bool IsOpen(int hour)
        {
            int opens = GetOpeningHour(), closes = GetClosingHour();
            if (opens == closes) return true;
            return opens < closes ? hour >= opens && hour < closes : hour >= opens || hour < closes;
        }

        public static string HourText(int hour)
        {
            return hour.ToString("00", CultureInfo.InvariantCulture) + ":00";
        }

        // stored as "08:00", so it reads well in the activity log too
        private int GetHour(string key, int fallback)
        {
            string text;
            if (!hours.TryGetValue(key, out text))
                hours[key] = text = db.AppSettings.AsNoTracking().Where(s => s.Key == key && !s.IsDeleted).Select(s => s.Value).FirstOrDefault();

            int value;
            return text != null && int.TryParse(text.Split(':')[0], NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= 23 ? value : fallback;
        }

        /// <summary>How many months of activity are kept, or null for all of it.</summary>
        public int? GetActivityMonths()
        {
            return Months(ActivityRow());
        }

        /// <summary>
        /// Activity before this moment (UTC) may be deleted; null when nothing may. A new limit counts
        /// from the next day, so a mistyped one can still be corrected.
        /// </summary>
        public DateTime? GetActivityCutoff()
        {
            var row = ActivityRow();
            int? months = Months(row);
            if (!months.HasValue || AppTime.ToLocal(row.ModifiedOn ?? row.CreatedOn).Date >= AppTime.Now.Date)
                return null;

            return AppTime.ToUtc(AppTime.Now.Date.AddMonths(-months.Value));
        }

        private AppSetting ActivityRow()
        {
            return db.AppSettings.AsNoTracking().FirstOrDefault(s => s.Key == ActivityMonthsKey && !s.IsDeleted);
        }

        // anything out of range counts as "keep everything": never delete on a damaged value
        private static int? Months(AppSetting row)
        {
            int value;
            return row != null && int.TryParse(row.Value, NumberStyles.None, CultureInfo.InvariantCulture, out value) && IsMonths(value) ? value : (int?)null;
        }

        private static bool IsMonths(int value)
        {
            return value >= MinActivityMonths && value <= MaxActivityMonths;
        }

        /// <summary>Current value of every option, for the Settings page.</summary>
        public SettingsViewModel GetAll()
        {
            return new SettingsViewModel
            {
                LowStockThreshold = GetLowStockThreshold(),
                ShowLowStockAlerts = GetShowLowStockAlerts(),
                OpensAt = GetOpeningHour(),
                ClosesAt = GetClosingHour(),
                ActivityMonths = GetActivityMonths()
            };
        }

        /// <summary>Validates and saves every option on the Settings page.</summary>
        public ServiceResult Save(SettingsViewModel model)
        {
            if (!IsHour(model.OpensAt))
                return ServiceResult.Fail(LanguageHelper.T("Choose the opening hour.", "اختر ساعة الفتح."), "OpensAt");
            if (!IsHour(model.ClosesAt))
                return ServiceResult.Fail(LanguageHelper.T("Choose the closing hour.", "اختر ساعة الإغلاق."), "ClosesAt");

            if (model.ActivityMonths.HasValue && !IsMonths(model.ActivityMonths.Value))
                return ServiceResult.Fail(LanguageHelper.T(
                    "Enter " + MinActivityMonths + " to " + MaxActivityMonths + " months, or leave it empty.",
                    "أدخل من " + MinActivityMonths + " إلى " + MaxActivityMonths + " شهراً، أو اتركه فارغاً."), "ActivityMonths");

            var result = SetLowStockThreshold(model.LowStockThreshold);
            if (!result.Success)
                return result;

            SetValue(ShowLowStockKey, model.ShowLowStockAlerts.ToString());
            SetValue(OpensAtKey, HourText(model.OpensAt.Value));
            SetValue(ClosesAtKey, HourText(model.ClosesAt.Value));
            if (model.ActivityMonths != GetActivityMonths())
                SetValue(ActivityMonthsKey, (model.ActivityMonths ?? 0).ToString(CultureInfo.InvariantCulture));   // 0: keep everything
            hours.Clear();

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

        private static bool IsHour(int? hour)
        {
            return hour >= 0 && hour <= 23;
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
