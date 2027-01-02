using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Tables;

/// <summary>
/// What a sheet hides of its table. Only a spreadsheet can say so: every other format
/// shows the text, and its writer reports that.
/// </summary>
internal static class HiddenCells
{
    /// <summary>What a writer reports that shows them, where <see cref="HoldText(RichTextDocument)"/>.</summary>
    internal const string ShownMessage =
        "A sheet hides rows or columns with text in them. That text was written as well, and is visible now.";

    /// <summary>The hidden columns, in order. One that is 0 wide shows nothing either.</summary>
    public static int[] Columns(DocumentTable table) =>
        [.. (table.Columns ?? []).Where(column => column.Hidden || column.Width <= 0).Select(column => column.ColumnIndex).Distinct().Order()];

    /// <summary>The hidden rows, in order.</summary>
    public static int[] Rows(DocumentTable table) =>
        [.. Enumerable.Range(0, table.Rows.Count).Where(row => table.Rows[row].IsHidden)];

    /// <summary>How many of the columns or rows before this one are visible.</summary>
    /// <param name="hidden">The hidden ones, in order.</param>
    public static int VisibleBefore(int[] hidden, int position)
    {
        int index = Array.BinarySearch(hidden, position);
        return position - (index < 0 ? ~index : index);
    }

    public static bool HoldText(RichTextDocument document) => document.Tables.Any(table => HoldText(document, table));

    /// <summary>Whether text stands in a cell of which nothing is visible. A merged cell may reach into visible rows and columns.</summary>
    public static bool HoldText(RichTextDocument document, DocumentTable table)
    {
        int[] columns = Columns(table);
        int[] rows = Rows(table);
        if (columns.Length == 0 && rows.Length == 0)
            return false;

        for (int r = 0; r < table.Rows.Count; r++)
        {
            foreach (TableCell cell in table.Rows[r].Cells)
            {
                bool visible = VisibleBefore(columns, cell.ColumnIndex + cell.ColumnSpan) > VisibleBefore(columns, cell.ColumnIndex) &&
                    VisibleBefore(rows, r + cell.RowSpan) > VisibleBefore(rows, r);
                for (int index = cell.ParagraphIndex; !visible && index < Math.Min(cell.ParagraphEnd, document.ParagraphCount); index++)
                {
                    if (document.Paragraphs[index].Length > 0)
                        return true;
                }
            }
        }

        return false;
    }
}
