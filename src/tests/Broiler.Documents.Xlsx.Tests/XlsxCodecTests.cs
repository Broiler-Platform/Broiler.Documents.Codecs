using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

public sealed class XlsxCodecTests
{
    private readonly XlsxDocumentCodec _codec = new();

    [Fact]
    public void Resolves_Indexed_And_Tinted_Theme_Colors()
    {
        var theme = System.Xml.Linq.XElement.Parse(
            "<clrScheme><accent1><srgbClr val='000000'/></accent1></clrScheme>");
        var indexed = XlsxCellAppearance.ReadColor(System.Xml.Linq.XElement.Parse("<color indexed='10'/>"));
        var tinted = XlsxCellAppearance.ReadColor(System.Xml.Linq.XElement.Parse("<color theme='4' tint='0.5'/>"), theme);
        Assert.Equal(Broiler.Graphics.Color.BColor.FromArgb(255, 0, 0), indexed);
        Assert.Equal(Broiler.Graphics.Color.BColor.FromArgb(128, 128, 128), tinted);
    }

    [Theory]
    [InlineData("Liberation Sans", 10f, "Liberation Sans", 10f)] // An ODS that names no font.
    [InlineData("Arial", 12f, "Arial", 12f)]
    [InlineData(null, 12f, "Calibri", 11f)] // Nothing said about fonts at all.
    public void Cells_Without_A_Font_Are_Set_In_The_One_Their_Document_Has(
        string? family, float size, string expectedFamily, float expectedSize)
    {
        var plain = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("plain"));
        var own = new SpreadsheetCell(new CellAddress(0, 1), CellValue.FromText("own")) { Font = new InlineStyle { FontFamily = "Georgia", FontSize = 9 } };
        RichTextDocument source = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("Fonts", [new SpreadsheetRow(0, [plain, own])])]).ToRichTextDocument();
        source = source.WithStyleDefaults(source.StyleDefaults with { FontFamily = family, FontSizePoints = size });
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(source, stream).Status);
        stream.Position = 0;

        SpreadsheetWorksheet sheet = Assert.Single(Assert.IsType<XlsxReadResult>(_codec.Read(stream)).Workbook.Sheets);

        Assert.Equal((expectedFamily, expectedSize), (sheet[0, 0]!.Font.FontFamily, sheet[0, 0]!.Font.FontSize));
        Assert.Equal(("Georgia", 9f), (sheet[0, 1]!.Font.FontFamily, sheet[0, 1]!.Font.FontSize));
    }

    [Fact]
    public void Cell_Font_Borders_And_Horizontal_Alignment_Roundtrip()
    {
        var color = Broiler.Graphics.Color.BColor.FromArgb(51, 102, 153);
        var border = new TableBorder(color, 1.5, TableBorderStyle.Dashed);
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Styled"))
        {
            Alignment = TextAlignment.Right,
            Font = new InlineStyle { FontFamily = "Arial", FontSize = 15, Bold = true, Italic = true, Foreground = color },
            Borders = CellBorders.All(border),
        };
        var workbook = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("Styles", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var actual = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.Equal(cell.Font, actual.Font);
        Assert.Equal(cell.Borders, actual.Borders);
        Assert.Equal(cell.Alignment, actual.Alignment);
        Assert.Equal(cell.Font, result.Document.Paragraphs[0].StyleAt(0));
    }

    [Fact]
    public void Column_Widths_Use_Calibri_Digit_Metrics_And_Pixel_Rounding()
    {
        Assert.Equal(45.75, XlsxColumnWidth.ToPoints(8.7109375));
        Assert.Equal(8.7109375, XlsxColumnWidth.FromPoints(45.75));
        Assert.Equal(99.75, XlsxColumnWidth.ToPoints(XlsxColumnWidth.FromPoints(100)));
    }

    [Fact]
    public void Worksheet_Default_Width_Fills_Gaps_And_Trailing_Used_Columns()
    {
        var row = new SpreadsheetRow(0, [new(new CellAddress(0, 2), CellValue.FromNumber(1))]);
        using var stream = new MemoryStream();
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Widths", [row])]);
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            System.Xml.Linq.XElement root;
            using (var part = entry.Open())
                root = System.Xml.Linq.XElement.Load(part);
            var ns = root.Name.Namespace;
            root.Element(ns + "sheetFormatPr")?.Remove();
            root.Element(ns + "cols")?.Remove();
            root.Element(ns + "sheetData")!.AddBeforeSelf(
                new System.Xml.Linq.XElement(ns + "sheetFormatPr", new System.Xml.Linq.XAttribute("defaultColWidth", 11)),
                new System.Xml.Linq.XElement(ns + "cols", new System.Xml.Linq.XElement(ns + "col",
                    new System.Xml.Linq.XAttribute("min", 2), new System.Xml.Linq.XAttribute("max", 2),
                    new System.Xml.Linq.XAttribute("width", 15))));
            entry.Delete();
            using var replacement = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            root.Save(replacement);
        }

        stream.Position = 0;
        var sheet = Assert.Single(Assert.IsType<XlsxReadResult>(_codec.Read(stream)).Workbook.Sheets);
        double[] expected = [XlsxColumnWidth.ToPoints(11), XlsxColumnWidth.ToPoints(15), XlsxColumnWidth.ToPoints(11)];
        Assert.Equal(expected, sheet.ColumnWidths);
        Assert.Equal<double?>([ .. expected ], System.Linq.Enumerable.Select(sheet.Columns!, column => column.Width));
    }

    [Fact]
    public void Workbook_1904_Dates_Normalize_Without_Shifting_Times_Or_Numbers()
    {
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Dates",
            [new SpreadsheetRow(0,
            [
                new(new CellAddress(0, 0), CellValue.FromNumber(0), numberFormat: "yyyy-mm-dd"),
                new(new CellAddress(0, 1), CellValue.FromNumber(0.5), numberFormat: "hh:mm"),
                new(new CellAddress(0, 2), CellValue.FromNumber(0)),
            ])])]);
        using var stream = new MemoryStream();
        _codec.Write(workbook.ToRichTextDocument(), stream);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/workbook.xml")!;
            System.Xml.Linq.XElement root;
            using (var part = entry.Open())
                root = System.Xml.Linq.XElement.Load(part);
            root.AddFirst(new System.Xml.Linq.XElement(root.Name.Namespace + "workbookPr",
                new System.Xml.Linq.XAttribute("date1904", "1")));
            entry.Delete();
            using var replacement = zip.CreateEntry("xl/workbook.xml").Open();
            root.Save(replacement);
        }

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(1462d, sheet[0, 0]?.Value.Number);
        Assert.Equal("1904-01-01", sheet[0, 0]?.CachedText);
        Assert.Equal(0.5d, sheet[0, 1]?.Value.Number);
        Assert.Equal(0d, sheet[0, 2]?.Value.Number);
    }

    [Fact]
    public void Format_Descriptor_Matches_Expected_Extensions_And_Mime_Type()
    {
        Assert.Equal("XLSX", _codec.Descriptor.Name);
        Assert.True(_codec.Descriptor.MatchesExtension(".xlsx"));
        Assert.True(_codec.Descriptor.MatchesExtension(".xlsm"));
        Assert.True(_codec.Descriptor.MatchesExtension(".xltx"));
        Assert.True(_codec.Descriptor.MatchesMimeType("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
    }

    [Fact]
    public void Probe_Recognizes_Zip_Containing_Workbook_Part()
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("xl/workbook.xml");
            using var s = entry.Open();
            s.Write(Encoding.UTF8.GetBytes("<workbook/>"));
        }
        ms.Position = 0;

        byte[] prefix = new byte[Math.Min(ms.Length, 4096)];
        ms.ReadExactly(prefix);

        var request = new DocumentProbeRequest(prefix, DocumentSourceHints.Empty);
        DocumentProbeResult result = _codec.Probe(request);

        Assert.True(result.IsMatch);
        Assert.Equal(DocumentProbeConfidence.High, result.Confidence);
        Assert.Equal("XLSX", result.FormatName);
    }

    [Fact]
    public void Probe_Matches_With_Extension_Hint_On_Zip_Header()
    {
        byte[] zipHeader = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00, 0x00];
        var hints = new DocumentSourceHints("financials.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        var request = new DocumentProbeRequest(zipHeader, hints);

        DocumentProbeResult result = _codec.Probe(request);

        Assert.True(result.IsMatch);
        Assert.Equal(DocumentProbeConfidence.High, result.Confidence);
    }

    [Fact]
    public void Roundtrip_Preserves_Number_Formats_And_Solid_Fills()
    {
        var fill = Broiler.Graphics.Color.BColor.FromArgb(34, 102, 153);
        var row = new SpreadsheetRow(0,
        [
            new(new CellAddress(0, 0), CellValue.FromNumber(45000), formula: "=44999+1",
                numberFormat: "yyyy-mm-dd", cachedText: "2023-03-15", columnSpan: 2, shading: fill),
            new(new CellAddress(0, 2), CellValue.Empty, shading: fill),
            new(new CellAddress(0, 3), CellValue.FromNumber(12.5), numberFormat: "$0.00", shading: fill) { VerticalAlignment = CellVerticalAlignment.Center },
            new(new CellAddress(0, 4), CellValue.FromNumber(15), numberFormat: "$0.00", shading: fill) { VerticalAlignment = CellVerticalAlignment.Center }
        ]);
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Styled", [row])]);

        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        {
            using var stylesPart = archive.GetEntry("xl/styles.xml")!.Open();
            var styles = System.Xml.Linq.XElement.Load(stylesPart);
            var ns = styles.Name.Namespace;
            Assert.Equal("2", (string?)styles.Element(ns + "numFmts")?.Attribute("count"));
            Assert.Equal("3", (string?)styles.Element(ns + "fills")?.Attribute("count"));
            Assert.Equal("4", (string?)styles.Element(ns + "cellXfs")?.Attribute("count"));
        }

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal("yyyy-mm-dd", sheet[0, 0]?.NumberFormat);
        Assert.Equal(45000d, sheet[0, 0]?.Value.Number);
        Assert.Equal("=44999+1", sheet[0, 0]?.Formula);
        Assert.Equal(2, sheet[0, 0]?.ColumnSpan);
        Assert.Equal(fill, sheet[0, 0]?.Shading);
        Assert.Equal(fill, sheet[0, 2]?.Shading);
        Assert.Equal("$0.00", sheet[0, 3]?.NumberFormat);
        Assert.Equal(CellVerticalAlignment.Center, sheet[0, 3]?.VerticalAlignment);
        Assert.Equal(fill, sheet[0, 4]?.Shading);
    }

    [Fact]
    public void Roundtrip_Single_Sheet_With_Mixed_Cell_Types_And_Formulas()
    {
        var cells = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Product")),
            new(new CellAddress(0, 1), CellValue.FromText("Price")),
            new(new CellAddress(0, 2), CellValue.FromText("In Stock")),
            new(new CellAddress(1, 0), CellValue.FromText("Apples")),
            new(new CellAddress(1, 1), CellValue.FromNumber(2.50), numberFormat: "$#,##0.00"),
            new(new CellAddress(1, 2), CellValue.FromBoolean(true)),
            new(new CellAddress(2, 0), CellValue.FromText("Total")),
            new(new CellAddress(2, 1), CellValue.FromNumber(2.50), formula: "=SUM(B2:B2)")
        };

        var row0 = new SpreadsheetRow(0, cells.GetRange(0, 3));
        var row1 = new SpreadsheetRow(1, cells.GetRange(3, 3));
        var row2 = new SpreadsheetRow(2, cells.GetRange(6, 2));

        var sheet = new SpreadsheetWorksheet("Inventory", [row0, row1, row2], [120.0, 80.0, 60.0]);
        var workbook = new SpreadsheetWorkbook([sheet]);

        RichTextDocument originalDoc = workbook.ToRichTextDocument();

        // Write to stream
        using var stream = new MemoryStream();
        DocumentWriteResult writeResult = _codec.Write(originalDoc, stream);
        Assert.Equal(DocumentResultStatus.Success, writeResult.Status);
        Assert.True(stream.Length > 0);

        // Read back from stream
        stream.Position = 0;
        DocumentReadResult readResult = _codec.Read(stream);

        Assert.Equal(DocumentResultStatus.Success, readResult.Status);
        Assert.IsType<XlsxReadResult>(readResult);

        var xlsxResult = (XlsxReadResult)readResult;
        SpreadsheetWorkbook readWb = xlsxResult.Workbook;

        Assert.Single(readWb.Sheets);
        SpreadsheetWorksheet readSheet = readWb.Sheets[0];
        Assert.Equal("Inventory", readSheet.Name);
        Assert.Equal(3, readSheet.RowCount);

        Assert.Equal("Apples", readSheet[1, 0]?.CachedText);
        Assert.Equal(2.50, readSheet[1, 1]?.Value.Number);
        Assert.True(readSheet[1, 2]?.Value.Boolean);
        Assert.Equal("=SUM(B2:B2)", readSheet[2, 1]?.Formula);

        // Verify document table mapping
        Assert.Single(readResult.Document.Tables);
        DocumentTable table = readResult.Document.Tables[0];
        Assert.Equal("Inventory", table.Name);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal("=SUM(B2:B2)", table.Rows[2].Cells[1].Formula);
    }

    [Fact]
    public void Roundtrip_Multiple_Sheets_With_Merged_Cells()
    {
        var cells1 = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Quarterly Report"), columnSpan: 3, rowSpan: 1),
            new(new CellAddress(1, 0), CellValue.FromText("Q1")),
            new(new CellAddress(1, 1), CellValue.FromNumber(100.0)),
            new(new CellAddress(1, 2), CellValue.FromNumber(150.0))
        };
        var sheet1 = new SpreadsheetWorksheet("Summary", [
            new SpreadsheetRow(0, [cells1[0]]),
            new SpreadsheetRow(1, cells1.GetRange(1, 3))
        ]);

        var cells2 = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Notes")),
            new(new CellAddress(1, 0), CellValue.FromText("Preliminary numbers subject to audit."))
        };
        var sheet2 = new SpreadsheetWorksheet("Disclaimer", [
            new SpreadsheetRow(0, [cells2[0]]),
            new SpreadsheetRow(1, [cells2[1]])
        ]);

        var workbook = new SpreadsheetWorkbook([sheet1, sheet2]);
        RichTextDocument doc = workbook.ToRichTextDocument();

        using var stream = new MemoryStream();
        _codec.Write(doc, stream);

        stream.Position = 0;
        var readResult = (XlsxReadResult)_codec.Read(stream);

        Assert.Equal(2, readResult.Workbook.Sheets.Count);
        Assert.Equal("Summary", readResult.Workbook.Sheets[0].Name);
        Assert.Equal("Disclaimer", readResult.Workbook.Sheets[1].Name);

        SpreadsheetCell? mergedCell = readResult.Workbook.Sheets[0][0, 0];
        Assert.NotNull(mergedCell);
        Assert.Equal("Quarterly Report", mergedCell.CachedText);
        Assert.Equal(3, mergedCell.ColumnSpan);
        Assert.Equal(1, mergedCell.RowSpan);

        Assert.Equal(2, readResult.Document.Tables.Count);
        Assert.Equal("Summary", readResult.Document.Tables[0].Name);
        Assert.Equal("Disclaimer", readResult.Document.Tables[1].Name);
    }

    [Fact]
    public void Rectangular_Merge_Filters_Explicit_Covered_Cells_In_Source_Order()
    {
        XlsxReadResult result = ReadWorksheetMarkup("""
            <sheetData>
              <row r="4"><c r="C4"><v>1</v></c><c r="E4"><v>2</v></c></row>
              <row r="2"><c r="B2"><v>3</v></c><c><v>4</v></c><c r="E2"><v>5</v></c></row>
              <row r="3"><c r="D3"><v>6</v></c></row>
              <row r="5"><c r="C5"><v>7</v></c></row>
            </sheetData>
            <mergeCells><mergeCell ref="B2:D4"/></mergeCells>
            """);

        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Collection(sheet.Rows,
            row =>
            {
                Assert.Equal(3, row.RowIndex);
                Assert.Equal(new CellAddress(3, 4), Assert.Single(row.Cells).Address);
            },
            row =>
            {
                Assert.Equal(1, row.RowIndex);
                Assert.Collection(row.Cells,
                    cell =>
                    {
                        Assert.Equal(new CellAddress(1, 1), cell.Address);
                        Assert.Equal(3d, cell.Value.Number);
                        Assert.Equal(3, cell.ColumnSpan);
                        Assert.Equal(3, cell.RowSpan);
                    },
                    cell => Assert.Equal(new CellAddress(1, 4), cell.Address));
            },
            row =>
            {
                Assert.Equal(2, row.RowIndex);
                Assert.Empty(row.Cells);
            },
            row => Assert.Equal(new CellAddress(4, 2), Assert.Single(row.Cells).Address));
    }

    [Fact]
    public void Overlapping_Merges_Keep_Coverage_And_Last_Anchor_Span()
    {
        XlsxReadResult result = ReadWorksheetMarkup("""
            <sheetData>
              <row r="1"><c r="A1"><v>1</v></c><c r="C1"><v>2</v></c></row>
              <row r="2"><c r="B2"><v>3</v></c></row>
              <row r="4"><c r="D4"><v>4</v></c><c r="E4"><v>5</v></c></row>
              <row r="5"><c r="H5"><v>6</v></c></row>
            </sheetData>
            <mergeCells>
              <mergeCell ref="A1:C3"/>
              <mergeCell ref="B2:D4"/>
              <mergeCell ref="A1:B2"/>
              <mergeCell ref="G5:H5"/>
            </mergeCells>
            """);

        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        SpreadsheetCell anchor = Assert.Single(sheet.Rows[0].Cells);
        Assert.Equal(new CellAddress(0, 0), anchor.Address);
        Assert.Equal(2, anchor.ColumnSpan);
        Assert.Equal(2, anchor.RowSpan);
        Assert.Empty(sheet.Rows[1].Cells);
        Assert.Equal(new CellAddress(3, 4), Assert.Single(sheet.Rows[2].Cells).Address);
        Assert.Empty(sheet.Rows[3].Cells);
    }

    [Fact]
    public void Intersecting_Merges_Keep_The_First_Root_In_Document_Order()
    {
        XlsxReadResult result = ReadWorksheetMarkup("""
            <sheetData>
              <row r="2"><c r="A2"><v>1</v></c></row>
              <row r="1"><c r="B1"><v>2</v></c></row>
              <row r="3"><c r="D3"><v>3</v></c></row>
            </sheetData>
            <mergeCells><mergeCell ref="A2:C3"/><mergeCell ref="B1:B3"/></mergeCells>
            """);

        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(1d, sheet["A2"]?.Value.Number);
        Assert.Equal(2d, sheet["B1"]?.Value.Number);
        DocumentTable table = Assert.Single(result.Document.Tables);
        TableCell sourceFirst = Assert.Single(table.Rows[0].Cells);
        Assert.Same(sourceFirst, table.ToGrid().GetMergedRoot(1, 1).RootCell);
    }

    [Fact]
    public void Sparse_Merges_Keep_Their_Spans_At_Worksheet_Edges()
    {
        XlsxReadResult result = ReadWorksheetMarkup("""
            <sheetData>
              <row r="1"><c r="A1"><v>1</v></c></row>
              <row r="2000"><c r="A2000"><v>2</v></c><c r="B2000"><v>3</v></c></row>
              <row r="1048575"><c r="XFC1048575"><v>4</v></c></row>
              <row r="1048576"><c r="XFD1048576"><v>5</v></c></row>
            </sheetData>
            <mergeCells>
              <mergeCell ref="A1:A2000"/>
              <mergeCell ref="XFC1048575:XFD1048576"/>
              <mergeCell ref="XFC1048575:XFE1048576"/>
            </mergeCells>
            """);

        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(4, sheet.Rows.Count);
        Assert.Equal(2000, Assert.Single(sheet.Rows[0].Cells).RowSpan);
        Assert.Equal(new CellAddress(1999, 1), Assert.Single(sheet.Rows[1].Cells).Address);
        SpreadsheetCell edge = Assert.Single(sheet.Rows[2].Cells);
        Assert.Equal(2, edge.RowSpan);
        Assert.Equal(2, edge.ColumnSpan);
        Assert.Empty(sheet.Rows[3].Cells);
    }

    private XlsxReadResult ReadWorksheetMarkup(string markup)
    {
        using var stream = new MemoryStream();
        RichTextDocument seed = RichTextDocument.FromParagraphs([RichTextParagraph.Plain("Seed")]);
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(seed, stream).Status);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            const string SheetPart = "xl/worksheets/sheet1.xml";
            zip.GetEntry(SheetPart)!.Delete();
            using Stream replacement = zip.CreateEntry(SheetPart).Open();
            XElement.Parse("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
                + markup + "</worksheet>").Save(replacement);
        }

        stream.Position = 0;
        return Assert.IsType<XlsxReadResult>(_codec.Read(stream));
    }

    [Fact]
    public void Read_Corrupt_Zip_Returns_Rejected_Status_With_Diagnostic()
    {
        byte[] junk = [0x50, 0x4B, 0x03, 0x04, 0xFF, 0xFF, 0xFF, 0xFF];
        using var stream = new MemoryStream(junk);

        DocumentReadResult result = _codec.Read(stream);

        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == "xlsx.corrupt");
    }

    [Fact]
    public void Cell_Notes_Roundtrip_In_Xlsx()
    {
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromNumber(42))
        {
            Note = new CellNote("Important figure for Q3", "Finance Team")
        };
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Sheet1", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var actual = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.NotNull(actual.Note);
        Assert.Equal("Important figure for Q3", actual.Note.Text);
        Assert.Equal("Finance Team", actual.Note.Author);
    }

    [Fact]
    public void ConditionalFormatting_Roundtrip_In_Xlsx()
    {
        var redFill = Broiler.Graphics.Color.BColor.FromArgb(255, 255, 199, 206);
        var redText = Broiler.Graphics.Color.BColor.FromArgb(255, 156, 0, 6);
        var greenFill = Broiler.Graphics.Color.BColor.FromArgb(255, 198, 239, 206);
        var greenText = Broiler.Graphics.Color.BColor.FromArgb(255, 0, 97, 0);

        var rule1 = new ConditionalFormatRule(
            ConditionalFormatRuleType.CellIs,
            ConditionalFormatOperator.GreaterThan,
            Formula1: "100",
            Style: new ConditionalFormatStyle(Shading: greenFill, Foreground: greenText, Bold: true),
            Priority: 1);

        var rule2 = new ConditionalFormatRule(
            ConditionalFormatRuleType.ContainsText,
            Formula1: "Overdue",
            Style: new ConditionalFormatStyle(Shading: redFill, Foreground: redText),
            Priority: 2);

        var rule3 = new ConditionalFormatRule(
            ConditionalFormatRuleType.ColorScale,
            ColorScale: new ColorScaleConfiguration(
                Broiler.Graphics.Color.BColor.FromArgb(255, 255, 0, 0),
                Broiler.Graphics.Color.BColor.FromArgb(255, 0, 255, 0)),
            Priority: 3);

        var cf1 = new ConditionalFormat(
            [new CellRangeAddress(new CellAddress(0, 0), new CellAddress(9, 2))],
            [rule1, rule2]);

        var cf2 = new ConditionalFormat(
            [new CellRangeAddress(new CellAddress(0, 4), new CellAddress(9, 4))],
            [rule3]);

        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromNumber(150));
        var sheet = new SpreadsheetWorksheet("Report", [new SpreadsheetRow(0, [cell])])
        {
            ConditionalFormats = [cf1, cf2]
        };

        var workbook = new SpreadsheetWorkbook([sheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);
        Assert.NotNull(readSheet.ConditionalFormats);
        Assert.Equal(2, readSheet.ConditionalFormats.Count);

        var readCf1 = readSheet.ConditionalFormats[0];
        Assert.Single(readCf1.Ranges);
        Assert.Equal(0, readCf1.Ranges[0].StartRow);
        Assert.Equal(9, readCf1.Ranges[0].EndRow);
        Assert.Equal(0, readCf1.Ranges[0].StartCol);
        Assert.Equal(2, readCf1.Ranges[0].EndCol);
        Assert.Equal(2, readCf1.Rules.Count);

        var readRule1 = readCf1.Rules[0];
        Assert.Equal(ConditionalFormatRuleType.CellIs, readRule1.Type);
        Assert.Equal(ConditionalFormatOperator.GreaterThan, readRule1.Operator);
        Assert.Equal("100", readRule1.Formula1);
        Assert.NotNull(readRule1.Style);
        Assert.Equal(greenFill, readRule1.Style.Shading);
        Assert.Equal(greenText, readRule1.Style.Foreground);
        Assert.True(readRule1.Style.Bold);

        var readRule2 = readCf1.Rules[1];
        Assert.Equal(ConditionalFormatRuleType.ContainsText, readRule2.Type);
        Assert.Equal("Overdue", readRule2.Formula1);
        Assert.NotNull(readRule2.Style);
        Assert.Equal(redFill, readRule2.Style.Shading);
        Assert.Equal(redText, readRule2.Style.Foreground);

        var readCf2 = readSheet.ConditionalFormats[1];
        Assert.Single(readCf2.Rules);
        Assert.Equal(ConditionalFormatRuleType.ColorScale, readCf2.Rules[0].Type);
        Assert.NotNull(readCf2.Rules[0].ColorScale);
        Assert.Equal(Broiler.Graphics.Color.BColor.FromArgb(255, 255, 0, 0), readCf2.Rules[0].ColorScale!.MinColor);
        Assert.Equal(Broiler.Graphics.Color.BColor.FromArgb(255, 0, 255, 0), readCf2.Rules[0].ColorScale!.MaxColor);
    }

    [Fact]
    public void WrapText_Roundtrip_In_Xlsx()
    {
        var cells = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Wrapped text")) { WrapText = true },
            new(new CellAddress(0, 1), CellValue.FromText("Normal text")) { WrapText = false }
        };

        var row = new SpreadsheetRow(0, cells);
        var worksheet = new SpreadsheetWorksheet("Sheet1", [row]);
        var workbook = new SpreadsheetWorkbook([worksheet]);

        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);
        Assert.True(readSheet[0, 0]!.WrapText);
        Assert.False(readSheet[0, 1]!.WrapText);
    }

    [Fact]
    public void DataValidation_Roundtrip_In_Xlsx()
    {
        var dvList = new DataValidation(
            [new CellRangeAddress(new CellAddress(0, 0), new CellAddress(9, 0))],
            DataValidationType.List,
            Formula1: "\"Apples,Bananas,Cherries\"",
            AllowBlank: true,
            ShowDropdown: true,
            ShowInputMessage: true,
            InputTitle: "Choose a fruit",
            InputMessage: "Select from the list",
            ShowErrorMessage: true,
            ErrorTitle: "Invalid Fruit",
            ErrorMessage: "The entered fruit is not valid.",
            ErrorStyle: DataValidationErrorStyle.Stop);

        var dvNumber = new DataValidation(
            [new CellRangeAddress(new CellAddress(0, 1), new CellAddress(9, 1))],
            DataValidationType.WholeNumber,
            DataValidationOperator.Between,
            Formula1: "1",
            Formula2: "100",
            AllowBlank: false,
            ShowDropdown: false,
            ErrorStyle: DataValidationErrorStyle.Warning);

        var worksheet = new SpreadsheetWorksheet("Sheet1", [])
        {
            DataValidations = [dvList, dvNumber]
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);
        Assert.NotNull(readSheet.DataValidations);
        Assert.Equal(2, readSheet.DataValidations.Count);

        var readList = readSheet.DataValidations[0];
        Assert.Equal(DataValidationType.List, readList.Type);
        Assert.Equal("\"Apples,Bananas,Cherries\"", readList.Formula1);
        Assert.True(readList.AllowBlank);
        Assert.True(readList.ShowDropdown);
        Assert.True(readList.ShowInputMessage);
        Assert.Equal("Choose a fruit", readList.InputTitle);
        Assert.Equal("Select from the list", readList.InputMessage);
        Assert.True(readList.ShowErrorMessage);
        Assert.Equal("Invalid Fruit", readList.ErrorTitle);
        Assert.Equal("The entered fruit is not valid.", readList.ErrorMessage);
        Assert.Equal(DataValidationErrorStyle.Stop, readList.ErrorStyle);

        var readNumber = readSheet.DataValidations[1];
        Assert.Equal(DataValidationType.WholeNumber, readNumber.Type);
        Assert.Equal(DataValidationOperator.Between, readNumber.Operator);
        Assert.Equal("1", readNumber.Formula1);
        Assert.Equal("100", readNumber.Formula2);
        Assert.False(readNumber.AllowBlank);
        Assert.False(readNumber.ShowDropdown);
        Assert.Equal(DataValidationErrorStyle.Warning, readNumber.ErrorStyle);
    }

    [Fact]
    public void AutoFilter_And_HiddenRows_Roundtrip()
    {
        var row0 = new SpreadsheetRow(0, [
            new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Category")),
            new SpreadsheetCell(new CellAddress(0, 1), CellValue.FromText("Amount"))
        ]);
        var row1 = new SpreadsheetRow(1, [
            new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText("Food")),
            new SpreadsheetCell(new CellAddress(1, 1), CellValue.FromNumber(50))
        ], hidden: false);
        var row2 = new SpreadsheetRow(2, [
            new SpreadsheetCell(new CellAddress(2, 0), CellValue.FromText("Travel")),
            new SpreadsheetCell(new CellAddress(2, 1), CellValue.FromNumber(100))
        ], hidden: true);

        var af = new SpreadsheetAutoFilter(
            new CellRangeAddress(new CellAddress(0, 0), new CellAddress(2, 1)),
            [new SpreadsheetFilterColumn(0, ["Food"], includeBlanks: false)]);

        var worksheet = new SpreadsheetWorksheet("Sheet1", [row0, row1, row2])
        {
            AutoFilter = af
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

        Assert.Equal(3, readSheet.Rows.Count);
        Assert.False(readSheet.Rows[0].Hidden);
        Assert.False(readSheet.Rows[1].Hidden);
        Assert.True(readSheet.Rows[2].Hidden);

        Assert.NotNull(readSheet.AutoFilter);
        Assert.Equal("A1:B3", readSheet.AutoFilter!.Range.Format());
        var col0 = Assert.Single(readSheet.AutoFilter.Columns);
        Assert.Equal(0, col0.ColumnIndex);
        Assert.Equal(["Food"], col0.Values);
        Assert.False(col0.IncludeBlanks);
    }

    [Fact]
    public void Cell_Hyperlinks_External_And_Internal_Roundtrip()
    {
        var extCell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Example Site"))
        {
            Hyperlink = new CellHyperlink("https://example.com/docs", "Documentation")
        };
        var intCell = new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText("Jump to Sheet 2"))
        {
            Hyperlink = new CellHyperlink("Sheet2!B5", "Go to details")
        };

        var worksheet = new SpreadsheetWorksheet("Sheet1", [
            new SpreadsheetRow(0, [extCell]),
            new SpreadsheetRow(1, [intCell])
        ]);

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

        var readExt = readSheet[0, 0];
        Assert.NotNull(readExt);
        Assert.NotNull(readExt!.Hyperlink);
        Assert.Equal("https://example.com/docs", readExt.Hyperlink!.Target);
        Assert.Equal("Documentation", readExt.Hyperlink.Tooltip);
        Assert.False(readExt.Hyperlink.IsInternal);

        var readInt = readSheet[1, 0];
        Assert.NotNull(readInt);
        Assert.NotNull(readInt!.Hyperlink);
        Assert.Equal("Sheet2!B5", readInt.Hyperlink!.Target);
        Assert.Equal("Go to details", readInt.Hyperlink.Tooltip);
        Assert.True(readInt.Hyperlink.IsInternal);
    }

    [Fact]
    public void Outline_And_Grouping_Properties_Roundtrip()
    {
        var row0 = new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Group 1 Header"))], outlineLevel: 0, collapsed: false);
        var row1 = new SpreadsheetRow(1, [new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText("Detail 1"))], outlineLevel: 1, collapsed: true, hidden: true);
        var row2 = new SpreadsheetRow(2, [new SpreadsheetCell(new CellAddress(2, 0), CellValue.FromText("Sub-Detail 1"))], outlineLevel: 2, collapsed: true, hidden: true);
        var row3 = new SpreadsheetRow(3, [new SpreadsheetCell(new CellAddress(3, 0), CellValue.FromText("Summary"))], outlineLevel: 0, collapsed: false);

        var col0 = new SpreadsheetColumn(0, width: 80.0, hidden: false, outlineLevel: 0, collapsed: false);
        var col1 = new SpreadsheetColumn(1, width: 60.0, hidden: true, outlineLevel: 1, collapsed: true);

        var worksheet = new SpreadsheetWorksheet("Outlines", [row0, row1, row2, row3], [80.0, 60.0])
        {
            Columns = [col0, col1],
            SummaryRowsBelow = false,
            SummaryColumnsRight = false,
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

        Assert.False(readSheet.SummaryRowsBelow);
        Assert.False(readSheet.SummaryColumnsRight);

        Assert.Equal(4, readSheet.Rows.Count);
        Assert.Equal(0, readSheet.Rows[0].OutlineLevel);
        Assert.False(readSheet.Rows[0].Collapsed);
        Assert.False(readSheet.Rows[0].Hidden);

        Assert.Equal(1, readSheet.Rows[1].OutlineLevel);
        Assert.True(readSheet.Rows[1].Collapsed);
        Assert.True(readSheet.Rows[1].Hidden);

        Assert.Equal(2, readSheet.Rows[2].OutlineLevel);
        Assert.True(readSheet.Rows[2].Collapsed);
        Assert.True(readSheet.Rows[2].Hidden);

        Assert.NotNull(readSheet.Columns);
        var rCol1 = readSheet.Columns!.FirstOrDefault(c => c.ColumnIndex == 1);
        Assert.NotNull(rCol1);
        Assert.Equal(1, rCol1!.OutlineLevel);
        Assert.True(rCol1.Collapsed);
        Assert.True(rCol1.Hidden);
    }

    [Fact]
    public void Malformed_Root_Relationships_Reports_Diagnostic_Without_Unhandled_XmlException()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry rels = archive.CreateEntry("_rels/.rels");
            using (var writer = new StreamWriter(rels.Open(), Encoding.UTF8))
                writer.Write("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship");

            ZipArchiveEntry wb = archive.CreateEntry("xl/workbook.xml");
            using (var writer = new StreamWriter(wb.Open(), Encoding.UTF8))
                writer.Write("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheets/></workbook>");
        }

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        Assert.Contains(result.Diagnostics, d => d.Code == XlsxDiagnosticCodes.RelationshipsInvalid);
    }

    [Fact]
    public void NonSeekable_Stream_Exceeding_MaxDocumentBytes_Throws_LimitExceeded()
    {
        var workbook = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("S1", [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Payload"))])])]);
        using var buffer = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), buffer).Status);

        using var nonSeekable = new NonSeekableReadStream(buffer.ToArray());
        var options = new DocumentReadOptions(limits: new DocumentLimits(maxDocumentBytes: 32));
        Assert.Throws<DocumentLimitExceededException>(() => _codec.Read(nonSeekable, options));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("javascript:alert('Sheet1!A1')")]
    [InlineData("file:///etc/passwd")]
    [InlineData("report.pdf")]
    [InlineData("../secret.xlsx")]
    public void Disallowed_Cell_Hyperlinks_Are_Omitted_On_Write(string disallowed)
    {
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Click"))
        {
            Hyperlink = new CellHyperlink(disallowed, "Unsafe"),
        };
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Links", [new SpreadsheetRow(0, [cell])])]);

        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        SpreadsheetCell readCell = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.Equal("Click", readCell.Value.Text);
        Assert.Null(readCell.Hyperlink);
    }

    [Fact]
    public void Missing_Worksheet_Part_Reports_Partial_Alongside_Readable_Sheet_And_Rejected_When_None_Survive()
    {
        var wb = new SpreadsheetWorkbook([
            new SpreadsheetWorksheet("Keep", [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Alive"))])]),
            new SpreadsheetWorksheet("Lost", [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Gone"))])]),
        ]);
        using var partialStream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(wb.ToRichTextDocument(), partialStream).Status);
        using (var zip = new ZipArchive(partialStream, ZipArchiveMode.Update, leaveOpen: true))
            zip.GetEntry("xl/worksheets/sheet2.xml")!.Delete();

        partialStream.Position = 0;
        var partialResult = Assert.IsType<XlsxReadResult>(_codec.Read(partialStream));
        Assert.Equal(DocumentResultStatus.Partial, partialResult.Status);
        Assert.Contains(partialResult.Diagnostics, d => d.Code == XlsxDiagnosticCodes.MissingWorksheet);
        SpreadsheetWorksheet surviving = Assert.Single(partialResult.Workbook.Sheets);
        Assert.Equal("Keep", surviving.Name);
        Assert.Equal("Alive", surviving[0, 0]?.Value.Text);

        using var rejectedStream = new MemoryStream(partialStream.ToArray());
        using (var zip = new ZipArchive(rejectedStream, ZipArchiveMode.Update, leaveOpen: true))
            zip.GetEntry("xl/worksheets/sheet1.xml")!.Delete();

        rejectedStream.Position = 0;
        var rejectedResult = Assert.IsType<XlsxReadResult>(_codec.Read(rejectedStream));
        Assert.Equal(DocumentResultStatus.Rejected, rejectedResult.Status);
        Assert.Contains(rejectedResult.Diagnostics, d => d.Code == XlsxDiagnosticCodes.MissingWorksheet);
    }

    [Fact]
    public void Shared_Formulas_Translate_Relative_And_Mixed_References_And_Preserve_Quoted_Literals()
    {
        XlsxReadResult result = ReadWorksheetMarkup("""
            <sheetData>
              <row r="1">
                <c r="A1"><v>10</v></c>
                <c r="B1"><f t="shared" ref="B1:C2" si="0">A1+$D$1+E$1+$F1+LEN("A1")</f><v>15</v></c>
                <c r="C1"><f t="shared" si="0"/><v>25</v></c>
              </row>
              <row r="2">
                <c r="A2"><v>20</v></c>
                <c r="B2"><f t="shared" si="0"/><v>35</v></c>
                <c r="C2"><f t="shared" si="0"/><v>45</v></c>
                <c r="D2"><f t="shared" si="99"/><v>99</v></c>
              </row>
            </sheetData>
            """);

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == XlsxDiagnosticCodes.SharedFormulaInvalid);
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal("=A1+$D$1+E$1+$F1+LEN(\"A1\")", sheet["B1"]?.Formula);
        Assert.Equal("=B1+$D$1+F$1+$F1+LEN(\"A1\")", sheet["C1"]?.Formula);
        Assert.Equal("=A2+$D$1+E$1+$F2+LEN(\"A1\")", sheet["B2"]?.Formula);
        Assert.Equal("=B2+$D$1+F$1+$F2+LEN(\"A1\")", sheet["C2"]?.Formula);
        Assert.Null(sheet["D2"]?.Formula);
        Assert.Equal(99d, sheet["D2"]?.Value.Number);
    }

    [Fact]
    public void BuiltIn_DateTime_Format_22_And_General_Horizontal_Alignment_Follow_SpreadsheetML_Rules()
    {
        using var stream = new MemoryStream();
        RichTextDocument seed = RichTextDocument.FromParagraphs([RichTextParagraph.Plain("Seed")]);
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(seed, stream).Status);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("xl/styles.xml")!.Delete();
            using (Stream stylesStream = zip.CreateEntry("xl/styles.xml").Open())
            {
                XElement.Parse("""
                    <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                      <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
                      <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
                      <borders count="1"><border><left/><right/><top/><bottom/></border></borders>
                      <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
                      <cellXfs count="3">
                        <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                        <xf numFmtId="22" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="general"/></xf>
                        <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="left"/></xf>
                      </cellXfs>
                    </styleSheet>
                    """).Save(stylesStream);
            }

            zip.GetEntry("xl/worksheets/sheet1.xml")!.Delete();
            using (Stream sheetStream = zip.CreateEntry("xl/worksheets/sheet1.xml").Open())
            {
                XElement.Parse("""
                    <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                      <sheetData>
                        <row r="1">
                          <c r="A1" s="1"><v>45366.5</v></c>
                          <c r="B1" s="0" t="b"><v>1</v></c>
                          <c r="C1" s="0" t="e"><v>#DIV/0!</v></c>
                          <c r="D1" s="2"><v>42</v></c>
                          <c r="E1" s="0" t="inlineStr"><is><t>Hello</t></is></c>
                        </row>
                      </sheetData>
                    </worksheet>
                    """).Save(sheetStream);
            }
        }

        stream.Position = 0;
        var result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal("2024-03-15 12:00", sheet["A1"]?.CachedText);
        Assert.Equal(45366.5d, sheet["A1"]?.Value.Number);
        Assert.Equal(TextAlignment.Right, sheet["A1"]?.Alignment);
        Assert.Equal(TextAlignment.Center, sheet["B1"]?.Alignment);
        Assert.Equal(TextAlignment.Center, sheet["C1"]?.Alignment);
        Assert.Equal(TextAlignment.Left, sheet["D1"]?.Alignment);
        Assert.Equal(TextAlignment.Left, sheet["E1"]?.Alignment);
    }

    [Fact]
    public void Request_Overloads_Honor_Cancellation_And_Leave_Destination_Untouched()
    {
        var wb = new SpreadsheetWorkbook([
            new SpreadsheetWorksheet("S1", [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Data"))])])
        ]);
        using var written = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(wb.ToRichTextDocument(), written).Status);
        byte[] bytes = written.ToArray();

        using var cts = new System.Threading.CancellationTokenSource();
        var input = DocumentInput.FromStream(new CancellingReadStream(bytes, cts), leaveOpen: false);
        DocumentReadResult cancelledRead = _codec.Read(new DocumentReadRequest(input, cancellationToken: cts.Token));
        Assert.Equal(DocumentResultStatus.Rejected, cancelledRead.Status);
        Assert.Contains(cancelledRead.Diagnostics, d => d.Code == DocumentDiagnosticCodes.Cancelled);

        using var writeCts = new System.Threading.CancellationTokenSource();
        writeCts.Cancel();
        using var dest = new MemoryStream();
        DocumentWriteResult cancelledWrite = _codec.Write(new DocumentWriteRequest(wb.ToRichTextDocument(), dest, cancellationToken: writeCts.Token));
        Assert.Equal(DocumentResultStatus.Rejected, cancelledWrite.Status);
        Assert.Equal(0, dest.Length);
    }

    private sealed class CancellingReadStream(byte[] bytes, System.Threading.CancellationTokenSource cts) : Stream
    {
        private int _offset;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_offset >= bytes.Length)
                return 0;
            int n = Math.Min(16, Math.Min(count, bytes.Length - _offset));
            Array.Copy(bytes, _offset, buffer, offset, n);
            _offset += n;
            cts.Cancel();
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class NonSeekableReadStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes, writable: false);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
