using Broiler.Documents.Model;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Doc.Tests;

public sealed class DocWriteTests
{
    [Fact]
    public void Writes_Heading_Link_List_Page_Geometry_And_A_Simple_Table()
    {
        var list = new ListReference(ListDefinition.PlainNumbers, 0);
        var document = RichTextDocument.FromParagraphs([
            RichTextParagraph.Create("Heading Ω", new InlineStyle { Bold = true, FontSize = 15, Foreground = BColor.FromArgb(0x1a, 0x69, 0x2c) },
                ParagraphStyle.Default with { HeadingLevel = 2, Alignment = TextAlignment.Center, SpacingAfter = 9 }),
            RichTextParagraph.Create("Linked", new InlineStyle { LinkHref = "https://example.org/", Underline = true }),
            RichTextParagraph.Plain("Item").WithParagraphStyle(ParagraphStyle.Default with { List = list, ListKind = list.Kind }),
            RichTextParagraph.Plain("A1"), RichTextParagraph.Plain("B1"),
            RichTextParagraph.Plain("A2"), RichTextParagraph.Plain("B2"),
            RichTextParagraph.Plain("Last\u2028line\tend").WithParagraphStyle(ParagraphStyle.Default with { PageBreakBefore = true }),
        ]).WithTables([new DocumentTable(3, 4, [
            new TableRow([new TableCell(3, 1, 0), new TableCell(4, 1, 1)]),
            new TableRow([new TableCell(5, 1, 0), new TableCell(6, 1, 1)]),
        ], [108, 132])]).WithPageGeometry(new PageGeometry(792, 612, 54, 54, 36, 36, 24, 24));

        var codec = new DocDocumentCodec();
        using var destination = new MemoryStream();
        DocumentWriteResult result = codec.Write(document, destination);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        destination.Position = 0;
        var read = codec.Read(destination);
        Assert.True(read.IsUsable);
        Assert.Equal(document.PlainText, read.Document.PlainText);
        Assert.Equal(2, read.Document.Paragraphs[0].Style.HeadingLevel);
        Assert.Equal(TextAlignment.Center, read.Document.Paragraphs[0].Style.Alignment);
        Assert.Equal(15, read.Document.Paragraphs[0].StyleAt(0).FontSize);
        Assert.True(read.Document.Paragraphs[0].StyleAt(0).Bold);
        Assert.Equal(BColor.FromArgb(0x1a, 0x69, 0x2c), read.Document.Paragraphs[0].StyleAt(0).Foreground);
        Assert.Equal("https://example.org/", read.Document.Paragraphs[1].StyleAt(0).LinkHref);
        Assert.Equal(ListKind.Numbered, read.Document.Paragraphs[2].Style.List?.Kind);
        Assert.True(read.Document.Paragraphs[^1].Style.PageBreakBefore);
        Assert.Equal(new[] { 108d, 132d }, Assert.Single(read.Document.Tables).ColumnWidths);
        Assert.Equal(2, Assert.Single(read.Document.Tables).Rows.Count);
        Assert.True(read.Document.PageGeometry!.IsLandscape);
    }

    [Fact]
    public void A_Row_Without_Cells_Gets_Empty_Ones()
    {
        // The blank rows of a sheet come without any.
        var document = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("A2"), RichTextParagraph.Plain("B2"),
            RichTextParagraph.Plain("A4"), RichTextParagraph.Plain("B4"), RichTextParagraph.Plain("after"),
        ]).WithTables([new DocumentTable(0, 4, [
            new TableRow([]), new TableRow([new TableCell(0, 1, 0), new TableCell(1, 1, 1)]),
            new TableRow([]), new TableRow([new TableCell(2, 1, 0), new TableCell(3, 1, 1)]),
        ], [108, 132])]);

        var codec = new DocDocumentCodec();
        using var destination = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, codec.Write(document, destination).Status);
        destination.Position = 0;
        RichTextDocument read = codec.Read(destination).Document;

        DocumentTable table = Assert.Single(read.Tables);
        Assert.Equal(["|", "A2|B2", "|", "A4|B4"],
            table.Rows.Select(row => string.Join('|', row.Cells.Select(cell => read.Paragraphs[cell.ParagraphIndex].Text))));
        Assert.Equal("after", read.Paragraphs[^1].Text);
    }

    [Fact]
    public void Refuses_A_Reserved_Control_Without_Changing_The_Destination()
    {
        using var stream = new MemoryStream([1, 2, 3]);
        stream.Position = 1;
        var result = new DocDocumentCodec().Write(RichTextDocument.FromPlainText("abc\u0013bad"), stream);
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Equal(DocumentDestinationState.NotStarted, result.DestinationState);
        Assert.Equal(new byte[] { 1, 2, 3 }, stream.ToArray());
        Assert.Equal(1, stream.Position);
    }
}
