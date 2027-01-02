using System;
using System.Globalization;

namespace Broiler.Documents.Xlsx;

/// <summary>
/// The sizes behind the paper numbers of an XLSX, in points and upright. They are the ones
/// LibreOffice 24.2 uses, and where it knows none, neither does this.
/// </summary>
internal static class XlsxPaper
{
    /// <summary>Half a millimetre: an A4 is 210 mm in one file, 21.001 cm in another and 11906 twips in a third.</summary>
    private const double Tolerance = 1.5;

    private const int Last = 90;

    public static (double Width, double Height)? Size(int number) => number switch
    {
        1 or 2 or 18 or 54 => Inches(8.5, 11), // Letter
        3 or 17 => Inches(11, 17), // Tabloid
        4 => Inches(17, 11), // Ledger
        5 => Inches(8.5, 14), // Legal
        6 => Inches(5.5, 8.5),
        7 => Inches(7.25, 10.5), // Executive
        8 or 67 => Millimetres(297, 420), // A3
        9 or 10 or 55 => Millimetres(210, 297), // A4
        11 or 61 => Millimetres(148, 210), // A5
        12 => Millimetres(257, 364), // B4, as JIS has it
        13 or 62 => Millimetres(182, 257), // B5, as JIS has it
        14 or 41 => Inches(8.5, 13), // Folio
        15 => Millimetres(215, 275),
        16 => Inches(10, 14),
        19 => Inches(3.875, 8.875), // Envelopes
        20 => Inches(4.125, 9.5),
        21 => Inches(4.5, 10.375),
        22 => Inches(4.75, 11),
        23 => Inches(5, 11.5),
        24 => Inches(17, 22),
        25 => Inches(22, 34),
        26 => Inches(34, 44),
        27 => Millimetres(110, 220), // DL
        28 => Millimetres(162, 229), // C5
        29 => Millimetres(324, 458),
        30 => Millimetres(229, 324), // C4
        31 => Millimetres(114, 162), // C6
        32 => Millimetres(114, 229),
        33 or 42 => Millimetres(250, 353), // B4
        34 => Millimetres(176, 250), // B5
        35 => Millimetres(176, 125),
        36 => Millimetres(110, 230),
        37 => Inches(3.875, 7.5),
        38 => Inches(3.625, 6.5),
        39 => Inches(14.875, 11), // Continuous paper
        40 => Inches(8.5, 12),
        43 or 69 => Millimetres(200, 148),
        44 => Inches(9, 11),
        45 => Inches(10, 11),
        46 => Inches(15, 11),
        47 => Millimetres(220, 220),
        50 or 56 => Inches(9.5, 12),
        51 => Inches(9.5, 15),
        52 => Inches(11.69, 18),
        53 => Millimetres(235, 322),
        57 => Millimetres(227, 356),
        58 => Millimetres(305, 487),
        59 => Inches(8.5, 12.69),
        60 => Millimetres(210, 330),
        63 or 68 => Millimetres(322, 445),
        64 => Millimetres(174, 235),
        65 => Millimetres(201, 276),
        66 => Millimetres(420, 594), // A2
        70 => Millimetres(105, 148), // A6
        75 => Inches(11, 8.5), // The same papers turned
        76 => Millimetres(420, 297),
        77 => Millimetres(297, 210),
        78 => Millimetres(210, 148),
        79 => Millimetres(364, 257),
        80 => Millimetres(257, 182),
        81 => Millimetres(148, 100),
        82 => Millimetres(148, 200),
        83 => Millimetres(148, 105),
        88 => Millimetres(128, 182),
        89 => Millimetres(182, 128),
        90 => Inches(12, 11),
        _ => null,
    };

    /// <summary>The number of an upright paper, or null for a size that has none.</summary>
    public static int? Number(double width, double height)
    {
        for (int number = 1; number <= Last; number++)
        {
            if (Size(number) is var (paperWidth, paperHeight) &&
                Math.Abs(paperWidth - width) <= Tolerance && Math.Abs(paperHeight - height) <= Tolerance)
                return number;
        }

        return null;
    }

    /// <summary>A length with its unit, such as <c>210mm</c>, in points, or null for none.</summary>
    public static double? Length(string? text)
    {
        if (text is not { Length: > 2 } ||
            !double.TryParse(text.AsSpan(0, text.Length - 2), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) || value <= 0)
            return null;

        return text[^2..] switch
        {
            "mm" => value / 25.4 * 72,
            "cm" => value / 2.54 * 72,
            "in" => value * 72,
            "pt" => value,
            "pc" or "pi" => value * 12,
            _ => null,
        };
    }

    private static (double, double) Millimetres(double width, double height) => (width / 25.4 * 72, height / 25.4 * 72);

    private static (double, double) Inches(double width, double height) => (width * 72, height * 72);
}
