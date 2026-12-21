namespace Broiler.Documents.Docx.Tests;

/// <summary>Section breaks that come back from a re-save as they were read.</summary>
public sealed class DocxSectionResaveTests
{
    private static RichTextDocument Read(byte[] package)
    {
        using var stream = new MemoryStream(package, writable: false);
        return new DocxDocumentCodec().Read(stream).Document;
    }

    private static string Section(string type, int columns = 1) =>
        "<w:sectPr><w:type w:val=\"" + type + "\"/><w:pgSz w:w=\"12240\" w:h=\"15840\"/><w:cols w:num=\"" + columns + "\"/></w:sectPr>";

    [Fact]
    public void A_Section_Before_A_New_Page_Keeps_Its_Own_Start()
    {
        // w:type says how a section starts against the one before it. The
        // middle section is continuous though the one after it starts a page;
        // written as nextPage it made a page of its own.
        RichTextDocument source = Read(DocxTestPackage.FromBody(
            "<w:p><w:pPr>" + Section("nextPage") + "</w:pPr><w:r><w:t>one</w:t></w:r></w:p>" +
            "<w:p><w:pPr>" + Section("continuous", 2) + "</w:pPr><w:r><w:t>two</w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>three</w:t></w:r></w:p>" + Section("nextPage")));
        RichTextDocument restored = Read(DocxDocumentCodec.WriteToArray(source));

        Assert.Equal([false, false, true], source.Paragraphs.Select(paragraph => paragraph.Style.PageBreakBefore));
        Assert.Equal([false, false, true], restored.Paragraphs.Select(paragraph => paragraph.Style.PageBreakBefore));
        Assert.Equal(source.Sections.Select(section => section.BreakType), restored.Sections.Select(section => section.BreakType));
    }

    [Fact]
    public void An_Empty_Paragraph_Ending_A_Section_Keeps_The_Space_Below_It()
    {
        RichTextDocument source = Read(DocxTestPackage.FromBody(
            "<w:p><w:r><w:t>one</w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:spacing w:after=\"200\"/></w:pPr></w:p>" +
            "<w:p><w:pPr><w:spacing w:after=\"200\"/>" + Section("nextPage") + "</w:pPr></w:p>" +
            "<w:p><w:r><w:t>two</w:t></w:r></w:p>" + Section("nextPage", 2)));
        RichTextDocument restored = Read(DocxDocumentCodec.WriteToArray(source));

        Assert.Equal(10, source.Paragraphs[1].Style.SpacingAfter, 2);
        Assert.Equal(source.ParagraphCount, restored.ParagraphCount);
        Assert.Equal(10, restored.Paragraphs[1].Style.SpacingAfter, 2);
    }
}
