using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.SpreadsheetInterop;

internal static class SpreadsheetDocumentProjection
{
    /// <summary>
    /// The font and size of cells that state none: the document's, or neither where
    /// it says nothing about fonts, as a CSV does, and the program may choose.
    /// </summary>
    internal static InlineStyle DefaultFont(RichTextDocument document)
    {
        DocumentStyleDefaults defaults = document.StyleDefaults;
        bool named = !string.IsNullOrWhiteSpace(defaults.FontFamily);
        return !named && defaults.FontSizePoints == DocumentStyleDefaults.FallbackFontSizePoints
            ? InlineStyle.Default
            : InlineStyle.Default with { FontFamily = named ? defaults.FontFamily : null, FontSize = defaults.FontSizePoints };
    }

    /// <param name="pages">The page of each sheet, in the order of the sheets.</param>
    internal static SpreadsheetWorkbook CreateWorkbook(
        RichTextDocument document, CancellationToken cancellationToken, out IReadOnlyList<SheetPage> pages)
    {
        SpreadsheetWorkbook tables = SpreadsheetWorkbook.FromRichTextDocument(document);
        pages = SheetPage.Of(document, Enumerable.Repeat(0, tables.Sheets.Count));
        if (document.Tables.Count == 0)
            return tables;

        // Keep table cell coordinates and interleave text-only sheets in document order.
        var sheets = new List<SpreadsheetWorksheet>();
        var starts = new List<int>();
        var names = new HashSet<string>(tables.Sheets.Select(sheet => sheet.Name), StringComparer.OrdinalIgnoreCase);
        int nextTextSheet = 1;
        int paragraphIndex = 0;
        for (int i = 0; i < document.Tables.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DocumentTable table = document.Tables[i];
            AddTextSheet(paragraphIndex, table.ParagraphIndex);
            sheets.Add(tables.Sheets[i]);
            starts.Add(table.ParagraphIndex);
            paragraphIndex = Math.Max(paragraphIndex, table.ParagraphEnd);
        }
        AddTextSheet(paragraphIndex, document.ParagraphCount);
        pages = SheetPage.Of(document, starts);
        return sheets.Count == tables.Sheets.Count ? tables : new SpreadsheetWorkbook(sheets);

        void AddTextSheet(int start, int end)
        {
            // A gap of empty paragraphs is a layout separator.
            if (start >= end || !document.Paragraphs.Skip(start).Take(end - start).Any(p => p.Text.Length > 0))
                return;

            string name;
            do
            {
                name = "Text " + nextTextSheet.ToString(CultureInfo.InvariantCulture);
                nextTextSheet++;
            } while (!names.Add(name));

            var rows = new List<SpreadsheetRow>(end - start);
            for (int i = start; i < end; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RichTextParagraph paragraph = document.Paragraphs[i];
                int row = i - start;
                string text = paragraph.Text;
                var cell = new SpreadsheetCell(new CellAddress(row, 0), CellValue.FromText(text), cachedText: text)
                {
                    Alignment = paragraph.Style.Alignment,
                    Font = paragraph.Runs.Count switch
                    {
                        0 => paragraph.MarkStyle,
                        1 => paragraph.Runs[0].Style,
                        _ => InlineStyle.Default,
                    },
                    Hyperlink = paragraph.Runs.Count == 1 && paragraph.Runs[0].Style.IsLink
                        ? new CellHyperlink(paragraph.Runs[0].Style.LinkHref!)
                        : null,
                };
                rows.Add(new SpreadsheetRow(row, [cell]));
            }

            sheets.Add(new SpreadsheetWorksheet(name, rows));
            starts.Add(start);
        }
    }
}
