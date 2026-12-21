using System.Text;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>What a re-save as RTF used to move, resize or leave out.</summary>
public sealed class RtfResaveTests
{
    private const string Box =
        "{\\shp{\\*\\shpinst\\shpleft720\\shptop1440\\shpright2160\\shpbottom2880\\shpbxpage\\shpbypage\\shpwr3" +
        "{\\sp{\\sn shapeType}{\\sv 202}}{\\shptxt\\pard\\plain box\\par}}}";

    private static RichTextDocument Read(string rtf) => RtfReader.Read(Encoding.ASCII.GetBytes(rtf)).Document;

    private static string Write(RichTextDocument document) => Encoding.ASCII.GetString(RtfWriter.WriteToArray(document));

    [Fact]
    public void A_Paragraph_Of_Shapes_Alone_Still_Starts_Its_Page()
    {
        // n818997.rtf: a \page waits for text, so before a paragraph that only
        // anchors a shape it left the shape on the page before.
        RichTextDocument source = Read("{\\rtf1 first\\par\\pard\\pagebb " + Box + "\\par}");
        Assert.True(source.Paragraphs[1].Style.PageBreakBefore);

        RichTextDocument restored = Read(Write(source));

        Assert.True(restored.Paragraphs[1].Style.PageBreakBefore);
        Assert.Equal(1, Assert.Single(restored.Shapes).ParagraphIndex);
    }

    [Fact]
    public void An_Empty_Paragraph_Keeps_The_Size_Of_Its_Mark()
    {
        // tdf158978.rtf: every blank line came back in \plain's 12 points.
        RichTextDocument source = Read(
            "{\\rtf1{\\fonttbl{\\f0 Arial;}{\\f1 Courier New;}}\\pard\\plain\\f1\\fs18 \\par\\pard\\plain\\fs24 text{\\fs40\\par}" +
            "\\trowd\\cellx3000\\pard\\intbl\\plain\\fs14 \\cell\\row\\pard\\plain end\\par}");

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(9, restored.Paragraphs[0].MarkStyle.FontSize);
        Assert.Equal("Courier New", restored.Paragraphs[0].MarkStyle.FontFamily);
        Assert.Equal(20, restored.Paragraphs[1].MarkStyle.FontSize);
        Assert.Equal(12, restored.Paragraphs[1].StyleAt(0).FontSize);
        Assert.Equal(7, restored.Paragraphs[2].MarkStyle.FontSize);
    }

    [Fact]
    public void Collapsed_Paragraph_Spacing_Is_Kept()
    {
        Assert.True(Read(Write(Read("{\\rtf1\\htmautsp a\\par b\\par}"))).StyleDefaults.CollapsesParagraphSpacing);
        Assert.False(Read(Write(Read("{\\rtf1 a\\par b\\par}"))).StyleDefaults.CollapsesParagraphSpacing);
    }

    [Fact]
    public void Header_And_Footer_Shapes_Are_Written_Where_They_Stood()
    {
        // fdo45183.rtf: a header's picture filled the page and was left out.
        RichTextDocument source = Read(
            "{\\rtf1\\titlepg{\\headerf\\pard\\plain " + Box + "\\par}{\\footer\\pard\\plain foot" + Box + "\\par}body\\par}");
        DocumentShape header = Assert.Single(source.RunningContent.HeaderShapes(PageSelection.First));
        DocumentShape footer = Assert.Single(source.RunningContent.FooterShapes(PageSelection.Default));

        RichTextDocument restored = Read(Write(source));

        DocumentShape again = Assert.Single(restored.RunningContent.HeaderShapes(PageSelection.First));
        Assert.Equal((header.OffsetX, header.OffsetY, header.Width, header.Height), (again.OffsetX, again.OffsetY, again.Width, again.Height));
        Assert.Equal("box", Assert.Single(again.Paragraphs).Text);
        Assert.Equal(footer.OffsetY, Assert.Single(restored.RunningContent.FooterShapes(PageSelection.Default)).OffsetY);
        Assert.Empty(restored.Shapes);
    }

    [Fact]
    public void The_Original_Of_A_Converted_Picture_Is_Read_Back()
    {
        // RTF has no blip for a GIF. The writer converts it for other readers
        // and keeps the original in the group they skip.
        const string Gif = "47494638396101000100800000000000ffffff21f90401000000002c00000000010001000002024401003b";
        const string Png = "89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d49444154789c6360000002000005000" +
            "10d0a2db40000000049454e44ae426082";
        RichTextDocument document = Read(
            "{\\rtf1 a{\\*\\shppict{\\pict\\pngblip " + Png + "}}{\\nonshppict{\\pict\\pngblip " + Gif + "}}b\\par}");

        Assert.Equal("a" + InlineImage.PlaceholderText + "b", document.Paragraphs[0].Text);
        Assert.Equal("image/gif", document.Paragraphs[0].StyleAt(1).Image?.ContentType);
    }
}
