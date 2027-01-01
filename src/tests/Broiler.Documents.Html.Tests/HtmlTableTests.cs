using System.Text;

namespace Broiler.Documents.Html.Tests;

public sealed class HtmlTableTests
{
    [Fact]
    public void Keeps_Cells_Borders_And_Empty_Cells_Separate_From_Body()
    {
        RichTextDocument document = Read("<p>before</p><table border='1' cellpadding='2' width='80%'>" +
            "<tr><th>A</th><th>B</th></tr><tr><td></td><td>value</td></tr></table><p>after</p>");
        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal(1, table.ParagraphIndex);
        Assert.Equal(4, table.ParagraphCount);
        Assert.Equal(80, table.WidthPercent);
        Assert.Equal("before\nA\nB\n\nvalue\nafter", document.PlainText);
        Assert.True(document.Paragraphs[1].StyleAt(0).Bold);
        TableCell cell = table.Rows[1].Cells[0];
        Assert.Equal(.75, cell.Borders.Left.Width);
        Assert.Equal(1.5, cell.Padding!.Value.Top);
        Assert.Equal(1, cell.ParagraphCount);
    }

    [Fact]
    public void Places_Row_And_Column_Spans_And_Retains_Nested_Tables()
    {
        RichTextDocument document = Read("<table><tr><td rowspan='2'>A</td><td colspan='2'>B</td></tr>" +
            "<tr><td><table><tr><td>inner</td></tr></table></td><td>C</td></tr></table>");
        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal(2, table.Rows[0].Cells[0].RowSpan);
        Assert.Equal(2, table.Rows[0].Cells[1].ColumnSpan);
        Assert.Equal(1, table.Rows[1].Cells[0].ColumnIndex);
        Assert.Equal(2, table.Rows[1].Cells[1].ColumnIndex);
        DocumentTable inner = Assert.Single(table.Rows[1].Cells[0].Tables);
        Assert.Equal("inner", document.Paragraphs[inner.ParagraphIndex].Text);
        Assert.Equal("A\nB\ninner\nC", document.PlainText);
    }

    [Fact]
    public void Keeps_Caption_And_Multiple_Paragraphs_In_A_Cell()
    {
        RichTextDocument document = Read("<table><caption>caption</caption><tr><td><p>one</p><p>two</p></td></tr></table>");
        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal("caption\none\ntwo", document.PlainText);
        Assert.Equal(1, table.ParagraphIndex);
        Assert.Equal(2, table.ParagraphCount);
        Assert.True(table.AutoFit);
    }

    [Fact]
    public void Roundtrip_Preserves_Nested_Tables_Spans_And_Cell_Formatting()
    {
        RichTextDocument original = Read("<p>before</p><table width='80%'>" +
            "<tr><th rowspan='2' style='background-color:#336699;border-left:2pt dashed #000000;padding:1pt 2pt 3pt 4pt'>A</th>" +
            "<th colspan='2'>B</th></tr><tr><td><table><tr><td>inner</td></tr></table></td><td></td></tr></table><p>after</p>");

        string html = Encoding.UTF8.GetString(HtmlWriter.WriteToArray(original));
        Assert.Contains("rowspan=\"2\"", html);
        Assert.Contains("colspan=\"2\"", html);
        RichTextDocument result = Read(html);
        Assert.Equal(original.PlainText, result.PlainText);
        DocumentTable table = Assert.Single(result.Tables);
        Assert.Equal(80, table.WidthPercent);
        Assert.True(table.Rows[0].IsHeader);
        TableCell cell = table.Rows[0].Cells[0];
        Assert.Equal(original.Tables[0].Rows[0].Cells[0].Shading, cell.Shading);
        Assert.Equal(4, cell.Padding!.Value.Left);
        Assert.Equal(2, cell.Borders.Left.Width);
        Assert.Equal(TableBorderStyle.Dashed, cell.Borders.Left.Style);
        Assert.Equal(1, table.Rows[1].Cells[0].ColumnIndex);
        Assert.Single(table.Rows[1].Cells[0].Tables);
    }

    [Fact]
    public void A_Row_Without_Cells_Is_Written_With_One_Unless_A_Merge_Fills_It()
    {
        // The blank rows of a sheet come without any, and a reader may pass over an empty row.
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [.. "ABCDE".Select(letter => RichTextParagraph.Plain(letter.ToString()))]).WithTables([new DocumentTable(0, 4, [
                new TableRow([new TableCell(0, 1, 0, rowSpan: 2), new TableCell(1, 1, 1)]),
                new TableRow([]),
                new TableRow([]),
                new TableRow([new TableCell(2, 1, 0, columnSpan: 2, rowSpan: 2)]),
                new TableRow([]),
                new TableRow([new TableCell(3, 1, 0)]),
            ])]);

        string html = Encoding.UTF8.GetString(HtmlWriter.WriteToArray(document));

        Assert.Equal([2, 1, 1, 1, 0, 1], html.Split("<tr>")[1..].Select(row => row.Split("<td").Length - 1));
    }

    [Theory]
    [InlineData("", 1.4)]
    [InlineData(" cellpadding='1'", 1.4)]
    [InlineData(" cellpadding='4'", 3)]
    [InlineData(" cellpadding='0'", 0)]
    [InlineData(" cellpadding='0' border='1'", 1.4)]
    public void Cell_Padding_Is_At_Least_Writers_Minimum_Unless_Stated_Away(string attributes, double padding)
    {
        RichTextDocument document = Read("<table" + attributes + "><tr><td>A</td></tr></table>");

        TableCellPadding cell = Assert.Single(document.Tables).Rows[0].Cells[0].Padding!.Value;
        Assert.Equal(padding, cell.Left, 6);
        Assert.Equal(padding, cell.Top, 6);
        Assert.Equal(padding, cell.Right, 6);
        Assert.Equal(padding, cell.Bottom, 6);
    }

    private static RichTextDocument Read(string html) =>
        new HtmlDocumentCodec().Read(new MemoryStream(Encoding.UTF8.GetBytes(html))).Document;
}
