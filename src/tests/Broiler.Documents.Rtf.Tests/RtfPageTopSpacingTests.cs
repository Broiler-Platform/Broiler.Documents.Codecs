using System.Text;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>
/// tdf#165047: LibreOffice reads an RTF with its <c>TabOverMargin</c> setting,
/// which takes the space below the paragraph before off a page top's space
/// above.
/// </summary>
public sealed class RtfPageTopSpacingTests
{
    [Fact]
    public void An_Rtf_Consolidates_The_Space_Above_At_A_Page_Top()
    {
        RichTextDocument document = RtfReader.Read(Encoding.ASCII.GetBytes(@"{\rtf1 one\sa1000\par\page\sb1200 two\par}")).Document;

        Assert.True(document.StyleDefaults.ConsolidatesSpaceAboveAtPageTop);
    }
}
