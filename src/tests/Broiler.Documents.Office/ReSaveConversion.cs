using System;
using System.Collections.Generic;

namespace Broiler.Documents.Office;

/// <summary>A re-save into another format, by the format keys the corpus samples carry.</summary>
/// <param name="From">The samples taken, by extension: <c>odt</c> covers <c>.odt</c>, <c>.ott</c> and <c>.fodt</c>.</param>
/// <param name="To">The format they are saved in.</param>
internal sealed record ReSaveConversion(string From, string To)
{
    /// <summary>What the tracked list and the workflow's artifact are called, e.g. <c>odt-to-docx</c>.</summary>
    public string Name => From + "-to-" + To;

    public override string ToString() => From.ToUpperInvariant() + " to " + To.ToUpperInvariant();
}

/// <summary>What a re-save is held to, which depends on what its target can hold.</summary>
/// <param name="Policy">The criterion's name in the JSON report.</param>
/// <param name="Arguments">What <c>roundtrip</c> is told beyond the format, so a failure re-runs as printed.</param>
/// <param name="Pages">Whether the rendered pages are compared too.</param>
/// <param name="Description">One sentence for the report.</param>
/// <remarks>
/// <para>
/// A document saved in its own format can keep everything, so there every
/// difference counts. Another format of the same kind can too, except that it
/// rounds measurements to units of its own; that much is allowed and nothing else.
/// </para>
/// <para>
/// A sheet has no size of its own, and every reader stops somewhere else, so one is
/// compared over the cells that hold something. Saved as a text document it becomes
/// a table that holds the same but for the formulas: no text format here keeps one,
/// only its result. Its pages are not compared. A sheet wider than its page goes on
/// to the right, on pages a text document does not have.
/// </para>
/// <para>
/// A text document saved as a spreadsheet keeps the least. Its tables become sheets
/// and its loose paragraphs rows of sheets between them, so neither pages nor
/// formatting say anything. What it says does: every paragraph in order, every table
/// cell where it stood, every picture and note.
/// </para>
/// </remarks>
internal sealed record ReSaveCriterion(string Policy, IReadOnlyList<string> Arguments, bool Pages, string Description)
{
    private static readonly HashSet<string> Spreadsheets =
        new(StringComparer.OrdinalIgnoreCase) { "XLSX", "XLS", "ODS", "CSV", "TSV" };

    /// <summary>Formats that hold what a document says and nothing of how it looks.</summary>
    private static readonly HashSet<string> TextOnly =
        new(StringComparer.OrdinalIgnoreCase) { "CSV", "TSV", "Markdown" };

    /// <summary>A document in its own format: no difference is allowed.</summary>
    public static ReSaveCriterion SameFormat { get; } =
        new("normalized-roundtrip", [], true, "Comparison: **normalized round-trip fidelity**.");

    /// <summary>The criterion for a detected source format and a target, both by codec name.</summary>
    public static ReSaveCriterion For(string source, string target)
    {
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            return SameFormat;

        bool fromSheet = Spreadsheets.Contains(source);
        bool toSheet = Spreadsheets.Contains(target);
        if (TextOnly.Contains(target) || (toSheet && !fromSheet))
        {
            return new("cross-format-content", ["--content-only"], false,
                "Comparison: **content**: the text and whether it is shown, where each table cell stands, pictures and notes. " +
                "The target lays them out its own way, so formatting and pages are not compared.");
        }

        const string whole = "Comparison: **text, formatting, tables, notes and pictures**, allowing only for the target's rounding of measurements.";
        if (!fromSheet)
            return new("cross-format", ["--allow-rounding"], true, whole);

        return toSheet
            ? new("cross-format", ["--allow-rounding", "--ignore-empty"], true,
                whole + " Sheets are compared over the cells that hold something.")
            : new("cross-format", ["--allow-rounding", "--ignore-empty", "--ignore-formulas"], false,
                whole + " Sheets are compared over the cells that hold something, and by a formula's result: " +
                "a table in a text document keeps no formula. Pages are not compared: a sheet wider than its " +
                "page goes on to the right, which a text document cannot.");
    }
}
