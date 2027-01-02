using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Documents;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Cli.Tests;

/// <summary>The page of a sheet in the commands: what its header names is filled in where it is drawn, and stays a field in another sheet.</summary>
public sealed class SheetHeaderFieldsTests : IDisposable
{
    private readonly CliHarness _cli = new();

    public void Dispose() => _cli.Dispose();

    private static RichTextDocument Workbook(string header, bool sheet = true)
    {
        RunningContent running = RunningContent.Empty.WithHeader(PageSelection.Default,
            [RichTextParagraph.Create(header, InlineStyle.Default with { Bold = true })]);
        RichTextDocument document = new SpreadsheetWorkbook(
            [.. new[] { "A", "B" }.Select(name => new SpreadsheetWorksheet(name,
                [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText(name), cachedText: name)])]))]).ToRichTextDocument();
        return document.WithRunningContent(running).WithStyleDefaults(document.StyleDefaults with { PrintsSheets = sheet }).WithSections(
            [.. document.Tables.Select((table, index) => new DocumentSection(table.ParagraphIndex, table.ParagraphCount, 1, 0,
                new PageGeometry(300 + index, 400, 20, 20, 40, 20, 10), running, breakType: SectionBreakType.NextPage))]);
    }

    [Fact]
    public void The_Fields_Of_A_Header_Are_Filled_In()
    {
        string file = _cli.Path("book.xlsx");
        RichTextDocument filled = SheetHeaderFields.Fill(Workbook("&[File], &[Date] &[Time], &[Path]&[File] && &[Other]"), file, new DateTime(2027, 1, 2, 3, 4, 5));

        foreach (RunningContent running in new[] { filled.RunningContent, filled.Sections[0].RunningContent!, filled.Sections[1].RunningContent! })
        {
            RichTextParagraph header = running.Header(PageSelection.Default)[0];
            Assert.Equal($"book.xlsx, 2027-01-02 03:04, {file} && &[Other]", header.Text);
            Assert.True(header.StyleAt(header.Length - 1).Bold && header.Runs.Count == 1);
        }

        Assert.Equal((301, SectionBreakType.NextPage), (filled.Sections[1].Page!.Width, filled.Sections[1].BreakType));
        Assert.Equal(", ", SheetHeaderFields.Fill(Workbook("&[File], &[Path]"), "-", default).RunningContent.Header(PageSelection.Default)[0].Text);
        Assert.Equal("&[Path].xlsx", SheetHeaderFields.Fill(Workbook("&[File]"), "&[Path].xlsx", default).RunningContent.Header(PageSelection.Default)[0].Text);
        // In a text document that is what somebody wrote.
        Assert.Equal("&[Date]", SheetHeaderFields.Fill(Workbook("&[Date]", sheet: false), file, default).RunningContent.Header(PageSelection.Default)[0].Text);
    }

    [Fact]
    public void A_Header_Of_Very_Many_Fields_Is_Not_Copied_For_Each_Of_Them()
    {
        RichTextDocument document = Workbook(string.Concat(Enumerable.Repeat("&[Date]", 5000)));

        long before = GC.GetAllocatedBytesForCurrentThread();
        RichTextDocument filled = SheetHeaderFields.Fill(document, "-", default);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(50_000, filled.RunningContent.Header(PageSelection.Default)[0].Length);
        Assert.InRange(allocated, 0, 50_000_000);
    }

    [Fact]
    public void A_Field_Stays_One_In_A_Sheet_And_Is_Text_Elsewhere()
    {
        string source = _cli.Path("source.xlsx");
        using (FileStream stream = File.Create(source))
            Assert.Equal(DocumentResultStatus.Success, new Xlsx.XlsxDocumentCodec().Write(Workbook("&[File]"), stream).Status);

        foreach ((string target, string header) in new[] { ("sheet.ods", "&[File]"), ("sheet.xlsx", "&[File]"), ("text.docx", "source.xlsx"), ("text.odt", "source.xlsx") })
        {
            string path = _cli.Path(target);
            CliHarness.RunExpecting(ExitCode.Ok, "convert", source, "--out", path, "--quiet");
            DocumentCodecCatalog catalog = CodecComposition.CreateCatalog();
            Assert.Equal(header, DocumentIo.LoadOrThrow(path, catalog, new DocumentReadOptions(), null).Document.RunningContent.Header(PageSelection.Default)[0].Text);
        }
    }

    [Fact]
    public void A_Sheet_Taken_Out_Of_A_Workbook_Keeps_Its_Page()
    {
        RichTextDocument sheet = DocumentOptions.ExtractSheet(Workbook("head"), 1);
        Assert.Equal(301, sheet.PageGeometry!.Width);
        Assert.Equal("head", sheet.RunningContent.Header(PageSelection.Default)[0].Text);
    }
}
