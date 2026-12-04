using System.Xml.Linq;

namespace Broiler.Documents.Docx.Tests;

public sealed class DocxPackageValidationTests
{
    [Fact]
    public void The_Iterative_Xml_Copy_Preserves_Namespaces_And_Node_Kinds()
    {
        XElement wrapper = XElement.Parse(
            "<outer xmlns='urn:outer' xmlns:o='urn:objects'>" +
            "<o:style o:kind='run'><property> <![CDATA[data]]><!--extra--><?setting value?></property><empty/></o:style>" +
            "</outer>", LoadOptions.PreserveWhitespace);
        XElement source = Assert.Single(wrapper.Elements());
        XElement copy = DocxPackage.CopyElement(source);

        Assert.True(XNode.DeepEquals(source, copy));
        Assert.Null(copy.Parent);
        Assert.Same(wrapper, source.Parent);
        Assert.NotSame(source.FirstNode, copy.FirstNode);
    }

    [Theory]
    [InlineData("<!DOCTYPE root [<!ENTITY text 'expanded'>]><root>&text;</root>")]
    [InlineData("<root>")]
    public void Invalid_Xml_And_Dtds_Reject_The_Main_Part(string xml)
    {
        byte[] bytes = DocxTestPackage.FromBody("", extraParts: new Dictionary<string, string>
        {
            ["word/document.xml"] = xml,
        });
        using var stream = new MemoryStream(bytes);
        DocumentReadResult result = new DocxDocumentCodec().Read(stream);
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "docx.document.xml");
        Assert.Equal(string.Empty, result.Document.PlainText);
    }

    [Fact]
    public void A_Compressed_Main_Part_Over_The_Byte_Budget_Is_Rejected()
    {
        string body = "<w:p><w:r><w:t>" + new string('x', 100_000) + "</w:t></w:r></w:p>";
        using var stream = new MemoryStream(DocxTestPackage.FromBody(body));
        DocumentReadResult result = new DocxDocumentCodec().Read(stream,
            new DocumentReadOptions(new DocumentLimits(maxBinBytes: 4096)));
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "docx.document.xml.limit");
    }
}
