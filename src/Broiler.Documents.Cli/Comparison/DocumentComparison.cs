using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Broiler.Documents.Cli.Documents;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.FormatCodes;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Comparison;

/// <summary>What to leave out of a structural comparison.</summary>
public sealed class ComparisonOptions
{
    /// <summary>Collapse runs of whitespace and trim before comparing text.</summary>
    public bool IgnoreWhitespace { get; init; }

    /// <summary>Compare text without regard to letter case.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>Compare text and paragraph structure only, not run formatting.</summary>
    public bool IgnoreInlineStyle { get => field || ContentOnly; init; }

    /// <summary>Compare text and run formatting only, not alignment, lists, indents, or spacing.</summary>
    public bool IgnoreParagraphStyle { get => field || ContentOnly; init; }

    /// <summary>Compare tabular data and structure only, ignoring cell widths, padding, and borders.</summary>
    public bool IgnoreTableLayout { get => field || ContentOnly; init; }

    /// <summary>
    /// Compare the values cells show, not the formulas behind them. A table in a
    /// text document keeps a sheet's results and not its calculations.
    /// </summary>
    public bool IgnoreFormulas { get => field || ContentOnly; init; }

    /// <summary>
    /// Leave out what holds nothing: empty paragraphs, cells without text, formula,
    /// fill or border, the rows and columns after the last other cell, and tables of
    /// nothing else.
    /// </summary>
    /// <remarks>
    /// For a spreadsheet. A sheet has no size of its own: one reader stops at the last
    /// value, another at the last column that states a width. A table in a text
    /// document has to fill its gaps, and needs a paragraph after it. In a document
    /// that was text to begin with, an empty line or row is there on purpose.
    /// </remarks>
    public bool IgnoreEmpty { get; init; }

    /// <summary>
    /// Compare only what a spreadsheet can hold of a text document: the text of
    /// its paragraphs in order, the text of its table cells where they stood, its
    /// pictures and notes, and whether text is shown at all.
    /// </summary>
    /// <remarks>
    /// A spreadsheet has no room for loose paragraphs, so a writer gives them
    /// sheets of their own between the document's tables and drops the empty ones
    /// that only kept tables apart. Neither is a loss. Each table on the left is
    /// therefore compared with the one on the right that holds its text, wherever
    /// that stands, and a table or an empty paragraph only the right side has is
    /// not a difference.
    /// </remarks>
    public bool ContentOnly { get; init; }

    /// <summary>How far a measurement may move because a format rounds to its own units.</summary>
    public UnitRounding Rounding { get; init; } = UnitRounding.None;

    /// <summary>
    /// When specified, floating-point tolerance delta for cell value comparisons.
    /// Numeric cells differing by at most this delta are considered equal.
    /// </summary>
    public double? NumericTolerance { get; init; }

    /// <summary>Stop listing differences after this many.</summary>
    public int MaxDifferences { get; init; } = 50;

    /// <summary>
    /// Largest paragraph-pair product to align with a longest-common-subsequence
    /// pass before falling back to comparing by index.
    /// </summary>
    public int MaxAlignmentCells { get; init; } = 4_000_000;
}

/// <summary>One way in which two documents disagree.</summary>
public sealed class DocumentDifference(
    string kind,
    int? leftParagraph,
    int? rightParagraph,
    string detail,
    int? tableIndex = null,
    string? cellCoordinate = null)
{
    /// <summary>What sort of difference: <c>text</c>, <c>paragraph-style</c>, <c>inline-style</c>, <c>missing</c>, <c>extra</c>, or table difference kinds.</summary>
    public string Kind { get; } = kind;

    /// <summary>The paragraph on the left, or null when the paragraph exists only on the right.</summary>
    public int? LeftParagraph { get; } = leftParagraph;

    /// <summary>The paragraph on the right, or null when the paragraph exists only on the left.</summary>
    public int? RightParagraph { get; } = rightParagraph;

    public string Detail { get; } = detail;

    /// <summary>The 0-based index of the table this difference occurred in, or null if outside a table or table count mismatch.</summary>
    public int? TableIndex { get; } = tableIndex;

    /// <summary>The spreadsheet-style cell coordinate (e.g. "A1", "C4") or column name ("A"), or null if at table level.</summary>
    public string? CellCoordinate { get; } = cellCoordinate;

    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["kind"] = Kind,
            ["leftParagraph"] = LeftParagraph,
            ["rightParagraph"] = RightParagraph,
            ["detail"] = Detail,
        };

        if (TableIndex.HasValue)
            json["tableIndex"] = TableIndex.Value;

        if (CellCoordinate is not null)
            json["cellCoordinate"] = CellCoordinate;

        return json;
    }

    public override string ToString()
    {
        string where;
        if (TableIndex.HasValue)
        {
            where = "table " + TableIndex.Value.ToString(CultureInfo.InvariantCulture);
            if (CellCoordinate is not null)
                where += ", cell " + CellCoordinate;
        }
        else
        {
            where = (LeftParagraph, RightParagraph) switch
            {
                (int l, int r) when l == r => "paragraph " + l.ToString(CultureInfo.InvariantCulture),
                (int l, int r) => "paragraph " + l.ToString(CultureInfo.InvariantCulture) + "/" +
                    r.ToString(CultureInfo.InvariantCulture),
                (int l, null) => "paragraph " + l.ToString(CultureInfo.InvariantCulture) + " (left only)",
                (null, int r) => "paragraph " + r.ToString(CultureInfo.InvariantCulture) + " (right only)",
                _ => "document",
            };
        }

        return where + ": " + Detail;
    }
}

/// <summary>
/// Compares two documents through the model rather than through their bytes.
/// </summary>
/// <remarks>
/// <para>
/// This is the comparison to reach for first when hunting a codec gap. A pixel
/// diff tells you two exports look different; this tells you that paragraph 14
/// lost its bold run or that the second document has three paragraphs the first
/// does not, which is a sentence you can turn into a test.
/// </para>
/// <para>
/// Paragraphs are aligned with a longest-common-subsequence pass over their
/// text before anything is compared, so a single dropped paragraph reports as
/// one missing paragraph instead of as every following paragraph differing. The
/// alignment falls back to index-wise comparison on documents large enough for
/// the quadratic pass to matter, and says so when it does.
/// </para>
/// <para>
/// The Formatting Codes projection is compared alongside the model because it is
/// the component's own canonical, versioned rendering of a document's semantics
/// (ADR 0006). Two documents whose projections match are equal in every property
/// that grammar covers, and the projection's diagnostics name model values -
/// non-finite sizes, over-long quoted values - that the model itself will hold
/// without complaint.
/// </para>
/// </remarks>
public sealed class DocumentComparison
{
    private readonly List<DocumentDifference> _differences = [];

    // What text that states no font or size has, in either document.
    private DocumentStyleDefaults _leftDefaults = DocumentStyleDefaults.Default;
    private DocumentStyleDefaults _rightDefaults = DocumentStyleDefaults.Default;

    // Whether the left document says nothing about fonts, in its defaults or its
    // text, as a CSV does. What the right sets it in is then no change.
    private bool _namesNoFont;

    /// <summary>What the left document shows, by the right paragraph that shows the same error under another name.</summary>
    private readonly Dictionary<int, string> _renamedErrors = [];

    private DocumentComparison(ComparisonOptions options) => Options = options;

    public ComparisonOptions Options { get; }

    public bool TextEqual { get; private set; }

    public bool FormatCodesEqual { get; private set; }

    /// <summary>True when nothing the options asked about differs.</summary>
    public bool Equal => _differences.Count == 0 && !Truncated;

    /// <summary>True when the difference list hit <see cref="ComparisonOptions.MaxDifferences"/>.</summary>
    public bool Truncated { get; private set; }

