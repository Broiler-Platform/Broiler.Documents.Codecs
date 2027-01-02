using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>
/// Excel writes no row for a blank one. The table of a sheet has to have it, or
/// everything below moves up and the formulas point at other cells.
/// </summary>
public sealed class XlsxBlankRowTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private readonly XlsxDocumentCodec _codec = new();

    [Fact]
    public void A_Row_The_File_Leaves_Out_Is_Blank_In_The_Table()
    {
        XlsxReadResult result = Read("""
            <sheetData><row r="2"><c r="B2"><v>1</v></c></row><row r="5"><c r="A5"><v>2</v></c></row></sheetData>
            """);

        DocumentTable table = Assert.Single(result.Document.Tables);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Equal([0, 1, 0, 0, 1], table.Rows.Select(row => row.Cells.Count));
        Assert.Equal("1", TextAt(result.Document, 1, 1));
        Assert.Equal("2", TextAt(result.Document, 4, 0));
        // The rows of a workbook know their numbers, so it stays as sparse as the file.
        Assert.Equal([1, 4], Assert.Single(result.Workbook.Sheets).Rows.Select(row => row.RowIndex));
    }

    [Fact]
    public void A_Formula_Still_Points_At_Its_Cells_After_A_Re_Save()
    {
        XlsxReadResult result = Read("""
            <sheetData>
              <row r="2"><c r="B2"><v>1</v></c></row>
              <row r="6"><c r="B6"><v>2</v></c></row>
              <row r="9"><c r="B9"><f>B2+B6</f><v>3</v></c></row>
            </sheetData>
            """);

        XElement[] rows = [.. Save(result.Document).Descendants(Ns + "row")];

        Assert.Equal(Enumerable.Range(1, 9).Select(number => number.ToString()), rows.Select(row => (string)row.Attribute("r")!));
        XElement[] cells = [.. rows.Elements(Ns + "c").Where(cell => cell.HasElements)];
        Assert.Equal(["B2", "B6", "B9"], cells.Select(cell => (string)cell.Attribute("r")!));
        Assert.Equal("B2+B6", cells[2].Element(Ns + "f")?.Value);
    }

    [Fact]
    public void A_Blank_Row_Has_Only_The_Height_Its_File_Gives_It()
    {
        XlsxReadResult result = Read("""
            <sheetFormatPr defaultRowHeight="20"/>
            <sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4" ht="33"/><row r="6"><c r="A6"><v>2</v></c></row></sheetData>
            """);

        // Any other would be written as one somebody chose, and a CSV would warn of losing it.
        Assert.Equal([0, 0, 0, 33, 0, 0], Assert.Single(result.Document.Tables).Rows.Select(row => row.MinHeight));
        Assert.All(Save(result.Document).Descendants(Ns + "row"), row => Assert.Equal((string?)row.Attribute("r") == "4", row.Attribute("ht") is not null));
    }

    [Fact]
    public void Rows_A_Sheet_Hides_Unless_It_States_Them_Are_Hidden()
    {
        XlsxReadResult result = Read("""
            <sheetFormatPr defaultRowHeight="15" zeroHeight="1"/>
            <sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4"><c r="A4"><v>2</v></c></row></sheetData>
            """);

        DocumentTable table = Assert.Single(result.Document.Tables);
        Assert.Equal([false, true, true, false], table.Rows.Select(row => row.IsHidden));
    }

    [Fact]
    public void A_Merge_Keeps_Its_Cells_Over_Rows_The_File_Leaves_Out()
    {
        XlsxReadResult result = Read("""
            <sheetData><row r="2"><c r="A2"><v>1</v></c></row><row r="7"><c r="A7"><v>2</v></c></row></sheetData>
            <mergeCells><mergeCell ref="A2:B5"/></mergeCells>
            """);

        DocumentTable table = Assert.Single(result.Document.Tables);
        Assert.Equal(7, table.Rows.Count);
        Assert.Same(table.Rows[1].Cells[0], table.ToGrid().GetMergedRoot(4, 1).RootCell);
        Assert.Equal("2", TextAt(result.Document, 6, 0));
    }

    [Fact]
    public void Rows_After_The_Last_That_Holds_Something_Stay_As_They_Are()
    {
        XlsxReadResult result = Read("""
            <sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="500"/><row r="900" ht="30"/></sheetData>
            """);

        Assert.Equal([0, 0, 30], Assert.Single(result.Document.Tables).Rows.Select(row => row.MinHeight));
    }

    [Fact]
    public void Rows_Out_Of_Order_Come_Out_In_Order()
    {
        XlsxReadResult result = Read("""
            <sheetData><row r="4"><c r="A4"><v>4</v></c></row><row r="2"><c r="A2"><v>2</v></c></row></sheetData>
            """);

        Assert.Equal(4, Assert.Single(result.Document.Tables).Rows.Count);
        Assert.Equal("2", TextAt(result.Document, 1, 0));
        Assert.Equal("4", TextAt(result.Document, 3, 0));
    }

    [Fact]
    public void A_Gap_Too_Large_Is_Left_Out_And_Reported()
    {
        XlsxReadResult result = Read("""
            <sheetData>
              <row r="1"><c r="A1"><v>1</v></c></row>
              <row r="1048570"><c r="A1048570"><v>2</v></c></row>
              <row r="1048573"><c r="A1048573"><v>3</v></c></row>
            </sheetData>
            """);

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal(XlsxDiagnosticCodes.BlankRowLimit, Assert.Single(result.Diagnostics).Code);
        // Later gaps of the sheet are still kept.
        Assert.Equal([1, 1, 0, 0, 1], Assert.Single(result.Document.Tables).Rows.Select(row => row.Cells.Count));
    }

    [Theory]
    [InlineData("XFD", 1025, true)]
    [InlineData("XFD", 1026, false)] // 1,025 blank rows of 16,384 cells are more than a CSV should have to write.
    [InlineData("A", 65537, true)]
    [InlineData("A", 65538, false)]
    [InlineData("A", 101, true, 100)]
    [InlineData("A", 102, false, 100)]
    public void The_Ceiling_Counts_The_Columns_In_Use_And_What_The_Caller_Allows(
        string column, int row, bool kept, int limit = DocumentLimits.DefaultMaxParagraphCount)
    {
        XlsxReadResult result = Read($"""
            <sheetData><row r="1"><c r="{column}1"><v>1</v></c></row><row r="{row + 1}"><c r="A{row + 1}"><v>2</v></c></row></sheetData>
            """, new DocumentReadOptions(new DocumentLimits(maxParagraphCount: limit)));

        Assert.Equal(kept ? row + 1 : 2, Assert.Single(result.Document.Tables).Rows.Count);
        Assert.Equal(kept ? DocumentResultStatus.Success : DocumentResultStatus.Partial, result.Status);
    }

    private static string TextAt(RichTextDocument document, int row, int column) =>
        document.Paragraphs[document.Tables[0].Rows[row].Cells.Single(cell => cell.ColumnIndex == column).ParagraphIndex].Text;

    private XElement Save(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        return XElement.Load(sheet);
    }

    [Fact]
    public void A_Column_Without_A_Width_Is_Hidden()
    {
        XlsxReadResult result = Read("""
            <cols><col min="1" max="1" width="9"/><col min="2" max="3" width="0" customWidth="1"/><col min="4" max="4" width="0" hidden="true"/></cols>
            <sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c></row></sheetData>
            """);

        Assert.Equal([false, true, true, true], Assert.Single(result.Workbook.Sheets).Columns!.Select(column => column.Hidden));
        Assert.Equal(44.25, result.Document.Tables[0].ColumnWidths[1]); // The usual width, for when it is shown again.
        Assert.Equal(["0", "1", "1", "1"], Save(result.Document).Descendants(Ns + "col").Select(column => (string?)column.Attribute("hidden") ?? "0"));
    }

    private XlsxReadResult Read(string worksheet, DocumentReadOptions? options = null)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success,
            _codec.Write(RichTextDocument.FromParagraphs([RichTextParagraph.Plain("Seed")]), stream).Status);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            const string SheetPart = "xl/worksheets/sheet1.xml";
            zip.GetEntry(SheetPart)!.Delete();
            using Stream replacement = zip.CreateEntry(SheetPart).Open();
            XElement.Parse("<worksheet xmlns=\"" + Ns + "\">" + worksheet + "</worksheet>").Save(replacement);
        }

        stream.Position = 0;
        return Assert.IsType<XlsxReadResult>(_codec.Read(stream, options ?? new DocumentReadOptions()));
    }
}
