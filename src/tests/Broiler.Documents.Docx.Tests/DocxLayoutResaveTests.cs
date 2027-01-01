using Broiler.Documents.Resources;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Docx.Tests;

/// <summary>Layout a DOCX re-save used to lose without the text showing it.</summary>
public sealed class DocxLayoutResaveTests
{
    private static RichTextDocument Read(byte[] package)
    {
        using var stream = new MemoryStream(package, writable: false);
        return new DocxDocumentCodec().Read(stream).Document;
    }

    private static RichTextDocument Resave(RichTextDocument document) => Read(DocxDocumentCodec.WriteToArray(document));

    private static RichTextDocument Body(string xml) => DocxTestPackage.ReadBody(xml).Document;

    [Theory]
    [InlineData("<w:docDefaults><w:rPrDefault><w:rPr/></w:rPrDefault></w:docDefaults>", "Times New Roman", 10f)]
    [InlineData("<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Arial\" w:hAnsi=\"Arial\"/><w:sz w:val=\"28\"/></w:rPr></w:rPrDefault></w:docDefaults>", "Arial", 14f)]
    // lastEmptyLineWithDirectFormatting.docx: Calibri comes from there being no
    // w:rPrDefault, so it must not come back as the text's own family.
    [InlineData("<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:rPr><w:sz w:val=\"96\"/></w:rPr></w:style>", "Calibri", 48f)]
    [InlineData("", "Calibri", 11f)]
    // floattable-anchorpos.docx: here the family is stated and the size is the one left out.
    [InlineData("<w:docDefaults><w:rPrDefault/></w:docDefaults><w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\"/></w:rPr></w:style>", "Calibri", 10f)]
    // No w:rPrDefault and a family in the default style: the size left out is 11, not 10.
    [InlineData("<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:rPr><w:rFonts w:ascii=\"Arial\" w:hAnsi=\"Arial\"/></w:rPr></w:style>", "Arial", 11f)]
    public void The_Font_Text_Falls_Back_To_Is_Kept(string styles, string family, float size)
    {
        foreach (string own in (string[])["<w:rPr><w:sz w:val=\"24\"/></w:rPr>", ""])
        {
            RichTextDocument source = DocxTestPackage.ReadStyled(
                "<w:p><w:r>" + own + "<w:t>text</w:t></w:r></w:p><w:p/>", styles).Document;
            Assert.Equal((family, size), (source.StyleDefaults.FontFamily, source.StyleDefaults.FontSizePoints));

            RichTextDocument restored = Resave(source);

            Assert.Equal((family, size), (restored.StyleDefaults.FontFamily, restored.StyleDefaults.FontSizePoints));
            Assert.Equal(source.Paragraphs[0].StyleAt(0), restored.Paragraphs[0].StyleAt(0));
        }
    }

    [Theory]
    [InlineData("Liberation Serif", 12f)] // An ODT that names no font.
    [InlineData("Liberation Sans", 10f)] // An ODS.
    [InlineData("Times New Roman", 12f)] // An RTF.
    [InlineData("Arial", 12f)]
    [InlineData("Calibri", 10f)]
    [InlineData("Calibri", 12f)]
    public void Text_From_Another_Format_Keeps_The_Font_Its_Document_Has(string family, float size)
    {
        RichTextDocument plain = RichTextDocument.FromPlainText("text\n");
        RichTextDocument source = plain.WithStyleDefaults(plain.StyleDefaults with { FontFamily = family, FontSizePoints = size });

        RichTextDocument restored = Resave(source);

        InlineStyle text = restored.Paragraphs[0].StyleAt(0);
        Assert.Equal((family, size), (restored.StyleDefaults.FontFamilyOf(text), restored.StyleDefaults.FontSizeOf(text)));
        Assert.Equal((family, size), (restored.StyleDefaults.FontFamily, restored.StyleDefaults.FontSizePoints));
    }

    [Fact]
    public void Lowered_Text_Without_A_Size_Is_Measured_At_Its_Documents()
    {
        // fdo36089.rtf: five points at the RTF's 12, and four and a half at 11.
        var lowered = new BaselineShift(BaselinePosition.Offset, -5 / 12.0, 1);
        RichTextDocument plain = RichTextDocument.FromParagraphs(
            [RichTextParagraph.Create("text", InlineStyle.Default with { Shift = lowered })]);

        InlineStyle text = Resave(plain.WithStyleDefaults(plain.StyleDefaults with { FontFamily = "Arial", FontSizePoints = 12 })).Paragraphs[0].StyleAt(0);

        Assert.Equal(12, text.FontSize);
        Assert.Equal(-5 / 12.0, text.Shift!.Value.Offset, 6);
    }

