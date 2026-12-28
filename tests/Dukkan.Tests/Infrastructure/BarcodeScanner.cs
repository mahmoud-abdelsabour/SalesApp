using ZXing;
using ZXing.Common;

namespace Dukkan.Tests.Infrastructure;

/// <summary>Reads a picture of a barcode with a library the app doesn't use, in the place of a real scanner.</summary>
public static class BarcodeScanner
{
    /// <summary>The kind and text of the barcode in a grey picture (one byte per dot), or null.</summary>
    public static (string Kind, string Text)? Read(byte[] grey, int width, int height)
    {
        var reader = new BarcodeReaderGeneric
        {
            Options = new DecodingOptions { TryHarder = true, PossibleFormats = [BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.CODE_128] }
        };
        var found = reader.Decode(grey, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
        return found == null ? null : (found.BarcodeFormat.ToString().Replace("_", ""), found.Text);
    }

    /// <summary>The same for a list of bar widths, drawn three dots to the thinnest bar.</summary>
    public static (string Kind, string Text)? Read(string widths)
    {
        var line = new List<byte>(Enumerable.Repeat((byte)255, 33));
        for (int i = 0; i < widths.Length; i++)
            line.AddRange(Enumerable.Repeat((byte)(i % 2 == 0 ? 0 : 255), 3 * (widths[i] - '0')));
        line.AddRange(Enumerable.Repeat((byte)255, 33));
        return Read(Enumerable.Repeat(line, 40).SelectMany(l => l).ToArray(), line.Count, 40);
    }
}
