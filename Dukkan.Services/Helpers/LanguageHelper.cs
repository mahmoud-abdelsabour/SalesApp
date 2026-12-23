using System;
using System.Globalization;
using System.Threading;
using Dukkan.Data;

namespace Dukkan.Services.Helpers
{
    public static class LanguageHelper
    {
        private const string CookieName = "lang";

        public static void SetLanguage(string lang)
        {
            AppHost.Request.SetCookie(CookieName, lang, DateTime.Now.AddYears(1));
        }

        public static string GetLanguage()
        {
            return AppHost.Request?.GetCookie(CookieName) ?? "en";
        }

        public static bool IsArabic()
        {
            return GetLanguage() == "ar";
        }

        /// <summary>Picks the English or Arabic text for the current language.</summary>
        public static string T(string en, string ar)
        {
            return IsArabic() ? ar : en;
        }

        public static void ApplyLanguage()
        {
            var lang = GetLanguage();
            var culture = new CultureInfo(lang == "ar" ? "ar-EG" : "en-US");
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
        }
    }
}