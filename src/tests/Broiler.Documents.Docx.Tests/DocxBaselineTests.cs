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
    public void A_Paragraph_Styles_Lowering_Is_A_Distance_Kept_Under_The_Runs_Own_Size()
    {
        // tdf140668.docx: the Normal style lowers its runs by w:position -1,
        // half a point, and the run states 12.5 points. The offset was taken
        // as a share of the 11 points known when the style was read, so the
        // run was lowered by 0.56 points and read back, once saved, by 0.5.
        DocumentReadResult result = DocxTestPackage.ReadStyled(
            "<w:p><w:pPr><w:pStyle w:val=\"Lowered\"/></w:pPr><w:r><w:rPr><w:sz w:val=\"25\"/></w:rPr><w:t>x</w:t></w:r></w:p>",
            DocxTestPackage.Style("Lowered", "<w:rPr><w:position w:val=\"-1\"/></w:rPr>"));

        BaselineShift shift = Assert.IsType<BaselineShift>(Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift);
        Assert.Equal(BaselinePosition.Offset, shift.Position);
        Assert.Equal(1, shift.Scale);
        Assert.Equal(-0.5, shift.Offset * 12.5, 6);
    }

    [Theory]
    [InlineData("paragraph", "2", BaselinePosition.AutoSuperscript)]
    [InlineData("character", "6", BaselinePosition.AutoSuperscript)]
    [InlineData("character", "-1", BaselinePosition.AutoSubscript)]
    public void A_Styles_Position_Is_The_Automatic_Superscript_Or_Subscript(
        string type, string position, BaselinePosition expected)
    {
        // tdf143384_tableInFoot_negativeMargins.docx: the Normal style raises
        // its text by w:position 2. LibreOffice cannot measure a style's raise
        // against the size a run ends up with, so it draws the automatic
        // superscript at 58% (writerfilter, tdf#99602): the 13 point body at
        // 7.5. broilerdoc drew 13 points, and the body ran onto a second page.
        string run = type == "paragraph"
            ? "<w:p><w:pPr><w:pStyle w:val=\"Shifted\"/></w:pPr><w:r><w:rPr><w:sz w:val=\"26\"/></w:rPr><w:t>x</w:t></w:r></w:p>"
            : "<w:p><w:r><w:rPr><w:rStyle w:val=\"Shifted\"/><w:sz w:val=\"26\"/></w:rPr><w:t>x</w:t></w:r></w:p>";
        DocumentReadResult result = DocxTestPackage.ReadStyled(
            run,
            DocxTestPackage.Style("Shifted", "<w:rPr><w:position w:val=\"" + position + "\"/></w:rPr>", type));

        BaselineShift shift = Assert.IsType<BaselineShift>(Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift);
        Assert.Equal(expected, shift.Position);
        Assert.Equal(BaselineShift.DefaultScale, shift.Scale);
    }

    [Fact]
    public void A_Zero_Position_In_A_Style_Keeps_What_It_Inherits()
    {
        // The spec makes 0 the same as no value, and LibreOffice reads it so:
        // the pleading's "1.5 Spacing" style states 0 over Normal's 2 and its
        // text is still the automatic superscript.
        DocumentReadResult result = DocxTestPackage.ReadStyled(
            DocxTestPackage.StyledParagraph("Spacing", "x"),
            DocxTestPackage.Style("Normal", "<w:rPr><w:position w:val=\"2\"/></w:rPr>", isDefault: true) +
            DocxTestPackage.Style("Spacing", "<w:rPr><w:position w:val=\"0\"/></w:rPr>", basedOn: "Normal"));

        Assert.Equal(BaselinePosition.AutoSuperscript, Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift?.Position);
    }

    [Fact]
    public void A_Position_In_The_Document_Defaults_Is_Ignored()
    {
        // tdf140572_docDefault_superscript.docx: Word and LibreOffice both
        // ignore a w:position in w:docDefaults.
        DocumentReadResult result = DocxTestPackage.ReadStyled(
            "<w:p><w:r><w:t>x</w:t></w:r></w:p>",
            DocxTestPackage.DocumentDefaults("<w:rPr><w:position w:val=\"6\"/></w:rPr>"));

        Assert.Null(Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift);
    }

    [Fact]
    public void A_Runs_Own_Position_Is_A_Distance()
    {
        DocumentReadResult result = DocxTestPackage.ReadBody(
            "<w:p><w:r><w:rPr><w:sz w:val=\"24\"/><w:position w:val=\"6\"/></w:rPr><w:t>x</w:t></w:r></w:p>");

        BaselineShift shift = Assert.IsType<BaselineShift>(Assert.Single(result.Document.Paragraphs).StyleAt(0).Shift);
        Assert.Equal(BaselinePosition.Offset, shift.Position);
        Assert.Equal(3, shift.Offset * 12, 6);
    }
}
