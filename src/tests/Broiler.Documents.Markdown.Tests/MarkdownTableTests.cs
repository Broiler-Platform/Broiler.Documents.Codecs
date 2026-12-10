using System.Text;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Ods;
using Broiler.Documents.Xlsx;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.UI;
using Broiler.UI.RichEdit.Standard;
using Broiler.UI.Standard;

namespace Broiler.Documents.Markdown.Tests;

public sealed class MarkdownTableTests
{
    [Fact]
    public void Reads_Headers_Alignment_Inline_Style_And_Ragged_Rows()
    {
        const string input = """
            Before

            | Left | Center | Right |
            | :--- | :----: | ----: |
            | a\|b | *styled* | 7 |
            | short |
            | long | middle | 8 | ignored |

            After
            """;

        var result = Read(input);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Empty(result.Diagnostics);
        var document = result.Document;
        var table = Assert.Single(document.Tables);
        Assert.Equal(1, table.ParagraphIndex);
        Assert.Equal(12, table.ParagraphCount);
        Assert.Equal(4, table.Rows.Count);
        Assert.True(table.Rows[0].IsHeader);
        Assert.True(document.Paragraphs[1].StyleAt(0).Bold);
        Assert.All(table.Rows, row => Assert.Equal(3, row.Cells.Count));

        var cells = table.Rows[1].Cells.Select(cell => document.Paragraphs[cell.ParagraphIndex]).ToArray();
        Assert.Equal(new[] { "a|b", "styled", "7" }, cells.Select(cell => cell.Text));
        Assert.Equal(new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right },
            cells.Select(cell => cell.Style.Alignment));
        Assert.True(cells[1].StyleAt(0).Italic);
        Assert.Empty(document.Paragraphs[table.Rows[2].Cells[2].ParagraphIndex].Text);
        Assert.DoesNotContain("ignored", document.PlainText);
        Assert.Equal("After", document.Paragraphs[^1].Text);
    }

    [Theory]
    [InlineData("First | Second\n--- | ---:\nA | B")]
    [InlineData("| First | Second |\n| --- | ---: |\n| A | B |")]
    public void Renders_Table_Cells_Side_By_Side_In_The_Read_Only_Viewer(string input)
    {
        var document = Read(input).Document;
        var host = new RenderHost();
        using var session = new StandardUiSessionBuilder().WithDispatcher(new ImmediateUiDispatcher()).Build(host);
        session.AddRoot(new StandardRichEdit { Document = document, IsReadOnly = true, PreferredSize = host.ViewportSize });

        var commands = session.RenderFrame().Commands.OfType<BRenderCommand.DrawText>().ToArray();
        var left = Assert.Single(commands, command => command.Text.Text == "A");
        var right = Assert.Single(commands, command => command.Text.Text == "B");
        var header = Assert.Single(commands, command => command.Text.Text == "First");
        Assert.Equal(left.Origin.Y, right.Origin.Y, 3);
        Assert.True(right.Origin.X > left.Origin.X);
        Assert.True(left.Origin.Y > header.Origin.Y);
    }

    [Theory]
    [InlineData("| a | b |\n| --- |")]
    [InlineData("| a | b |\n| :--:: | --- |")]
    [InlineData("~~~\n| a | b |\n| --- | --- |\n~~~")]
    public void Leaves_Invalid_Or_Fenced_Table_Markup_As_Text(string input)
    {
        var document = Read(input).Document;
        Assert.Empty(document.Tables);
        Assert.Contains("| a | b |", document.PlainText);
    }

    [Fact]
    public void Paragraph_Limit_Drops_Whole_Rows()
    {
        var result = Read("| a | b |\n| --- | --- |\n| c | d |",
            new DocumentReadOptions(limits: new DocumentLimits(maxParagraphCount: 3)));
        var table = Assert.Single(result.Document.Tables);
        Assert.Single(table.Rows);
        Assert.Equal(2, table.ParagraphCount);
        Assert.Equal(2, result.Document.ParagraphCount);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "markdown.limit.paragraphs");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Preserves_Prose_Before_Between_And_After_Tables_In_Spreadsheet_Export(bool xlsx)
    {
        const string input = """
            Before

            | Item | Count |
            | --- | ---: |
            | Apples | 3 |

            001

            | Item | Count |
            | --- | ---: |
            | Pears | 5 |

            After
            """;

        DocumentCodec codec = xlsx ? new XlsxDocumentCodec() : new OdsDocumentCodec();
        using var output = new MemoryStream();
        var written = codec.Write(Read(input).Document, output);
        Assert.Equal(DocumentResultStatus.Success, written.Status);
        output.Position = 0;
        var reopened = codec.Read(output);
        Assert.True(reopened.IsUsable);
        SpreadsheetWorkbook workbook = reopened switch
        {
            XlsxReadResult result => result.Workbook,
            OdsReadResult result => result.Workbook,
            _ => throw new InvalidOperationException("Expected a workbook."),
        };

        Assert.Collection(workbook.Sheets,
            sheet => Assert.Equal("Before", sheet[0, 0]!.Value.Text),
            sheet =>
            {
                Assert.Equal("Apples", sheet[1, 0]!.Value.Text);
                Assert.Equal(3, sheet[1, 1]!.Value.Number);
            },
            sheet => Assert.Equal("001", sheet[0, 0]!.Value.Text),
            sheet =>
            {
                Assert.Equal("Pears", sheet[1, 0]!.Value.Text);
                Assert.Equal(5, sheet[1, 1]!.Value.Number);
            },
            sheet => Assert.Equal("After", sheet[0, 0]!.Value.Text));
    }

    private static DocumentReadResult Read(string markdown, DocumentReadOptions? options = null)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(markdown));
        return new MarkdownDocumentCodec().Read(input, options);
    }

    private sealed class RenderHost : IUiHost
    {
        public BSize ViewportSize => new(600, 400);
        public double Scale => 1;
        public BRenderList CreateRenderList(int capacity = 0) => new(capacity);
        public void Invalidate(UiInvalidation invalidation) { }
        public void Present(BRenderList renderList) { }
    }
}
