using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Tables;

/// <summary>A cell to write, and whether only the file has it: the table holds none there.</summary>
internal readonly record struct RowCell(TableCell Cell, bool Added)
{
    public int End => Cell.ColumnIndex + Cell.ColumnSpan;
}

/// <summary>
/// The cells a table's rows are written with in a format that only sets them one
/// after another, as DOCX and RTF do.
/// </summary>
/// <remarks>
/// <para>
/// The model gives every cell its column, and has nothing in a column that holds
/// none: a sheet's empty cells, and in an ODT the cells a merge above covers.
/// Left out of the file, every later cell of the row takes their place, and what a
/// sheet had in D1 came out in column B. So each such column is given a cell.
/// </para>
/// <para>
/// Word is reported not to open a file with more than 63 cells in a row. In a row
/// that reaches further, a gap is one cell as wide as the gap. So it is in a table
/// that would need very many cells: ten thousand rows with a value in the first and
/// the last of 63 columns made a DOCX too large for this repository's own reader.
/// </para>
/// <para>
/// A row has at least one cell. LibreOffice 24.2 takes a table with a row of none
/// apart, and sets everything in it as paragraphs of the text.
/// </para>
/// </remarks>
internal sealed class TableRowCells
{
    /// <summary>The most cells Word is said to take in a row; it lets nobody insert a table with more columns.</summary>
    internal const int MostCells = 63;

    /// <summary>The most empty columns a table gets a cell each for. No sheet of the corpus needs more than 13,159 as a DOCX.</summary>
    internal const int MostFilledColumns = 50_000;

    /// <summary>The points an XLSX gives a column that states no width.</summary>
    private const double DefaultWidth = 48;

    private readonly DocumentTable _table;
    private readonly bool _wholeRows;
    private readonly int _lastColumn;
    private readonly bool _wideGaps;
    private readonly List<(TableCell Cell, int EndRow)> _merges = [];
    private readonly Dictionary<TableCell, int> _unownedEnds = new(ReferenceEqualityComparer.Instance);
    private int _row;

    /// <param name="table">The table.</param>
    /// <param name="wholeRows">
    /// Fill every row from the first column to the last one the table has a cell
    /// in, for a format that cannot say that a row starts or ends elsewhere.
    /// </param>
    public TableRowCells(DocumentTable table, bool wholeRows)
    {
        _table = table;
        _wholeRows = wholeRows;
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
                _lastColumn = Math.Max(_lastColumn, cell.ColumnIndex + cell.ColumnSpan);
        }

        Columns = table.ColumnWidths.Count > MostCells ? _lastColumn : Math.Max(_lastColumn, table.ColumnWidths.Count);

        long empty = 0;
        bool pastTheMost = false;
        foreach (TableRow row in table.Rows)
        {
            (int start, int end) = ExtentOf([.. row.Cells.Select(cell => new RowCell(cell, false))]);
            int gaps = Math.Max(0, end - start - row.Cells.Sum(cell => cell.ColumnSpan));
            empty += gaps;
            pastTheMost |= gaps > 0 && end > MostCells;
        }

        _wideGaps = empty > MostFilledColumns;
        Widths = table.ColumnWidths.Count > Columns ? [.. table.ColumnWidths.Take(Columns)] : table.ColumnWidths;
        if ((_wideGaps || pastTheMost) && Widths.Count < _lastColumn)
            Widths = [.. Widths, .. Enumerable.Repeat(DefaultWidth, _lastColumn - Widths.Count)];

