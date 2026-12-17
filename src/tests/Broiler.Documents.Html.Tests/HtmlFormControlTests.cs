using System.Text;

namespace Broiler.Documents.Html.Tests;

public sealed class HtmlFormControlTests
{
    [Theory]
    [InlineData("radio")]
    [InlineData("checkbox")]
    [InlineData("RADIO")]
    public void A_Radio_Button_Or_Check_Box_In_A_Form_Is_Drawn_In_Its_Line(string type)
    {
        RichTextDocument document = Read("<form><p>A<input type='" + type + "'>B</p></form>");

        RichTextParagraph paragraph = Assert.Single(document.Paragraphs);
        Assert.Equal("A" + InlineImage.PlaceholderText + "B", paragraph.Text);
        InlineImage image = Assert.IsType<InlineImage>(paragraph.StyleAt(1).Image);
        Assert.Equal(9.9, image.Width);
        Assert.Equal(9.9, image.Height);
    }

    [Fact]
    public void A_Radio_Button_And_A_Check_Box_Are_Different_Pictures()
    {
        RichTextDocument document = Read("<form><p><input type='radio'><input type='checkbox'></p></form>");

        RichTextParagraph paragraph = Assert.Single(document.Paragraphs);
        Assert.False(paragraph.StyleAt(0).Image!.Data.Span.SequenceEqual(paragraph.StyleAt(1).Image!.Data.Span));
    }

    [Fact]
    public void An_Input_Outside_A_Form_Is_Not_Drawn()
    {
        RichTextDocument document = Read("<p>A<input type='radio'>B</p>");

        Assert.Equal("AB", Assert.Single(document.Paragraphs).Text);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("hidden")]
    [InlineData("submit")]
    [InlineData("")]
    public void Other_Input_Types_Are_Still_Skipped(string type)
    {
        RichTextDocument document = Read("<form><p>A<input type='" + type + "'>B</p></form>");

        Assert.Equal("AB", Assert.Single(document.Paragraphs).Text);
    }

    [Fact]
    public void A_Control_In_A_Nested_Table_Cell_Is_Drawn_In_That_Cell()
    {
        RichTextDocument document = Read(
            "<table><tr><td><div><table><tr><td><form><table><tr><td><input type='radio'/></td></tr></table>" +
            "</form></td></tr></table></div></td></tr></table>");

        DocumentTable outer = Assert.Single(document.Tables);
        DocumentTable middle = Assert.Single(outer.Rows[0].Cells[0].Tables);
        DocumentTable inner = Assert.Single(middle.Rows[0].Cells[0].Tables);
        Assert.NotNull(document.Paragraphs[inner.ParagraphIndex].StyleAt(0).Image);
    }

    private static RichTextDocument Read(string html) =>
        new HtmlDocumentCodec().Read(new MemoryStream(Encoding.UTF8.GetBytes(html))).Document;
}
