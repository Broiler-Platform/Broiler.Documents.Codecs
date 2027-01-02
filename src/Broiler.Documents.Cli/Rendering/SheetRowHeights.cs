using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Pagination;

namespace Broiler.Documents.Cli.Rendering;

/// <summary>
/// Gives the rows of a sheet that hold no text the height of a line, to draw them,
/// and takes the height of those after the last that shows anything.
/// </summary>
/// <remarks>
/// <para>
/// The layout gives an empty cell of a sheet no line, so a row without text is drawn
/// only as high as it says, and most say nothing: an XLSX states the height of a row
/// only where it is not the usual one, and leaves a blank row out. A spreadsheet
/// program draws them all. Here the text below moved up, and the borders of an empty
/// row fell together.
/// </para>
/// <para>
/// They get the height that a row with one line in the font most of the sheet's text
/// has. It does not go into the document itself, where it would be one somebody chose.
/// Hidden ones stay flat.
/// </para>
/// <para>
/// A spreadsheet program prints a sheet as far as it shows anything. The rows after that
/// may have a height all the same, and then the sheet would end in blank pages.
/// </para>
/// </remarks>
internal static class SheetRowHeights
{
    /// <summary>The document to lay out in place of <paramref name="document"/>; the same one where nothing has to change.</summary>
    /// <param name="layOut">Lays out a document, to measure a row.</param>
    public static RichTextDocument ForLayout(RichTextDocument document, Func<RichTextDocument, LayoutResult> layOut)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layOut);

        if (!document.StyleDefaults.PrintsSheets)
            return document;

        DocumentTable[] tables = [.. document.Tables];
        bool changed = false;
        for (int i = 0; i < tables.Length; i++)
        {
            DocumentTable table = tables[i];
            TableRow[] rows = [.. table.Rows];
            double? line = null;
            bool cut = false;
            int end = EndOfPrint(document, rows);
            for (int r = end; r < rows.Length; r++)
            {
                if (rows[r].MinHeight <= 0)
                    continue;

                rows[r] = WithHeight(rows[r], 0);
                cut = true;
            }

            for (int r = 0; r < end; r++)
            {
                // Text in a cell that reaches into the rows below is not the height of this one.
                if (rows[r].MinHeight > 0 || rows[r].IsHidden || rows[r].Cells.Any(cell => cell.RowSpan <= 1 && HasText(document, cell)))
                    continue;

                rows[r] = WithHeight(rows[r], line ??= LineHeight(document, table, layOut));
            }

            if (line is null && !cut)
                continue;

            tables[i] = WithRows(table, rows);
            changed = true;
        }

        return changed ? document.WithTables(tables) : document;
    }

    /// <summary>The number of rows down to the last that shows anything. A cell shows as many as it reaches over.</summary>
    private static int EndOfPrint(RichTextDocument document, TableRow[] rows)
    {
        int end = 0;
        for (int r = 0; r < rows.Length; r++)
        {
            foreach (TableCell cell in rows[r].Cells)
            {
                if (HasText(document, cell) || cell.Shading.A != 0 || cell.Borders.IsVisible)
                    end = Math.Max(end, r + Math.Max(1, cell.RowSpan));
            }
        }

        return Math.Min(end, rows.Length);
    }

    private static double LineHeight(RichTextDocument document, DocumentTable table, Func<RichTextDocument, LayoutResult> layOut)
    {
        // Not the document's font: an XLSX leaves it unstated, and states one in each cell.
        (string? family, float? size) = table.Rows.SelectMany(row => row.Cells)
            .Select(cell => document.Paragraphs.Skip(cell.ParagraphIndex).Take(cell.ParagraphCount).FirstOrDefault(paragraph => paragraph.Length > 0))
            .Where(paragraph => paragraph is not null)
            .GroupBy(paragraph => (paragraph!.Runs[0].Style.FontFamily, paragraph.Runs[0].Style.FontSize))
            .MaxBy(group => group.Count())?.Key ?? default;
        return Measure(document, table, [RichTextParagraph.Create("0", new InlineStyle { FontFamily = family, FontSize = size })], layOut);
    }

    /// <summary>The height of a row of <paramref name="table"/> with this text in one cell.</summary>
    /// <param name="width">The width of the cell, or nothing for the usual one.</param>
    internal static double Measure(RichTextDocument document, DocumentTable table, IReadOnlyList<RichTextParagraph> text,
        Func<RichTextDocument, LayoutResult> layOut, double? width = null, bool wrap = false) =>
        layOut(RichTextDocument.FromParagraphs(text)
            .WithStyleDefaults(document.StyleDefaults)
            .WithTables([new DocumentTable(0, text.Count, [new TableRow([new TableCell(0, text.Count, 0, wrapText: wrap)])],
                width is null ? null : [width.Value], table.CellPadding)]))
            .Pages[0].Cells[0].Bounds.Height;

    private static bool HasText(RichTextDocument document, TableCell cell)
    {
        for (int index = cell.ParagraphIndex; index < cell.ParagraphEnd; index++)
        {
            if (document.Paragraphs[index].Length > 0)
                return true;
        }

        return false;
    }

    private static TableRow WithHeight(TableRow row, double height) => new(
        row.Cells,
        row.IsHeader,
        height,
        row.CanSplit,
        row.ExactHeight && height > 0,
        row.KeepWithNext,
        row.IsHidden,
        row.OutlineLevel,
        row.IsCollapsed);

    private static DocumentTable WithRows(DocumentTable table, IReadOnlyList<TableRow> rows) => new(
        table.ParagraphIndex,
        table.ParagraphCount,
        rows,
        table.ColumnWidths,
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
        FrozenRows = table.FrozenRows,
        FrozenColumns = table.FrozenColumns,
        SplitRows = table.SplitRows,
        SplitColumns = table.SplitColumns,
        ConditionalFormats = table.ConditionalFormats,
        DataValidations = table.DataValidations,
        AutoFilter = table.AutoFilter,
        SummaryRowsBelow = table.SummaryRowsBelow,
        SummaryColumnsRight = table.SummaryColumnsRight,
        Columns = table.Columns,
    };
}
