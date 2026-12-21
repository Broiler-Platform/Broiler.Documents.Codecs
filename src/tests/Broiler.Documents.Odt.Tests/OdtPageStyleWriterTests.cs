using System.IO.Compression;

namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// Page styles written back as page styles: the paper, the running content and
/// the page number each stretch of the text is set on, and the exact numbers a
/// second read lays the same pages out from.
/// </summary>
public sealed class OdtPageStyleWriterTests
{
    private static string Masters(string next = "") => "<office:automatic-styles>" +
        "<style:page-layout style:name=\"a\"><style:page-layout-properties fo:page-width=\"200pt\" fo:page-height=\"300pt\" fo:margin=\"10pt\"/></style:page-layout>" +
        "<style:page-layout style:name=\"b\"><style:page-layout-properties fo:page-width=\"300pt\" fo:page-height=\"200pt\" fo:margin=\"20pt\"/></style:page-layout>" +
        "</office:automatic-styles><office:master-styles>" +
        "<style:master-page style:name=\"Standard\" style:page-layout-name=\"a\"" + next + "><style:header><text:p>head A</text:p></style:header></style:master-page>" +
        "<style:master-page style:name=\"Other\" style:page-layout-name=\"b\"><style:footer><text:p>foot B</text:p></style:footer></style:master-page>" +
        "</office:master-styles>";

    private static byte[] Write(RichTextDocument document) => OdtDocumentCodec.WriteToArray(document);

    private static RichTextDocument Read(byte[] package)
    {
        using var stream = new MemoryStream(package, writable: false);
        return new OdtDocumentCodec().Read(stream).Document;
    }

    private static string Part(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void A_Paragraph_That_Changes_The_Page_Style_Changes_It_Again()
    {
        RichTextDocument source = OdtTestPackage.ReadStyled(
            "<text:p>first</text:p><text:p text:style-name=\"switch\">second</text:p>", Masters(),
            "<style:style style:name=\"switch\" style:family=\"paragraph\" style:master-page-name=\"Other\">" +
            "<style:paragraph-properties style:page-number=\"5\"/></style:style>").Document;

        byte[] package = Write(source);
        RichTextDocument restored = Read(package);

        Assert.Contains("style:master-page-name=", Part(package, "content.xml"), StringComparison.Ordinal);
        Assert.Equal(2, restored.Sections.Count);
        Assert.Equal(200, restored.Sections[0].Page!.Width);
        Assert.Equal(300, restored.Sections[1].Page!.Width);
        Assert.Equal(5, restored.Sections[1].PageNumberStart);
        Assert.Equal("head A", Assert.Single(restored.Sections[0].RunningContent!.Header(PageSelection.Default)).Text);
        Assert.Empty(restored.Sections[1].RunningContent!.Header(PageSelection.Default));
        Assert.Equal("foot B", Assert.Single(restored.Sections[1].RunningContent!.Footer(PageSelection.Default)).Text);
    }

    [Fact]
    public void A_Table_That_Changes_The_Page_Style_Changes_It_Again()
    {
        RichTextDocument source = OdtTestPackage.ReadStyled(
            "<text:p>first</text:p><table:table table:style-name=\"switch\"><table:table-row><table:table-cell><text:p>cell</text:p></table:table-cell></table:table-row></table:table>",
            Masters(), "<style:style style:name=\"switch\" style:family=\"table\" style:master-page-name=\"Other\"/>").Document;

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(300, restored.Sections[1].Page!.Width);
        Assert.True(Assert.Single(restored.Tables).PageBreakBefore);
    }

    [Fact]
    public void The_Page_Style_After_The_First_Page_Is_Written_As_Its_Next_Style()
    {
        RichTextDocument source = OdtTestPackage.ReadStyled(
            "<text:p>first</text:p>", Masters(" style:next-style-name=\"Other\""), string.Empty).Document;
        PageStyleSequence before = Assert.Single(source.Sections).PageStyles!;

        byte[] package = Write(source);
        PageStyleSequence after = Assert.Single(Read(package).Sections).PageStyles!;

        Assert.Contains("style:next-style-name=", Part(package, "styles.xml"), StringComparison.Ordinal);
        Assert.Equal(before.Styles.Count, after.Styles.Count);
        Assert.Equal(before.RepeatFrom, after.RepeatFrom);
        Assert.Equal(before.Styles.Select(style => style.Page?.Width), after.Styles.Select(style => style.Page?.Width));
    }

    [Fact]
    public void The_Paper_Is_Written_To_The_Same_Pixel()
    {
        // 21 cm is 595.2756 points; written rounded, the re-saved page came
        // out a pixel narrower at 144 dpi.
        var page = new PageGeometry(595.27559, 841.88976, 56.69291, 56.69291, 56.69291, 56.69291);
        PageGeometry restored = Read(Write(RichTextDocument.FromPlainText("body").WithPageGeometry(page))).PageGeometry!;

        Assert.Equal(page.Width, restored.Width, 3);
        Assert.Equal(page.Height, restored.Height, 3);
        Assert.Equal(page.MarginLeft, restored.MarginLeft, 3);
    }

    [Fact]
    public void A_Page_Layout_That_States_No_Paper_Is_Writers_Default_Page()
    {
        // LibreOffice 24.2 lays such a page out on A4 with 2 cm margins.
        const string styles = "<office:automatic-styles><style:page-layout style:name=\"pm1\"/></office:automatic-styles>" +
            "<office:master-styles><style:master-page style:name=\"Standard\" style:page-layout-name=\"pm1\"/></office:master-styles>";
        PageGeometry page = OdtTestPackage.ReadStyled("<text:p>body</text:p>", styles, string.Empty).Document.PageGeometry!;

        Assert.Equal(595.3, page.Width, 1);
        Assert.Equal(841.9, page.Height, 1);
        Assert.Equal(56.7, page.MarginLeft, 1);
    }

    [Fact]
    public void An_Empty_Paragraph_Keeps_The_Height_Of_Its_Mark()
    {
        RichTextDocument source = OdtTestPackage.ReadBody(
            "<text:p text:style-name=\"big\"/><text:p>after</text:p>",
            "<style:style style:name=\"big\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"30pt\"/></style:style>").Document;
        Assert.Equal(30, source.Paragraphs[0].MarkStyle.FontSize);

        Assert.Equal(30, Read(Write(source)).Paragraphs[0].MarkStyle.FontSize);
    }
}
