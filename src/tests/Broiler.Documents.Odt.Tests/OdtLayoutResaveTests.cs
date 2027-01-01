using System.IO.Compression;

namespace Broiler.Documents.Odt.Tests;

/// <summary>Layout an ODT re-save used to lose without the text showing it.</summary>
public sealed class OdtLayoutResaveTests
{
    private const string Changes = "<text:tracked-changes xmlns:dc=\"http://purl.org/dc/elements/1.1/\">";

    private static string Deletion(string id, string author, string content) =>
        "<text:changed-region text:id=\"" + id + "\"><text:deletion>" +
        "<office:change-info><dc:creator>" + author + "</dc:creator><dc:date>2024-03-01T10:15:00</dc:date></office:change-info>" +
        content + "</text:deletion></text:changed-region>";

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

    private static IEnumerable<string> Describe(RichTextDocument document) => document.Paragraphs.Select(paragraph =>
        paragraph.Text + "|" + paragraph.Style.ListKind + "|" + paragraph.Style.LeftIndent + "|" + paragraph.Style.LineHeightRule + "|" +
        paragraph.MarkStyle.Revision?.Author + "|" +
        string.Join(",", paragraph.Runs.Where(static run => run.Length > 0).Select(static run => run.Length + ":" + run.Style.Revision?.Author)));

    [Fact]
    public void A_Deletion_Over_A_Table_Is_One_Deletion_Again()
    {
        // tdf132944.odt: written cell by cell, the table and the ends of its
        // paragraphs came back as kept.
        RichTextDocument source = OdtTestPackage.ReadBody(
            Changes + Deletion("c1", "A", "<text:p>before</text:p>" + OdtTestPackage.Table(["x", "y"]) + "<text:p>below</text:p><text:p/>") +
            "</text:tracked-changes><text:p>kept</text:p><text:p><text:change text:change-id=\"c1\"/>after</text:p>").Document;
        Assert.Single(source.Tables);

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(Describe(source), Describe(restored));
        Assert.Equal(source.Tables[0].ParagraphIndex, Assert.Single(restored.Tables).ParagraphIndex);
        Assert.Null(restored.Paragraphs[^1].StyleAt(0).Revision);
    }

    [Fact]
    public void A_Stretch_Two_People_Deleted_Keeps_Who_Deleted_What()
    {
        // fdo66304-1.odt: the last deleter's name was put on all of it.
        RichTextDocument source = OdtTestPackage.ReadBody(
            Changes + Deletion("c1", "A", "<text:p>one </text:p>") +
            Deletion("c2", "B", "<text:p>two</text:p>" + OdtTestPackage.Table(["x"]) + "<text:p>three</text:p><text:p/>") +
            "</text:tracked-changes><text:p><text:change text:change-id=\"c1\"/><text:change text:change-id=\"c2\"/>after</text:p>").Document;

        RichTextDocument restored = Read(Write(source));

        Assert.Equal("one two", restored.Paragraphs[0].Text);
        Assert.Equal(Describe(source), Describe(restored));
    }

    [Fact]
    public void A_Deletion_Over_A_Table_Into_A_List_Leaves_The_List_To_Its_Item()
    {
        RichTextDocument source = OdtTestPackage.ReadBody(
            Changes + Deletion("c1", "A", "<text:p text:style-name=\"own\">before</text:p>" + OdtTestPackage.Table(["x"]) +
                "<text:p text:style-name=\"own\">below</text:p><text:list text:style-name=\"L\"><text:list-item><text:p/></text:list-item></text:list>") +
            "</text:tracked-changes><text:p><text:change text:change-id=\"c1\"/>item</text:p>",
            OdtTestPackage.BulletListStyle("L") +
            OdtTestPackage.Style("own", "<style:paragraph-properties fo:margin-left=\"20pt\"/>")).Document;
        Assert.Equal(ListKind.Bullet, source.Paragraphs[^1].Style.ListKind);

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(Describe(source).SkipLast(1), Describe(restored).SkipLast(1));
        Assert.Equal("item", restored.Paragraphs[^1].Text);
        Assert.Equal(ListKind.Bullet, restored.Paragraphs[^1].Style.ListKind);
    }

    [Fact]
    public void A_Deleted_Paragraph_With_No_Formatting_Of_Its_Own_Keeps_None()
    {
        // tdf130680.odt: a reader takes the formatting of the paragraph the
        // mark is in for one in a plain style, so the plain one has to say so.
        RichTextDocument source = OdtTestPackage.ReadBody(
            Changes + Deletion("c1", "A", "<text:p text:style-name=\"own\">one</text:p><text:p text:style-name=\"plain\">two</text:p>") +
            Deletion("c2", "A", "<text:p>three</text:p><text:p text:style-name=\"own\"/>") +
            "</text:tracked-changes><text:p text:style-name=\"own\"><text:change text:change-id=\"c1\"/><text:change text:change-id=\"c2\"/>after</text:p>",
            OdtTestPackage.Style("own", "<style:paragraph-properties fo:margin-left=\"20pt\"/>") +
            OdtTestPackage.Style("plain", "<style:text-properties fo:font-size=\"12pt\"/>")).Document;

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(Describe(source), Describe(restored));
    }

