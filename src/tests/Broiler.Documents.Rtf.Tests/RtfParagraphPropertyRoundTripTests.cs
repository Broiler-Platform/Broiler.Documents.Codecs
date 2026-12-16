using System.Text;
using Broiler.Documents.Model;

namespace Broiler.Documents.Rtf.Tests;

public sealed class RtfParagraphPropertyRoundTripTests
{
    private static RichTextDocument Read(string rtf)
    {
        using var input = new MemoryStream(Encoding.ASCII.GetBytes(rtf));
        return new RtfDocumentCodec().Read(input).Document;
    }

    private static RichTextDocument ReSave(RichTextDocument document)
    {
        using var written = new MemoryStream();
        new RtfDocumentCodec().Write(document, written);
        written.Position = 0;
        return new RtfDocumentCodec().Read(written).Document;
    }

    [Fact]
    public void Indents_Keeps_And_Tabs_From_A_Style_Survive_A_ReSave()
    {
        // The writer names no stylesheet, so a style's hanging indent, right
        // indent, keep flags and tab stops must be spelled on the paragraph.
        var document = Read(
            @"{\rtf1{\stylesheet{\s0 Normal;}{\s1\keepn\tqr\tldot\tx4320\tqc\tx7200 Lead;}}" +
            @"\pard\plain\s1\fi-480\li480\ri300\keep x\par}");
        ParagraphStyle source = Assert.Single(document.Paragraphs).Style;
        Assert.True(source.KeepWithNext);
        Assert.True(source.KeepTogether);
        Assert.Equal(-24, source.FirstLineIndentIn, 3);
        Assert.Equal(15, source.RightIndentIn, 3);
        Assert.Equal(2, source.TabStops!.Count);

        ParagraphStyle round = Assert.Single(ReSave(document).Paragraphs).Style;
        Assert.True(round.KeepWithNext);
        Assert.True(round.KeepTogether);
        Assert.Equal(-24, round.FirstLineIndentIn, 3);
        Assert.Equal(15, round.RightIndentIn, 3);
        Assert.Equal(source.TabStops, round.TabStops);
    }

    [Fact]
    public void Keep_Words_Take_A_Zero_To_Turn_Off_And_Pard_Clears_Them()
    {
        var document = Read(@"{\rtf1\pard\keepn\keep a\par\keepn0\keep0 b\par\pard c\par}");
        Assert.True(document.Paragraphs[0].Style.KeepWithNext);
        Assert.True(document.Paragraphs[0].Style.KeepTogether);
        Assert.False(document.Paragraphs[1].Style.KeepWithNext);
        Assert.False(document.Paragraphs[1].Style.KeepTogether);
        Assert.False(document.Paragraphs[2].Style.KeepWithNext);
    }
}
