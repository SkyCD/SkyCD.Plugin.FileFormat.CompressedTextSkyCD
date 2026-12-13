using System;
using System.Globalization;
using SkyCD.Text.Formatting;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Models;

internal static class LegacyScdSize
{
    public static bool TryParse(string text, out long bytes) =>
        ByteSizeParser.TryParseExactBytes(text, out bytes);

    public static string Format(long bytes)
    {
        // Convert2 used bits internally, inclusive unit boundaries, and a ten-character number field.
        if (bytes == 0) return "0          Bits ";
        var (divisor, unit) = bytes switch
        {
            <= 1024 => (1m, " Bytes"),
            <= 1024L * 1024 => (1024m, " KB   "),
            <= 1024L * 1024 * 1024 => (1024m * 1024, " MB   "),
            <= 1024L * 1024 * 1024 * 1024 => (1024m * 1024 * 1024, " GB   "),
            _ => (1024m * 1024 * 1024 * 1024, " TB   ")
        };
        var number = decimal.Round(bytes / divisor, 10).ToString("0.##########", CultureInfo.InvariantCulture);
        return (number.Length > 10 ? number[..10] : number.PadRight(10)) + unit;
    }
}
