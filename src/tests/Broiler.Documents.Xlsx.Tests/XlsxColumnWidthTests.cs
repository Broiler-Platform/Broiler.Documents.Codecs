using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.SpreadsheetInterop;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>How wide the columns of a sheet are, above all those that say nothing of it: most sheets leave that to Excel.</summary>
public sealed class XlsxColumnWidthTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private readonly XlsxDocumentCodec _codec = new();

    [Theory]
    [InlineData("", 48)] // 8 digits of 7 pixels, 5 more, and then to a multiple of 8: 64 pixels.
    [InlineData("<sheetFormatPr defaultRowHeight=\"15\"/>", 48)]
    [InlineData("<sheetFormatPr baseColWidth=\"10\" defaultRowHeight=\"15\"/>", 60)] // As a German Excel has it.
    [InlineData("<sheetFormatPr baseColWidth=\"0\"/>", 48)]
    [InlineData("<sheetFormatPr baseColWidth=\"10\" defaultColWidth=\"20.7109375\"/>", 108.75)]
    public void A_Column_Without_A_Width_Has_The_One_Excel_Works_Out(string format, double points)
    {
        XlsxReadResult result = Read(format + "<cols><col min=\"3\" max=\"3\" width=\"30.7109375\" customWidth=\"1\"/></cols>", "A1", "E1");

        // B stands before the column with a width, and D and E behind it. Nothing stands in F.
        Assert.Equal([points, points, 161.25, points, points], Assert.Single(result.Workbook.Sheets).ColumnWidths);
        Assert.Equal([points, points, 161.25, points, points], result.Document.Tables[0].ColumnWidths);
    }

    [Theory] // All from files of Excel, where every width is whole pixels divided by this number.
    [InlineData("Calibri", 11d, 7)]
    [InlineData("Aptos Narrow", 11d, 7)]
    [InlineData("Arial", 10d, 7)]
    [InlineData("arial", 11d, 8)]
    [InlineData("Century Gothic", 11d, 8)]
    [InlineData("Times New Roman", 10d, 6)]
    [InlineData("游ゴシック", 10d, 7)]
    [InlineData("Calibri", 13.75, 9)] // 11 points at 120 dots per inch, and 22 at twice as many as usual.
    [InlineData("Calibri", 22d, 15)]
    [InlineData("Arial", 15d, 11)]
    [InlineData(null, 11d, 7)]
    [InlineData("Arial", null, 7)]
    public void The_Digit_Of_The_Standard_Font_Has_The_Pixels_It_Has_In_Excel(string? font, double? size, double pixels) =>
        Assert.Equal(pixels, SpreadsheetColumnWidth.DigitWidth(font, size));

    [Theory] // What files of Excel state as the default width, in digits.
    [InlineData(7, 8, 9.140625)]
    [InlineData(7, 10, 11.42578125)]
    [InlineData(12, 8, 8.6640625)]
    [InlineData(10, 10, 11.19921875)]
    public void The_Default_Width_Is_What_Excel_Writes_Where_It_States_It(double digit, int characters, double width) =>
        Assert.Equal(width, SpreadsheetColumnWidth.ToOoxmlWidth(SpreadsheetColumnWidth.Default(digit, characters), digit));

    [Fact]
    public void Another_Standard_Font_Makes_All_Columns_Wider()
    {
        XlsxReadResult result = Read("<cols><col min=\"1\" max=\"1\" width=\"20.875\" customWidth=\"1\"/></cols>", "A1", "B1", font: "Arial");
        // 167 pixels, as tdf167019.xlsx states it, and 8 digits of 8 pixels with their margin: 72.
        Assert.Equal([125.25, 54], Assert.Single(result.Workbook.Sheets).ColumnWidths);
    }

    [Fact]
    public void A_Column_Of_The_Usual_Width_Is_Saved_As_One_Nobody_Changed()
    {
        XlsxReadResult result = Read("<cols><col min=\"2\" max=\"2\" width=\"20.7109375\" customWidth=\"1\"/><col min=\"3\" max=\"3\" hidden=\"1\"/></cols>", "A1", "E1");
        XElement[] columns = Columns(result.Document);

        Assert.Equal(["2", "3"], columns.Select(column => (string?)column.Attribute("min")));
        Assert.Equal("9.140625", (string?)columns[1].Attribute("width")); // For the day it is shown again.
        Assert.Empty(Columns(Read("", "A1", "E1").Document));
        // Without a cell to show that there is such a column, the width has to.
        Assert.Equal(["1", "2"], Columns(new SpreadsheetWorkbook([new SpreadsheetWorksheet("S", [], [48, 48])]).ToRichTextDocument()).Select(column => (string?)column.Attribute("min")));

        using var stream = new MemoryStream();
        _codec.Write(result.Document, stream);
        stream.Position = 0;
        Assert.Equal(result.Document.Tables[0].ColumnWidths, _codec.Read(stream).Document.Tables[0].ColumnWidths);
    }

    private XElement[] Columns(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        return [.. XElement.Load(sheet).Elements(Main + "cols").Elements()];
    }

    private XlsxReadResult Read(string columns, string first, string last, string font = "Calibri")
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }

            const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{office}\"><sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                $"<Relationship Id=\"rId0\" Type=\"{office}/styles\" Target=\"styles.xml\"/>" +
                $"<Relationship Id=\"rId1\" Type=\"{office}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Add("xl/styles.xml", $"<styleSheet xmlns=\"{Main}\"><fonts><font><sz val=\"11\"/><name val=\"{font}\"/></font></fonts></styleSheet>");
            Add("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\">{columns}<sheetData><row r=\"1\"><c r=\"{first}\"><v>1</v></c><c r=\"{last}\"><v>2</v></c></row></sheetData></worksheet>");
        }

        stream.Position = 0;
        XlsxReadResult result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        return result;
    }
}
