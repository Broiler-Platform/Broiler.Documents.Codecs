namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// ODF has no paragraph mark of its own: an empty paragraph is as tall as its
/// paragraph style's text properties say, which is what the reader gives the
/// model's mark.
/// </summary>
public sealed class OdtParagraphMarkTests
{
    [Fact]
    public void An_Empty_Paragraph_Has_Its_Paragraph_Style_Text_Properties_As_Its_Mark()
    {
        DocumentReadResult result = OdtTestPackage.ReadBody(
            "<text:p text:style-name=\"P1\"/>" + OdtTestPackage.Paragraph("after"),
            OdtTestPackage.Style("P1", "<style:text-properties fo:font-size=\"8pt\"/>"));

        RichTextParagraph empty = result.Document.Paragraphs[0];
        Assert.Equal(0, empty.Length);
        Assert.Equal(8f, empty.MarkStyle.FontSize);
        Assert.Null(result.Document.Paragraphs[1].MarkStyle.FontSize);
    }

    [Fact]
    public void Empty_Span_Mark_Styles_Use_The_Inline_Depth_Limit()
    {
        string styles = OdtTestPackage.Style("P1", "<style:text-properties fo:font-size='12pt'/>") +
            OdtTestPackage.Style("S1", "<style:text-properties fo:font-size='14pt'/>", family: "text") +
            OdtTestPackage.Style("S2", "<style:text-properties fo:font-size='16pt'/>", family: "text");
        string body = "<text:p text:style-name='P1'><text:span text:style-name='S1'>" +
            "<text:span text:style-name='S2'/></text:span></text:p>" + OdtTestPackage.Paragraph("after");

        var limited = OdtTestPackage.ReadBody(body, styles, new DocumentReadOptions(new DocumentLimits(maxGroupDepth: 2)));
        var admitted = OdtTestPackage.ReadBody(body, styles, new DocumentReadOptions(new DocumentLimits(maxGroupDepth: 3)));

        Assert.Equal(12f, limited.Document.Paragraphs[0].MarkStyle.FontSize);
        Assert.Equal("after", limited.Document.Paragraphs[1].Text);
        Assert.Contains(limited.Diagnostics, diagnostic => diagnostic.Code == "odt.limit.depth");
        Assert.Equal(16f, admitted.Document.Paragraphs[0].MarkStyle.FontSize);
        Assert.DoesNotContain(admitted.Diagnostics, diagnostic => diagnostic.Code == "odt.limit.depth");
    }
}
