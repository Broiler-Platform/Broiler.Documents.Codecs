using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Pagination;

namespace Broiler.Documents.Cli.Rendering;

/// <summary>
/// Takes the hidden columns and rows out of a sheet, to draw it. Only what is laid out
/// changes; the document keeps them.
/// </summary>
/// <remarks>
/// <para>
/// The layout draws every column of a sheet, one that is 0 wide even at the usual width,
/// and every row with text. A spreadsheet program prints none of the hidden ones. What is
/// hidden may also be what nobody is meant to see, so its text does not reach the layout
/// at all.
/// </para>
/// <para>
/// What comes after a hidden column or row moves up before the sheet is cut into pages. A
/// merged cell covers what is visible of it, and is drawn there even if it starts in a
/// hidden one. A sheet with nothing else leaves no page, as an empty one does.
/// </para>
/// <para>
/// A column or row is hidden where the sheet says so. That it is collapsed is not enough:
/// an XLSX says that of the visible one beside a group that is folded.
/// </para>
/// <para>
/// Calc gives a row the height its cells in hidden columns need too, unless it states one,
/// and so does this. Text beside a hidden cell with text is cut off there by Calc; here it
/// runs on. The layout could only break it into lines, and the row would get higher.
/// </para>
/// </remarks>
internal static class SheetHiddenCells
{
    /// <summary>The width the layout gives a column that states none.</summary>
    private const double DefaultColumnWidth = 72;

