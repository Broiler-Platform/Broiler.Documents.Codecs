using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Documents;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// A sheet saved as a text document keeps every value in the row and column it has,
/// whatever its rows leave empty.
/// </summary>
public sealed class SheetColumnsTests
{
    private const string Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    /// <summary>A flat ODS of the given cells; null is an empty one.</summary>
    private static string Sheet(params string?[][] rows) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document xmlns:office=\"" + Office + "\" " +
        "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" " +
        "office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.spreadsheet\"><office:body><office:spreadsheet>" +
        "<table:table table:name=\"Sheet1\">" + string.Concat(rows.Select(row => "<table:table-row>" + string.Concat(row.Select(text =>
            text is null ? "<table:table-cell/>" : $"<table:table-cell office:value-type=\"string\"><text:p>{text}</text:p></table:table-cell>")) +
            "</table:table-row>")) + "</table:table></office:spreadsheet></office:body></office:document>";

    private static string[] Values(RichTextDocument document) =>
        [.. document.Tables[0].Rows.SelectMany((row, index) => row.Cells
            .Where(cell => cell.ParagraphCount > 0 && document.Paragraphs[cell.ParagraphIndex].Length > 0)
            .Select(cell => new CellAddress(index, cell.ColumnIndex).Format() + "=" + document.Paragraphs[cell.ParagraphIndex].Text))];

    [Theory]
    [InlineData(".docx")]
    [InlineData(".rtf")]
    [InlineData(".odt")]
    public void Every_Value_Keeps_Its_Place(string extension)
    {
        string directory = Directory.CreateTempSubdirectory("sheet-columns").FullName;
        try
        {
            string source = Path.Combine(directory, "sheet.fods");
            string target = Path.Combine(directory, "text" + extension);
            File.WriteAllText(source, Sheet(
                ["A1", null, "C1", null, "E1"],
                [null, null, null, null, null],
                [null, "B3", null, null, "E3"],
                [null, null, null, "D4", null],
                ["A5", "B5"]));

            Assert.Equal(0, Program.Run(["convert", source, "--out", target], TextWriter.Null, TextWriter.Null));
            RichTextDocument read = DocumentIo.LoadOrThrow(target, CodecComposition.CreateCatalog(), new DocumentReadOptions(), null).Document;

            Assert.Equal(["A1=A1", "C1=C1", "E1=E1", "B3=B3", "E3=E3", "D4=D4", "A5=A5", "B5=B5"], Values(read));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
