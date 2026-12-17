namespace Broiler.Documents.Docx.Tests;

/// <summary>
/// An inline drawing (<c>wp:inline</c>) that shares its line with text or tabs
/// stands in the line where it was written, as a character
/// (<see cref="DocumentShape.CharacterSlot"/>). tdf149546.docx's footer holds
/// two tabs and a group of a triangle and a text box: LibreOffice sets the
/// group against the right tab stop. broilerdoc drew it at the column's left
/// edge, below the footer's line and off the page.
/// </summary>
public sealed class DocxInlineShapeSlotTests
{
    private const string Effect = "<wp:effectExtent l=\"12700\" t=\"25400\" r=\"38100\" b=\"50800\"/>";

    private static string Box(string id, long x, long y, long cx, long cy) =>
        "<wps:wsp><wps:cNvPr id=\"" + id + "\" name=\"r" + id + "\"/><wps:cNvSpPr/>" +
        "<wps:spPr><a:xfrm><a:off x=\"" + x + "\" y=\"" + y + "\"/><a:ext cx=\"" + cx + "\" cy=\"" + cy + "\"/></a:xfrm>" +
        "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" +
        "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln><a:noFill/></a:ln></wps:spPr>" +
        "<wps:bodyPr/></wps:wsp>";

    /// <summary>An inline drawing 200 by 100 points holding <paramref name="graphicXml"/>.</summary>
    private static string Inline(string uri, string graphicXml) =>
        "<w:r><w:drawing>" +
        "<wp:inline xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\">" +
        "<wp:extent cx=\"2540000\" cy=\"1270000\"/>" + Effect + "<wp:docPr id=\"1\" name=\"d\"/>" +
        "<a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
        "<a:graphicData uri=\"" + uri + "\">" + graphicXml + "</a:graphicData></a:graphic></wp:inline>" +
        "</w:drawing></w:r>";

    private static string Group(string children) => Inline(
        "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup",
        "<wpg:wgp xmlns:wpg=\"http://schemas.microsoft.com/office/word/2010/wordprocessingGroup\" " +
        "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\">" +
        "<wpg:cNvGrpSpPr/><wpg:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2540000\" cy=\"1270000\"/>" +
        "<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"2540000\" cy=\"1270000\"/></a:xfrm></wpg:grpSpPr>" +
        children + "</wpg:wgp>");

    private static string Shape() => Inline(
        "http://schemas.microsoft.com/office/word/2010/wordprocessingShape",
        Box("2", 0, 0, 2540000, 1270000).Replace("<wps:wsp>",
            "<wps:wsp xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\">"));

    private const string Tabs = "<w:r><w:tab/></w:r><w:r><w:tab/></w:r>";

    [Fact]
    public void A_Group_After_Two_Tabs_Shares_One_Slot_At_The_Tabs()
    {
        RichTextDocument document = DocxTestPackage.ReadBody("<w:p>" + Tabs +
            Group(Box("2", 0, 0, 1270000, 1270000) + Box("3", 1270000, 635000, 1270000, 635000)) + "</w:p>").Document;

        Assert.Equal(2, document.Shapes.Count);
        DocumentShape first = document.Shapes[0], second = document.Shapes[1];
        ShapeCharacterSlot slot = Assert.IsType<ShapeCharacterSlot>(first.CharacterSlot);
        Assert.Same(slot, second.CharacterSlot);
        Assert.Equal(2, slot.Offset);
        // The extent and the effect extent round it: 1 + 200 + 3 by 2 + 100 + 4.
        Assert.Equal(204, slot.Width, 3);
        Assert.Equal(106, slot.Height, 3);
        // Each box from the slot's corner, the effect extent in.
        Assert.Equal((1, 2), (first.OffsetX, first.OffsetY));
        Assert.Equal((101, 52), (second.OffsetX, second.OffsetY));
        Assert.False(first.OffsetFromPage);
    }

    [Fact]
    public void A_Shape_After_Text_Stands_At_The_End_Of_The_Text()
    {
        RichTextDocument document = DocxTestPackage.ReadBody(
            "<w:p><w:r><w:t>Test AnchorId</w:t></w:r>" + Shape() + "</w:p>").Document;

        DocumentShape shape = Assert.Single(document.Shapes);
        Assert.Equal(13, Assert.IsType<ShapeCharacterSlot>(shape.CharacterSlot).Offset);
        Assert.Equal("Test AnchorId", document.PlainText);
    }

    [Fact]
    public void A_Shape_Alone_In_Its_Paragraph_Keeps_The_Line_Reserved_For_It()
    {
        RichTextDocument document = DocxTestPackage.ReadBody("<w:p>" + Shape() + "</w:p>").Document;

        Assert.Null(Assert.Single(document.Shapes).CharacterSlot);
    }

    [Fact]
    public void A_Floating_Shape_Has_No_Slot()
    {
        string anchored = Shape()
            .Replace("<wp:inline ", "<wp:anchor behindDoc=\"0\" relativeHeight=\"1\" ")
            .Replace("</wp:inline>", "</wp:anchor>")
            .Replace("<wp:extent ", "<wp:positionH relativeFrom=\"column\"><wp:posOffset>0</wp:posOffset></wp:positionH>" +
                "<wp:positionV relativeFrom=\"paragraph\"><wp:posOffset>0</wp:posOffset></wp:positionV><wp:extent ");
        RichTextDocument document = DocxTestPackage.ReadBody("<w:p>" + Tabs + anchored + "</w:p>").Document;

        Assert.Null(Assert.Single(document.Shapes).CharacterSlot);
    }
}
