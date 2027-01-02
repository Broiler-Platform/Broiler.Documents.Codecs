using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Documents;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// Only a spreadsheet can hide rows and columns. Saved as anything else, their text is
/// kept and can be read, and whoever passes the file on has to be told.
/// </summary>
public sealed class HiddenCellsWarningTests : IDisposable
{
    private readonly CliHarness _cli = new();

    public void Dispose() => _cli.Dispose();

    private static RichTextDocument Sheet(bool column = false, bool row = false, string secret = "secret", int columnSpan = 1)
    {
        SpreadsheetCell At(int r, int c, string text, int span = 1) =>
            new(new CellAddress(r, c), text.Length == 0 ? CellValue.Empty : CellValue.FromText(text), columnSpan: span);
        SpreadsheetRow[] rows =
        [
            new(0, columnSpan > 1 ? [At(0, 0, "A1"), At(0, 1, secret, columnSpan)] : [At(0, 0, "A1"), At(0, 1, column ? secret : "B1"), At(0, 2, "C1")]),
            new(1, [At(1, 0, row ? secret : "A2"), At(1, 1, ""), At(1, 2, row ? "" : "C2")], hidden: row),
        ];
        return new SpreadsheetWorkbook([new SpreadsheetWorksheet("Sheet", rows, [60, 60, 60])
        {
            Columns = [new SpreadsheetColumn(0, 60), new SpreadsheetColumn(1, 60, hidden: column), new SpreadsheetColumn(2, 60)],
        }]).ToRichTextDocument();
    }

    private static DocumentWriteResult Write(RichTextDocument document, string format, out byte[] bytes)
    {
        using var stream = new MemoryStream();
        DocumentWriteResult result = CodecComposition.Resolve(CodecComposition.CreateCatalog(), format)!.Write(document, stream);
        bytes = stream.ToArray();
        return result;
    }

    [Theory]
    [InlineData("docx", "docx.table.hidden")]
    [InlineData("odt", "odt.table.hidden")]
    [InlineData("rtf", "rtf.table.hidden")]
    [InlineData("html", "html.table.hidden")]
    [InlineData("markdown", "markdown.table.hidden")]
    [InlineData("csv", "csv.table.hidden")]
    [InlineData("tsv", "csv.table.hidden")]
    [InlineData("doc", "doc.write.table-hidden")]
    public void Hidden_Text_Is_Kept_And_Reported(string format, string code)
    {
        foreach (RichTextDocument document in new[] { Sheet(column: true), Sheet(row: true) })
        {
            DocumentWriteResult result = Write(document, format, out byte[] bytes);
            DocumentDiagnostic warning = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == code);
            Assert.Equal(DocumentDiagnosticSeverity.Warning, warning.Severity);

            using var stream = new MemoryStream(bytes);
            RichTextDocument read = CodecComposition.Resolve(CodecComposition.CreateCatalog(), format)!.Read(stream).Document;
            Assert.Contains(read.Paragraphs, paragraph => paragraph.Text.Contains("secret", StringComparison.Ordinal));
        }

        Assert.DoesNotContain(Write(Sheet(), format, out _).Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Nothing_Is_Reported_Where_No_Text_Is_Hidden()
    {
        Assert.DoesNotContain(Write(Sheet(column: true, secret: ""), "docx", out _).Diagnostics, diagnostic => diagnostic.Code == "docx.table.hidden");
        // The cell reaches into column C and is visible there.
        Assert.DoesNotContain(Write(Sheet(column: true, columnSpan: 2), "docx", out _).Diagnostics, diagnostic => diagnostic.Code == "docx.table.hidden");
    }

    [Theory]
    [InlineData("ods")]
    [InlineData("xlsx")]
    [InlineData("xls")]
    public void A_Spreadsheet_Hides_It_Still(string format) =>
        Assert.DoesNotContain(Write(Sheet(column: true, row: true), format, out _).Diagnostics, diagnostic => diagnostic.Code.Contains("hidden", StringComparison.Ordinal));

    [Fact]
    public void The_Command_Line_Says_So_Without_Verbose()
    {
        const string Warning = "warning: A sheet hides rows or columns with text in them.";
        string hidden = Save("hidden.xlsx", Sheet(column: true));
        string plain = Save("plain.xlsx", Sheet());

        Assert.Contains(Warning, CliHarness.RunExpecting(ExitCode.Ok, "convert", hidden, "--out", _cli.Path("a.csv"), "--quiet").Error);
        Assert.Contains(Warning, CliHarness.RunExpecting(ExitCode.Ok, "extract", hidden, "--to", "csv").Error);
        Assert.Contains(Warning, CliHarness.RunExpecting(ExitCode.Ok, "extract", hidden, "--to", "csv", "--range", "A1:B1").Error);
        Assert.DoesNotContain(Warning, CliHarness.RunExpecting(ExitCode.Ok, "convert", plain, "--out", _cli.Path("b.csv")).Error);
        Assert.DoesNotContain(Warning, CliHarness.RunExpecting(ExitCode.Ok, "extract", plain, "--to", "csv").Error);
        Assert.DoesNotContain(Warning, CliHarness.RunExpecting(ExitCode.Ok, "convert", hidden, "--out", _cli.Path("c.ods")).Error);
    }

    private string Save(string name, RichTextDocument document)
    {
        string path = _cli.Path(name);
        using FileStream stream = File.Create(path);
        new Xlsx.XlsxDocumentCodec().Write(document, stream);
        return path;
    }
}
