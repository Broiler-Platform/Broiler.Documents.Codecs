using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>
/// Cells that state a date as such (<c>t="d"</c>), as Excel writes them into Strict
/// workbooks, and how dates and times are shown at all.
/// </summary>
public sealed class XlsxDateCellTests
{
    private const string Moment = "yyyy\\-mm\\-dd\\ hh:mm:ss";
    private readonly XlsxDocumentCodec _codec = new();

    [Theory]
    [InlineData("2012-03-01", "yyyy\\-mm\\-dd", 40969d, "2012-03-01")]
    [InlineData("2012-03-01T14:30:00", Moment, 40969.604166666664, "2012-03-01 14:30:00")]
    [InlineData("2012-03-01T14:30:15.250", Moment, 40969.604343171298, "2012-03-01 14:30:15")]
    [InlineData("2012-03-01T14:30", Moment, 40969.604166666664, "2012-03-01 14:30:00")]
    [InlineData("2012-03-01T14:30:00Z", Moment, 40969.604166666664, "2012-03-01 14:30:00")]
    [InlineData("2012-03-01T14:30:00+02:00", Moment, 40969.520833333336, "2012-03-01 12:30:00")] // As LibreOffice reads it.
    [InlineData("1900-01-01", "yyyy\\-mm\\-dd", 1d, "1900-01-01")]
    [InlineData("14:30:00", "hh:mm", 0.60416666666666663, "14:30")]
    [InlineData("T01:00", "hh:mm", 0.041666666666666664, "01:00")]
    [InlineData("1899-12-30T01:00:00", "hh:mm", 0.041666666666666664, "01:00")] // The day a Strict workbook counts from.
    [InlineData("PT25H30M", "[h]:mm:ss", 1.0625, "25:30:00")] // Excel writes durations, which the standard has not.
    [InlineData("2012-03-01", "General", 40969d, "40969")] // As in Excel: what it looks like is the format's.
    public void A_Date_Cell_Is_The_Serial_Number_It_Stands_For(string value, string format, double serial, string text)
    {
        foreach (string properties in new[] { "", "<workbookPr date1904=\"1\"/>" })
        {
            (SpreadsheetCell cell, string shown) = ReadCell($"<c r=\"A1\" s=\"1\" t=\"d\"><v>{value}</v></c>", format, properties);

            Assert.Equal(serial, cell.Value.Number, 9);
            Assert.Equal(text, shown);
        }
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("2012-02-30")]
    [InlineData("01/03/2012")]
    [InlineData("PT")]
    public void What_Is_No_Date_Stays_The_Text_It_Is(string value)
    {
        (SpreadsheetCell cell, string shown) = ReadCell($"<c r=\"A1\" s=\"1\" t=\"d\"><v>{value}</v></c>", Moment);

        Assert.Equal(value, cell.Value.Text);
        Assert.Equal(value, shown);
    }

    [Fact]
    public void A_Time_Is_Shown_As_It_Is_And_Not_A_Minute_Early()
    {
        // A third of these are stored a hair too low: 01:00 was shown as 00:59.
        for (int minutes = 0; minutes < 24 * 60; minutes += 5)
        {
            var time = new DateTime(2012, 3, 1).AddMinutes(minutes);
            string day = (40969 + minutes / 1440d).ToString("R", CultureInfo.InvariantCulture);
            string part = (minutes / 1440d).ToString("R", CultureInfo.InvariantCulture);

            Assert.Equal(time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), ReadCell($"<c r=\"A1\" s=\"1\"><v>{day}</v></c>", "yyyy\\-mm\\-dd\\ hh:mm").Shown);
            Assert.Equal(time.ToString("HH:mm", CultureInfo.InvariantCulture), ReadCell($"<c r=\"A1\" s=\"1\"><v>{part}</v></c>", "hh:mm").Shown);
        }

        // What is there stays there.
        Assert.Equal("12:59", ReadCell("<c r=\"A1\" s=\"1\"><v>0.54165509259259</v></c>", "hh:mm").Shown);
        Assert.Equal("0.1234567890", ReadCell("<c r=\"A1\" s=\"1\"><v>0.1234567890</v></c>", "0.0000000000").Shown);
    }

    private (SpreadsheetCell Cell, string Shown) ReadCell(string cell, string format, string workbookProperties = "")
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Packages = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string xml) in new[]
            {
                ("_rels/.rels", $"<Relationships xmlns=\"{Packages}\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
                ("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\">{workbookProperties}<sheets><sheet name=\"Dates\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>"),
                ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Packages}\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    $"<Relationship Id=\"r2\" Type=\"{Office}/styles\" Target=\"styles.xml\"/></Relationships>"),
                ("xl/styles.xml", $"<styleSheet xmlns=\"{Main}\"><numFmts count=\"1\"><numFmt numFmtId=\"170\" formatCode=\"{format}\"/></numFmts>" +
                    "<cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"170\"/></cellXfs></styleSheet>"),
                ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData><row r=\"1\">{cell}</row></sheetData></worksheet>"),
            })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }
        }

        stream.Position = 0;
        XlsxReadResult result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        return (Assert.Single(result.Workbook.Sheets)[0, 0]!, Assert.Single(result.Document.Paragraphs).Text);
    }
}
