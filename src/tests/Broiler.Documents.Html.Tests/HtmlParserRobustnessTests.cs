using System.Text;
using Broiler.Documents.TestSupport;

namespace Broiler.Documents.Html.Tests;

public sealed class HtmlParserRobustnessTests : ParserRobustnessTests
{
    protected override DocumentCodec CreateCodec() => new HtmlDocumentCodec();
    protected override byte[] Seed() => Encoding.UTF8.GetBytes("<html><body><p>Alpha &amp; café</p><ul><li><b>Beta</b></li></ul><a href=\"https://example.test\">link</a></body></html>");

    [Theory]
    [InlineData(3, DocumentResultStatus.Success)]
    [InlineData(2, DocumentResultStatus.Rejected)]
    public void Html_Depth_Is_Checked_Before_Projecting_The_Tree(int depth, DocumentResultStatus expected)
    {
        const string html = "<!doctype html><html><head><title>Fixture</title></head><body>" +
            "<main><p><strong>Nested text</strong></p></main><p>Sibling text</p></body></html>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(html), writable: false);

        var result = new HtmlDocumentCodec().Read(stream, new DocumentReadOptions(new DocumentLimits(maxGroupDepth: depth)));

        Assert.Equal(expected, result.Status);
        if (expected == DocumentResultStatus.Success)
        {
            Assert.Equal(["Nested text", "Sibling text"], result.Document.Paragraphs.Select(paragraph => paragraph.Text));
            Assert.True(result.Document.Paragraphs[0].StyleAt(0).Bold);
        }
        else
        {
            Assert.Empty(result.Document.PlainText);
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "html.limit.depth");
        }
    }
}