    /// <summary>True when the documents were compared by index because alignment was too expensive.</summary>
    public bool AlignedByIndex { get; private set; }

    public IReadOnlyList<DocumentDifference> Differences => _differences;

    public DocumentStatistics LeftStatistics { get; private set; } = new();

    public DocumentStatistics RightStatistics { get; private set; } = new();

    /// <summary>The first character offset at which the two plain texts diverge, or null.</summary>
    public int? FirstTextDifference { get; private set; }

    public static DocumentComparison Compare(
        RichTextDocument left,
        RichTextDocument right,
        ComparisonOptions options) => Compare(left, right, options, withDefaults: true);

    /// <param name="withDefaults">False for a note, whose text shares its document's defaults.</param>
    private static DocumentComparison Compare(
        RichTextDocument left,
        RichTextDocument right,
        ComparisonOptions options,
        bool withDefaults)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(options);

        var comparison = new DocumentComparison(options)
        {
            LeftStatistics = DocumentReport.Measure(left),
            RightStatistics = DocumentReport.Measure(right),
            _leftDefaults = left.StyleDefaults,
            _rightDefaults = right.StyleDefaults,
            _namesNoFont = options.Rounding.EffectiveValues && string.IsNullOrWhiteSpace(left.StyleDefaults.FontFamily) &&
                left.StyleDefaults.FontSizePoints == DocumentStyleDefaults.FallbackFontSizePoints &&
                !AnyText(left, style => style.FontFamily is not null || style.FontSize is not null),
        };

        int[]? inOrder = options.ContentOnly ? null : comparison.MatchTablesInOrder(left, right);
        if (inOrder is not null && options.Rounding.EffectiveValues)
            comparison.FindRenamedErrors(left, right, inOrder);

        string leftText = comparison.Normalize(comparison.TextOf(left, index => left.Paragraphs[index].Text));
        string rightText = comparison.Normalize(comparison.TextOf(right, index => comparison.TextOnRight(right, index)));
        comparison.TextEqual = string.Equals(leftText, rightText, StringComparison.Ordinal);
        comparison.FirstTextDifference = comparison.TextEqual ? null : FirstDifference(leftText, rightText);
        _ = new FormatCodeProjector();
        comparison.FormatCodesEqual = string.Equals(
            FormatCodeProjector.Project(left).Text,
            FormatCodeProjector.Project(right).Text,
            StringComparison.Ordinal);

        IReadOnlyList<(int? Left, int? Right)> pairs = comparison.AlignParagraphs(left, right);
        int[] leftTableMap = BuildParagraphTableMap(left);
        int[] rightTableMap = BuildParagraphTableMap(right);
        int[] tableMatches = inOrder ?? MatchTablesByText(pairs, leftTableMap, rightTableMap, left.Tables.Count);