    [Fact]
    public void A_Shape_Anchored_To_A_List_Item_Is_Written()
    {
        RichTextDocument source = OdtTestPackage.ReadBody(
            "<text:list text:style-name=\"L\"><text:list-item><text:p>one</text:p></text:list-item><text:list-item><text:p>" +
            "<draw:rect text:anchor-type=\"paragraph\" svg:x=\"10pt\" svg:y=\"5pt\" svg:width=\"40pt\" svg:height=\"30pt\"/>two</text:p></text:list-item></text:list>",
            OdtTestPackage.BulletListStyle("L")).Document;
        Assert.Equal(1, Assert.Single(source.Shapes).ParagraphIndex);

        RichTextDocument restored = Read(Write(source));

        Assert.Equal(1, Assert.Single(restored.Shapes).ParagraphIndex);
        Assert.Equal("two", restored.Paragraphs[1].Text);
    }

    [Fact]
    public void The_Layout_Settings_Come_Back()
    {
        RichTextDocument plain = OdtTestPackage.ReadStyled("<text:p>a</text:p>",
            "<office:styles><style:default-style style:family=\"paragraph\"><style:text-properties fo:font-family=\"Arial\" fo:font-size=\"10pt\"/></style:default-style></office:styles>").Document;
        RichTextDocument source = plain.WithStyleDefaults(plain.StyleDefaults with
        {
            CollapsesParagraphSpacing = true,
            PreserveOpeningParagraphSpacing = false,
        });

        byte[] package = Write(source);
        DocumentStyleDefaults restored = Read(package).StyleDefaults;

        Assert.True(restored.CollapsesParagraphSpacing);
        Assert.False(restored.PreserveOpeningParagraphSpacing);
        Assert.Equal("Arial", restored.FontFamily);
        Assert.Equal(10, restored.FontSizePoints);
        // Undeclared, the prefix of "ooo:configuration-settings" makes
        // LibreOffice skip the set; a flag left out makes it an old document's.
        string settings = Part(package, "settings.xml");
        Assert.Contains("AddParaTableSpacing", settings, StringComparison.Ordinal);
        Assert.Contains("xmlns:ooo=\"http://openoffice.org/2004/office\"", settings, StringComparison.Ordinal);
        Assert.Contains("UseFormerLineSpacing", settings, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Calibri", 11f)] // A DOCX that names no font,
    [InlineData("Times New Roman", 10f)] // or one that has run defaults and names none there.
    [InlineData("Arial", 12f)]
    [InlineData("Liberation Sans", 10f)] // An ODS.
    [InlineData("Ari\u0001al", 12f)]
    public void Text_From_Another_Format_Keeps_The_Font_Its_Document_Has(string family, float size)
    {
        RichTextDocument plain = OdtTestPackage.ReadBody("<text:p>a</text:p><text:p/>").Document;
        RichTextDocument source = plain.WithStyleDefaults(plain.StyleDefaults with { FontFamily = family, FontSizePoints = size });

        RichTextDocument restored = Read(Write(source));

        InlineStyle text = restored.Paragraphs[0].StyleAt(0);
        family = family.Replace("\u0001", string.Empty, StringComparison.Ordinal);
        Assert.Equal((family, size), (restored.StyleDefaults.FontFamilyOf(text), restored.StyleDefaults.FontSizeOf(text)));
        Assert.Equal((family, size), (restored.StyleDefaults.FontFamily, restored.StyleDefaults.FontSizePoints));
    }

    [Fact]
    public void Writers_Own_Font_Is_Not_Given_To_Text_That_Names_None()
    {
        RichTextDocument source = OdtTestPackage.ReadBody("<text:p>a</text:p>").Document;
        Assert.Equal("Liberation Serif", source.StyleDefaults.FontFamily);

        InlineStyle restored = Read(Write(source)).Paragraphs[0].StyleAt(0);

        Assert.Null(restored.FontFamily);
        Assert.Null(restored.FontSize);
    }

    [Fact]
    public void A_Hatch_Keeps_Its_Exact_Distance()
    {
        // pagestyle_background_lo64.odt: rounded to four places the lines of a
        // page's hatch drifted a pixel off over the page.
        RichTextDocument source = OdtTestPackage.ReadStyled("<text:p>a</text:p>",
            "<office:styles><draw:hatch draw:name=\"h\" draw:style=\"double\" draw:color=\"#800000\" draw:distance=\"0.076cm\" draw:rotation=\"900\"/></office:styles>" +
            "<office:automatic-styles><style:page-layout style:name=\"a\"><style:page-layout-properties fo:page-width=\"200pt\" fo:page-height=\"300pt\" fo:margin=\"10pt\" " +
            "draw:fill=\"hatch\" draw:fill-hatch-name=\"h\"/></style:page-layout></office:automatic-styles>" +
            "<office:master-styles><style:master-page style:name=\"Standard\" style:page-layout-name=\"a\"/></office:master-styles>").Document;
        double distance = source.PageBackground!.Hatch!.Distance;

        Assert.Equal(distance, Read(Write(source)).PageBackground!.Hatch!.Distance, 8);
    }
}
