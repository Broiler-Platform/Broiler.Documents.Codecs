using System;
using System.Globalization;
using System.Text;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Documents;

/// <summary>
/// Shared Unicode box-drawing renderer for tabular CLI output (<c>extract --to text</c>
/// and <c>tables</c> introspection).
/// </summary>
internal static class TableBoxGridRenderer
{
    private const int MaxDisplayWidth = 40;

    public static string Render(
        int rowCount,
        int columnCount,
        Func<int, int, string> getCellText,
        Func<int, bool>? isHeaderRow = null,
        int firstRowIndex = 0,
        int firstColumnIndex = 0)
    {
        if (rowCount == 0 || columnCount == 0)
            return "(empty table)\n";

        int rowHeaderWidth = Math.Max(2, (firstRowIndex + rowCount).ToString(CultureInfo.InvariantCulture).Length);
        int[] colWidths = new int[columnCount];
        string[,] truncated = new string[rowCount, columnCount];

        for (int c = 0; c < columnCount; c++)
        {
            string colLetter = CellAddress.ColumnToLetters(firstColumnIndex + c);
            colWidths[c] = Math.Max(3, colLetter.Length);
        }

        for (int r = 0; r < rowCount; r++)
        {
            for (int c = 0; c < columnCount; c++)
            {
                string text = getCellText(r, c) ?? string.Empty;
                if (text.Length > MaxDisplayWidth)
                    text = text[..(MaxDisplayWidth - 3)] + "...";
                truncated[r, c] = text;
                if (text.Length > colWidths[c])
                    colWidths[c] = text.Length;
            }
        }

        var sb = new StringBuilder();

        sb.Append('┌').Append('─', rowHeaderWidth + 2);
        for (int c = 0; c < columnCount; c++)
            sb.Append('┬').Append('─', colWidths[c] + 2);
        sb.AppendLine("┐");

        sb.Append("│ ").Append(' ', rowHeaderWidth).Append(' ');
        for (int c = 0; c < columnCount; c++)
        {
            string colLetter = CellAddress.ColumnToLetters(firstColumnIndex + c);
            sb.Append("│ ").Append(colLetter.PadRight(colWidths[c])).Append(' ');
        }
        sb.AppendLine("│");

        sb.Append('├').Append('─', rowHeaderWidth + 2);
        for (int c = 0; c < columnCount; c++)
            sb.Append('┼').Append('─', colWidths[c] + 2);
        sb.AppendLine("┤");

        for (int r = 0; r < rowCount; r++)
        {
            string rowNum = (firstRowIndex + r + 1).ToString(CultureInfo.InvariantCulture).PadLeft(rowHeaderWidth);
            sb.Append("│ ").Append(rowNum).Append(' ');

            for (int c = 0; c < columnCount; c++)
                sb.Append("│ ").Append(truncated[r, c].PadRight(colWidths[c])).Append(' ');
            sb.AppendLine("│");

            if (isHeaderRow is not null && r < rowCount - 1 && isHeaderRow(r))
            {
                sb.Append('╞').Append('═', rowHeaderWidth + 2);
                for (int c = 0; c < columnCount; c++)
                    sb.Append('╪').Append('═', colWidths[c] + 2);
                sb.AppendLine("╡");
            }
        }

        sb.Append('└').Append('─', rowHeaderWidth + 2);
        for (int c = 0; c < columnCount; c++)
            sb.Append('┴').Append('─', colWidths[c] + 2);
        sb.AppendLine("┘");

        return sb.ToString();
    }
}
