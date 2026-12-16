namespace Broiler.Documents.Docx.Tests;

public sealed class DocxBaselineTests
{
    [Theory]
    [InlineData(PageFieldKind.PageNumber, ListNumberFormat.LowerRoman, false)]
    [InlineData(PageFieldKind.PageNumber, ListNumberFormat.Decimal, true)]
    [InlineData(PageFieldKind.PageCount, ListNumberFormat.Decimal, false)]
    [InlineData(PageFieldKind.SectionPageCount, ListNumberFormat.Decimal, false)]
    public void Page_Fields_Roundtrip_With_Their_Cached_Text(
        PageFieldKind kind, ListNumberFormat format, bool followsPageFormat)
    {
        var field = new PageField(kind, format) { FollowsPageFormat = followsPageFormat };
        var document = RichTextDocument.FromParagraphs(
            [RichTextParagraph.Create("cached", new InlineStyle { PageField = field })]);
        using var stream = new MemoryStream(DocxDocumentCodec.WriteToArray(document));
        var result = new DocxDocumentCodec().Read(stream);
        var paragraph = Assert.Single(result.Document.Paragraphs);
        Assert.Equal("cached", paragraph.Text);
        Assert.Equal(field, paragraph.StyleAt(0).PageField);
    }

    [Theory]
    [InlineData(BaselinePosition.AutoSuperscript, 0, 0.58)]
    [InlineData(BaselinePosition.AutoSubscript, 0, 0.58)]
    [InlineData(BaselinePosition.Offset, 0.25, 1)]
    [InlineData(BaselinePosition.Offset, -0.25, 1)]
    public void Baseline_Formatting_Roundtrips(BaselinePosition position, double offset, double scale)
    {
        var shift = new BaselineShift(position, offset, scale);
        var paragraph = RichTextParagraph.Create("Text", new InlineStyle { FontSize = 12, Shift = shift });
        var document = RichTextDocument.FromParagraphs([paragraph]);

        using var stream = new MemoryStream(DocxDocumentCodec.WriteToArray(document));
        var result = new DocxDocumentCodec().Read(stream);
        var back = Assert.Single(result.Document.Paragraphs);
        Assert.Equal("Text", back.Text);
        Assert.Equal(shift, back.StyleAt(0).Shift);
    }

    [Fact]
    public void A_Styles_Position_Is_A_Distance_Kept_Under_The_Runs_Own_Size()
    {
        // tdf140668.docx: a character style lowers its runs by w:position -1,
        // half a point, and the run states 12.5 points. The offset was taken
        // as a share of the 11 points known when the style was read, so the
        // run was lowered by 0.56 points and read back, once saved, by 0.5.
        DocumentReadResult result = DocxTestPackage.ReadStyled(
            "<w:p><w:r><w:rPr><w:rStyle w:val=\"Lowered\"/><w:sz w:val=\"25\"/></w:rPr><w:t>x</w:t></w:r></w:p>",
            DocxTestPackage.Style("Lowered", "<w:rPr><w:position w:val=\"-1\"/></w:rPr>", type: "character"));

        BaselineShift shift = Assert.IsType<BaselineShift>(Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift);
        Assert.Equal(BaselinePosition.Offset, shift.Position);
        Assert.Equal(-0.5, shift.Offset * 12.5, 6);
    }
}
