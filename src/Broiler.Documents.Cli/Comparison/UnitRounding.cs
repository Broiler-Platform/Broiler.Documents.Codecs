using System;

namespace Broiler.Documents.Cli.Comparison;

/// <summary>
/// The largest error that rounding to a format's own units can cause, per measure.
/// </summary>
/// <remarks>
/// <para>
/// A document that changes format has its measurements rounded to the units of the
/// new one: a spacing of 10.006 points is 10 in a DOCX, which counts in twentieths
/// of a point. Nothing was lost that the format could have held, and reported as a
/// difference it hides the ones that are losses. <c>--allow-rounding</c> accepts
/// exactly this much and no more.
/// </para>
/// <para>
/// Each value is half the format's step, which is as far as rounding to the nearest
/// one moves a value. Three are a whole step, because the writer cannot do better: RTF
/// states a cell by its right edge, so a width is the difference of two rounded
/// edges, DOCX draws no line thinner than one eighth of a point, and the time of a
/// tracked change loses its seconds in RTF and DOC.
/// </para>
/// <para>
/// <see cref="FontSize"/> also holds for how far text is raised or lowered, which the
/// formats that count font sizes in half points count in half points too.
/// </para>
/// </remarks>
public sealed record UnitRounding(
    double Length,
    double FontSize,
    double LineSpacing,
    double BorderWidth,
    double ColumnWidth,
    TimeSpan RevisionTime = default)
{
    private const double HalfTwip = 1 / 40.0;
    private const double QuarterPoint = 1 / 4.0;
    private const double Half240thOfALine = 1 / 480.0;
    private const double HalfPixel = 0.75 / 2;

    /// <summary>A comparison that allows no rounding.</summary>
    public static UnitRounding None { get; } = new(0, 0, 0, 0, 0) { EffectiveValues = false };

    /// <summary>A format that states measurements as decimals.</summary>
    public static UnitRounding Decimals { get; } = new(0, 0, 0, 0, 0);

    /// <summary>
    /// Compare what a document comes to where formats state it in different ways.
    /// </summary>
    /// <remarks>
    /// An indent is compared in points and a list item by its nesting, not by the level
    /// of the indent. No format states that level, so every reader works it out from
    /// what its own does state: DOCX counts 18-point steps to the label, RTF to the
    /// text, and ODT the lists an item is in. And text that states no font or size has
    /// the document's: RTF falls back to 12 points, so its writer states any other. An
    /// error is compared by which one it is, not by its name: an ODS has codes such as
    /// <c>Err:502</c> and names in every language.
    /// </remarks>
    public bool EffectiveValues { get; init; } = true;

    /// <summary>What the named codec rounds to, <see cref="Decimals"/> when it does not round.</summary>
    public static UnitRounding For(string formatName)
    {
        ArgumentNullException.ThrowIfNull(formatName);

        return formatName.ToUpperInvariant() switch
        {
            "DOCX" => new(HalfTwip, QuarterPoint, Half240thOfALine, 1 / 8.0, HalfTwip),
            "DOC" => new(HalfTwip, QuarterPoint, Half240thOfALine, 1 / 8.0, HalfTwip, TimeSpan.FromMinutes(1)),
            "RTF" => new(HalfTwip, QuarterPoint, Half240thOfALine, HalfTwip, 2 * HalfTwip, TimeSpan.FromMinutes(1)),

            // A workbook counts column widths in characters, which both writers
            // round to whole pixels first. Everything else in an XLSX is a decimal.
            "XLSX" => Decimals with { ColumnWidth = HalfPixel },
            "XLS" => new(HalfTwip, HalfTwip, 0, 0, HalfPixel),
            _ => Decimals,
        };
    }

    /// <summary>The wider allowance of the two, for a comparison of two files either of which was rounded.</summary>
    public static UnitRounding Widest(UnitRounding left, UnitRounding right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return new(
            Math.Max(left.Length, right.Length),
            Math.Max(left.FontSize, right.FontSize),
            Math.Max(left.LineSpacing, right.LineSpacing),
            Math.Max(left.BorderWidth, right.BorderWidth),
            Math.Max(left.ColumnWidth, right.ColumnWidth),
            left.RevisionTime > right.RevisionTime ? left.RevisionTime : right.RevisionTime)
        {
            EffectiveValues = left.EffectiveValues || right.EffectiveValues,
        };
    }
}
