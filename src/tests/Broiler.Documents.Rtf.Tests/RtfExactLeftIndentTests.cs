using System.Text;

namespace Broiler.Documents.Rtf.Tests;

public sealed class RtfExactLeftIndentTests
{
    [Theory]
    [InlineData(500, 25)]
    [InlineData(510, 25.5)]
    [InlineData(-100, -5)]
    [InlineData(0, 0)]
    public void Exact_Left_Indents_Are_Kept_On_Read_And_Write(int twips, double expected)
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes("{\\rtf1\\li" + twips + " offset}"));
        var document = new RtfDocumentCodec().Read(input).Document;
        var paragraph = Assert.Single(document.Paragraphs);
        Assert.Equal(expected, paragraph.Style.LeftIndentIn(), 4);
        using var written = new MemoryStream();
        new RtfDocumentCodec().Write(document, written);
        written.Position = 0;
        Assert.Equal(expected, Assert.Single(new RtfDocumentCodec().Read(written).Document.Paragraphs).Style.LeftIndentIn(), 4);
    }

    [Theory]
    [InlineData("\\pard\\li0\\ls1\\ilvl0 item\\par}")]
    [InlineData("\\pard\\ls1\\ilvl1 item}")]
    public void A_List_Item_Is_At_Indent_Level_One_At_Least_Where_It_Stands(string body)
    {
        // DOCX and HTML read a list item at its margin as level one; read as
        // level nought here, it changed level on every trip through RTF.
        const string lists =
            "{\\rtf1{\\*\\listtable{\\list\\listtemplateid1{\\listlevel\\levelnfc23{\\leveltext\\'01\\u8226 ?;}}" +
            "{\\listlevel\\levelnfc23{\\leveltext\\'01\\u8226 ?;}}\\listid1}}" +
            "{\\*\\listoverridetable{\\listoverride\\listid1\\listoverridecount0\\ls1}}";
        using var input = new MemoryStream(Encoding.ASCII.GetBytes(lists + body));
        var paragraph = Assert.Single(new RtfDocumentCodec().Read(input).Document.Paragraphs);
        Assert.NotEqual(ListKind.None, paragraph.Style.ListKind);
        Assert.Equal(1, paragraph.Style.IndentLevel);
        Assert.Equal(0, paragraph.Style.LeftIndentIn(), 4);
    }
}
