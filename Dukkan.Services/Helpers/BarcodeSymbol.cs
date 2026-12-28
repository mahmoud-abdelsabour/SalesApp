using System.Linq;
using System.Text;

namespace Dukkan.Services.Helpers
{
    /// <summary>
    /// The bars of a barcode. Codes with a right check digit are drawn as the EAN bars found on bought products
    /// (13 or 8 digits; 12 are the same bars as 13 with a zero in front), every other code as Code 128.
    /// Nothing is corrected or added: a scanner reads back the code as it was saved.
    /// </summary>
    public sealed class BarcodeSymbol
    {
        public const string Ean13 = "EAN13", Ean8 = "EAN8", Code128 = "CODE128";

        public string Type { get; private set; }

        /// <summary>The code to write under the bars.</summary>
        public string Text { get; private set; }

        /// <summary>The widths of bar, space, bar, space... in units of the thinnest bar.</summary>
        public string Widths { get; private set; }

        public static BarcodeSymbol For(string barcode)
        {
            string digits = barcode.Length == 12 ? "0" + barcode : barcode;
            if ((digits.Length == 13 || digits.Length == 8) && barcode.All(char.IsAsciiDigit) && BarcodeHelper.HasCheckDigit(digits))
                return new BarcodeSymbol { Type = digits.Length == 13 ? Ean13 : Ean8, Text = digits, Widths = EanWidths(digits) };

            return new BarcodeSymbol { Type = Code128, Text = barcode, Widths = Code128Widths(barcode) };
        }

        // ---------- EAN ----------

        private static readonly string[] EanDigits = { "3211", "2221", "2122", "1411", "1132", "1231", "1114", "1312", "1213", "3112" };

        // The first of 13 digits has no bars of its own: it shows in which of the next six are drawn mirrored (G)
        private static readonly string[] FirstDigit = { "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL" };

        private static string EanWidths(string digits)
        {
            bool long13 = digits.Length == 13;
            string mirrored = long13 ? FirstDigit[digits[0] - '0'] : "LLLL";
            string drawn = long13 ? digits.Substring(1) : digits;
            int half = drawn.Length / 2;

            var widths = new StringBuilder("111");
            for (int i = 0; i < half; i++)
            {
                string digit = EanDigits[drawn[i] - '0'];
                widths.Append(mirrored[i] == 'G' ? new string(digit.Reverse().ToArray()) : digit);
            }
            widths.Append("11111");
            for (int i = half; i < drawn.Length; i++)
                widths.Append(EanDigits[drawn[i] - '0']);
            return widths.Append("111").ToString();
        }

        // ---------- Code 128 ----------

        private const int SwitchToC = 99, SwitchToB = 100, StartB = 104, StartC = 105, Stop = 106;

        // Set B is letters, digits and signs; set C is pairs of digits, which makes long numbers half as wide
        private static string Code128Widths(string text)
        {
            var symbols = new System.Collections.Generic.List<int>();
            bool pairs = false;
            int i = 0;
            while (i < text.Length)
            {
                int digits = text.Skip(i).TakeWhile(char.IsAsciiDigit).Count();
                bool worthIt = digits >= 6 || digits >= 4 && (i == 0 || i + digits == text.Length);
                if (!pairs && worthIt && digits % 2 == 0)
                {
                    symbols.Add(i == 0 ? StartC : SwitchToC);
                    pairs = true;
                }
                else if (pairs && digits < 2)
                {
                    symbols.Add(SwitchToB);
                    pairs = false;
                }
                else if (i == 0 && symbols.Count == 0)
                    symbols.Add(StartB);

                if (pairs)
                {
                    symbols.Add((text[i] - '0') * 10 + text[i + 1] - '0');
                    i += 2;
                }
                else
                    symbols.Add(text[i++] - ' ');
            }

            symbols.Add((symbols[0] + symbols.Skip(1).Select((symbol, place) => symbol * (place + 1)).Sum()) % 103);
            symbols.Add(Stop);
            return string.Concat(symbols.Select(symbol => Code128Symbols[symbol]));
        }

        private static readonly string[] Code128Symbols = (
            "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 " +
            "223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 " +
            "112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 " +
            "311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 " +
            "122411 142112 142211 241211 221114 413111 241112 134111 111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 " +
            "214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112").Split(' ');
    }
}