        if (withDefaults && options.Rounding.EffectiveValues && !options.IgnoreInlineStyle)
            comparison.CompareDefaults(left, right);
        comparison.CompareParagraphs(left, right, pairs, leftTableMap, rightTableMap, tableMatches);
        if (options.ContentOnly)
            comparison.CompareTableContent(left, right, tableMatches);
        else
            comparison.CompareTables(left, right, tableMatches);
        return comparison;
    }

    /// <summary>The text compared as a whole: all of it, or what the compared paragraphs hold.</summary>
    private string TextOf(RichTextDocument document, Func<int, string> paragraph) =>
        Options.ContentOnly || Options.IgnoreEmpty || _renamedErrors.Count > 0
            ? string.Join('\n', ComparedParagraphs(document).Select(paragraph))
            : document.PlainText;

    /// <summary>A paragraph's text in the right document, where an error has the name it has in the left one.</summary>
    private string TextOnRight(RichTextDocument right, int index) =>
        _renamedErrors.TryGetValue(index, out string? text) ? text : right.Paragraphs[index].Text;

    /// <summary>
    /// Finds the cells that hold the same error under another name. An ODS has one in every
    /// language and codes such as <c>Err:502</c>, and an XLSX neither.
    /// </summary>
    private void FindRenamedErrors(RichTextDocument left, RichTextDocument right, int[] tableMatches)
    {
        for (int table = 0; table < left.Tables.Count; table++)
        {
            if (tableMatches[table] < 0)
                continue;

            IReadOnlyList<TableRow> rowsL = left.Tables[table].Rows;
            IReadOnlyList<TableRow> rowsR = right.Tables[tableMatches[table]].Rows;
            for (int row = 0; row < Math.Min(rowsL.Count, rowsR.Count); row++)
            {
                foreach (TableCell cellL in rowsL[row].Cells)
                {
                    if (cellL is { Value.IsError: true, ParagraphCount: 1 } &&
                        rowsR[row].Cells.FirstOrDefault(cell => cell.ColumnIndex == cellL.ColumnIndex) is { ParagraphCount: 1 } cellR &&
                        SameError(cellL, cellR))
                    {
                        _renamedErrors[cellR.ParagraphIndex] = CellText(left, cellL);
                    }
                }
            }
        }
    }

    private static bool SameError(TableCell left, TableCell right) =>
        left.Value is { IsError: true } errorL && right.Value is { IsError: true } errorR && errorL.Error == errorR.Error;

    /// <summary>
    /// The same formula, or none beside one that only names the cell's error. ODS has no other
    /// way to state an error that was entered, so there the two are the same.
    /// </summary>
    private bool SameFormula(TableCell left, string textL, TableCell right, string textR) =>
        string.Equals(left.Formula, right.Formula, StringComparison.Ordinal) ||
        (Options.Rounding.EffectiveValues && SameError(left, right) &&
         ((left.Formula is null && right.Formula == "=" + textR) || (right.Formula is null && left.Formula == "=" + textL)));

    /// <summary>The paragraphs taking part in the comparison, by index.</summary>
    private int[] ComparedParagraphs(RichTextDocument document)
    {
        IEnumerable<int> all = Enumerable.Range(0, document.Paragraphs.Count);
        return Options.ContentOnly ? [.. all.Where(index => !string.IsNullOrWhiteSpace(document.Paragraphs[index].Text))]
            : Options.IgnoreEmpty ? [.. all.Where(index => document.Paragraphs[index].Length > 0)]
            : [.. all];
    }

    private IReadOnlyList<(int? Left, int? Right)> AlignParagraphs(RichTextDocument left, RichTextDocument right)
    {
        int[] leftIndexes = ComparedParagraphs(left);
        int[] rightIndexes = ComparedParagraphs(right);
        string[] leftKeys = [.. leftIndexes.Select(index => Normalize(left.Paragraphs[index].Text))];
        string[] rightKeys = [.. rightIndexes.Select(index => Normalize(TextOnRight(right, index)))];

        IReadOnlyList<(int? Left, int? Right)> pairs;
        if ((long)leftKeys.Length * rightKeys.Length > Options.MaxAlignmentCells)
        {
            AlignedByIndex = true;
            pairs = AlignByIndex(leftKeys.Length, rightKeys.Length);
        }
        else
        {
            pairs = Coalesce(Align(leftKeys, rightKeys));
        }

        return [.. pairs.Select(pair => (
            pair.Left is int l ? leftIndexes[l] : (int?)null,
            pair.Right is int r ? rightIndexes[r] : (int?)null))];
    }

    /// <summary>
    /// The font and size of text that states none, once for the document. Every
    /// paragraph could tell, and the list would hold nothing else.
    /// </summary>
    private void CompareDefaults(RichTextDocument left, RichTextDocument right)
    {
        if (_namesNoFont)
            return;

        // The size always has a value; a family may have none, and nothing to lose.
        if (!string.IsNullOrWhiteSpace(_leftDefaults.FontFamily) && !string.Equals(_leftDefaults.FontFamily, _rightDefaults.FontFamily, StringComparison.Ordinal) &&
            AnyText(left, style => style.FontFamily is null) && AnyText(right, style => style.FontFamily is null))
        {
            Add("inline-style", null, null, "default font " + Quote(_leftDefaults.FontFamily) + " vs " + Quote(_rightDefaults.FontFamily));
        }

        if (!NullableNear(_leftDefaults.FontSizePoints, _rightDefaults.FontSizePoints, Options.Rounding.FontSize) &&
            AnyText(left, style => style.FontSize is null) && AnyText(right, style => style.FontSize is null))
        {
            Add("inline-style", null, null, "default font size " + OptionalNumber(_leftDefaults.FontSizePoints) + " vs " +
                OptionalNumber(_rightDefaults.FontSizePoints));
        }
    }

    /// <summary>Whether any text, in the body or a note, has formatting that meets <paramref name="condition"/>.</summary>
    private static bool AnyText(RichTextDocument document, Func<InlineStyle, bool> condition) =>
        document.Paragraphs.Any(paragraph => paragraph.Runs.Any(run => run.Length > 0 && run.Style.Image is null &&
            (condition(run.Style) || run.Style.Note?.Paragraphs.Any(note => note.Runs.Any(inner => condition(inner.Style))) == true)));

    private void CompareParagraphs(
        RichTextDocument left,
        RichTextDocument right,
        IReadOnlyList<(int? Left, int? Right)> pairs,
        int[] leftTableMap,
        int[] rightTableMap,
        int[] tableMatches)
    {
        // A spreadsheet is all tables. The cells of one that has a counterpart are
        // compared where they stand, which says what changed and where. As a
        // paragraph here and another there, each would be reported twice more.
        bool byCell = Options.IgnoreEmpty || Options.ContentOnly;
        HashSet<int> matched = [.. tableMatches];
        bool IsComparedByCell(int? leftIndex, int? rightIndex) =>
            (leftIndex is int l && leftTableMap[l] >= 0 && tableMatches[leftTableMap[l]] >= 0) ||
            (rightIndex is int r && rightTableMap[r] >= 0 && matched.Contains(rightTableMap[r]));

        foreach ((int? leftIndex, int? rightIndex) in pairs)
        {
            if (_differences.Count >= Options.MaxDifferences)
            {
                Truncated = true;
                return;
            }

            if (byCell && (leftIndex is null || rightIndex is null) && IsComparedByCell(leftIndex, rightIndex))
                continue;

            if (leftIndex is null)
            {
                Add("extra", null, rightIndex, "paragraph only in the right document: " +
                    Preview(right.Paragraphs[rightIndex!.Value].Text));
                continue;
            }

            if (rightIndex is null)
            {
                Add("missing", leftIndex, null, "paragraph only in the left document: " +
                    Preview(left.Paragraphs[leftIndex.Value].Text));
                continue;
            }

            ComparePair(
                left.Paragraphs[leftIndex.Value],
                right.Paragraphs[rightIndex.Value],
                TextOnRight(right, rightIndex.Value),
                leftIndex.Value,
                rightIndex.Value,
                leftTableMap,
                rightTableMap,
                tableMatches);
        }
    }

    private void ComparePair(
        RichTextParagraph left,
        RichTextParagraph right,
        string rightText,
        int leftIndex,
        int rightIndex,
        int[] leftTableMap,
        int[] rightTableMap,
        int[] tableMatches)
    {
        bool inSameTable = leftIndex < leftTableMap.Length &&
                           rightIndex < rightTableMap.Length &&
                           leftTableMap[leftIndex] >= 0 &&
                           rightTableMap[rightIndex] >= 0 &&
                           tableMatches[leftTableMap[leftIndex]] == rightTableMap[rightIndex];

        if (!string.Equals(Normalize(left.Text), Normalize(rightText), StringComparison.Ordinal))
        {
            if (inSameTable)
            {
                // In matching tables, cell value differences and numeric tolerance
                // are reported by CompareTables under "table.cell-value".
                return;
            }

            Add("text", leftIndex, rightIndex,
                "text differs: " + Preview(left.Text) + " vs " + Preview(right.Text));
            return;
        }

        if (!Options.IgnoreParagraphStyle)
        {
            foreach (string difference in CompareParagraphStyle(left.Style, right.Style, Options.Rounding))
                Add("paragraph-style", leftIndex, rightIndex, difference);
        }

        string? inline = FirstInlineDifference(left, right, Options);
        if (inline is not null)
            Add("inline-style", leftIndex, rightIndex, inline);
    }

    private void CompareTables(RichTextDocument left, RichTextDocument right, int[] tableMatches)
    {
        if (_differences.Count >= Options.MaxDifferences)
        {
            Truncated = true;
            return;
        }

        int leftTables = ComparedTables(left).Length;
        int rightTables = ComparedTables(right).Length;
        if (leftTables != rightTables)
        {
            Add("table.grid-mismatch", null, null,
                $"table count differs: {leftTables} vs {rightTables}");
        }

        for (int i = 0; i < left.Tables.Count; i++)
        {
            if (tableMatches[i] < 0)
                continue;

            if (_differences.Count >= Options.MaxDifferences)
            {
                Truncated = true;
                return;
            }

            DocumentTable tableL = left.Tables[i];
            DocumentTable tableR = right.Tables[tableMatches[i]];
            TableGrid gridL = tableL.Grid;
            TableGrid gridR = tableR.Grid;
            (int rowsL, int columnsL) = ExtentOf(left, tableL);
            (int rowsR, int columnsR) = ExtentOf(right, tableR);

            // 1. Grid mismatch (row/column counts)
            if (rowsL != rowsR || columnsL != columnsR)
            {
                Add("table.grid-mismatch", tableL.ParagraphIndex, tableR.ParagraphIndex,
                    $"grid dimensions differ: {rowsL}x{columnsL} vs {rowsR}x{columnsR}",
                    tableIndex: i);
            }

            // 2. Table-level layout
            if (!Options.IgnoreTableLayout)
            {
                if (tableL.Alignment != tableR.Alignment)
                {
                    Add("table.cell-layout", tableL.ParagraphIndex, tableR.ParagraphIndex,
                        $"alignment {tableL.Alignment} vs {tableR.Alignment}",
                        tableIndex: i);
                }

                // The table's padding is only the default of a cell that states
                // none, and the cell comparison below weighs what each cell
                // takes. It is a difference of its own only where both tables
                // have a cell that takes it: ODF has no table default, so an ODT
                // writes it on each cell and reads the table's back as 0.
                if (!Near(tableL.CellPadding, tableR.CellPadding, Options.Rounding.Length) &&
                    TakesDefaultPadding(left, tableL) && TakesDefaultPadding(right, tableR))
                {
                    Add("table.cell-layout", tableL.ParagraphIndex, tableR.ParagraphIndex,
                        $"padding {Number(tableL.CellPadding)} vs {Number(tableR.CellPadding)}",
                        tableIndex: i);
                }

                // The widths of columns nothing stands in are no one's, and the
                // zeros a reader ends a grid with are no widths.
                int widthsL = Options.IgnoreEmpty ? Math.Min(StatedWidths(tableL), columnsL) : tableL.ColumnWidths.Count;
                int widthsR = Options.IgnoreEmpty ? Math.Min(StatedWidths(tableR), columnsR) : tableR.ColumnWidths.Count;
                for (int c = 0; c < Math.Min(widthsL, widthsR); c++)
                {
                    double wL = tableL.ColumnWidths[c];
                    double wR = tableR.ColumnWidths[c];
                    if (!Near(wL, wR, Options.Rounding.ColumnWidth))
                    {
                        string colLetter = CellAddress.ColumnToLetters(c);
                        Add("table.cell-layout", tableL.ParagraphIndex, tableR.ParagraphIndex,
                            $"column {colLetter} width {Number(wL)} vs {Number(wR)}",
                            tableIndex: i,
                            cellCoordinate: colLetter);
                    }
                }
                if (widthsL != widthsR)
                {
                    Add("table.cell-layout", tableL.ParagraphIndex, tableR.ParagraphIndex,
                        $"column width count {widthsL} vs {widthsR}",
                        tableIndex: i);
                }
            }

            // 3. Cell-level comparison
            int rows = Math.Min(gridL.RowCount, gridR.RowCount);
            int cols = Math.Min(gridL.ColumnCount, gridR.ColumnCount);
            var reportedSpanMismatchesL = new HashSet<(int, int)>();
            var reportedSpanMismatchesR = new HashSet<(int, int)>();

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (_differences.Count >= Options.MaxDifferences)
                    {
                        Truncated = true;
                        return;
                    }

                    TableGridSlot slotL = gridL.GetSlot(r, c);
                    TableGridSlot slotR = gridR.GetSlot(r, c);
                    string coord = new CellAddress(r, c).Format();

                    // Span mismatch
                    bool spanDiffers = slotL.RowSpan != slotR.RowSpan || slotL.ColumnSpan != slotR.ColumnSpan;
                    if (spanDiffers && (slotL.IsRoot || slotR.IsRoot) &&
                        (TakesPart(left, slotL.RootCell) || TakesPart(right, slotR.RootCell)))
                    {
                        bool alreadyReported =
                            (!slotL.IsRoot && reportedSpanMismatchesL.Contains((slotL.RootRow, slotL.RootColumn))) ||
                            (!slotR.IsRoot && reportedSpanMismatchesR.Contains((slotR.RootRow, slotR.RootColumn)));

                        if (!alreadyReported)
                        {
                            Add("table.cell-span-mismatch",
                                slotL.RootCell?.ParagraphIndex,
                                slotR.RootCell?.ParagraphIndex,
                                DescribeSpans(slotL, slotR),
                                tableIndex: i,
                                cellCoordinate: coord);

                            reportedSpanMismatchesL.Add((slotL.RootRow, slotL.RootColumn));
                            reportedSpanMismatchesR.Add((slotR.RootRow, slotR.RootColumn));
                        }
                    }

                    if (slotL.IsRoot && slotR.IsEmpty)
                    {
                        if (TakesPart(left, slotL.RootCell))
                        {
                            Add("table.cell-value",
                                slotL.RootCell?.ParagraphIndex,
                                null,
                                "cell value present only on left: " + Preview(CellText(left, slotL.RootCell!)),
                                tableIndex: i,
                                cellCoordinate: coord);
                        }
                    }
                    else if (slotL.IsEmpty && slotR.IsRoot)
                    {
                        if (TakesPart(right, slotR.RootCell))
                        {
                            Add("table.cell-value",
                                null,
                                slotR.RootCell?.ParagraphIndex,
                                "cell value present only on right: " + Preview(CellText(right, slotR.RootCell!)),
                                tableIndex: i,
                                cellCoordinate: coord);
                        }
                    }
                    else if (slotL.IsRoot && slotR.IsRoot)
                    {
                        TableCell cellL = slotL.RootCell!;
                        TableCell cellR = slotR.RootCell!;

                        if (!Options.IgnoreTableLayout)
                        {
                            if (!SameBorders(cellL.Borders, cellR.Borders, Options.Rounding.BorderWidth))
                            {
                                Add("table.cell-layout", cellL.ParagraphIndex, cellR.ParagraphIndex,
                                    "borders differ",
                                    tableIndex: i,
                                    cellCoordinate: coord);
                            }

                            TableCellPadding padL = cellL.PaddingFor(tableL);
                            TableCellPadding padR = cellR.PaddingFor(tableR);
                            double padding = Options.Rounding.Length;
                            if (!Near(padL.Left, padR.Left, padding) || !Near(padL.Top, padR.Top, padding) ||
                                !Near(padL.Right, padR.Right, padding) || !Near(padL.Bottom, padR.Bottom, padding))
                            {
                                Add("table.cell-layout", cellL.ParagraphIndex, cellR.ParagraphIndex,
                                    "cell padding differs",
                                    tableIndex: i,
                                    cellCoordinate: coord);
                            }

                            if (cellL.Shading != cellR.Shading)
                            {
                                Add("table.cell-layout", cellL.ParagraphIndex, cellR.ParagraphIndex,
                                    $"shading {ColorText.Format(cellL.Shading)} vs {ColorText.Format(cellR.Shading)}",
                                    tableIndex: i,
                                    cellCoordinate: coord);
                            }

                            if (cellL.VerticalAlignment != cellR.VerticalAlignment)
                            {
                                Add("table.cell-layout", cellL.ParagraphIndex, cellR.ParagraphIndex,
                                    $"vertical alignment {cellL.VerticalAlignment} vs {cellR.VerticalAlignment}",
                                    tableIndex: i,
                                    cellCoordinate: coord);
                            }
                        }

                        string textL = CellText(left, cellL);
                        string textR = CellText(right, cellR);
                        string normL = Normalize(textL);
                        string normR = Normalize(_renamedErrors.GetValueOrDefault(cellR.ParagraphIndex, textR));

                        if (!string.Equals(normL, normR, StringComparison.Ordinal))
                        {
                            bool tolerated = false;
                            if (Options.NumericTolerance is double tol &&
                                TryParseNumber(normL, out double valL) &&
                                TryParseNumber(normR, out double valR))
                            {
                                if (Math.Abs(valL - valR) <= tol)
                                    tolerated = true;
                            }

                            if (!tolerated)
                            {
                                bool bothNumeric = TryParseNumber(normL, out _) && TryParseNumber(normR, out _);
                                string detail = (bothNumeric ? "value differs: " : "text differs: ") +
                                    Preview(textL) + " vs " + Preview(textR);

                                Add("table.cell-value",
                                    cellL.ParagraphIndex,
                                    cellR.ParagraphIndex,
                                    detail,
                                    tableIndex: i,
                                    cellCoordinate: coord);
                            }
                        }

                        if (!Options.IgnoreFormulas && !SameFormula(cellL, textL, cellR, textR))
                        {
                            Add("table.cell-value",
                                cellL.ParagraphIndex,
                                cellR.ParagraphIndex,
                                $"formula {Quote(cellL.Formula)} vs {Quote(cellR.Formula)}",
                                tableIndex: i,
                                cellCoordinate: coord);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Whether a cell takes part in the comparison: any does, unless
    /// <see cref="ComparisonOptions.IgnoreEmpty"/> leaves out those that hold
    /// nothing to read and nothing to see.
    /// </summary>
    private bool TakesPart(RichTextDocument document, TableCell? cell)
    {
        if (!Options.IgnoreEmpty)
            return true;
        if (cell is null)
            return false;
        if ((!Options.IgnoreFormulas && !string.IsNullOrEmpty(cell.Formula)) ||
            (!Options.IgnoreTableLayout && (cell.Shading.A > 0 || cell.Borders.IsVisible)))
            return true;

        for (int index = cell.ParagraphIndex; index < Math.Min(document.Paragraphs.Count, cell.ParagraphEnd); index++)
        {
            if (document.Paragraphs[index].Length > 0)
                return true;
        }

        return false;
    }

    /// <summary>How many columns a table gives a width, up to the last that has one.</summary>
    private static int StatedWidths(DocumentTable table)
    {
        int count = table.ColumnWidths.Count;
        while (count > 0 && table.ColumnWidths[count - 1] <= 0)
            count--;
        return count;
    }

    /// <summary>The tables taking part in the comparison, by index.</summary>
    private int[] ComparedTables(RichTextDocument document) =>
        [.. Enumerable.Range(0, document.Tables.Count).Where(index =>
            !Options.IgnoreEmpty || ExtentOf(document, document.Tables[index]).Rows > 0)];

    /// <summary>For each table on the left, the one in the same place on the right, or -1.</summary>
    private int[] MatchTablesInOrder(RichTextDocument left, RichTextDocument right)
    {
        int[] leftTables = ComparedTables(left);
        int[] rightTables = ComparedTables(right);
        int[] matches = new int[left.Tables.Count];
        Array.Fill(matches, -1);
        for (int i = 0; i < Math.Min(leftTables.Length, rightTables.Length); i++)
            matches[leftTables[i]] = rightTables[i];
        return matches;
    }

    /// <summary>The rows and columns of a table up to the last that take part.</summary>
    private (int Rows, int Columns) ExtentOf(RichTextDocument document, DocumentTable table)
    {
        if (!Options.IgnoreEmpty)
            return (table.Grid.RowCount, table.Grid.ColumnCount);

        int rows = 0;
        int columns = 0;
        for (int row = 0; row < table.Rows.Count; row++)
        {
            foreach (TableCell cell in table.Rows[row].Cells)
            {
                if (!TakesPart(document, cell))
                    continue;
                rows = row + 1;
                columns = Math.Max(columns, cell.ColumnIndex + 1);
            }
        }

        return (rows, columns);
    }

    /// <summary>
    /// For each table on the left, the table on the right that holds most of its
    /// aligned paragraphs, or -1 when none of them ended up in a table.
    /// </summary>
    private static int[] MatchTablesByText(
        IReadOnlyList<(int? Left, int? Right)> pairs, int[] leftTableMap, int[] rightTableMap, int leftTables)
    {
        var votes = new Dictionary<(int Left, int Right), int>();
        foreach ((int? left, int? right) in pairs)
        {
            if (left is int l && right is int r && leftTableMap[l] >= 0 && rightTableMap[r] >= 0)
                votes[(leftTableMap[l], rightTableMap[r])] = votes.GetValueOrDefault((leftTableMap[l], rightTableMap[r])) + 1;
        }

        int[] matches = new int[leftTables];
        Array.Fill(matches, -1);
        foreach (IGrouping<int, KeyValuePair<(int Left, int Right), int>> table in votes.GroupBy(vote => vote.Key.Left))
            matches[table.Key] = table.OrderByDescending(vote => vote.Value).ThenBy(vote => vote.Key.Right).First().Key.Right;
        return matches;
    }

    /// <summary>
    /// Compares the text of matched tables cell by cell. Rows and columns that only
    /// one side has matter when they hold text, which is then out of place.
    /// </summary>
    private void CompareTableContent(RichTextDocument left, RichTextDocument right, int[] tableMatches)
    {
        var owned = new HashSet<int>();
        for (int i = 0; i < left.Tables.Count; i++)
        {
            DocumentTable tableL = left.Tables[i];
            int match = tableMatches[i];
            if (match < 0)
            {
                // Its paragraphs are compared like any others, so the text is
                // accounted for. What is missing is the grid they stood in.
                if (TextsIn(left, tableL.ParagraphIndex, tableL.ParagraphEnd).Any())
                {
                    Add("table.grid-mismatch", tableL.ParagraphIndex, null,
                        "table only in the left document", tableIndex: i);
                }

                continue;
            }

            DocumentTable tableR = right.Tables[match];
            if (!owned.Add(match))
            {
                Add("table.grid-mismatch", tableL.ParagraphIndex, tableR.ParagraphIndex,
                    "table joined with an earlier one in the right document", tableIndex: i);
                continue;
            }

            TableGrid gridL = tableL.Grid;
            TableGrid gridR = tableR.Grid;

            // Where several tables became one, what lies beyond the first one's
            // grid is the others, and each of those is reported as joined.
            bool joined = tableMatches.Count(other => other == match) > 1;
            int rows = joined ? gridL.RowCount : Math.Max(gridL.RowCount, gridR.RowCount);
            int columns = joined ? gridL.ColumnCount : Math.Max(gridL.ColumnCount, gridR.ColumnCount);
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    TableGridSlot? slotL = RootAt(gridL, r, c);
                    TableGridSlot? slotR = RootAt(gridR, r, c);
                    string textL = ContentOf(left, slotL);
                    string textR = ContentOf(right, slotR);
                    if (textL.Length == 0 && textR.Length == 0)
                        continue;

                    string coord = new CellAddress(r, c).Format();
                    if (!SameValue(Normalize(textL), Normalize(textR)))
                    {
                        Add("table.cell-value", slotL?.RootCell?.ParagraphIndex, slotR?.RootCell?.ParagraphIndex,
                            "text differs: " + Preview(textL) + " vs " + Preview(textR),
                            tableIndex: i, cellCoordinate: coord);
                    }
                    else if (slotL is { } rootL && slotR is { } rootR &&
                        (rootL.RowSpan != rootR.RowSpan || rootL.ColumnSpan != rootR.ColumnSpan))
                    {
                        Add("table.cell-span-mismatch", rootL.RootCell?.ParagraphIndex, rootR.RootCell?.ParagraphIndex,
                            DescribeSpans(rootL, rootR), tableIndex: i, cellCoordinate: coord);
                    }

                    if (Truncated)
                        return;
                }
            }
        }
    }

    private static string DescribeSpans(TableGridSlot left, TableGridSlot right)
    {
        string rows = $"row span {left.RowSpan} vs {right.RowSpan}";
        string columns = $"column span {left.ColumnSpan} vs {right.ColumnSpan}";
        return left.RowSpan == right.RowSpan ? columns
            : left.ColumnSpan == right.ColumnSpan ? rows
            : rows + ", " + columns;
    }

    /// <summary>The cell that starts at a position, or null outside the grid and inside a span.</summary>
    private static TableGridSlot? RootAt(TableGrid grid, int row, int column) =>
        row < grid.RowCount && column < grid.ColumnCount && grid.GetSlot(row, column) is { IsRoot: true } slot
            ? slot
            : null;

    /// <summary>A cell's paragraphs without its empty ones, one per line.</summary>
    private static string ContentOf(RichTextDocument document, TableGridSlot? slot) =>
        slot?.RootCell is { } cell
            ? string.Join('\n', TextsIn(document, cell.ParagraphIndex, cell.ParagraphEnd))
            : string.Empty;

    /// <summary>The text of the paragraphs in a range that hold any.</summary>
    private static IEnumerable<string> TextsIn(RichTextDocument document, int start, int end)
    {
        for (int index = start; index < Math.Min(document.Paragraphs.Count, end); index++)
        {
            string text = document.Paragraphs[index].Text;
            if (!string.IsNullOrWhiteSpace(text))
                yield return text;
        }
    }

    /// <summary>Equal text, or numbers no further apart than <see cref="ComparisonOptions.NumericTolerance"/>.</summary>
    private bool SameValue(string left, string right) =>
        string.Equals(left, right, StringComparison.Ordinal) ||
        (Options.NumericTolerance is double tolerance &&
         TryParseNumber(left, out double leftValue) &&
         TryParseNumber(right, out double rightValue) &&
         Math.Abs(leftValue - rightValue) <= tolerance);

    private static int[] BuildParagraphTableMap(RichTextDocument doc)
    {
        int[] map = new int[doc.Paragraphs.Count];
        Array.Fill(map, -1);
        for (int t = 0; t < doc.Tables.Count; t++)
        {
            var table = doc.Tables[t];
            int end = Math.Min(doc.Paragraphs.Count, table.ParagraphEnd);
            for (int p = table.ParagraphIndex; p < end; p++)
                map[p] = t;
        }
        return map;
    }

    private static string CellText(RichTextDocument doc, TableCell cell)
    {
        if (cell.ParagraphCount == 0)
            return string.Empty;

        if (cell.ParagraphCount == 1)
        {
            return cell.ParagraphIndex < doc.Paragraphs.Count
                ? doc.Paragraphs[cell.ParagraphIndex].Text
                : string.Empty;
        }

        var sb = new StringBuilder();
        int end = Math.Min(doc.Paragraphs.Count, cell.ParagraphEnd);
        for (int p = cell.ParagraphIndex; p < end; p++)
        {
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(doc.Paragraphs[p].Text);
        }
        return sb.ToString();
    }

    private static bool TryParseNumber(string text, out double value)
    {
        text = text.Trim();
        if (double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value))
            return true;
        if (double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands | NumberStyles.AllowCurrencySymbol, CultureInfo.InvariantCulture, out value))
            return true;
        if (double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value))
            return true;
        if (text.EndsWith('%') &&
            (double.TryParse(text[..^1].Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double pct) ||
             double.TryParse(text[..^1].Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out pct)))
        {
            value = pct / 100.0;
            return true;
        }

        value = 0;
        return false;
    }

    private static IEnumerable<string> CompareParagraphStyle(
        ParagraphStyle left, ParagraphStyle right, UnitRounding rounding)
    {
        if (left.Alignment != right.Alignment)
            yield return "alignment " + left.Alignment + " vs " + right.Alignment;
        if (left.ListKind != right.ListKind)
            yield return "list " + left.ListKind + " vs " + right.ListKind;
        if (!rounding.EffectiveValues)
        {
            if (left.IndentLevel != right.IndentLevel)
                yield return "indent level " + left.IndentLevel + " vs " + right.IndentLevel;
        }
        else if (left.ListKind != ListKind.None && right.ListKind != ListKind.None && ListLevel(left) != ListLevel(right))
        {
            yield return "list level " + ListLevel(left) + " vs " + ListLevel(right);
        }
        if (!Near((float)left.LeftIndentIn(), (float)right.LeftIndentIn(), rounding.Length))
            yield return "left indent " + Number((float)left.LeftIndentIn()) + " vs " + Number((float)right.LeftIndentIn());
        if (!Near((float)left.RightIndentIn, (float)right.RightIndentIn, rounding.Length))
            yield return "right indent " + Number((float)left.RightIndentIn) + " vs " + Number((float)right.RightIndentIn);
        if (!Near((float)left.FirstLineIndentIn, (float)right.FirstLineIndentIn, rounding.Length))
            yield return "first line indent " + Number((float)left.FirstLineIndentIn) + " vs " + Number((float)right.FirstLineIndentIn);
        if (!Near(left.LineSpacing, right.LineSpacing, rounding.LineSpacing))
            yield return "line spacing " + Number(left.LineSpacing) + " vs " + Number(right.LineSpacing);
        if (left.LineHeightRule != right.LineHeightRule)
            yield return "line height rule " + left.LineHeightRule + " vs " + right.LineHeightRule;
        if (!Near(left.LineHeight, right.LineHeight, rounding.Length))
            yield return "line height " + Number(left.LineHeight) + " vs " + Number(right.LineHeight);
        if (left.KeepWithNext != right.KeepWithNext)
            yield return "keep with next " + left.KeepWithNext + " vs " + right.KeepWithNext;
        if (left.KeepTogether != right.KeepTogether)
            yield return "keep together " + left.KeepTogether + " vs " + right.KeepTogether;
        if (left.OrphanLines != right.OrphanLines || left.WidowLines != right.WidowLines)
            yield return "widow/orphan line counts differ";
        if (!Near(left.SpacingBefore, right.SpacingBefore, rounding.Length))
            yield return "spacing before " + Number(left.SpacingBefore) + " vs " + Number(right.SpacingBefore);
        if (!Near(left.SpacingAfter, right.SpacingAfter, rounding.Length))
            yield return "spacing after " + Number(left.SpacingAfter) + " vs " + Number(right.SpacingAfter);
        if (((left.TabStops?.Count ?? 0) > 0 || (right.TabStops?.Count ?? 0) > 0) && !TabStopsEqual(left.TabStops, right.TabStops, rounding))
            yield return "tab stops differ";
    }

    /// <summary>
    /// How deep a list item is nested, from one. An item whose source named no list
    /// has only its indent to say so, and the writers go by that as well.
    /// </summary>
    private static int ListLevel(ParagraphStyle style) =>
        style.List is ListReference list ? list.Level + 1 : Math.Max(1, style.IndentLevel);

    private static bool TabStopsEqual(ParagraphTabStops? left, ParagraphTabStops? right, UnitRounding rounding)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount)
            return false;

        for (int i = 0; i < leftCount; i++)
        {
            var a = left![i];
            var b = right![i];
            if (!Near(a.Position, b.Position, rounding.Length) ||
                a.Alignment != b.Alignment ||
                a.DecimalCharacter != b.DecimalCharacter ||
                !string.Equals(a.Leader, b.Leader, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Walks both run lists together and names the first character offset whose
    /// resolved style differs. Comparing run lists directly would report a
    /// difference for a document that merely split its runs differently while
    /// resolving to identical formatting at every character.
    /// </summary>
    private string? FirstInlineDifference(RichTextParagraph left, RichTextParagraph right, ComparisonOptions options)
    {
        int leftRun = 0;
        int rightRun = 0;
        int leftRemaining = left.Runs.Count > 0 ? left.Runs[0].Length : 0;
        int rightRemaining = right.Runs.Count > 0 ? right.Runs[0].Length : 0;
        int offset = 0;
        int length = Math.Min(left.Length, right.Length);

        while (offset < length)
        {
            while (leftRemaining == 0 && leftRun + 1 < left.Runs.Count)
                leftRemaining = left.Runs[++leftRun].Length;
            while (rightRemaining == 0 && rightRun + 1 < right.Runs.Count)
                rightRemaining = right.Runs[++rightRun].Length;

            if (leftRun >= left.Runs.Count || rightRun >= right.Runs.Count)
                break;

            InlineStyle a = left.Runs[leftRun].Style;
            InlineStyle b = right.Runs[rightRun].Style;
            string? difference = options.IgnoreInlineStyle
                ? DescribeStandingDifference(a, b, options) ??
                    DescribeNoteDifference(a.Note, b.Note, options) ?? DescribeImageDifference(a.Image, b.Image, options)
                : DescribeInlineDifference(a, b, options);
            if (difference is not null)
            {
                return "formatting differs from character " +
                    offset.ToString(CultureInfo.InvariantCulture) + ": " + difference;
            }

            int step = Math.Max(1, Math.Min(leftRemaining, rightRemaining));
            step = Math.Min(step, length - offset);
            offset += step;
            leftRemaining -= step;
            rightRemaining -= step;
        }

        return null;
    }

    /// <summary>
    /// Text a document holds without showing it is not formatting to a target that
    /// cannot say so: what a tracked change deleted would read as if it still stood.
    /// </summary>
    private static string? DescribeStandingDifference(InlineStyle left, InlineStyle right, ComparisonOptions options)
    {
        return options.ContentOnly && Standing(left) != Standing(right)
            ? "text " + Standing(left) + " vs " + Standing(right)
            : null;

        static string Standing(InlineStyle style) =>
            style.Revision?.Kind == RevisionKind.Deletion ? "deleted" : style.Hidden ? "hidden" : "shown";
    }

    /// <summary>The same change, its time within <paramref name="allowance"/>.</summary>
    private static bool SameRevision(TextRevision? left, TextRevision? right, TimeSpan allowance) =>
        Equals(left, right) ||
        (left?.Date is DateTimeOffset leftTime && right?.Date is DateTimeOffset rightTime &&
         (leftTime - rightTime).Duration() < allowance &&
         left with { Date = rightTime } == right);

    private static string DescribeRevision(TextRevision? revision) =>
        revision is null
            ? "none"
            : (revision.Moved ? "moved " : string.Empty) + revision.Kind.ToString().ToLowerInvariant() +
                (revision.Author is string author ? " by " + Quote(author) : string.Empty) +
                (revision.Date is DateTimeOffset date ? " on " + date.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) : string.Empty);

    /// <summary>
    /// The same shift. The model holds an offset as a share of the text's size, and
    /// <paramref name="allowance"/> is in points, as the formats that round one state it.
    /// </summary>
    private static bool SameShift(InlineStyle left, InlineStyle right, double allowance)
    {
        if (left.Shift is not BaselineShift before || right.Shift is not BaselineShift after)
            return left.Shift == right.Shift;

        // Text that states no size is 11 points to the DOCX codec and 12 to the RTF one.
        double size = Math.Max(1, Math.Min(left.FontSize ?? 11, right.FontSize ?? 11));
        return before.Position == after.Position &&
            Near(before.Scale, after.Scale) && Near(before.Offset, after.Offset, allowance / size);
    }

    private static string DescribeShift(BaselineShift? shift) =>
        shift is not BaselineShift value
            ? "none"
            : FormattableString.Invariant($"{value.Position} {value.Offset:0.###} at {value.Scale:0.###}");

    private static string DescribePageField(PageField? field) =>
        field is not PageField value
            ? "none"
            : FormattableString.Invariant($"{value.Kind} ({value.Format}, adjust {value.Adjust})");

    private static string DescribeStyleReference(StyleReferenceField? reference) =>
        reference is not StyleReferenceField value
            ? "none"
            : Quote(value.StyleName) + (value.FromBottom ? " (from bottom)" : string.Empty);

    private string? DescribeInlineDifference(InlineStyle left, InlineStyle right, ComparisonOptions options)
    {
        if (left.Bold != right.Bold)
            return "bold " + left.Bold + " vs " + right.Bold;
        if (left.Italic != right.Italic)
            return "italic " + left.Italic + " vs " + right.Italic;
        if (left.Underline != right.Underline)
            return "underline " + left.Underline + " vs " + right.Underline;
        if (left.Strikethrough != right.Strikethrough)
            return "strikethrough " + left.Strikethrough + " vs " + right.Strikethrough;
        if (left.Hidden != right.Hidden)
            return "hidden " + left.Hidden + " vs " + right.Hidden;
        if (left.Capitalization != right.Capitalization)
            return "capitalization " + left.Capitalization + " vs " + right.Capitalization;
        if (!SameShift(left, right, options.Rounding.FontSize))
            return "baseline shift " + DescribeShift(left.Shift) + " vs " + DescribeShift(right.Shift);
        if (DescribeFontDifference(left, right, options.Rounding) is string font)
            return font;
        if (left.Foreground != right.Foreground)
            return "foreground " + ColorText.Format(left.Foreground) + " vs " + ColorText.Format(right.Foreground);
        if (left.Background != right.Background)
            return "background " + ColorText.Format(left.Background) + " vs " + ColorText.Format(right.Background);
        if (!string.Equals(left.LinkHref, right.LinkHref, StringComparison.Ordinal))
            return "link " + Quote(left.LinkHref) + " vs " + Quote(right.LinkHref);
        if (!string.Equals(left.CharacterStyle, right.CharacterStyle, StringComparison.Ordinal))
            return "character style " + Quote(left.CharacterStyle) + " vs " + Quote(right.CharacterStyle);
        if (left.PageField != right.PageField)
            return "page field " + DescribePageField(left.PageField) + " vs " + DescribePageField(right.PageField);
        if (left.StyleReference != right.StyleReference)
            return "style reference " + DescribeStyleReference(left.StyleReference) + " vs " + DescribeStyleReference(right.StyleReference);
        if (!SameRevision(left.Revision, right.Revision, options.Rounding.RevisionTime))
            return "tracked change " + DescribeRevision(left.Revision) + " vs " + DescribeRevision(right.Revision);
        if (DescribeNoteDifference(left.Note, right.Note, options) is string noteDiff)
            return noteDiff;

        return DescribeImageDifference(left.Image, right.Image, options);
    }

    /// <summary>
    /// The font and size of two runs: as each states them, or for
    /// <see cref="UnitRounding.EffectiveValues"/> the document's where only one states
    /// none. Where neither does, <see cref="CompareDefaults"/> has said so already, and
    /// a picture, which stands on the line as a character, has neither to compare. Nor
    /// has text whose document names none either.
    /// </summary>
    private string? DescribeFontDifference(InlineStyle left, InlineStyle right, UnitRounding rounding)
    {
        if (rounding.EffectiveValues)
        {
            if (left.Image is not null)
                return null;

            if (left.FontFamily is null && string.IsNullOrWhiteSpace(_leftDefaults.FontFamily))
            {
                right = right with { FontFamily = null };
            }
            else if (left.FontFamily is null != right.FontFamily is null)
            {
                left = left with { FontFamily = _leftDefaults.FontFamilyOf(left) };
                right = right with { FontFamily = _rightDefaults.FontFamilyOf(right) };
            }

            if (left.FontSize is null && _namesNoFont)
            {
                right = right with { FontSize = null };
            }
            else if (left.FontSize is null != right.FontSize is null)
            {
                left = left with { FontSize = _leftDefaults.FontSizeOf(left) };
                right = right with { FontSize = _rightDefaults.FontSizeOf(right) };
            }
        }

        if (!string.Equals(left.FontFamily, right.FontFamily, StringComparison.Ordinal))
            return "font family " + Quote(left.FontFamily) + " vs " + Quote(right.FontFamily);
        return NullableNear(left.FontSize, right.FontSize, rounding.FontSize)
            ? null
            : "font size " + OptionalNumber(left.FontSize) + " vs " + OptionalNumber(right.FontSize);
    }

    private string? DescribeNoteDifference(DocumentNote? left, DocumentNote? right, ComparisonOptions options)
    {
        if (ReferenceEquals(left, right))
            return null;
        if (left is null)
            return "note present only on the right (" + right!.Kind.ToString().ToLowerInvariant() + ")";
        if (right is null)
            return "note present only on the left (" + left.Kind.ToString().ToLowerInvariant() + ")";
        if (left.Kind != right.Kind)
            return "note kind " + left.Kind + " vs " + right.Kind;
        if (!string.Equals(left.CustomMark, right.CustomMark, StringComparison.Ordinal))
            return "note custom mark " + Quote(left.CustomMark) + " vs " + Quote(right.CustomMark);

        RichTextDocument leftDoc = RichTextDocument.FromParagraphs(left.Paragraphs).WithStyleDefaults(_leftDefaults);
        if (left.Tables.Count > 0)
            leftDoc = leftDoc.WithTables(left.Tables);
        RichTextDocument rightDoc = RichTextDocument.FromParagraphs(right.Paragraphs).WithStyleDefaults(_rightDefaults);
        if (right.Tables.Count > 0)
            rightDoc = rightDoc.WithTables(right.Tables);

        DocumentComparison inner = Compare(leftDoc, rightDoc, options, withDefaults: false);
        if (!inner.Equal)
        {
            string detail = inner.Differences.Count > 0 ? inner.Differences[0].Detail : "content differs";
            return "note content differs (" + detail + ")";
        }

        return null;
    }

    /// <summary>
    /// Compares two possibly-automatic dimensions. Two automatic sizes agree:
    /// both mean "take it from the picture", and reporting them as a difference
    /// would flag every unsized image against every other one.
    /// </summary>
    private static bool NearOrBothAuto(double? left, double? right, double allowance) =>
        (left, right) switch
        {
            (null, null) => true,
            (double l, double r) => Near(l, r, allowance),
            _ => false,
        };

    private static string Dimension(double? value) => value is double v ? Number(v) : "auto";

    private static string? DescribeImageDifference(InlineImage? left, InlineImage? right, ComparisonOptions options)
    {
        if (left is null && right is null)
            return null;
        if (left is null)
            return "image present only on the right (" + right!.ContentType + ")";
        if (right is null)
            return "image present only on the left (" + left.ContentType + ")";

        if (!string.Equals(left.ContentType, right.ContentType, StringComparison.OrdinalIgnoreCase))
            return "image content type " + left.ContentType + " vs " + right.ContentType;
        if (left.Data.Length != right.Data.Length)
            return "image byte length " + left.Data.Length + " vs " + right.Data.Length;
        if (!NearOrBothAuto(left.Width, right.Width, options.Rounding.Length) ||
            !NearOrBothAuto(left.Height, right.Height, options.Rounding.Length))
        {
            return "image size " + Dimension(left.Width) + "x" + Dimension(left.Height) + " vs " +
                Dimension(right.Width) + "x" + Dimension(right.Height);
        }
        if (!left.Data.Span.SequenceEqual(right.Data.Span))
            return "image payload bytes differ";

        return null;
    }

    /// <summary>
    /// Aligns two paragraph sequences by longest common subsequence, so a single
    /// insertion does not make everything after it look different.
    /// </summary>
    private static List<(int? Left, int? Right)> Align(string[] left, string[] right)
    {
        int[,] lengths = new int[left.Length + 1, right.Length + 1];
        for (int i = left.Length - 1; i >= 0; i--)
        {
            for (int j = right.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = string.Equals(left[i], right[j], StringComparison.Ordinal)
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var pairs = new List<(int?, int?)>();
        int x = 0;
        int y = 0;

        while (x < left.Length && y < right.Length)
        {
            if (string.Equals(left[x], right[y], StringComparison.Ordinal))
            {
                pairs.Add((x++, y++));
            }
            else if (lengths[x + 1, y] >= lengths[x, y + 1])
            {
                pairs.Add((x++, null));
            }
            else
            {
                pairs.Add((null, y++));
            }
        }

        while (x < left.Length)
            pairs.Add((x++, null));
        while (y < right.Length)
            pairs.Add((null, y++));

        return pairs;
    }

    /// <summary>
    /// Pairs a deletion immediately followed by an insertion back into one
    /// changed paragraph.
    /// </summary>
    /// <remarks>
    /// A longest-common-subsequence pass has no concept of "changed": a
    /// paragraph whose text was edited comes out as a delete and an insert.
    /// Reported that way, one reworded sentence reads as two findings and says
    /// nothing about what actually changed. Pairing them back up turns it into
    /// the one comparison a reader wants - old text against new - and also
    /// restores the style comparison, which only runs on a matched pair.
    /// </remarks>
    private static List<(int? Left, int? Right)> Coalesce(List<(int? Left, int? Right)> pairs)
    {
        var coalesced = new List<(int?, int?)>(pairs.Count);

        for (int i = 0; i < pairs.Count; i++)
        {
            bool changed = i + 1 < pairs.Count &&
                pairs[i].Left is not null && pairs[i].Right is null &&
                pairs[i + 1].Left is null && pairs[i + 1].Right is not null;

            if (changed)
            {
                coalesced.Add((pairs[i].Left, pairs[i + 1].Right));
                i++;
                continue;
            }

            coalesced.Add(pairs[i]);
        }

        return coalesced;
    }

    private static List<(int? Left, int? Right)> AlignByIndex(int leftCount, int rightCount)
    {
        var pairs = new List<(int?, int?)>(Math.Max(leftCount, rightCount));
        for (int i = 0; i < Math.Max(leftCount, rightCount); i++)
        {
            pairs.Add((i < leftCount ? i : null, i < rightCount ? i : null));
        }

        return pairs;
    }

    private void Add(string kind, int? leftIndex, int? rightIndex, string detail, int? tableIndex = null, string? cellCoordinate = null)
    {
        if (_differences.Count >= Options.MaxDifferences)
        {
            Truncated = true;
            return;
        }

        _differences.Add(new DocumentDifference(kind, leftIndex, rightIndex, detail, tableIndex, cellCoordinate));
    }

    private string Normalize(string text)
    {
        if (Options.IgnoreWhitespace)
        {
            var builder = new StringBuilder(text.Length);
            bool pendingSpace = false;

            foreach (char character in text)
            {
                if (char.IsWhiteSpace(character) && character != '\n')
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace && character != '\n')
                    builder.Append(' ');
                pendingSpace = false;
                builder.Append(character);
            }

            text = builder.ToString();
        }

        return Options.IgnoreCase ? text.ToUpperInvariant() : text;
    }

    private static int FirstDifference(string left, string right)
    {
        int limit = Math.Min(left.Length, right.Length);
        for (int i = 0; i < limit; i++)
        {
            if (left[i] != right[i])
                return i;
        }

        return limit;
    }

    /// <param name="allowance">How much further apart the two may be, from <see cref="ComparisonOptions.Rounding"/>.</param>
    private static bool Near(double left, double right, double allowance = 0) =>
        Math.Abs(left - right) < 0.0005 + allowance;

    /// <summary>The same lines on every edge, their widths within <paramref name="allowance"/>.</summary>
    private static bool SameBorders(CellBorders left, CellBorders right, double allowance)
    {
        // Without an allowance a border is compared exactly, as a record is.
        return left == right || (allowance > 0 &&
            SameEdge(left.Left, right.Left) && SameEdge(left.Top, right.Top) &&
            SameEdge(left.Right, right.Right) && SameEdge(left.Bottom, right.Bottom) &&
            SameEdge(left.DiagonalDown, right.DiagonalDown) && SameEdge(left.DiagonalUp, right.DiagonalUp));

        bool SameEdge(TableBorder a, TableBorder b) => a == b ||
            (a.Color == b.Color && a.Style == b.Style && Near(a.Width, b.Width, allowance));
    }

    /// <summary>Whether a cell of <paramref name="table"/> states no padding of its own, so takes the table's.</summary>
    private bool TakesDefaultPadding(RichTextDocument document, DocumentTable table) =>
        table.Rows.Any(row => row.Cells.Any(cell => cell.Padding is null && TakesPart(document, cell)));

    private static bool NullableNear(float? left, float? right, double allowance)
    {
        if (left is null && right is null)
            return true;
        if (left is null || right is null)
            return false;
        return Near(left.Value, right.Value, allowance);
    }

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string OptionalNumber(float? value) =>
        value is null ? "default" : value.Value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Quote(string? value) => value is null ? "default" : "\"" + value + "\"";

    private static string Preview(string text)
    {
        string collapsed = text.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        return collapsed.Length <= 60
            ? "\"" + collapsed + "\""
            : "\"" + collapsed[..57] + "...\"";
    }

    public JsonObject ToJson()
    {
        var differences = new JsonArray();
        foreach (DocumentDifference difference in _differences)
            differences.Add(difference.ToJson());

        return new JsonObject
        {
            ["equal"] = Equal,
            ["plainTextEqual"] = TextEqual,
            ["formatCodesEqual"] = FormatCodesEqual,
            ["firstTextDifference"] = FirstTextDifference,
            ["alignedByIndex"] = AlignedByIndex,
            ["differenceCount"] = _differences.Count,
            ["differencesTruncated"] = Truncated,
            ["differences"] = differences,
            ["left"] = LeftStatistics.ToJson(),
            ["right"] = RightStatistics.ToJson(),
        };
    }

    /// <summary>The counts that differ between the two documents, as report lines.</summary>
    public IEnumerable<string> DescribeStatistics()
    {
        Dictionary<string, long> right = RightStatistics.Counts().ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        foreach (KeyValuePair<string, long> entry in LeftStatistics.Counts())
        {
            long other = right[entry.Key];
            if (entry.Value == other)
                continue;

            yield return $"  {entry.Key,-20} {entry.Value,10} {other,10}   {other - entry.Value:+#;-#;0}";
        }
    }
}
