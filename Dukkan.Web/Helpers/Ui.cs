using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using Dukkan.Services.Helpers;
using Microsoft.AspNetCore.Html;

namespace Dukkan.Web.Helpers
{
    /// <summary>Small markup helpers for the "Dukkan" design (money, icons, illustrations).</summary>
    public static class Ui
    {
        /// <summary>The folder of the public files (wwwroot), set when the site starts.</summary>
        public static string FilesFolder { get; set; }

        private static readonly ConcurrentDictionary<string, string> Illustrations = new ConcurrentDictionary<string, string>();

        /// <summary>Formats an amount with 2 decimals (always Latin digits, like the rest of the app).</summary>
        public static string Amount(decimal value)
        {
            return value.ToString("N2", CultureInfo.InvariantCulture);
        }

        /// <summary>EGP amount as the design's money markup; the currency goes after the number in Arabic.</summary>
        public static HtmlString Money(decimal value, string cssClass = "money")
        {
            string amt = "<span class=\"amt\">" + Amount(value) + "</span>";
            string cur = "<span class=\"cur\">" + (LanguageHelper.IsArabic() ? "ج.م" : "EGP") + "</span>";
            return new HtmlString("<span class=\"" + cssClass + "\">" + (LanguageHelper.IsArabic() ? amt + cur : cur + amt) + "</span>");
        }

        /// <summary>
        /// Dukkan logo: a signage-yellow tile with a scalloped shop awning over a doorway shaped like the letter D
        /// (the hibiscus dot is the door knob). Inline SVG so print and theme styles can recolour it.
        /// </summary>
        public static HtmlString Logo(string extraClass = null)
        {
            return new HtmlString(
                "<span class=\"brand-logo" + (extraClass != null ? " " + extraClass : "") + "\" aria-hidden=\"true\">" +
                "<svg viewBox=\"0 0 48 48\" xmlns=\"http://www.w3.org/2000/svg\">" +
                "<rect class=\"lg-tile\" width=\"48\" height=\"48\" rx=\"12\"/>" +
                "<path class=\"lg-ink\" d=\"M9 13a3 3 0 0 1 3-3h24a3 3 0 0 1 3 3v4a3.75 3.75 0 0 1-7.5 0a3.75 3.75 0 0 1-7.5 0a3.75 3.75 0 0 1-7.5 0a3.75 3.75 0 0 1-7.5 0z\"/>" +
                "<path class=\"lg-ink\" d=\"M17 22h5.5a8.5 8.5 0 0 1 0 17H17z\"/>" +
                "<path class=\"lg-cut\" d=\"M21 26h1.5a4.5 4.5 0 0 1 0 9H21z\"/>" +
                "<circle class=\"lg-knob\" cx=\"24.6\" cy=\"30.5\" r=\"1.6\"/>" +
                "</svg></span>");
        }

        /// <summary>Product name; the current language comes first and the other one is the accent.</summary>
        public static HtmlString BrandName()
        {
            return new HtmlString(LanguageHelper.IsArabic()
                ? "<span class=\"brand-name\">دكان <b>Dukkan</b></span>"
                : "<span class=\"brand-name\">Dukkan <b>دكان</b></span>");
        }

        /// <summary>Phosphor duotone icon.</summary>
        public static HtmlString Icon(string name, string extraClass = null)
        {
            return new HtmlString("<i class=\"ph-duotone ph-" + name + (extraClass != null ? " " + extraClass : "") + "\" aria-hidden=\"true\"></i>");
        }

        /// <summary>Inline SVG illustration from Content/vts/illustrations (inline so it takes its colours from the CSS).</summary>
        public static HtmlString Illustration(string name)
        {
            string svg = Illustrations.GetOrAdd(name, n =>
            {
                string path = Path.Combine(FilesFolder, "Content", "vts", "illustrations", n + ".svg");
                return File.Exists(path) ? File.ReadAllText(path) : "";
            });
            return new HtmlString(svg);
        }
    }
}
