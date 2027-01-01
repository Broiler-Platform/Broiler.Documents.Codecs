using System.IO.Compression;
using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Documents;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// An XLSX says nothing about its blank rows. Whatever it is saved as, its values
/// stay in their rows.
/// </summary>
public sealed class SheetRowsTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Packages = "http://schemas.openxmlformats.org/package/2006/";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static void WriteWorkbook(string path, string rows)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string name, string xml) in new[]
        {
            ("[Content_Types].xml", $"<Types xmlns=\"{Packages}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>"),
            ("_rels/.rels", $"<Relationships xmlns=\"{Packages}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
            ("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Rows\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Packages}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>"),
            ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData>{rows}</sheetData></worksheet>"),
        })
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(xml);
        }
    }

    private static string[] Values(RichTextDocument document) =>
        [.. document.Tables[0].Rows.SelectMany((row, index) => row.Cells
            .Where(cell => cell.ParagraphCount > 0 && document.Paragraphs[cell.ParagraphIndex].Length > 0)
            .Select(cell => new CellAddress(index, cell.ColumnIndex).Format() + "=" + document.Paragraphs[cell.ParagraphIndex].Text))];

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".xls")]
    [InlineData(".ods")]
    [InlineData(".docx")]
    [InlineData(".rtf")]
    [InlineData(".odt")]
    [InlineData(".html")]
    public void Every_Value_Stays_In_Its_Row(string extension)
    {
        string directory = Directory.CreateTempSubdirectory("sheet-rows").FullName;
        try
        {
            string source = Path.Combine(directory, "source.xlsx");
            string target = Path.Combine(directory, "target" + extension);
            WriteWorkbook(source,
                "<row r=\"2\"><c r=\"B2\"><v>1</v></c></row><row r=\"5\"><c r=\"A5\"><v>2</v></c></row>" +
                "<row r=\"30\"><c r=\"A30\"><v>3</v></c><c r=\"C30\"><v>4</v></c></row>");

            Assert.Equal(0, Program.Run(["convert", source, "--out", target], TextWriter.Null, TextWriter.Null));
            RichTextDocument read = DocumentIo.LoadOrThrow(target, CodecComposition.CreateCatalog(), new DocumentReadOptions(), null).Document;

            Assert.Equal(["B2=1", "A5=2", "A30=3", "C30=4"], Values(read));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
