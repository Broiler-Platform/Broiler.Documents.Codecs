using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// Keeps the rows of a sheet at their numbers where the sheet becomes a table.
/// </summary>
/// <remarks>
/// <para>
/// A file leaves blank rows out: Excel writes none, and an ODS has one element for a
/// run of them. The rows of a <see cref="SpreadsheetWorkbook"/> know their numbers, so
/// it stays as sparse as the file. A <see cref="DocumentTable"/> has only the order of
/// its rows. What stood in row 5 came out in row 3 there, and in every file written
/// from it, while a formula still said A5.
/// </para>
/// <para>
/// A blank row has no cells, so it adds no paragraph, and it has no height unless the
/// file gives it one: a height counts as one somebody chose, in every format.
/// </para>
/// </remarks>
/// <param name="limit">The paragraphs the caller allows a document (<c>DocumentLimits.MaxParagraphCount</c>), which rows count against as well.</param>
internal sealed class SpreadsheetBlankRows(int limit)
{
    /// <summary>
    /// The most blank rows a workbook is given, as many as an XLS sheet has rows. Some
    /// files hold something in the last of 1,048,576.
    /// </summary>
    internal const int MostRows = 65_536;

    /// <summary>
    /// The most cells those rows make up over the columns their sheets use. A CSV has a
    /// separator for each, and one merge across a whole sheet makes 16,384 of a row.
    /// </summary>
    internal const int MostCells = 1 << 24;

    /// <summary>What a reader reports when <see cref="LeftOut"/>.</summary>
    internal const string LeftOutMessage =
        "The workbook has more blank rows above something than are kept. Some were left out, so what comes after them stands higher than in the file.";

    private int _rows = Math.Min(MostRows, limit);
    private int _cells = MostCells;

    /// <summary>True once a gap was left closed because it is too large.</summary>
    public bool LeftOut { get; private set; }

    /// <summary>The sheet with every blank row above the last that holds something.</summary>
    /// <param name="sheet">The sheet with the rows the file states.</param>
    /// <param name="blank">Makes the blank row with an index. The indexes it is asked for only grow.</param>
    public SpreadsheetWorksheet Fill(SpreadsheetWorksheet sheet, Func<int, SpreadsheetRow> blank)
    {
        SpreadsheetRow[] rows = [.. sheet.Rows.OrderBy(row => row.RowIndex)];
        int last = Array.FindLastIndex(rows, row => row.Cells.Any(HoldsSomething));
        if (last < 0)
            return sheet;

        int width = Math.Max(1, rows.SelectMany(row => row.Cells).Max(cell => cell.Address.Column + cell.ColumnSpan));
        var filled = new List<SpreadsheetRow>(rows.Length);
        int next = 0;
        for (int i = 0; i <= last; i++)
        {
            SpreadsheetRow row = rows[i];
            if (row.RowIndex - next > Math.Min(_rows, _cells / width))
                LeftOut = true;
            else
            {
                for (; next < row.RowIndex; next++, _rows--, _cells -= width)
                    filled.Add(blank(next));
            }

            filled.Add(row);
            next = Math.Max(next, row.RowIndex + 1);
        }

        filled.AddRange(rows[(last + 1)..]);
        return WithRows(sheet, filled);
    }

    private static bool HoldsSomething(SpreadsheetCell cell) =>
        !cell.Value.IsEmpty || !string.IsNullOrEmpty(cell.Formula) || cell.Shading.A != 0 || cell.Borders.IsVisible ||
        cell.ColumnSpan > 1 || cell.RowSpan > 1 || cell.Note is not null || cell.Hyperlink is not null;

    private static SpreadsheetWorksheet WithRows(SpreadsheetWorksheet sheet, IReadOnlyList<SpreadsheetRow> rows) =>
        new(sheet.Name, rows, sheet.ColumnWidths)
        {
            Columns = sheet.Columns,
            SummaryRowsBelow = sheet.SummaryRowsBelow,
            SummaryColumnsRight = sheet.SummaryColumnsRight,
            ShowGridlines = sheet.ShowGridlines,
            FrozenRows = sheet.FrozenRows,
            FrozenColumns = sheet.FrozenColumns,
            SplitRows = sheet.SplitRows,
            SplitColumns = sheet.SplitColumns,
            ConditionalFormats = sheet.ConditionalFormats,
            DataValidations = sheet.DataValidations,
            AutoFilter = sheet.AutoFilter,
        };
}
