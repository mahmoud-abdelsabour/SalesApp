using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Dukkan.Services.Helpers
{
    /// <summary>What a product's barcode may look like, and the shop's own codes for products without a printed one.</summary>
    public static class BarcodeHelper
    {
        // the characters shop barcodes use; the scanner script in app.js expects at least 4 as well
        private static readonly Regex Allowed = new Regex(@"^[A-Za-z0-9 .\-_/+$%:]{4,50}\z");

        /// <summary>Without spaces around it and with Western digits, or null when nothing is left.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            return string.Concat(text.Trim().Select(c =>
                c >= '٠' && c <= '٩' ? (char)(c - '٠' + '0') :
                c >= '۰' && c <= '۹' ? (char)(c - '۰' + '0') : c));
        }

        public static bool IsValid(string barcode)
        {
            return Allowed.IsMatch(barcode);
        }

        /// <summary>
        /// The same code as another scanner may send it: 12 digits (UPC), or 13 with a zero in front (EAN).
        /// Null for every other code.
        /// </summary>
        public static string OtherForm(string barcode)
        {
            if (barcode == null || !barcode.All(char.IsAsciiDigit))
                return null;

            return barcode.Length == 12 ? "0" + barcode :
                barcode.Length == 13 && barcode[0] == '0' ? barcode.Substring(1) : null;
        }

        /// <summary>
        /// A new EAN-13 code starting with 200: numbers from 200 to 299 are set aside for shops' own use,
        /// so it can't be the code of a bought product.
        /// </summary>
        public static string NewStoreCode()
        {
            string digits = "200" + RandomNumberGenerator.GetInt32(1000000000).ToString("D9");
            return digits + CheckDigit(digits);
        }

        /// <summary>True when the last digit is the check digit of the ones before it.</summary>
        public static bool HasCheckDigit(string digits)
        {
            return digits[digits.Length - 1] - '0' == CheckDigit(digits.Substring(0, digits.Length - 1));
        }

        // the last digit, by which a scanner notices a misread; the digits count 3, 1, 3, 1... from the right
        private static int CheckDigit(string digits)
        {
            int sum = digits.Select((c, i) => (c - '0') * ((digits.Length - i) % 2 == 0 ? 1 : 3)).Sum();
            return (10 - sum % 10) % 10;
        }
    }
}
