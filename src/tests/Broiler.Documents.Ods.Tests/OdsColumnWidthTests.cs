using System.IO;
using System.Text;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

/// <summary>How wide the columns are that say nothing of it: as wide as Calc makes them, 64 points.</summary>
public sealed class OdsColumnWidthTests
{
    [Theory]
    [InlineData("", 64, 64, 64)] // A table need not declare its columns.
    [InlineData("<table:table-column table:number-columns-repeated=\"3\"/>", 64, 64, 64)]
    [InlineData("<table:table-column table:style-name=\"wide\"/>", 144, 64, 64)]
    [InlineData("<table:table-column table:style-name=\"bare\"/><table:table-column table:style-name=\"wide\"/>", 64, 144, 64)]
    public void A_Column_Without_A_Width_Has_The_One_Of_Calc(string columns, double first, double second, double third)
    {
        // Calc takes no notice of the default style, which says 3 inches here.
        string xml = $"""
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0" xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:mimetype="application/vnd.oasis.opendocument.spreadsheet">
              <office:styles><style:default-style style:family="table-column"><style:table-column-properties style:column-width="3in"/></style:default-style></office:styles>
              <office:automatic-styles>
                <style:style style:name="wide" style:family="table-column"><style:table-column-properties style:column-width="2in"/></style:style>
                <style:style style:name="bare" style:family="table-column"><style:table-column-properties fo:break-before="auto"/></style:style>
              </office:automatic-styles>
              <office:body><office:spreadsheet><table:table table:name="S">{columns}
                <table:table-row><table:table-cell table:number-columns-repeated="2"/><table:table-cell><text:p>x</text:p></table:table-cell></table:table-row>
              </table:table></office:spreadsheet></office:body>
            </office:document>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));

        SpreadsheetWorksheet sheet = Assert.Single(Assert.IsType<OdsReadResult>(new OdsDocumentCodec().Read(stream)).Workbook.Sheets);
        Assert.Equal([first, second, third], sheet.ColumnWidths);
    }
}