        FindUnownedParagraphs();
    }

    /// <summary>
    /// The columns of the table: up to the last that holds a cell, and any after it
    /// that it gives a width. Not where it gives one to more columns than a row
    /// takes cells: that is a sheet with a width for all 16,384, of which it uses
    /// seven, and LibreOffice made each a hundredth of an inch wide to fit them in.
    /// </summary>
    public int Columns { get; }

    /// <summary>
    /// The widths to write for them, in points. LibreOffice sets a cell that is wider
    /// than one column wherever its turn comes in a table that gives no widths, so a
    /// table with such gaps gives one to every column.
    /// </summary>
    public IReadOnlyList<double> Widths { get; }

    /// <summary>
    /// The end of the paragraphs to write into a cell, which start at its
    /// <see cref="TableCell.ParagraphIndex"/>.
    /// </summary>
    /// <remarks>
    /// A cell that a merge above covers can count no paragraphs and still have some:
    /// an RTF's are left in the document between those of the cells around it, and no
    /// cell owns them. But such a cell can as well have none, and name the paragraph
    /// the next cell starts with, or the first one after the table. So it is given
    /// the paragraphs from its index on that no cell of the table owns, up to where
    /// another covered cell starts.
    /// </remarks>
    public int ParagraphEndOf(TableCell cell) => _unownedEnds.TryGetValue(cell, out int end) ? end : cell.ParagraphEnd;

    private void FindUnownedParagraphs()
    {
        int first = _table.ParagraphIndex;
        int last = _table.ParagraphEnd;
        TableCell[] covered = [.. _table.Rows.SelectMany(row => row.Cells).Where(cell =>
            cell.IsRowSpanContinuation && cell.ParagraphCount == 0 && cell.ParagraphIndex >= first && cell.ParagraphIndex < last)];
        if (covered.Length == 0)
            return;

        var taken = new bool[last - first];
        foreach (TableCell cell in _table.Rows.SelectMany(row => row.Cells))
        {
            for (int p = Math.Max(first, cell.ParagraphIndex); p < Math.Min(last, cell.ParagraphEnd); p++)
                taken[p - first] = true;
        }

        var starts = covered.Select(cell => cell.ParagraphIndex).ToHashSet();
        foreach (TableCell cell in covered)
        {
            int end = cell.ParagraphIndex;
            while (end < last && !taken[end - first] && (end == cell.ParagraphIndex || !starts.Contains(end)))
                taken[end++ - first] = true;
            if (end > cell.ParagraphIndex)
                _unownedEnds[cell] = end;
        }
    }

    /// <summary>The cells to write for the table's next row, from left to right. Rows are asked for in order.</summary>
    public IReadOnlyList<RowCell> Next(TableRow row)
    {
        var cells = new List<RowCell>(row.Cells.Count);
        foreach (TableCell cell in row.Cells)
            cells.Add(new RowCell(cell, false));

        _merges.RemoveAll(merge => merge.EndRow <= _row);
        foreach ((TableCell merge, _) in _merges)
        {
            if (!cells.Any(cell => cell.Cell.ColumnIndex < merge.ColumnIndex + merge.ColumnSpan && cell.End > merge.ColumnIndex))
            {
                cells.Add(new RowCell(new TableCell(_table.ParagraphEnd, 0, merge.ColumnIndex, merge.ColumnSpan,
                    shading: merge.Shading, borders: merge.Borders, isRowSpanContinuation: true,
                    padding: merge.Padding, verticalAlignment: merge.VerticalAlignment), true));
            }
        }

        foreach (TableCell cell in row.Cells)
        {
            if (!cell.IsRowSpanContinuation && cell.RowSpan > 1)
                _merges.Add((cell, _row + cell.RowSpan));
        }

        _row++;
        cells = [.. cells.OrderBy(cell => cell.Cell.ColumnIndex)];

        (int start, int end) = ExtentOf(cells);
        var filled = new List<RowCell>(cells.Count);
        int column = start;
        foreach (RowCell cell in cells)
        {
            Fill(cell.Cell.ColumnIndex);
            filled.Add(cell);
            column = Math.Max(column, cell.End);
        }

        Fill(end);
        return filled;

        void Fill(int to)
        {
            while (column < to)
            {
                int span = _wideGaps || end > MostCells ? to - column : 1;
                filled.Add(new RowCell(new TableCell(_table.ParagraphEnd, 0, column, span), true));
                column += span;
            }
        }
    }

    /// <summary>The columns a row with these cells is written from and up to; one column for a row of none.</summary>
    private (int Start, int End) ExtentOf(IReadOnlyCollection<RowCell> cells)
    {
        int start = _wholeRows || cells.Count == 0 ? 0 : cells.Min(cell => cell.Cell.ColumnIndex);
        int end = cells.Count == 0 ? start + 1 : cells.Max(cell => cell.End);
        return (start, _wholeRows ? Math.Max(end, _lastColumn) : end);
    }
}
