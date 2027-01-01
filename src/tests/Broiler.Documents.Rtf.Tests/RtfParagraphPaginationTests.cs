using System.Text;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>
/// Widow and orphan control: <c>\widctlpar</c> and <c>\nowidctlpar</c> on a
/// paragraph or its style, and <c>\widowctrl</c> for the document. The expected
/// lines are those soffice 24.2 writes as <c>fo:orphans</c> and <c>fo:widows</c>
/// for the same RTF.
/// </summary>
public sealed class RtfParagraphPaginationTests
{
    private static RichTextDocument Read(string rtf) => RtfReader.Read(Encoding.Latin1.GetBytes(rtf)).Document;

    private static (string Rtf, DocumentWriteResult Result) Write(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        DocumentWriteResult result = new RtfDocumentCodec().Write(document, stream);
        return (Encoding.Latin1.GetString(stream.ToArray()), result);
    }

    private static RichTextDocument Keeping(int? orphans, int? widows) =>
        RichTextDocument.FromParagraphs([RichTextParagraph.Create("body", InlineStyle.Default,
            ParagraphStyle.Default with { OrphanLines = orphans, WidowLines = widows })]);

    private static void AssertLines(int? expected, ParagraphStyle style)
    {
        Assert.Equal(expected, style.OrphanLines);
        Assert.Equal(expected, style.WidowLines);
    }

    [Theory]
    [InlineData(@"\pard", null)]
    [InlineData(@"\pard\widctlpar", 2)]
    [InlineData(@"\pard\nowidctlpar", 0)]
    // The last one counts.
    [InlineData(@"\pard\widctlpar\nowidctlpar", 0)]
    [InlineData(@"\pard\nowidctlpar\widctlpar", 2)]
    // LibreOffice reads no number on either.
    [InlineData(@"\pard\widctlpar0", 2)]
    [InlineData(@"\pard\nowidctlpar0", 0)]
    // \pard takes it off again.
    [InlineData(@"\pard\widctlpar\pard", null)]
    public void A_Paragraph_States_Its_Widow_Control(string words, int? lines) =>
        AssertLines(lines, Read(@"{\rtf1" + words + @" body\par}").Paragraphs[0].Style);

    [Fact]
    public void A_Style_Gives_Its_Widow_Control_And_A_Paragraph_Overrides_It()
    {
        RichTextDocument document = Read(
            @"{\rtf1{\stylesheet{\s0\widctlpar Normal;}{\s1\nowidctlpar\sbasedon0 Off;}{\s2\sbasedon0 Inherits;}}" +
            @"\pard\plain One\par \pard\plain\s1 Two\par \pard\plain\s2 Three\par \pard\plain\s2\nowidctlpar Four\par}");

        AssertLines(2, document.Paragraphs[0].Style);
        AssertLines(0, document.Paragraphs[1].Style);
        AssertLines(2, document.Paragraphs[2].Style);
        AssertLines(0, document.Paragraphs[3].Style);
    }

    [Fact]
    public void The_Documents_Widow_Control_Is_For_Paragraphs_That_State_None()
    {
        RichTextDocument document = Read(@"{\rtf1\widowctrl \pard One\par \pard\nowidctlpar Two\par}");

        Assert.Equal("One\nTwo", document.PlainText);
        Assert.Equal(2, document.StyleDefaults.WidowOrphanLines);
        AssertLines(null, document.Paragraphs[0].Style);
        Assert.Equal(2, document.StyleDefaults.OrphanLinesOf(document.Paragraphs[0].Style));
        Assert.Equal(0, document.StyleDefaults.OrphanLinesOf(document.Paragraphs[1].Style));
    }

    [Theory]
    [InlineData(@"{\rtf1\pard One\par}")]
    // LibreOffice takes it only ahead of the text.
    [InlineData(@"{\rtf1\pard One\par \widowctrl\pard Two\par}")]
    public void A_Document_Without_Widow_Control_Ahead_Of_Its_Text_Has_None(string rtf) =>
        Assert.Equal(0, Read(rtf).StyleDefaults.WidowOrphanLines);

    [Theory]
    [InlineData(null, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    [InlineData(null, 2)]
    [InlineData(0, 2)]
    [InlineData(2, 2)]
    public void Widow_Control_Survives_A_Round_Trip(int? lines, int documentLines)
    {
        RichTextDocument source = Keeping(lines, lines);
        source = source.WithStyleDefaults(source.StyleDefaults with { WidowOrphanLines = documentLines });

        (string rtf, DocumentWriteResult result) = Write(source);
        RichTextDocument read = Read(rtf);

        AssertLines(lines, read.Paragraphs[0].Style);
        Assert.Equal(documentLines, read.StyleDefaults.WidowOrphanLines);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "rtf.paragraph.pagination");
    }

    [Fact]
    public void A_Document_That_States_None_Writes_None()
    {
        string rtf = Write(Keeping(null, null)).Rtf;

        Assert.DoesNotContain("widctlpar", rtf);
        Assert.DoesNotContain("widowctrl", rtf);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(4, 4)]
    [InlineData(2, 0)]
    [InlineData(1, null)]
    public void Counts_RTF_Cannot_State_Are_Reported(int? orphans, int? widows)
    {
        (string rtf, DocumentWriteResult result) = Write(Keeping(orphans, widows));

        Assert.Contains(@"\widctlpar", rtf);
        Assert.Single(result.Diagnostics, d => d.Code == "rtf.paragraph.pagination");
        AssertLines(2, Read(rtf).Paragraphs[0].Style);
    }
}
