using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

public sealed class OdsCodecTests
{
    private readonly OdsDocumentCodec _codec = new();

    [Fact]
    public void Cell_Font_Borders_And_Alignment_Survive_On_A_Blank_Cell()
    {
        var color = Broiler.Graphics.Color.BColor.FromArgb(51, 102, 153);
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.Empty)
        {
            Font = new InlineStyle { FontFamily = "Arial", FontSize = 15, Bold = true, Foreground = color },
            Borders = CellBorders.All(new TableBorder(color, 1.5, TableBorderStyle.Dashed)),
            Alignment = TextAlignment.Right,
            VerticalAlignment = CellVerticalAlignment.Center,
        };
        var workbook = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("Styles", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;

        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var actual = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.True(actual.Value.IsEmpty);
        Assert.Equal(cell.Font, actual.Font);
        Assert.Equal(cell.Borders, actual.Borders);
        Assert.Equal(cell.Alignment, actual.Alignment);
        Assert.Equal(cell.VerticalAlignment, actual.VerticalAlignment);
    }

    [Theory]
    [InlineData("Arial", 10f)]
    [InlineData("Times New Roman", 12f)]
    [InlineData("Liberation Sans", 10.5f)]
    [InlineData("Liberation Sans", 10f)] // Calc's own, which needs no saying.
    public void Cells_Without_A_Font_Keep_The_One_Their_Document_Has(string family, float size)
    {
        var plain = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("plain"));
        var own = new SpreadsheetCell(new CellAddress(0, 1), CellValue.FromText("own")) { Font = new InlineStyle { FontFamily = "Georgia", FontSize = 9 } };
        RichTextDocument source = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("Fonts", [new SpreadsheetRow(0, [plain, own])])]).ToRichTextDocument();
        source = source.WithStyleDefaults(source.StyleDefaults with { FontFamily = family, FontSizePoints = size });
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(source, stream).Status);
        stream.Position = 0;

        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));

        Assert.Equal((family, size), (result.Document.StyleDefaults.FontFamily, result.Document.StyleDefaults.FontSizePoints));
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        // Still the document's and not the cell's: an ODS saved again stays as it was.
        Assert.Equal((null, null), (sheet[0, 0]!.Font.FontFamily, sheet[0, 0]!.Font.FontSize));
        Assert.Equal(("Georgia", 9f), (sheet[0, 1]!.Font.FontFamily, sheet[0, 1]!.Font.FontSize));
    }

    [Fact]
    public void Plain_Top_Aligned_Text_And_A_Left_Aligned_Number_Survive_The_Calc_Defaults()
    {
        // A cell with no style reads as Calc shows it: text at the foot of the
        // cell, a number to the right. The model's plain cell is top-aligned,
        // and a number may be left-aligned, so the writer has to say so; it
        // gave neither a style, and both came back as Calc's defaults.
        var text = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("plain"));
        var number = new SpreadsheetCell(new CellAddress(0, 1), CellValue.FromNumber(42)) { Alignment = TextAlignment.Left };
        var right = new SpreadsheetCell(new CellAddress(0, 2), CellValue.FromNumber(7)) { Alignment = TextAlignment.Right };
        var workbook = new SpreadsheetWorkbook(
            [new SpreadsheetWorksheet("Defaults", [new SpreadsheetRow(0, [text, number, right])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;

        SpreadsheetWorksheet sheet = Assert.Single(Assert.IsType<OdsReadResult>(_codec.Read(stream)).Workbook.Sheets);
        Assert.Equal(CellVerticalAlignment.Top, sheet[0, 0]!.VerticalAlignment);
        Assert.Equal(TextAlignment.Left, sheet[0, 0]!.Alignment);
        Assert.Equal(TextAlignment.Left, sheet[0, 1]!.Alignment);
        Assert.Equal(TextAlignment.Right, sheet[0, 2]!.Alignment);
    }

    [Fact]
    public void Format_Descriptor_Matches_Expected_Extensions_And_Mime_Type()
    {
        Assert.Equal("ODS", _codec.Descriptor.Name);
        Assert.True(_codec.Descriptor.MatchesExtension(".ods"));
        Assert.True(_codec.Descriptor.MatchesExtension(".ots"));
        Assert.True(_codec.Descriptor.MatchesMimeType("application/vnd.oasis.opendocument.spreadsheet"));
    }

    [Fact]
    public void Probe_Recognizes_Uncompressed_MimeType_Entry()
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using var s = entry.Open();
            s.Write(Encoding.ASCII.GetBytes("application/vnd.oasis.opendocument.spreadsheet"));
        }
        ms.Position = 0;

        byte[] prefix = new byte[Math.Min(ms.Length, 4096)];
        ms.ReadExactly(prefix);

        var request = new DocumentProbeRequest(prefix, DocumentSourceHints.Empty);
        DocumentProbeResult result = _codec.Probe(request);

        Assert.True(result.IsMatch);
        Assert.Equal(DocumentProbeConfidence.Certain, result.Confidence);
        Assert.Equal("ODS", result.FormatName);
    }

    [Fact]
    public void Probe_Matches_With_Extension_Hint_On_Zip_Header()
    {
        byte[] zipHeader = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00, 0x00];
        var hints = new DocumentSourceHints("budget.ods", "application/vnd.oasis.opendocument.spreadsheet");
        var request = new DocumentProbeRequest(zipHeader, hints);

        DocumentProbeResult result = _codec.Probe(request);

        Assert.True(result.IsMatch);
        Assert.Equal(DocumentProbeConfidence.High, result.Confidence);
    }

    [Fact]
    public void Roundtrip_Preserves_Styles_And_Dimensions()
    {
        var fill = Broiler.Graphics.Color.BColor.FromArgb(34, 102, 153);
        var row = new SpreadsheetRow(0,
        [
            new(new CellAddress(0, 0), CellValue.FromNumber(450.75), formula: "=450+0.75",
                numberFormat: "$#,##0.00", columnSpan: 2, shading: fill),
            new(new CellAddress(0, 2), CellValue.FromNumber(0.25), numberFormat: "0.0%"),
            new(new CellAddress(0, 3), CellValue.Empty, shading: fill)
        ], height: 24);
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Styled", [row], [80, 90, 100, 110])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        using (var content = archive.GetEntry("content.xml")!.Open())
        {
            var xml = System.Xml.Linq.XElement.Load(content);
            Assert.Equal("urn:oasis:names:tc:opendocument:xmlns:of:1.2",
                xml.GetNamespaceOfPrefix("of")?.NamespaceName);
        }

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(new double[] { 80, 90, 100, 110 }, sheet.ColumnWidths);
        Assert.Equal(24d, Assert.Single(sheet.Rows).Height);
        Assert.Equal("$#,##0.00", sheet[0, 0]?.NumberFormat);
        Assert.Equal(450.75, sheet[0, 0]?.Value.Number);
        Assert.Equal("=450+0.75", sheet[0, 0]?.Formula);
        Assert.Equal(2, sheet[0, 0]?.ColumnSpan);
        Assert.Equal(fill, sheet[0, 0]?.Shading);
        Assert.Equal("0.0%", sheet[0, 2]?.NumberFormat);
        Assert.Equal(fill, sheet[0, 3]?.Shading);
        Assert.True(sheet[0, 3]?.Value.IsEmpty);
    }

    [Theory]
    [InlineData(45000d, "yyyy-mm-dd")]
    [InlineData(45000d, "dd.mm.yyyy")]
    [InlineData(45000d, "mm/dd/yyyy")]
    [InlineData(45300d, @"yyyy\-mm\-dd")]
    [InlineData(45300d, @"dd\.mm\.yyyy")]
    [InlineData(45300d, @"mm\/dd\/yyyy")]
    [InlineData(59.5d, "yyyy-mm-dd")]
    public void Date_Format_Roundtrips_With_Its_Numeric_Value(double serial, string format)
    {
        var row = new SpreadsheetRow(0,
            [new(new CellAddress(0, 0), CellValue.FromNumber(serial), numberFormat: format)]);
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Dates", [row])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var cell = result.Workbook.Sheets[0][0, 0];
        Assert.Equal(serial, cell?.Value.Number);
        Assert.Equal(format.Replace("\\", "", StringComparison.Ordinal), cell?.NumberFormat);
    }

    [Fact]
    public void Iso_Date_Uses_The_Explicit_Null_Date_Without_Changing_Ordinary_Numbers()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:number="urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0">
              <office:automatic-styles>
                <number:date-style style:name="iso"><number:year number:style="long"/><number:text>-</number:text><number:month number:style="long"/><number:text>-</number:text><number:day number:style="long"/></number:date-style>
                <style:style style:name="date" style:family="table-cell" style:data-style-name="iso"/>
              </office:automatic-styles>
              <office:body><office:spreadsheet>
                <table:calculation-settings><table:null-date table:date-value="1904-01-01"/></table:calculation-settings>
                <table:table table:name="Dates"><table:table-column table:default-cell-style-name="date"/><table:table-column/><table:table-row>
                  <table:table-cell table:number-columns-repeated="2" office:value-type="float" office:value="0"/>
                </table:table-row></table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(1462d, sheet[0, 0]?.Value.Number);
        Assert.Equal("yyyy-mm-dd", sheet[0, 0]?.NumberFormat);
        Assert.Equal(0d, sheet[0, 1]?.Value.Number);
    }

    [Fact]
    public void Unsupported_Number_Format_Reports_Loss_And_Preserves_Value()
    {
        var row = new SpreadsheetRow(0,
            [new(new CellAddress(0, 0), CellValue.FromNumber(45000), numberFormat: "dddd, mmmm d")]);
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Dates", [row])]);
        using var stream = new MemoryStream();
        var written = _codec.Write(workbook.ToRichTextDocument(), stream);
        Assert.Contains(written.Diagnostics, d => d.Code == OdsDiagnosticCodes.NumberFormatUnsupported);

        stream.Position = 0;
        var read = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(45000d, read.Workbook.Sheets[0][0, 0]?.Value.Number);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public void Repeated_Cells_Share_The_Workbook_Expansion_Allowance(int limit, bool fits)
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0">
              <office:body><office:spreadsheet>
                <table:table table:name="First">
                  <table:table-row><table:table-cell table:number-columns-repeated="2"
                      office:value-type="float" office:value="7"/></table:table-row>
                </table:table>
                <table:table table:name="Second">
                  <table:table-row><table:table-cell office:value-type="float"
                      office:value="9"/></table:table-row>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        stream.Position = 0;

        var options = new DocumentReadOptions(new DocumentLimits(maxParagraphCount: limit));
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream, options));

        Assert.Equal(2, result.Workbook.Sheets.Count);
        Assert.Equal(7d, result.Workbook.Sheets[0]["A1"]?.Value.Number);
        Assert.Equal(7d, result.Workbook.Sheets[0]["B1"]?.Value.Number);
        if (fits)
        {
            Assert.Equal(DocumentResultStatus.Success, result.Status);
            Assert.Equal(9d, result.Workbook.Sheets[1]["A1"]?.Value.Number);
            Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == OdsDiagnosticCodes.GridExpansionLimit);
        }
        else
        {
            Assert.Equal(DocumentResultStatus.Partial, result.Status);
            Assert.Null(result.Workbook.Sheets[1]["A1"]);
            Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == OdsDiagnosticCodes.GridExpansionLimit);
        }
    }

    [Fact]
    public void Roundtrip_Single_Sheet_With_Mixed_Cell_Types_And_Formulas()
    {
        var cells = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Category")),
            new(new CellAddress(0, 1), CellValue.FromText("Amount")),
            new(new CellAddress(0, 2), CellValue.FromText("Approved")),
            new(new CellAddress(1, 0), CellValue.FromText("Travel")),
            new(new CellAddress(1, 1), CellValue.FromNumber(450.75)),
            new(new CellAddress(1, 2), CellValue.FromBoolean(true)),
            new(new CellAddress(2, 0), CellValue.FromText("Total")),
            new(new CellAddress(2, 1), CellValue.FromNumber(450.75), formula: "=SUM(B2:B2)")
        };

        var row0 = new SpreadsheetRow(0, cells.GetRange(0, 3));
        var row1 = new SpreadsheetRow(1, cells.GetRange(3, 3));
        var row2 = new SpreadsheetRow(2, cells.GetRange(6, 2));

        var sheet = new SpreadsheetWorksheet("Expenses", [row0, row1, row2]);
        var workbook = new SpreadsheetWorkbook([sheet]);

        RichTextDocument originalDoc = workbook.ToRichTextDocument();

        // Write
        using var stream = new MemoryStream();
        DocumentWriteResult writeResult = _codec.Write(originalDoc, stream);
        Assert.Equal(DocumentResultStatus.Success, writeResult.Status);
        Assert.True(stream.Length > 0);

        // Verify mimetype is first entry
        stream.Position = 0;
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        {
            Assert.Equal("mimetype", archive.Entries[0].FullName);
        }

        // Read back
        stream.Position = 0;
        DocumentReadResult readResult = _codec.Read(stream);

        Assert.Equal(DocumentResultStatus.Success, readResult.Status);
        Assert.IsType<OdsReadResult>(readResult);

        var odsResult = (OdsReadResult)readResult;
        SpreadsheetWorkbook readWb = odsResult.Workbook;

        Assert.Single(readWb.Sheets);
        SpreadsheetWorksheet readSheet = readWb.Sheets[0];
        Assert.Equal("Expenses", readSheet.Name);
        Assert.Equal(3, readSheet.RowCount);

        Assert.Equal("Travel", readSheet[1, 0]?.CachedText);
        Assert.Equal(450.75, readSheet[1, 1]?.Value.Number);
        Assert.True(readSheet[1, 2]?.Value.Boolean);
        Assert.Equal("=SUM(B2:B2)", readSheet[2, 1]?.Formula);

        // Verify document table mapping
        Assert.Single(readResult.Document.Tables);
        DocumentTable table = readResult.Document.Tables[0];
        Assert.Equal("Expenses", table.Name);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal("=SUM(B2:B2)", table.Rows[2].Cells[1].Formula);
    }

    [Fact]
    public void Roundtrip_Multiple_Sheets_With_Merged_Cells()
    {
        var cells1 = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Overview"), columnSpan: 2, rowSpan: 1),
            new(new CellAddress(1, 0), CellValue.FromText("Alpha")),
            new(new CellAddress(1, 1), CellValue.FromNumber(42.0))
        };
        var sheet1 = new SpreadsheetWorksheet("OverviewSheet", [
            new SpreadsheetRow(0, [cells1[0]]),
            new SpreadsheetRow(1, cells1.GetRange(1, 2))
        ]);

        var cells2 = new List<SpreadsheetCell>
        {
            new(new CellAddress(0, 0), CellValue.FromText("Details")),
            new(new CellAddress(1, 0), CellValue.FromText("Line Item 1"))
        };
        var sheet2 = new SpreadsheetWorksheet("DetailsSheet", [
            new SpreadsheetRow(0, [cells2[0]]),
            new SpreadsheetRow(1, [cells2[1]])
        ]);

        var workbook = new SpreadsheetWorkbook([sheet1, sheet2]);
        RichTextDocument doc = workbook.ToRichTextDocument();

        using var stream = new MemoryStream();
        _codec.Write(doc, stream);

        stream.Position = 0;
        var readResult = (OdsReadResult)_codec.Read(stream);

        Assert.Equal(2, readResult.Workbook.Sheets.Count);
        Assert.Equal("OverviewSheet", readResult.Workbook.Sheets[0].Name);
        Assert.Equal("DetailsSheet", readResult.Workbook.Sheets[1].Name);

        SpreadsheetCell? mergedCell = readResult.Workbook.Sheets[0][0, 0];
        Assert.NotNull(mergedCell);
        Assert.Equal("Overview", mergedCell.CachedText);
        Assert.Equal(2, mergedCell.ColumnSpan);

        Assert.Equal(2, readResult.Document.Tables.Count);
        Assert.Equal("OverviewSheet", readResult.Document.Tables[0].Name);
        Assert.Equal("DetailsSheet", readResult.Document.Tables[1].Name);
    }

    [Fact]
    public void Merge_Coverage_Carries_Across_Emitted_Rows_And_Expires()
    {
        var worksheet = new SpreadsheetWorksheet("Merged", [
            new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 1),
                CellValue.FromText("Anchor"), columnSpan: 2, rowSpan: 3)]),
            new SpreadsheetRow(1, [new SpreadsheetCell(new CellAddress(1, 3), CellValue.FromNumber(21))]),
            new SpreadsheetRow(2, [new SpreadsheetCell(new CellAddress(2, 3), CellValue.FromNumber(31))]),
            new SpreadsheetRow(3, [new SpreadsheetCell(new CellAddress(3, 1), CellValue.FromNumber(41))]),
        ]);
        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        using (Stream content = zip.GetEntry("content.xml")!.Open())
        {
            XDocument xml = XDocument.Load(content);
            Assert.Collection(xml.Descendants(OdsNamespaces.Table + "table-row"),
                row => Assert.Equal(["table-cell", "table-cell", "covered-table-cell"], Slots(row)),
                row => Assert.Equal(["table-cell", "covered-table-cell", "covered-table-cell", "table-cell"], Slots(row)),
                row => Assert.Equal(["table-cell", "covered-table-cell", "covered-table-cell", "table-cell"], Slots(row)),
                row => Assert.Equal(["table-cell", "table-cell"], Slots(row)));
        }
        stream.Position = 0;

        var read = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        SpreadsheetWorksheet result = Assert.Single(read.Workbook.Sheets);
        Assert.Equal(2, result["B1"]?.ColumnSpan);
        Assert.Equal(3, result["B1"]?.RowSpan);
        Assert.Equal(21d, result["D2"]?.Value.Number);
        Assert.Equal(31d, result["D3"]?.Value.Number);
        Assert.Equal(41d, result["B4"]?.Value.Number);

        static IEnumerable<string> Slots(XElement row) => row.Elements().Select(cell => cell.Name.LocalName);
    }

    [Fact]
    public void Read_Corrupt_Zip_Returns_Rejected_Status_With_Diagnostic()
    {
        byte[] junk = [0x50, 0x4B, 0x03, 0x04, 0xAA, 0xBB, 0xCC, 0xDD];
        using var stream = new MemoryStream(junk);

        DocumentReadResult result = _codec.Read(stream);

        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == "ods.corrupt");
    }

    [Fact]
    public void Roundtrip_Preserves_Interior_Empty_Rows_And_Trims_Trailing_Empty_Rows()
    {
        RichTextDocument doc = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("First."),
            RichTextParagraph.Empty,
            RichTextParagraph.Plain("Third."),
            RichTextParagraph.Empty,
            RichTextParagraph.Plain("Last.")
        ]);

        using var stream = new MemoryStream();
        _codec.Write(doc, stream);

        stream.Position = 0;
        var readResult = (OdsReadResult)_codec.Read(stream);

        Assert.Equal(5, readResult.Document.ParagraphCount);
        Assert.Equal("First.", readResult.Document.Paragraphs[0].Text);
        Assert.Equal("", readResult.Document.Paragraphs[1].Text);
        Assert.Equal("Third.", readResult.Document.Paragraphs[2].Text);
        Assert.Equal("", readResult.Document.Paragraphs[3].Text);
        Assert.Equal("Last.", readResult.Document.Paragraphs[4].Text);
    }

    [Fact]
    public void Cell_Notes_Roundtrip_In_Ods()
    {
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Reviewed"))
        {
            Note = new CellNote("Checked and verified by auditor", "Auditor")
        };
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Sheet1", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var actual = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.NotNull(actual.Note);
        Assert.Equal("Checked and verified by auditor", actual.Note.Text);
        Assert.Equal("Auditor", actual.Note.Author);
    }

    [Fact]
    public void ConditionalFormatting_Roundtrip_In_Ods()
    {
        var redFill = Broiler.Graphics.Color.BColor.FromArgb(255, 255, 199, 206);
        var redText = Broiler.Graphics.Color.BColor.FromArgb(255, 156, 0, 6);
        var greenFill = Broiler.Graphics.Color.BColor.FromArgb(255, 198, 239, 206);
        var greenText = Broiler.Graphics.Color.BColor.FromArgb(255, 0, 97, 0);

        var rule1 = new ConditionalFormatRule(
            ConditionalFormatRuleType.CellIs,
            ConditionalFormatOperator.GreaterThan,
            Formula1: "100",
            Style: new ConditionalFormatStyle(Shading: greenFill, Foreground: greenText, Bold: true));

        var rule2 = new ConditionalFormatRule(
            ConditionalFormatRuleType.ContainsText,
            Formula1: "Overdue",
            Style: new ConditionalFormatStyle(Shading: redFill, Foreground: redText));

        var rule3 = new ConditionalFormatRule(
            ConditionalFormatRuleType.ColorScale,
            ColorScale: new ColorScaleConfiguration(
                Broiler.Graphics.Color.BColor.FromArgb(255, 255, 0, 0),
                Broiler.Graphics.Color.BColor.FromArgb(255, 0, 255, 0)));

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
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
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
    public void DataValidation_Roundtrip_In_Ods()
    {
        var dvList = new DataValidation(
            [new CellRangeAddress(new CellAddress(0, 0), new CellAddress(4, 0))],
            DataValidationType.List,
            Formula1: "\"Red,Green,Blue\"",
            AllowBlank: true,
            ShowDropdown: true,
            ShowInputMessage: true,
            InputTitle: "Color",
            InputMessage: "Choose a color",
            ShowErrorMessage: true,
            ErrorTitle: "Invalid",
            ErrorMessage: "Not a valid color",
            ErrorStyle: DataValidationErrorStyle.Stop);

        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Red"));
        var worksheet = new SpreadsheetWorksheet("Sheet1", [new SpreadsheetRow(0, [cell])])
        {
            DataValidations = [dvList]
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);
        Assert.NotNull(readSheet.DataValidations);
        Assert.Single(readSheet.DataValidations);

        var readList = readSheet.DataValidations[0];
        Assert.Equal(DataValidationType.List, readList.Type);
        Assert.Equal("\"Red,Green,Blue\"", readList.Formula1);
        Assert.True(readList.AllowBlank);
        Assert.True(readList.ShowDropdown);
        Assert.True(readList.ShowInputMessage);
        Assert.Equal("Color", readList.InputTitle);
        Assert.Equal("Choose a color", readList.InputMessage);
        Assert.True(readList.ShowErrorMessage);
        Assert.Equal("Invalid", readList.ErrorTitle);
        Assert.Equal("Not a valid color", readList.ErrorMessage);
        Assert.Equal(DataValidationErrorStyle.Stop, readList.ErrorStyle);
    }

    [Fact]
    public void Validation_Ranges_Keep_Their_Targets_And_Later_Rules_Win_On_Emitted_Cells()
    {
        var broad = new DataValidation([new CellRangeAddress(new CellAddress(0, 0), new CellAddress(127, 2))],
            DataValidationType.List, Formula1: "\"Red,Green\"");
        var narrow = new DataValidation([new CellRangeAddress(new CellAddress(0, 1), new CellAddress(0, 1))],
            DataValidationType.List, Formula1: "\"Blue\"");
        var sheet = new SpreadsheetWorksheet("Colors", [new SpreadsheetRow(0,
            [new(new CellAddress(0, 0), CellValue.FromText("Red")),
             new(new CellAddress(0, 1), CellValue.FromText("Blue"))])])
        {
            DataValidations = [broad, narrow],
        };
        using var stream = new MemoryStream();
        var workbook = new SpreadsheetWorkbook([sheet]);
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;

        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream content = zip.GetEntry("content.xml")!.Open();
        XDocument xml = XDocument.Load(content);
        Assert.Collection(xml.Descendants(OdsNamespaces.Table + "content-validation"),
            first => Assert.Equal("A1:C128", (string?)first.Attribute(OdsNamespaces.Calcext + "target-range-address")),
            second => Assert.Equal(narrow.Ranges[0].Format(), (string?)second.Attribute(OdsNamespaces.Calcext + "target-range-address")));
        Assert.Collection(xml.Descendants(OdsNamespaces.Table + "table-cell"),
            first => Assert.Equal("val_0", (string?)first.Attribute(OdsNamespaces.Table + "content-validation-name")),
            second => Assert.Equal("val_1", (string?)second.Attribute(OdsNamespaces.Table + "content-validation-name")));
    }

    [Fact]
    public void AutoFilter_And_HiddenRows_Roundtrip()
    {
        var row0 = new SpreadsheetRow(0, [
            new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Dept")),
            new SpreadsheetCell(new CellAddress(0, 1), CellValue.FromText("Headcount"))
        ]);
        var row1 = new SpreadsheetRow(1, [
            new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText("Engineering")),
            new SpreadsheetCell(new CellAddress(1, 1), CellValue.FromNumber(42))
        ], hidden: false);
        var row2 = new SpreadsheetRow(2, [
            new SpreadsheetCell(new CellAddress(2, 0), CellValue.FromText("Marketing")),
            new SpreadsheetCell(new CellAddress(2, 1), CellValue.FromNumber(15))
        ], hidden: true);

        var af = new SpreadsheetAutoFilter(
            new CellRangeAddress(new CellAddress(0, 0), new CellAddress(2, 1)),
            [new SpreadsheetFilterColumn(0, ["Engineering"])]);

        var worksheet = new SpreadsheetWorksheet("Team", [row0, row1, row2])
        {
            AutoFilter = af
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

        Assert.Equal(3, readSheet.Rows.Count);
        Assert.False(readSheet.Rows[0].Hidden);
        Assert.False(readSheet.Rows[1].Hidden);
        Assert.True(readSheet.Rows[2].Hidden);

        Assert.NotNull(readSheet.AutoFilter);
        Assert.Equal("A1:B3", readSheet.AutoFilter!.Range.Format());
        var col0 = Assert.Single(readSheet.AutoFilter.Columns);
        Assert.Equal(0, col0.ColumnIndex);
        Assert.Equal(["Engineering"], col0.Values);
    }

    [Fact]
    public void Cell_Hyperlinks_Roundtrip()
    {
        var extCell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("OpenDocument Spec"))
        {
            Hyperlink = new CellHyperlink("https://docs.oasis-open.org/office/v1.2", "ODF Specification")
        };
        var intCell = new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText("Sheet Link"))
        {
            Hyperlink = new CellHyperlink("#Sheet2.A1", "Internal Link")
        };

        var worksheet = new SpreadsheetWorksheet("Sheet1", [
            new SpreadsheetRow(0, [extCell]),
            new SpreadsheetRow(1, [intCell])
        ]);

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

        var readExt = readSheet[0, 0];
        Assert.NotNull(readExt);
        Assert.NotNull(readExt!.Hyperlink);
        Assert.Equal("https://docs.oasis-open.org/office/v1.2", readExt.Hyperlink!.Target);
        Assert.Equal("ODF Specification", readExt.Hyperlink.Tooltip);

        var readInt = readSheet[1, 0];
        Assert.NotNull(readInt);
        Assert.NotNull(readInt!.Hyperlink);
        Assert.Equal("#Sheet2.A1", readInt.Hyperlink!.Target);
        Assert.Equal("Internal Link", readInt.Hyperlink.Tooltip);
    }

    [Fact]
    public void A_Hidden_Column_Without_A_Width_Stays_Hidden()
    {
        var worksheet = new SpreadsheetWorksheet("Hidden",
            [new SpreadsheetRow(0, [.. Enumerable.Range(0, 3).Select(column => new SpreadsheetCell(new CellAddress(0, column), CellValue.FromText("text")))])], [80.0, 0.0, 60.0])
        {
            Columns = [new SpreadsheetColumn(1, width: 0.0, hidden: true)],
        };
        using var stream = new MemoryStream();
        _codec.Write(new SpreadsheetWorkbook([worksheet]).ToRichTextDocument(), stream);

        stream.Position = 0;
        SpreadsheetWorksheet read = Assert.Single(Assert.IsType<OdsReadResult>(_codec.Read(stream)).Workbook.Sheets);

        // ODF has no width of 0, so the usual one stands there, for when the column is shown again.
        Assert.Equal([80.0, 64.0, 60.0], read.ColumnWidths.Select(width => Math.Round(width, 1)));
        SpreadsheetColumn hidden = Assert.Single(read.Columns!);
        Assert.Equal((1, true), (hidden.ColumnIndex, hidden.Hidden));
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
        };

        var workbook = new SpreadsheetWorkbook([worksheet]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        var readSheet = Assert.Single(result.Workbook.Sheets);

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
    public void Probe_Detects_Ots_Template_And_Flat_Fods()
    {
        using (var otsStream = new MemoryStream())
        {
            using (var archive = new ZipArchive(otsStream, ZipArchiveMode.Create, leaveOpen: true))
            {
                ZipArchiveEntry mime = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using var writer = new StreamWriter(mime.Open(), new UTF8Encoding(false));
                writer.Write("application/vnd.oasis.opendocument.spreadsheet-template");
            }

            byte[] otsPrefix = otsStream.ToArray();
            DocumentProbeResult otsProbe = _codec.Probe(new DocumentProbeRequest(otsPrefix, new DocumentSourceHints(fileName: "template.ots")));
            Assert.True(otsProbe.IsMatch);
            Assert.Equal(DocumentProbeConfidence.High, otsProbe.Confidence);
        }

        byte[] fodsPrefix = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
            "office:mimetype=\"application/vnd.oasis.opendocument.spreadsheet\"><office:body/></office:document>");
        DocumentProbeResult fodsProbe = _codec.Probe(new DocumentProbeRequest(fodsPrefix, new DocumentSourceHints(fileName: "sheet.fods")));
        Assert.True(fodsProbe.IsMatch);
        Assert.Equal(DocumentProbeConfidence.Certain, fodsProbe.Confidence);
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
    [InlineData("javascript:alert('Sheet1.A1')")]
    [InlineData("file:///etc/passwd")]
    [InlineData("report.pdf")]
    [InlineData("../secret.ods")]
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
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        SpreadsheetCell readCell = Assert.Single(result.Workbook.Sheets)[0, 0]!;
        Assert.Equal("Click", readCell.Value.Text);
        Assert.Null(readCell.Hyperlink);
    }

    [Fact]
    public void Encrypted_Manifest_Is_Rejected_With_Corrupt_Diagnostic()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry mime = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var writer = new StreamWriter(mime.Open(), new UTF8Encoding(false)))
                writer.Write("application/vnd.oasis.opendocument.spreadsheet");

            ZipArchiveEntry manifest = archive.CreateEntry("META-INF/manifest.xml");
            using (var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false)))
            {
                writer.Write(
                    "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\">" +
                    "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\">" +
                    "<manifest:encryption-data/>" +
                    "</manifest:file-entry></manifest:manifest>");
            }

            ZipArchiveEntry content = archive.CreateEntry("content.xml");
            using (var writer = new StreamWriter(content.Open(), new UTF8Encoding(false)))
            {
                writer.Write(
                    "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\">" +
                    "<office:body><office:spreadsheet/></office:body></office:document-content>");
            }
        }

        stream.Position = 0;
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == OdsDiagnosticCodes.Corrupt);
    }

    [Fact]
    public void Shared_Conditional_Format_Style_And_Quoted_Dotted_Sheet_Range_Roundtrip()
    {
        var range1 = new CellRangeAddress(new CellAddress(0, 0), new CellAddress(1, 1));
        var range2 = new CellRangeAddress(new CellAddress(0, 2), new CellAddress(1, 3));
        var sharedStyle = new ConditionalFormatStyle
        {
            Shading = Broiler.Graphics.Color.BColor.FromArgb(255, 235, 156),
            Bold = true,
        };
        var cf1 = new ConditionalFormat(
            [range1],
            [new ConditionalFormatRule(ConditionalFormatRuleType.CellIs)
            {
                Operator = ConditionalFormatOperator.GreaterThan,
                Formula1 = "10",
                Style = sharedStyle,
            }]);
        var cf2 = new ConditionalFormat(
            [range2],
            [new ConditionalFormatRule(ConditionalFormatRuleType.CellIs)
            {
                Operator = ConditionalFormatOperator.LessThan,
                Formula1 = "0",
                Style = sharedStyle,
            }]);

        var sheet = new SpreadsheetWorksheet(
            "Q1.Sales",
            [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromNumber(15))])])
        {
            ConditionalFormats = [cf1, cf2],
        };

        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(new SpreadsheetWorkbook([sheet]).ToRichTextDocument(), stream).Status);

        using (var archive = new ZipArchive(new MemoryStream(stream.ToArray()), ZipArchiveMode.Read))
        {
            ZipArchiveEntry? contentEntry = archive.GetEntry("content.xml");
            Assert.NotNull(contentEntry);
            using var reader = new StreamReader(contentEntry!.Open(), Encoding.UTF8);
            string xml = reader.ReadToEnd();
            Assert.Contains("'Q1.Sales'.A1:'Q1.Sales'.B2", xml, StringComparison.Ordinal);
        }

        stream.Position = 0;
        var readResult = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        SpreadsheetWorksheet readSheet = Assert.Single(readResult.Workbook.Sheets);
        Assert.NotNull(readSheet.ConditionalFormats);
        Assert.Equal(2, readSheet.ConditionalFormats!.Count);
        Assert.Equal(range1, Assert.Single(readSheet.ConditionalFormats[0].Ranges));
        Assert.Equal(range2, Assert.Single(readSheet.ConditionalFormats[1].Ranges));
    }

    [Fact]
    public void Sparse_Row_And_Column_Repeats_Preserve_Logical_Addresses_Without_Wasting_Budget()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0">
              <office:body><office:spreadsheet>
                <table:table table:name="Sparse">
                  <table:table-column table:number-columns-repeated="1500"/>
                  <table:table-column/>
                  <table:table-row table:number-rows-repeated="500"/>
                  <table:table-row>
                    <table:table-cell table:number-columns-repeated="1500"/>
                    <table:table-cell office:value-type="float" office:value="42"/>
                  </table:table-row>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        stream.Position = 0;

        var options = new DocumentReadOptions(new DocumentLimits(maxParagraphCount: 2));
        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream, options));

        // The document would need more rows than allowed to have the value in its own.
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal("ods.limit.blank-rows", Assert.Single(result.Diagnostics).Code);
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Single(sheet.Rows);
        Assert.Equal(500, sheet.Rows[0].RowIndex);
        Assert.Equal(42d, sheet[500, 1500]?.Value.Number);
        Assert.Equal(1500, result.Document.Tables[0].Rows[0].Cells[0].ColumnIndex);
    }

    [Fact]
    public void Header_Row_And_Column_Wrappers_Are_Traversed_In_Order_And_Mark_Table_Headers()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
              <office:automatic-styles>
                <style:style style:name="coHdr" style:family="table-column">
                  <style:table-column-properties style:column-width="100pt"/>
                </style:style>
                <style:style style:name="coBody" style:family="table-column">
                  <style:table-column-properties style:column-width="120pt"/>
                </style:style>
              </office:automatic-styles>
              <office:body><office:spreadsheet>
                <table:table table:name="Wrapped">
                  <table:table-header-columns>
                    <table:table-column table:style-name="coHdr"/>
                  </table:table-header-columns>
                  <table:table-columns>
                    <table:table-column table:style-name="coBody"/>
                  </table:table-columns>
                  <table:table-header-rows>
                    <table:table-row>
                      <table:table-cell office:value-type="string"><text:p>Key</text:p></table:table-cell>
                      <table:table-cell office:value-type="string"><text:p>Amount</text:p></table:table-cell>
                    </table:table-row>
                  </table:table-header-rows>
                  <table:table-rows>
                    <table:table-row>
                      <table:table-cell office:value-type="string"><text:p>Alpha</text:p></table:table-cell>
                      <table:table-cell office:value-type="float" office:value="99"><text:p>99</text:p></table:table-cell>
                    </table:table-row>
                  </table:table-rows>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        stream.Position = 0;

        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal("Key", sheet["A1"]?.Value.Text);
        Assert.Equal("Amount", sheet["B1"]?.Value.Text);
        Assert.Equal("Alpha", sheet["A2"]?.Value.Text);
        Assert.Equal(99d, sheet["B2"]?.Value.Number);
        Assert.Equal([100d, 120d], sheet.ColumnWidths);
        Assert.True(result.Document.Tables[0].Rows[0].IsHeader);
        Assert.False(result.Document.Tables[0].Rows[1].IsHeader);
    }

    [Fact]
    public void Flat_Fods_Document_Reads_End_To_End_And_Rejects_Non_Spreadsheet_Mime()
    {
        const string fods = """
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:dc="http://purl.org/dc/elements/1.1/"
                office:mimetype="application/vnd.oasis.opendocument.spreadsheet"
                office:version="1.3">
              <office:meta><dc:title>Flat Budget</dc:title></office:meta>
              <office:body>
                <office:spreadsheet>
                  <table:table table:name="Q1">
                    <table:table-row>
                      <table:table-cell office:value-type="string"><text:p>Item</text:p></table:table-cell>
                      <table:table-cell office:value-type="float" office:value="125.5"><text:p>125.5</text:p></table:table-cell>
                    </table:table-row>
                  </table:table>
                </office:spreadsheet>
              </office:body>
            </office:document>
            """;
        using var fodsStream = new NonSeekableReadStream(Encoding.UTF8.GetBytes(fods));
        var result = Assert.IsType<OdsReadResult>(_codec.Read(fodsStream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.Equal("Q1", sheet.Name);
        Assert.Equal("Item", sheet["A1"]?.Value.Text);
        Assert.Equal(125.5d, sheet["B1"]?.Value.Number);

        string fodt = fods.Replace("application/vnd.oasis.opendocument.spreadsheet", "application/vnd.oasis.opendocument.text", StringComparison.Ordinal);
        using var fodtStream = new MemoryStream(Encoding.UTF8.GetBytes(fodt));
        var rejected = Assert.IsType<OdsReadResult>(_codec.Read(fodtStream));
        Assert.Equal(DocumentResultStatus.Rejected, rejected.Status);
        Assert.Contains(rejected.Diagnostics, d => d.Code == OdsDiagnosticCodes.Corrupt);
    }

    [Fact]
    public void Typed_Dates_Preserve_Numeric_Serial_With_Unstyled_Inherited_And_Custom_Styles()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:number="urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
              <office:automatic-styles>
                <number:date-style style:name="euDate">
                  <number:day number:style="long"/><number:text>.</number:text>
                  <number:month number:style="long"/><number:text>.</number:text>
                  <number:year number:style="long"/>
                </number:date-style>
                <number:date-style style:name="customDateTime">
                  <number:year number:style="long"/><number:text>-</number:text>
                  <number:month number:style="long"/><number:text>-</number:text>
                  <number:day number:style="long"/><number:text> </number:text>
                  <number:hours number:style="long"/>
                </number:date-style>
                <style:style style:name="dateBase" style:family="table-cell" style:data-style-name="euDate"/>
                <style:style style:name="boldDate" style:family="table-cell" style:parent-style-name="dateBase">
                  <style:text-properties fo:font-weight="bold"/>
                </style:style>
                <style:style style:name="customCell" style:family="table-cell" style:data-style-name="customDateTime"/>
              </office:automatic-styles>
              <office:body><office:spreadsheet>
                <table:table table:name="Dates">
                  <table:table-row>
                    <table:table-cell office:value-type="date" office:date-value="2024-03-15"><text:p>2024-03-15</text:p></table:table-cell>
                    <table:table-cell table:style-name="boldDate" office:value-type="date" office:date-value="2024-03-16"><text:p>16.03.2024</text:p></table:table-cell>
                    <table:table-cell table:style-name="customCell" office:value-type="date" office:date-value="2024-03-15T12:00:00"><text:p>2024-03-15 12</text:p></table:table-cell>
                  </table:table-row>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        stream.Position = 0;

        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook.Sheets);
        Assert.True(sheet[0, 0]!.Value.IsNumber);
        Assert.Equal(45366d, sheet[0, 0]!.Value.Number);
        Assert.Equal("yyyy-mm-dd", sheet[0, 0]!.NumberFormat);

        Assert.True(sheet[0, 1]!.Value.IsNumber);
        Assert.Equal(45367d, sheet[0, 1]!.Value.Number);
        Assert.Equal("dd.mm.yyyy", sheet[0, 1]!.NumberFormat);
        Assert.True(sheet[0, 1]!.Font.Bold);

        Assert.True(sheet[0, 2]!.Value.IsNumber);
        Assert.Equal(45366.5d, sheet[0, 2]!.Value.Number);
        Assert.Contains(result.Diagnostics, d => d.Code == OdsDiagnosticCodes.NumberFormatUnsupported);
    }

    [Fact]
    public void Shared_Content_Validation_Without_TargetRange_Collects_Cells_Per_Sheet()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
              <office:body><office:spreadsheet>
                <table:content-validations>
                  <table:content-validation table:name="sharedList" table:condition="of:cell-content-is-in-list(&quot;Yes,No&quot;)"/>
                </table:content-validations>
                <table:table table:name="First">
                  <table:table-row>
                    <table:table-cell table:content-validation-name="sharedList" office:value-type="string"><text:p>Yes</text:p></table:table-cell>
                    <table:table-cell/>
                    <table:table-cell table:content-validation-name="sharedList" office:value-type="string"><text:p>No</text:p></table:table-cell>
                  </table:table-row>
                </table:table>
                <table:table table:name="Second">
                  <table:table-row/>
                  <table:table-row>
                    <table:table-cell/>
                    <table:table-cell table:content-validation-name="sharedList" office:value-type="string"><text:p>Yes</text:p></table:table-cell>
                  </table:table-row>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        stream.Position = 0;

        var result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        DataValidation firstDv = Assert.Single(result.Workbook.Sheets[0].DataValidations!);
        Assert.Equal(["A1:A1", "C1:C1"], firstDv.Ranges.Select(r => r.Format()));

        DataValidation secondDv = Assert.Single(result.Workbook.Sheets[1].DataValidations!);
        Assert.Equal(["B2:B2"], secondDv.Ranges.Select(r => r.Format()));
    }

    [Fact]
    public void Formula_Normalization_Preserves_Quoted_Literals_And_Annotation_Offset_Timestamps_Roundtrip()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
              <office:body><office:spreadsheet>
                <table:table table:name="Formulas">
                  <table:table-row>
                    <table:table-cell table:formula="of:=IF([.A2]&gt;0,&quot;Ref [.B3] &quot;&quot;[.C4]&quot;&quot;&quot;,SUM([.D1:.D2]))"
                        office:value-type="string" office:string-value="Ref [.B3] &quot;[.C4]&quot;">
                      <text:p>Ref [.B3] "[.C4]"</text:p>
                    </table:table-cell>
                  </table:table-row>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var formulaStream = new MemoryStream();
        using (var zip = new ZipArchive(formulaStream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(content);
        formulaStream.Position = 0;

        var formulaResult = Assert.IsType<OdsReadResult>(_codec.Read(formulaStream));
        Assert.Equal("=IF(A2>0,\"Ref [.B3] \"\"[.C4]\"\"\",SUM(D1:D2))", formulaResult.Workbook.Sheets[0][0, 0]?.Formula);

        var offsetTime = new DateTimeOffset(2024, 7, 15, 14, 30, 0, TimeSpan.FromHours(2));
        var annotatedCell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Checked"))
        {
            Note = new CellNote("DST note", "Reviewer", offsetTime),
        };
        var wb = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Notes", [new SpreadsheetRow(0, [annotatedCell])])]);
        using var noteStream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(wb.ToRichTextDocument(), noteStream).Status);
        noteStream.Position = 0;

        var noteResult = Assert.IsType<OdsReadResult>(_codec.Read(noteStream));
        DateTimeOffset? roundtripped = noteResult.Workbook.Sheets[0][0, 0]?.Note?.Timestamp;
        Assert.NotNull(roundtripped);
        Assert.Equal(offsetTime.ToUniversalTime(), roundtripped!.Value.ToUniversalTime());
    }

    [Fact]
    public void Group_Depth_Limit_And_Mid_Operation_Cancellation_Are_Enforced()
    {
        const string deepGroups = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
              <office:body><office:spreadsheet>
                <table:table table:name="Nested">
                  <table:table-row><table:table-cell office:value-type="string"><text:p>Visible</text:p></table:table-cell></table:table-row>
                  <table:table-row-group>
                    <table:table-row-group>
                      <table:table-row-group>
                        <table:table-row><table:table-cell office:value-type="string"><text:p>TooDeep</text:p></table:table-cell></table:table-row>
                      </table:table-row-group>
                    </table:table-row-group>
                  </table:table-row-group>
                </table:table>
              </office:spreadsheet></office:body>
            </office:document-content>
            """;
        using var groupStream = new MemoryStream();
        using (var zip = new ZipArchive(groupStream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            writer.Write(deepGroups);
        byte[] packageBytes = groupStream.ToArray();

        var depthOptions = new DocumentReadOptions(new DocumentLimits(maxGroupDepth: 2));
        var depthResult = Assert.IsType<OdsReadResult>(_codec.Read(new MemoryStream(packageBytes), depthOptions));
        Assert.Equal(DocumentResultStatus.Partial, depthResult.Status);
        Assert.Contains(depthResult.Diagnostics, d => d.Code == OdsDiagnosticCodes.GroupDepthLimit);
        Assert.Single(depthResult.Workbook.Sheets[0].Rows);
        Assert.Equal("Visible", depthResult.Workbook.Sheets[0][0, 0]?.Value.Text);

        using var cts = new System.Threading.CancellationTokenSource();
        var cancellingInput = DocumentInput.FromStream(new CancellingReadStream(packageBytes, cts), leaveOpen: false);
        DocumentReadResult cancelledRead = _codec.Read(new DocumentReadRequest(cancellingInput, cancellationToken: cts.Token));
        Assert.Equal(DocumentResultStatus.Rejected, cancelledRead.Status);
        Assert.Contains(cancelledRead.Diagnostics, d => d.Code == DocumentDiagnosticCodes.Cancelled);

        using var preCancelled = new System.Threading.CancellationTokenSource();
        preCancelled.Cancel();
        using var untouchedDestination = new MemoryStream();
        DocumentWriteResult cancelledWrite = _codec.Write(new DocumentWriteRequest(depthResult.Document, untouchedDestination, cancellationToken: preCancelled.Token));
        Assert.Equal(DocumentResultStatus.Rejected, cancelledWrite.Status);
        Assert.Equal(0, untouchedDestination.Length);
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
