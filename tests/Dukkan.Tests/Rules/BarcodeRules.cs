using Dukkan.Services.Helpers;

namespace Dukkan.Tests.Rules;

public sealed class BarcodeRules
{
    /// <summary>The shop's own codes have to be real EAN-13 codes, or a scanner refuses the printed label.</summary>
    [Fact]
    public void Own_codes_have_a_correct_last_digit()
    {
        for (int i = 0; i < 500; i++)
        {
            var code = BarcodeHelper.NewStoreCode();
            Assert.Matches("^200[0-9]{10}$", code);
            Assert.True(BarcodeHelper.IsValid(code));
            // from the right: every second digit counts three times, and the sum ends in 0
            Assert.Equal(0, code.Reverse().Select((c, n) => (c - '0') * (n % 2 == 0 ? 1 : 3)).Sum() % 10);
        }
    }

    [Theory]
    [InlineData(null, null), InlineData("   ", null), InlineData(" 123456 ", "123456"), InlineData("٠١٢٣٤٥٦٧٨٩", "0123456789"), InlineData("۰۹AB", "09AB")]
    public void Barcode_is_cleaned(string typed, string kept) => Assert.Equal(kept, BarcodeHelper.Clean(typed));

    [Theory]
    [InlineData("712345678904", "0712345678904"), InlineData("0712345678904", "712345678904"), InlineData("6221111000036", null), InlineData("00012345", null), InlineData("ABCDEFGHIJKL", null), InlineData(null, null)]
    public void American_codes_have_two_forms(string barcode, string other) => Assert.Equal(other, BarcodeHelper.OtherForm(barcode));

    [Theory]
    [InlineData("1234", true), InlineData("CODE 39-./+$%:_", true), InlineData("123", false), InlineData("12345\n", false), InlineData("<b>12345", false), InlineData("شاي1234", false)]
    public void Only_characters_a_scanner_sends_are_allowed(string barcode, bool valid) => Assert.Equal(valid, BarcodeHelper.IsValid(barcode));
}
