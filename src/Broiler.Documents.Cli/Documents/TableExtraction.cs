using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Documents;

/// <summary>
/// Configuration options for table extraction.
/// </summary>
public sealed class TableExtractOptions
{
    public int? TableIndex { get; set; }
    public bool ExtractAll { get; set; }
    public string? Range { get; set; }
    public string TargetFormat { get; set; } = "csv";
    public bool Evaluate { get; set; }
    public bool Formatted { get; set; }
    public bool Headers { get; set; }
    public bool FillMerged { get; set; }
    public string EmptyValue { get; set; } = string.Empty;
    public char Delimiter { get; set; } = ',';
    public CultureInfo Culture { get; set; } = CultureInfo.InvariantCulture;
}

/// <summary>
/// An extracted table representation containing headers, 2D rows, and key-value records.
/// </summary>
public sealed class ExtractedTable
{
    private IReadOnlyList<IReadOnlyDictionary<string, string>>? _records;

    public int TableIndex { get; init; }
    public string Bounds { get; init; } = string.Empty;
    public int RowCount { get; init; }
    public int ColumnCount { get; init; }
    public IReadOnlyList<string> Headers { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Records
    {
        get => _records ??= BuildRecords();
        init => _records = value;
    }
    internal bool HasHeaderRow { get; init; }
    internal int FirstRowIndex { get; init; }
    internal int FirstColumnIndex { get; init; }
    internal string EmptyValue { get; init; } = string.Empty;

    private List<IReadOnlyDictionary<string, string>> BuildRecords()
    {
        int dataStartRow = HasHeaderRow ? 1 : 0;
        var records = new List<IReadOnlyDictionary<string, string>>(Math.Max(0, Rows.Count - dataStartRow));
        for (int r = dataStartRow; r < Rows.Count; r++)
        {
            var row = Rows[r];
            var dict = new Dictionary<string, string>(Headers.Count, StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < Headers.Count; c++)
            {
                string val = c < row.Count ? row[c] : EmptyValue;
                dict[Headers[c]] = val;
            }
            records.Add(dict);
        }
        return records;
    }

    public JsonObject ToJson()
    {
        var headersArray = new JsonArray();
        foreach (string h in Headers)
            headersArray.Add(h);

        var rowsArray = new JsonArray();
        foreach (var row in Rows)
        {
            var rowArray = new JsonArray();
            foreach (string val in row)
                rowArray.Add(val);
            rowsArray.Add(rowArray);
        }

        var recordsArray = new JsonArray();
        foreach (var record in Records)
        {
            var recObj = new JsonObject();
            foreach (var kvp in record)
                recObj[kvp.Key] = kvp.Value;
            recordsArray.Add(recObj);
        }

        return new JsonObject
        {
            ["index"] = TableIndex,
            ["bounds"] = Bounds,
            ["rowCount"] = RowCount,
            ["columnCount"] = ColumnCount,
            ["headers"] = headersArray,
            ["rows"] = rowsArray,
            ["records"] = recordsArray,
        };
    }

    /// <summary>
    /// Renders the extracted table into the specified output format.
    /// </summary>
    public string Render(string format, TableExtractOptions options, DocumentTable? sourceTable = null, RichTextDocument? sourceDoc = null)
    {
        return format.ToLowerInvariant() switch
        {
            "csv" => RenderCsv(options.Delimiter),
            "tsv" => RenderTsv(),
            "json" => RenderJson(options.Headers),
            "markdown" or "md" => RenderMarkdown(options.Headers),
            "html" or "htm" => RenderHtml(options.Headers),
            "text" or "grid" => RenderTextGrid(sourceTable),
            _ => RenderCsv(options.Delimiter)
        };
    }

    public string RenderCsv(char delimiter = ',')
    {
        var sb = new StringBuilder();
        foreach (var row in Rows)
        {
            for (int c = 0; c < row.Count; c++)
            {
                if (c > 0) sb.Append(delimiter);
                sb.Append(EscapeCsvField(row[c], delimiter));
            }
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    public string RenderTsv()
    {
        var sb = new StringBuilder();
        foreach (var row in Rows)
        {
            for (int c = 0; c < row.Count; c++)
            {
                if (c > 0) sb.Append('\t');
                string text = row[c].Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
                sb.Append(text);
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public string RenderJson(bool asRecords = false)
    {
        if (asRecords && Records.Count > 0)
        {
            var arr = new JsonArray();
            foreach (var rec in Records)
            {
                var obj = new JsonObject();
                foreach (var kvp in rec)
                    obj[kvp.Key] = kvp.Value;
                arr.Add(obj);
            }
            return arr.ToJsonString(JsonOutput.Indented);
        }

        var rowsArr = new JsonArray();
        foreach (var row in Rows)
        {
            var rowArr = new JsonArray();
            foreach (string val in row)
                rowArr.Add(val);
            rowsArr.Add(rowArr);
        }
        return rowsArr.ToJsonString(JsonOutput.Indented);
    }

    public string RenderMarkdown(bool useHeaders = false)
    {
        if (Rows.Count == 0)
            return "(empty table)\n";

        var sb = new StringBuilder();
        IReadOnlyList<string> headerRow = Headers.Count == ColumnCount || useHeaders ? Headers
            : [.. Enumerable.Range(0, ColumnCount).Select(CellAddress.ColumnToLetters)];
        IEnumerable<IReadOnlyList<string>> dataRows = HasHeaderRow || useHeaders ? Rows.Skip(1) : Rows;

        // Header
        sb.Append("| ").Append(string.Join(" | ", headerRow.Select(EscapeMarkdown))).AppendLine(" |");

        // Separator
        sb.Append("| ").Append(string.Join(" | ", headerRow.Select(_ => "---"))).AppendLine(" |");

        // Rows
        foreach (var row in dataRows)
        {
            sb.Append("| ");
            for (int c = 0; c < headerRow.Count; c++)
            {
                if (c > 0) sb.Append(" | ");
                string val = c < row.Count ? row[c] : string.Empty;
                sb.Append(EscapeMarkdown(val));
            }
            sb.AppendLine(" |");
        }

        return sb.ToString();
    }

    public string RenderHtml(bool useHeaders = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<table>");

        IReadOnlyList<string> headerRow = Headers;
        IEnumerable<IReadOnlyList<string>> dataRows = HasHeaderRow || useHeaders ? Rows.Skip(1) : Rows;

        if ((HasHeaderRow || useHeaders || Headers.Count == ColumnCount) && Rows.Count > 0)
        {
            sb.AppendLine("  <thead>");
            sb.AppendLine("    <tr>");
            foreach (string h in headerRow)
            {
                sb.Append("      <th>").Append(WebUtility.HtmlEncode(h)).AppendLine("</th>");
            }
            sb.AppendLine("    </tr>");
            sb.AppendLine("  </thead>");
        }

        sb.AppendLine("  <tbody>");
        foreach (var row in dataRows)
        {
            sb.AppendLine("    <tr>");
            foreach (string val in row)
            {
                sb.Append("      <td>").Append(WebUtility.HtmlEncode(val)).AppendLine("</td>");
            }
            sb.AppendLine("    </tr>");
        }
        sb.AppendLine("  </tbody>");
        sb.AppendLine("</table>");

        return sb.ToString();
    }

    private string RenderTextGrid(DocumentTable? sourceTable) =>
        TableBoxGridRenderer.Render(
            Rows.Count,
            ColumnCount,
            (r, c) =>
            {
                var row = Rows[r];
                return c < row.Count ? row[c].Replace("\r", "").Replace('\n', ' ') : string.Empty;
            },
            r => (r == 0 && HasHeaderRow) ||
                (sourceTable is not null && FirstRowIndex + r < sourceTable.Rows.Count &&
                    sourceTable.Rows[FirstRowIndex + r].IsHeader),
            FirstRowIndex,
            FirstColumnIndex);

    private static string EscapeCsvField(string? value, char delimiter)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        bool needsQuotes = value.Contains(delimiter) ||
                           value.Contains('"') ||
                           value.Contains('\r') ||
                           value.Contains('\n');

        if (!needsQuotes)
            return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string EscapeMarkdown(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value
            .Replace("|", "\\|")
            .Replace("\r\n", "<br>")
            .Replace('\r', ' ')
            .Replace('\n', ' ');
    }
}

/// <summary>
/// Engine for extracting tables from documents.
/// </summary>
public static class TableExtractor
{
    /// <summary>
    /// Extracts a single table according to options.
    /// </summary>
    public static ExtractedTable Extract(
        DocumentTable table,
        int tableIndex,
        RichTextDocument? document,
        TableExtractOptions options)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(options);

        TableGrid grid = TableGrid.FromTable(table);
        int totalRows = grid.RowCount;
        int totalCols = grid.ColumnCount;

        if (totalRows == 0 || totalCols == 0)
        {
            return new ExtractedTable
            {
                TableIndex = tableIndex,
                Bounds = "empty",
                RowCount = 0,
                ColumnCount = 0,
                Headers = [],
                Rows = [],
                Records = [],
            };
        }

        // Determine extraction bounds
        int minRow = 0;
        int maxRow = totalRows - 1;
        int minCol = 0;
        int maxCol = totalCols - 1;

        if (!string.IsNullOrWhiteSpace(options.Range))
        {
            (minRow, maxRow, minCol, maxCol) = ParseRange(options.Range, totalRows, totalCols);
        }

        int extractedColCount = maxCol - minCol + 1;

        TableEvaluationResult? eval = options.Evaluate
            ? TableFormulaEngine.Evaluate(table, document)
            : null;

        var rows = new List<IReadOnlyList<string>>(maxRow - minRow + 1);

        for (int r = minRow; r <= maxRow; r++)
        {
            var rowValues = new List<string>(extractedColCount);
            for (int c = minCol; c <= maxCol; c++)
            {
                string val = GetCellValue(grid, r, c, table, document, eval, options);
                rowValues.Add(val);
            }
            rows.Add(rowValues);
        }

        // A sheet may start further down. Its headers do too, unless a range says where they are.
        if (options.Headers && string.IsNullOrWhiteSpace(options.Range))
        {
            int blank = rows.FindIndex(row => row.Any(value => value.Length > 0 && value != options.EmptyValue));
            if (blank > 0)
            {
                rows.RemoveRange(0, blank);
                minRow += blank;
            }
        }

        int extractedRowCount = rows.Count;
        string bounds = $"{new CellAddress(minRow, minCol).Format()}:{new CellAddress(maxRow, maxCol).Format()}";

        // Headers and Records
        var headers = new List<string>(extractedColCount);
        bool hasHeaders = options.Headers || (table.Rows.Count > minRow && table.Rows[minRow].IsHeader);

        if (hasHeaders && rows.Count > 0)
        {
            var firstRow = rows[0];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int c = 0; c < extractedColCount; c++)
            {
                string rawH = c < firstRow.Count ? firstRow[c].Trim() : "";
                if (string.IsNullOrEmpty(rawH))
                    rawH = $"Column_{c + 1}";

                string uniqueH = rawH;
                int suffix = 2;
                while (!seen.Add(uniqueH))
                {
                    uniqueH = $"{rawH}_{suffix++}";
                }
                headers.Add(uniqueH);
            }
        }
        else
        {
            for (int c = 0; c < extractedColCount; c++)
            {
                headers.Add(CellAddress.ColumnToLetters(minCol + c));
            }
        }

        return new ExtractedTable
        {
            TableIndex = tableIndex,
            Bounds = bounds,
            RowCount = extractedRowCount,
            ColumnCount = extractedColCount,
            HasHeaderRow = hasHeaders,
            FirstRowIndex = minRow,
            FirstColumnIndex = minCol,
            EmptyValue = options.EmptyValue,
            Headers = headers,
            Rows = rows,
        };
    }

    /// <summary>
    /// Extracts all specified tables from a document.
    /// </summary>
    public static IReadOnlyList<ExtractedTable> ExtractAll(
        RichTextDocument document,
        TableExtractOptions options,
        IReadOnlyList<int>? tableIndices = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);

        var indices = tableIndices ?? [.. Enumerable.Range(0, document.Tables.Count)];
        var results = new List<ExtractedTable>(indices.Count);

        foreach (int idx in indices)
        {
            if (idx >= 0 && idx < document.Tables.Count)
            {
                results.Add(Extract(document.Tables[idx], idx, document, options));
            }
        }

        return results;
    }

    /// <summary>
    /// Combines multiple extracted tables into a single formatted text payload.
    /// </summary>
    public static string RenderCombined(
        IReadOnlyList<ExtractedTable> tables,
        string format,
        TableExtractOptions options,
        RichTextDocument? document = null)
    {
        if (tables.Count == 0)
            return string.Empty;

        if (tables.Count == 1)
        {
            DocumentTable? dt = document is not null && tables[0].TableIndex < document.Tables.Count
                ? document.Tables[tables[0].TableIndex]
                : null;
            return tables[0].Render(format, options, dt, document);
        }

        string fmt = format.ToLowerInvariant();
        if (fmt == "json")
        {
            var arr = new JsonArray();
            foreach (var t in tables)
                arr.Add(t.ToJson());
            return arr.ToJsonString(JsonOutput.Indented);
        }

        var sb = new StringBuilder();
        for (int i = 0; i < tables.Count; i++)
        {
            ExtractedTable t = tables[i];
            DocumentTable? dt = document is not null && t.TableIndex < document.Tables.Count
                ? document.Tables[t.TableIndex]
                : null;

            if (fmt is "markdown" or "md")
            {
                if (i > 0) sb.AppendLine();
                sb.AppendLine($"### Table {t.TableIndex} ({t.Bounds})");
                sb.AppendLine();
                sb.Append(t.Render(fmt, options, dt, document));
            }
            else if (fmt is "html" or "htm")
            {
                if (i > 0) sb.AppendLine();
                sb.Append(t.Render(fmt, options, dt, document));
            }
            else if (fmt is "text" or "grid")
            {
                if (i > 0) sb.AppendLine();
                sb.AppendLine($"Table {t.TableIndex} ({t.RowCount}x{t.ColumnCount}):");
                sb.Append(t.Render(fmt, options, dt, document));
            }
            else // csv or tsv
            {
                if (i > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"# Table {t.TableIndex} ({t.Bounds})");
                }
                sb.Append(t.Render(fmt, options, dt, document));
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static (int minRow, int maxRow, int minCol, int maxCol) ParseRange(string rangeStr, int totalRows, int totalCols)
    {
        string trimmed = rangeStr.Trim();

        if (CellRangeAddress.TryParse(trimmed, out var addressRange))
        {
            int minR = addressRange.IsWholeColumn ? 0 : Math.Clamp(addressRange.StartRow, 0, totalRows - 1);
            int maxR = addressRange.IsWholeColumn ? totalRows - 1 : Math.Clamp(addressRange.EndRow, 0, totalRows - 1);
            int minC = addressRange.IsWholeRow ? 0 : Math.Clamp(addressRange.StartCol, 0, totalCols - 1);
            int maxC = addressRange.IsWholeRow ? totalCols - 1 : Math.Clamp(addressRange.EndCol, 0, totalCols - 1);

            if (minR > maxR || minC > maxC)
                throw new UsageException($"Range '{rangeStr}' is outside table bounds (0..{totalRows - 1}, 0..{totalCols - 1}).");

            return (minR, maxR, minC, maxC);
        }

        if (CellAddress.TryParse(trimmed, out var single))
        {
            int r = Math.Clamp(single.Row, 0, totalRows - 1);
            int c = Math.Clamp(single.Column, 0, totalCols - 1);
            return (r, r, c, c);
        }

        throw new UsageException($"Invalid range expression '{rangeStr}'. Expected format like 'A1:D10', 'A:C', or '1:5'.");
    }

    private static string GetCellValue(
        TableGrid grid,
        int r,
        int c,
        DocumentTable table,
        RichTextDocument? document,
        TableEvaluationResult? eval,
        TableExtractOptions options)
    {
        TableGridSlot slot = grid.GetSlot(r, c);

        if (slot.IsEmpty)
            return options.EmptyValue;

        if (slot.IsContinuation)
        {
            if (options.FillMerged)
            {
                return GetCellValue(grid, slot.RootRow, slot.RootColumn, table, document, eval, options);
            }
            return options.EmptyValue;
        }

        TableCell rootCell = slot.RootCell!;
        var cellAddress = new CellAddress(r, c);

        if (options.Evaluate && eval is not null)
        {
            if (options.Formatted)
            {
                return eval.GetFormattedValue(cellAddress, options.Culture).Text;
            }

            if (eval.TryGetError(cellAddress, out FormulaError err))
                return err.ToErrorString();

            CellValue cv = eval.GetValue(cellAddress);
            return cv.Type switch
            {
                CellValueType.Empty => options.EmptyValue,
                CellValueType.Number => cv.Number.ToString("G", options.Culture),
                CellValueType.Boolean => cv.Boolean ? "TRUE" : "FALSE",
                CellValueType.Error => cv.Error.ToErrorString(),
                CellValueType.Text => cv.Text ?? string.Empty,
                _ => string.Empty
            };
        }

        // Not evaluating
        if (!string.IsNullOrWhiteSpace(rootCell.Formula))
            return rootCell.Formula;

        string text = TableIntrospection.GetCellText(rootCell, document);
        if (string.IsNullOrEmpty(text))
            return options.EmptyValue;

        if (rootCell.Value is null && text.Trim().StartsWith('='))
            return text.Trim();

        if (options.Formatted && !string.IsNullOrEmpty(rootCell.NumberFormat))
        {
            var formatted = CellNumberFormatter.Format(text, rootCell.NumberFormat, options.Culture);
            return formatted.Text;
        }

        return text;
    }
}
