namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// ODT read, written and read again comes back as it was read. Each case is a
/// LibreOffice sample from the Office re-save conformance run that used to
/// change on the way through.
/// </summary>
public sealed class OdtResaveTests
{
    private static DocumentReadResult Read(string body, string styles, string automaticStyles)
    {
        using var stream = new MemoryStream(
            OdtTestPackage.FromBody(body, automaticStyles, "<office:styles>" + styles + "</office:styles>"),
            writable: false);
        DocumentReadResult result = new OdtDocumentCodec().Read(
            stream,
            new DocumentReadOptions(resourcePolicy: DocumentResourcePolicy.AllowOwnDocuments));
        Assert.True(result.IsUsable);
        return result;
    }

    private static RichTextDocument ReadStyled(string body, string styles, string automaticStyles = "") =>
        Read(body, styles, automaticStyles).Document;

    private static RichTextDocument ReadBody(string body, string automaticStyles = "") =>
        ReadStyled(body, string.Empty, automaticStyles);

    [Fact]
    public void Single_Spacing_Under_A_Named_Style_With_Wider_Lines_Stays_Single()
    {
        // U-min.fodt: TextNormal sets 150%, and a paragraph over it sets 100%.
        // Single spacing is written as no attribute, so it read back at 150%.
        RichTextDocument document = ReadStyled(
            OdtTestPackage.StyledParagraph("P1", "x"),
            OdtTestPackage.Style("TextNormal", "<style:paragraph-properties fo:line-height=\"150%\"/>"),
            OdtTestPackage.Style("P1", "<style:paragraph-properties fo:line-height=\"100%\" fo:text-align=\"justify\"/>",
                parent: "TextNormal"));
        Assert.Equal(1f, document.Paragraphs[0].Style.LineSpacing, 3);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(1f, resaved.Paragraphs[0].Style.LineSpacing, 3);
    }

    private static RichTextParagraph NoteParagraph(RichTextDocument document) =>
        Assert.Single(Assert.IsType<DocumentNote>(document.Paragraphs[0].StyleAt(1).Note).Paragraphs);
}
