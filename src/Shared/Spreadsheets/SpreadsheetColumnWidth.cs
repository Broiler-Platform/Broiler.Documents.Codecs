using System;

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
