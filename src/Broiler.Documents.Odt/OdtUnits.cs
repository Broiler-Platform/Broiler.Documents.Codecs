using System;
using System.Globalization;
using Broiler.Documents.Packaging;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Odt;

/// <summary>
/// The value syntaxes ODF borrows from XSL-FO and CSS: lengths with a unit,
/// percentages, and <c>#rrggbb</c> colors.
/// </summary>
internal static class OdtUnits
{
    public const double MaxLengthPoints = OdfUnits.MaxLengthPoints;
    public const double PointsPerIndentLevel = 18.0;

    public static bool TryParseLength(string? value, out double points) =>
        OdfUnits.TryParseLength(value, out points);

    public static bool TryParsePercentage(string? value, out double multiplier) =>
        OdfUnits.TryParsePercentage(value, out multiplier);

    public static bool TryParseColor(string? value, out BColor color) =>
        OdfUnits.TryParseColor(value, out color);

    public static string FormatColor(BColor color) =>
        OdfUnits.FormatColor(color);

    /// <summary>
    /// Reads an ODF angle - a number with an optional <c>deg</c>, <c>grad</c> or
    /// <c>rad</c> unit - as degrees.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A bare number is tenths of a degree, and that is not a guess about the
    /// producer: ODF 1.2 typed <c>draw:angle</c> as an integer in tenths, ODF 1.3
    /// retyped it as an angle with a unit, and both spellings are in the wild
    /// because LibreOffice changed which it writes. Reading only the older one is
    /// how <c>draw:angle="30deg"</c> came back as no angle at all - a failed parse
    /// and an absent attribute reach the same branch, so the gradient drew the
    /// wrong way round and said nothing.
    /// </para>
    /// <para>
    /// The result is degrees in ODF's own frame, which is not the model's.
    /// Converting between the two belongs to the caller that knows what the angle
    /// is measuring; this only reads the number.
    /// </para>
    /// </remarks>
    public static bool TryParseAngle(string? value, out double degrees)
    {
        degrees = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string text = value.Trim();
        (string Suffix, double PerUnit)[] units =
        [
            ("deg", 1.0),
            ("grad", 0.9),
            ("rad", 180.0 / Math.PI),
        ];

        foreach ((string suffix, double perUnit) in units)
        {
            if (!text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!double.TryParse(
                    text[..^suffix.Length].Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double amount))
            {
                return false;
            }

            degrees = amount * perUnit;
            return double.IsFinite(degrees);
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double tenths))
            return false;

        degrees = tenths / 10.0;
        return double.IsFinite(degrees);
    }

    /// <summary>Writes an angle in degrees, with the unit ODF 1.3 asks for.</summary>
    public static string FormatAngle(double degrees) =>
        Round(degrees).ToString("0.##", CultureInfo.InvariantCulture) + "deg";

    /// <summary>Formats a length in points, with the trailing zeroes an ODF consumer does not need.</summary>
    public static string FormatPoints(double points) =>
        Round(points).ToString("0.####", CultureInfo.InvariantCulture) + "pt";

    /// <summary>
    /// Formats a length in points to the nine decimal places a read keeps, so it
    /// reads back as exactly the same length. A border's width is compared
    /// exactly: 0.002cm is 0.056692913pt, which four places wrote as 0.0567pt.
    /// </summary>
    public static string FormatExactPoints(double points) =>
        Math.Round(points, 9, MidpointRounding.AwayFromZero).ToString("0.#########", CultureInfo.InvariantCulture) + "pt";

    /// <summary>Formats a length in inches, which is how indents and frame extents read best.</summary>
    public static string FormatInches(double points) =>
        Math.Round(points / 72.0, 6, MidpointRounding.AwayFromZero).ToString("0.######", CultureInfo.InvariantCulture) + "in";

    public static string FormatPercentage(double multiplier) =>
        Round(multiplier * 100.0).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// Rounds away the last bits of a binary fraction, so a value that arrived as
    /// a float writes as <c>1.5</c> rather than <c>1.5000000596</c> and a package
    /// stays byte-for-byte reproducible.
    /// </summary>
    private static double Round(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
