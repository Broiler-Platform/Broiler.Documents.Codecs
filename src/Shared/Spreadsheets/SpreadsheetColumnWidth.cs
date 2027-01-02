using System;
using System.Collections.Generic;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// Shared character-unit ↔ typographic-point column width conversions for Open XML (.xlsx) and BIFF8 (.xls).
/// </summary>
internal static class SpreadsheetColumnWidth
{
    public const double DefaultMaximumDigitWidth = 7.0;
    public const double PointsPerPixel = 0.75;
    public const double UnitsPerCharacter = 256.0;
    private const double CellPaddingPixels = 5.0;

    // How wide a digit is, as a share of the font's size. Most fonts are close to Calibri.
    private const double DigitShare = 0.507;

    private static readonly Dictionary<string, double> DigitShares = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Arial"] = 0.556,
        ["Arial CE"] = 0.556,
        ["Arial Cyr"] = 0.556,
        ["Arial Unicode MS"] = 0.556,
        ["Century Gothic"] = 0.554,
        ["Courier New"] = 0.6,
        ["Helvetica"] = 0.556,
        ["Liberation Mono"] = 0.6,
        ["Liberation Sans"] = 0.556,
        ["Times New Roman"] = 0.48, // It is 0.5, but Excel has 6 pixels for it at 10 points, and not 7.
        ["Verdana"] = 0.636,
        ["Yu Gothic"] = 0.556,
        ["游ゴシック"] = 0.556,
    };

    /// <summary>
    /// The widest digit of a workbook's standard font, in whole pixels at 96 dots per inch. Excel
    /// counts the width of its columns in it.
    /// </summary>
    /// <remarks>
    /// The widths in a file of Excel's are whole pixels divided by this number, and so give it away:
    /// 7 with Calibri 11 and Arial 10, 8 with Arial 11, 6 with Times New Roman 10.
    /// </remarks>
    public static double DigitWidth(string? family, double? size)
    {
        if (size is not > 0)
            return DefaultMaximumDigitWidth;

        double share = family is not null && DigitShares.TryGetValue(family, out double known) ? known : DigitShare;
        return Math.Clamp(Math.Round(share * size.Value * 96 / 72), 1, 255);
    }

    /// <summary>The width in points of a column that states none, where its sheet states none either.</summary>
    /// <remarks>
    /// Excel makes room for <paramref name="characters"/> digits and the padding, and rounds up to a
    /// multiple of 8 pixels: 64 with a digit of 7, and 80 where the sheet counts 10 digits, as
    /// German versions do.
    /// </remarks>
    public static double Default(double digitWidth = DefaultMaximumDigitWidth, int characters = 8) =>
        Math.Ceiling((characters * digitWidth + CellPaddingPixels) / 8) * 8 * PointsPerPixel;

    public static double ToPoints(double widthCharacters, double digitWidth = DefaultMaximumDigitWidth) =>
        Math.Truncate(Math.Clamp(widthCharacters, 0, 255) * digitWidth +
            Math.Truncate(128.0 / digitWidth) * digitWidth / UnitsPerCharacter) * PointsPerPixel;

    public static double ToOoxmlWidth(double points, double digitWidth = DefaultMaximumDigitWidth) =>
        Math.Truncate(Math.Clamp(Math.Round(points / PointsPerPixel) / digitWidth, 0, 255)
            * UnitsPerCharacter) / UnitsPerCharacter;

    public static double ToBiffUnits(double points, double digitWidth = DefaultMaximumDigitWidth)
    {
        if (points == 0)
            return 0;
        return Math.Round(Math.Round(points / PointsPerPixel) / digitWidth * UnitsPerCharacter);
    }
}