    /// <summary>The document to lay out in place of <paramref name="document"/>; the same one where nothing is hidden.</summary>
    /// <param name="layOut">Lays out a document, to measure a row.</param>
    public static RichTextDocument ForLayout(RichTextDocument document, Func<RichTextDocument, LayoutResult> layOut)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layOut);

        if (!document.StyleDefaults.PrintsSheets)
            return document;

        DocumentTable[] tables = [.. document.Tables];
        RichTextParagraph[]? paragraphs = null;
        for (int i = 0; i < tables.Length; i++)
        {
            int[] columns = [.. (tables[i].Columns ?? []).Where(IsHidden).Select(column => column.ColumnIndex).Distinct().Order()];
            int[] rows = [.. Enumerable.Range(0, tables[i].Rows.Count).Where(row => tables[i].Rows[row].IsHidden)];
            if (columns.Length == 0 && rows.Length == 0)
                continue;

            paragraphs ??= [.. document.Paragraphs];
            tables[i] = Without(columns, rows, tables[i], document, paragraphs, layOut);
        }

        return paragraphs is null
            ? document
            : RichTextDocument.FromParagraphs(paragraphs)
                .WithRunningContent(document.RunningContent)
                .WithShapes(document.Shapes)
                .WithPageGeometry(document.PageGeometry)
                .WithTables(tables)
                .WithSections(document.Sections)
                .WithPageBackground(document.PageBackground)
                .WithNoteNumbering(document.NoteNumbering)
                .WithStyleDefaults(document.StyleDefaults)
                .WithShowsRevisions(document.ShowsRevisions);
    }

    private static bool IsHidden(SpreadsheetColumn column) => column.Hidden || column.Width <= 0;

    /// <param name="hiddenColumns">The hidden columns, in order.</param>
    /// <param name="hiddenRows">The hidden rows, in order.</param>
    /// <param name="paragraphs">The paragraphs to lay out. Those of the cells that are left out lose their text here.</param>
    private static DocumentTable Without(int[] hiddenColumns, int[] hiddenRows, DocumentTable table, RichTextDocument document,
        RichTextParagraph[] paragraphs, Func<RichTextDocument, LayoutResult> layOut)
    {
        var heights = new Dictionary<(InlineStyle Style, int Lines, string? Text, double Width), double>();
        TableRow[] visible = [.. table.Rows.Where(row => !row.IsHidden)];
        double[] rowHeights = [.. visible.Select(row => row.MinHeight)];
        // One more, for a merged cell that starts in the last row and reaches below the table.
        List<TableCell>[] cells = [.. Enumerable.Range(0, visible.Length + 1).Select(_ => new List<TableCell>())];
        for (int r = 0; r < table.Rows.Count; r++)
        {
            int row = Visible(hiddenRows, r);
            foreach (TableCell cell in table.Rows[r].Cells)
            {
                int column = Visible(hiddenColumns, cell.ColumnIndex);
                int columns = Visible(hiddenColumns, cell.ColumnIndex + cell.ColumnSpan) - column;
                int rows = Visible(hiddenRows, r + cell.RowSpan) - row;
                if (columns > 0 && rows > 0)
                {
                    cells[row].Add(At(cell, column, columns, rows));
                    continue;
                }

                // Text that reaches into the rows below is not the height of this one.
                if (rows > 0 && cell.RowSpan <= 1 && visible[row].MinHeight <= 0)
                    rowHeights[row] = Math.Max(rowHeights[row], Height(cell));
                for (int index = cell.ParagraphIndex; index < cell.ParagraphEnd; index++)
                    paragraphs[index] = RichTextParagraph.Empty.WithParagraphStyle(paragraphs[index].Style);
            }
        }

        // A cell that came out of a hidden row stands after those of its new one.
        List<TableRow> laidOut = [.. visible.Select((row, index) => new TableRow(
            [.. cells[index].OrderBy(cell => cell.ColumnIndex)],
            row.IsHeader,
            rowHeights[index],
            row.CanSplit,
            row.ExactHeight,
            row.KeepWithNext,
            isHidden: false,
            row.OutlineLevel,
            row.IsCollapsed))];
        if (cells[^1].Count > 0)
            laidOut.Add(new TableRow(cells[^1]));

        // What else a sheet states by column or row, such as its filter, is left out. It would name
        // the wrong ones now, and none of it is drawn.
        return new DocumentTable(
            table.ParagraphIndex,
            table.ParagraphCount,
            laidOut,
            [.. table.ColumnWidths.Where((_, column) => Array.BinarySearch(hiddenColumns, column) < 0)],
            table.CellPadding,
            table.Position,
            table.KeepWithNext,
            table.PreferredWidth,
            table.WidthPercent,
            table.Alignment,
            table.LeftIndent,
            table.PageBreakBefore,
            table.ColumnBreakBefore,
            table.AutoFit,
            table.KeepTogether,
            table.Name,
            table.SpacingBefore,
            table.SpacingAfter)
        {
            ShowGridlines = table.ShowGridlines,
        };

        double Height(TableCell cell)
        {
            RichTextParagraph[] text = paragraphs[cell.ParagraphIndex..cell.ParagraphEnd];
            if (text.FirstOrDefault(paragraph => paragraph.Length > 0) is not { } first)
                return 0;

            // Without wrapping, every text in the same font is as high.
            double width = Enumerable.Range(cell.ColumnIndex, cell.ColumnSpan).Sum(Width);
            var key = (first.Runs[0].Style, text.Length, cell.WrapText ? string.Join('\n', text.Select(paragraph => paragraph.Text)) : null, width);
            if (!heights.TryGetValue(key, out double height))
                heights[key] = height = SheetRowHeights.Measure(document, table, text, layOut, width, cell.WrapText);
            return height;
        }

        double Width(int column) =>
            column < table.ColumnWidths.Count && table.ColumnWidths[column] > 0 ? table.ColumnWidths[column] : DefaultColumnWidth;
    }

    /// <summary>How many of the columns or rows before this one are visible, which is where it stands now.</summary>
    private static int Visible(int[] hidden, int position)
    {
        int index = Array.BinarySearch(hidden, position);
        return position - (index < 0 ? ~index : index);
    }

    private static TableCell At(TableCell cell, int column, int columns, int rows) => new(
        cell.ParagraphIndex,
        cell.ParagraphCount,
        column,
        columns,
        rows,
        cell.Shading,
        cell.Borders,
        cell.IsRowSpanContinuation,
        cell.Tables,
        cell.Padding,
        cell.VerticalAlignment,
        cell.Formula,
        cell.NumberFormat,
        cell.Value,
        cell.WrapText,
        cell.Note,
        cell.Hyperlink);
}
