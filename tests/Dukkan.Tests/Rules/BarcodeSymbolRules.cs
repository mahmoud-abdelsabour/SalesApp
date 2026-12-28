using Dukkan.Services.Helpers;
using Dukkan.Tests.Infrastructure;

namespace Dukkan.Tests.Rules;

/// <summary>The bars drawn for a barcode give the same code back when they are read.</summary>
public sealed class BarcodeSymbolRules
{
    [Theory]
    [InlineData("6221111000039", "EAN13", "6221111000039")]
    [InlineData("0012345678905", "EAN13", "0012345678905")]
    [InlineData("012345678905", "EAN13", "0012345678905")]     // 12 digits: the same bars as 13 with a zero in front
    [InlineData("96385074", "EAN8", "96385074")]
    [InlineData("6221111000037", "CODE128", "6221111000037")]  // a wrong last digit is kept, not corrected
    [InlineData("96385075", "CODE128", "96385075")]
    [InlineData("1234", "CODE128", "1234")]
    [InlineData("12345", "CODE128", "12345")]
    [InlineData("Ab-12/3.4", "CODE128", "Ab-12/3.4")]
    [InlineData("AB123456CD", "CODE128", "AB123456CD")]
    [InlineData("AB1234567", "CODE128", "AB1234567")]
    [InlineData("1234567AB", "CODE128", "1234567AB")]
    [InlineData("CODE 39-./+$%:_", "CODE128", "CODE 39-./+$%:_")]
    [InlineData("99999999999999999999999999999999999999999999999999", "CODE128", "99999999999999999999999999999999999999999999999999")]
    public void Bars_are_read_as_the_saved_code(string barcode, string kind, string read)
    {
        var symbol = BarcodeSymbol.For(barcode);
        Assert.Equal((kind, read), (symbol.Type, symbol.Text));
        Assert.Equal((kind, read), BarcodeScanner.Read(symbol.Widths));
    }

    [Fact]
    public void Any_code_is_read_back()
    {
        const string allowed = "ABCXYZabcxyz0123456789012345678901234567890123456789 .-_/+$%:";
        var random = new Random(28);
        for (int i = 0; i < 1500; i++)
        {
            string code = i % 3 == 0 ? BarcodeHelper.NewStoreCode()
                : BarcodeHelper.Clean("x" + new string(Enumerable.Range(0, random.Next(3, 25)).Select(_ => allowed[random.Next(allowed.Length)]).ToArray()).Trim())[(i % 3 - 1)..];
            if (!BarcodeHelper.IsValid(code) || code != code.Trim()) continue;
            var symbol = BarcodeSymbol.For(code);
            Assert.True((symbol.Type, symbol.Text) == BarcodeScanner.Read(symbol.Widths), $"{code} as {symbol.Type}: {BarcodeScanner.Read(symbol.Widths)}");
        }
    }

    [Fact]
    public void Long_numbers_are_drawn_in_pairs()
    {
        int Width(string code) => BarcodeSymbol.For(code).Widths.Sum(c => c - '0');
        Assert.Equal(95, Width("6221111000039"));
        Assert.Equal(67, Width("96385074"));
        Assert.Equal(11 * 7 + 13, Width("1234567890"));       // start, five pairs, check, stop: half as wide as letters
        Assert.Equal(11 * 12 + 13, Width("ABCDEFGHIJ"));
    }
}