    [Fact]
    public void A_Document_That_Says_Nothing_About_Fonts_Is_Given_None()
    {
        // Plain text or Markdown: what it opens in is the program's choice.
        RichTextDocument restored = Resave(RichTextDocument.FromPlainText("text"));

        Assert.Null(restored.Paragraphs[0].StyleAt(0).FontFamily);
        Assert.Null(restored.Paragraphs[0].StyleAt(0).FontSize);
    }

    [Fact]
    public void A_Default_Font_Name_Is_Cleaned_Like_Any_Text()
    {
        RichTextDocument plain = RichTextDocument.FromPlainText("text");
        Assert.Equal("Arial", Resave(plain.WithStyleDefaults(plain.StyleDefaults with { FontFamily = "Ari\u0001al" })).StyleDefaults.FontFamily);
    }

    [Fact]
    public void Line_Numbers_Are_Kept()
    {
        RichTextDocument source = Body("<w:p><w:r><w:t>a</w:t></w:r></w:p><w:sectPr><w:pgSz w:w=\"12240\" w:h=\"15840\"/>" +
            "<w:pgMar w:left=\"1440\" w:right=\"1440\" w:top=\"1440\" w:bottom=\"1440\"/>" +
            "<w:lnNumType w:countBy=\"5\" w:start=\"2\" w:distance=\"200\" w:restart=\"continuous\"/></w:sectPr>");
        Assert.NotNull(source.PageGeometry!.LineNumbering);

        Assert.Equal(source.PageGeometry.LineNumbering, Resave(source).PageGeometry!.LineNumbering);
    }

    [Fact]
    public void A_Drop_Cap_Is_Written_As_One()
    {
        RichTextDocument source = Body(
            "<w:p><w:pPr><w:framePr w:dropCap=\"drop\" w:lines=\"3\" w:wrap=\"around\" w:vAnchor=\"text\" w:hAnchor=\"text\"/></w:pPr><w:r><w:t>D</w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>ropped initial</w:t></w:r></w:p>");
        Assert.Equal(3, source.Paragraphs[0].Style.DropCap?.Lines);

        RichTextDocument restored = Resave(source);

        Assert.Equal("Dropped initial", Assert.Single(restored.Paragraphs).Text);
        Assert.Equal(source.Paragraphs[0].Style.DropCap, restored.Paragraphs[0].Style.DropCap);
    }

    [Fact]
    public void A_Wrap_Distance_Clears_All_Sides()
    {
        // tdf105035_framePrB.docx: only the sides got the clearance, and the
        // text under the frame moved up by it.
        RichTextDocument source = RichTextDocument.FromPlainText("body").WithShapes(
        [
            new DocumentShape(0, 10, 10, 60, 40, ShapeFill.Solid(BColor.FromArgb(255, 1, 2, 3)), BColor.Empty, [], behindText: false,
                wrap: ShapeWrap.TopAndBottom, wrapDistance: 9),
        ]);

        TableCellPadding margins = Assert.Single(Resave(source).Shapes).WrapMargins!.Value;

        Assert.Equal(9, margins.Top, 2);
        Assert.Equal(9, margins.Bottom, 2);
        Assert.Equal(9, margins.Left, 2);
    }

    [Fact]
    public void A_Turned_Shape_Keeps_Its_Angle_And_Place()
    {
        RichTextDocument source = Body(
            "<w:p><w:r><w:pict xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:rect fillcolor=\"red\" style=\"position:absolute;margin-left:50pt;margin-top:20pt;" +
            "width:80pt;height:30pt;rotation:30\"/></w:pict></w:r><w:r><w:t>body</w:t></w:r></w:p>");
        DocumentShape shape = Assert.Single(source.Shapes);
        Assert.NotEqual(0, shape.RotationRadians);

        DocumentShape again = Assert.Single(Resave(source).Shapes);

        Assert.Equal(shape.RotationRadians, again.RotationRadians, 4);
        Assert.Equal(shape.OffsetX, again.OffsetX, 1);
        Assert.Equal(shape.OffsetY, again.OffsetY, 1);
    }

    [Fact]
    public void A_Cell_That_Ends_In_A_Table_Gains_No_Paragraph()
    {
        const string Inner = "<w:tbl><w:tblGrid><w:gridCol w:w=\"1000\"/></w:tblGrid><w:tr><w:tc><w:p><w:r><w:t>in</w:t></w:r></w:p></w:tc></w:tr></w:tbl>";
        RichTextDocument source = Body(
            "<w:tbl><w:tblGrid><w:gridCol w:w=\"3000\"/></w:tblGrid><w:tr><w:tc><w:p><w:r><w:t>out</w:t></w:r></w:p>" + Inner +
            "</w:tc></w:tr></w:tbl><w:p><w:r><w:t>after</w:t></w:r></w:p>");

        RichTextDocument restored = Resave(Resave(source));

        Assert.Equal(source.Paragraphs.Select(static paragraph => paragraph.Text), restored.Paragraphs.Select(static paragraph => paragraph.Text));
    }
}
