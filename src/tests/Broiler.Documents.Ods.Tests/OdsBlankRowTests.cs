using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

/// <summary>
/// An ODS has one element for a run of blank rows, and the reader passes over a long
/// one. The table of the sheet has to have them, or everything below moves up.
/// </summary>
public sealed class OdsBlankRowTests
{
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private readonly OdsDocumentCodec _codec = new();

    [Theory]
    [InlineData(3)]
    [InlineData(40)] // Longer than the reader gives rows of their own.
    public void What_Follows_Blank_Rows_Stays_In_Its_Row(int blank)
    {
        OdsReadResult result = Read(Row("one") + BlankRows(blank) + Row("last") + BlankRows(1000));

        DocumentTable table = Assert.Single(result.Document.Tables);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Equal(blank + 2, table.Rows.Count);
        Assert.Equal("last", result.Document.Paragraphs[table.Rows[blank + 1].Cells[0].ParagraphIndex].Text);
        Assert.All(table.Rows.Skip(1).Take(blank), row => Assert.Equal(13, row.MinHeight));
        Assert.Equal(blank + 1, Assert.Single(result.Workbook.Sheets).Rows[^1].RowIndex);
    }

    [Fact]
    public void A_Long_Run_Of_Hidden_Rows_Stays_Hidden()
    {
        OdsReadResult result = Read(Row("one") + BlankRows(12, " table:visibility=\"collapse\"") + Row("last"));

        DocumentTable table = Assert.Single(result.Document.Tables);
        Assert.Equal(14, table.Rows.Count);
        Assert.All(table.Rows.Skip(1).Take(12), row => Assert.True(row.IsHidden));
        Assert.False(table.Rows[13].IsHidden);
        // One the reader adds says no height, since a layout that draws hidden rows would leave it.
        Assert.All(table.Rows.Skip(2).Take(11), row => Assert.Equal(0, row.MinHeight));
    }

    [Fact]
    public void Blank_Rows_Are_Written_With_A_Cell_And_Come_Back_Without()
    {
        RichTextDocument source = Read(Row("one") + BlankRows(40) + Row("last")).Document;
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(source, stream).Status);

        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        using (Stream content = zip.GetEntry("content.xml")!.Open())
        {
            // ODF requires a cell in every row.
            Assert.All(XDocument.Load(content).Descendants(Table + "table-row"), row => Assert.NotEmpty(row.Elements()));
        }

        stream.Position = 0;
        RichTextDocument read = _codec.Read(stream).Document;
        Assert.Equal(source.ParagraphCount, read.ParagraphCount);
        Assert.Equal(source.Tables[0].Rows.Select(row => (row.Cells.Count, row.MinHeight)),
            read.Tables[0].Rows.Select(row => (row.Cells.Count, row.MinHeight)));
    }

    [Fact]
    public void A_Gap_Too_Large_Is_Left_Out_And_Reported()
    {
        OdsReadResult result = Read(Row("one") + BlankRows(1_048_570) + Row("last"));

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal(OdsDiagnosticCodes.BlankRowLimit, Assert.Single(result.Diagnostics).Code);
        Assert.Equal(2, Assert.Single(result.Document.Tables).Rows.Count);
    }

    private static string Row(string text) =>
        $"<table:table-row table:style-name=\"ro1\"><table:table-cell office:value-type=\"string\"><text:p>{text}</text:p></table:table-cell></table:table-row>";

    private static string BlankRows(int count, string attributes = "") =>
        $"<table:table-row table:style-name=\"ro1\" table:number-rows-repeated=\"{count}\"{attributes}><table:table-cell table:number-columns-repeated=\"4\"/></table:table-row>";

    private OdsReadResult Read(string rows)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
        {
            writer.Write("""
                <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                    xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                    xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                    xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0">
                  <office:automatic-styles>
                    <style:style style:name="ro1" style:family="table-row"><style:table-row-properties style:row-height="13pt"/></style:style>
                  </office:automatic-styles>
                  <office:body><office:spreadsheet><table:table table:name="Rows">
                """ + rows + "</table:table></office:spreadsheet></office:body></office:document-content>");
        }

        stream.Position = 0;
        return Assert.IsType<OdsReadResult>(_codec.Read(stream));
    }
}
