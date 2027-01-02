using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Pagination;

namespace Broiler.Documents.Cli.Rendering;

/// <summary>
/// Takes the hidden columns out of a sheet, to draw it. Only what is laid out changes;
/// the document keeps them.
/// </summary>
/// <remarks>
/// <para>
/// The layout draws every column of a sheet, and one that is 0 wide even at the usual
/// width. A spreadsheet program prints none of them. What is hidden may also be what
/// nobody is meant to see, so its text does not reach the layout at all.
/// </para>
/// <para>
/// The columns after a hidden one move up before the sheet is cut into pages. A merged
/// cell covers the visible ones among its columns, and is drawn there even if it starts
/// in a hidden one. A sheet with nothing else leaves no page, as an empty one does.
/// </para>
/// <para>
/// A column is hidden where the sheet says so. That it is <see cref="SpreadsheetColumn.Collapsed"/>
/// is not enough: an XLSX says that of the visible column beside a group that is folded.
/// </para>
/// <para>
/// Calc gives a row the height its hidden cells need too, unless it states one, and so
/// does this. Text beside a hidden cell with text is cut off there by Calc; here it runs on.
/// The layout could only break it into lines, and the row would get higher.
/// </para>
/// </remarks>
internal static class SheetHiddenColumns
{
    /// <summary>The width the layout gives a column that states none.</summary>
    private const double DefaultColumnWidth = 72;

    /// <summary>The document to lay out in place of <paramref name="document"/>; the same one where no column is hidden.</summary>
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
            int[] hidden = [.. (tables[i].Columns ?? []).Where(IsHidden).Select(column => column.ColumnIndex).Distinct().Order()];
            if (hidden.Length == 0)
                continue;

            paragraphs ??= [.. document.Paragraphs];
            tables[i] = Without(hidden, tables[i], document, paragraphs, layOut);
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

    /// <param name="hidden">The hidden columns, in order.</param>
    /// <param name="paragraphs">The paragraphs to lay out. Those of the cells that are left out lose their text here.</param>
    private static DocumentTable Without(
        int[] hidden, DocumentTable table, RichTextDocument document, RichTextParagraph[] paragraphs, Func<RichTextDocument, LayoutResult> layOut)
    {
        var heights = new Dictionary<(InlineStyle Style, int Lines, string? Text, double Width), double>();
        var rows = new List<TableRow>(table.Rows.Count);
        foreach (TableRow row in table.Rows)
        {
            var cells = new List<TableCell>(row.Cells.Count);
            double height = row.MinHeight;
            foreach (TableCell cell in row.Cells)
            {
                int start = Visible(cell.ColumnIndex);
                int span = Visible(cell.ColumnIndex + cell.ColumnSpan) - start;
                if (span > 0)
                {
                    cells.Add(span == cell.ColumnSpan && start == cell.ColumnIndex ? cell : At(cell, start, span));
                    continue;
                }

                // Text that reaches into the rows below is not the height of this one.
                if (row.MinHeight <= 0 && !row.IsHidden && cell.RowSpan <= 1)
                    height = Math.Max(height, Height(cell));
                for (int index = cell.ParagraphIndex; index < cell.ParagraphEnd; index++)
                    paragraphs[index] = RichTextParagraph.Empty.WithParagraphStyle(paragraphs[index].Style);
            }

            rows.Add(new TableRow(
                cells,
                row.IsHeader,
                height,
                row.CanSplit,
                row.ExactHeight,
                row.KeepWithNext,
                row.IsHidden,
                row.OutlineLevel,
                row.IsCollapsed));
        }

        // What else a sheet states by column, such as its filter, is left out. It would name
        // the wrong ones now, and none of it is drawn.
        return new DocumentTable(
            table.ParagraphIndex,
            table.ParagraphCount,
            rows,
            [.. table.ColumnWidths.Where((_, column) => Array.BinarySearch(hidden, column) < 0)],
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

        // How many of the columns before this one are visible, which is where it stands now.
        int Visible(int column)
        {
            int index = Array.BinarySearch(hidden, column);
            return column - (index < 0 ? ~index : index);
        }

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

    private static TableCell At(TableCell cell, int column, int span) => new(
        cell.ParagraphIndex,
        cell.ParagraphCount,
        column,
        span,
        cell.RowSpan,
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
