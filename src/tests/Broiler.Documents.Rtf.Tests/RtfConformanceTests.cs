using System.Text;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>
/// Validates the categories in <c>docs/notes/rtf.md</c>: honoured entity
/// control words produce the right characters, ignored control words are inert,
/// and skipped destinations contribute no text.
/// </summary>
public sealed class RtfConformanceTests
{
    private static RichTextDocument Read(string rtf) =>
        RtfReader.Read(Encoding.Latin1.GetBytes(rtf)).Document;

    [Theory]
    [InlineData("\\tab", 0x0009)]
    [InlineData("\\line", 0x2028)]
    [InlineData("\\lquote", 0x2018)]
    [InlineData("\\rquote", 0x2019)]
    [InlineData("\\ldblquote", 0x201C)]
    [InlineData("\\rdblquote", 0x201D)]
    [InlineData("\\bullet", 0x2022)]
    [InlineData("\\endash", 0x2013)]
    [InlineData("\\emdash", 0x2014)]
    public void Honoured_Entity_Control_Words_Produce_The_Right_Character(string word, int expected)
    {
        string text = Read("{\\rtf1 " + word + " x}").Paragraphs[0].Text;

        Assert.Equal(expected, text[0]);
        Assert.Equal('x', text[^1]);
    }

    [Theory]
    [InlineData("\\deff0")]
    [InlineData("\\viewkind4")]
    [InlineData("\\widowctrl")]
    [InlineData("\\sl240")]
    [InlineData("\\lang1033")]
    [InlineData("\\kerning0")]
    [InlineData("\\nosupersub")]
    public void Ignored_Control_Words_Do_Not_Affect_Text(string word)
    {
        Assert.Equal("hello", Read("{\\rtf1 " + word + " hello}").PlainText);
    }

    [Fact]
    public void An_At_Least_Height_Leaves_The_Multiplier_At_One()
    {
        // An at-least height is a height, not a multiple.
        RichTextDocument document = Read("{\\rtf1\\sl480\\slmult0 text\\par}");

        Assert.Equal(ParagraphStyle.Default.LineSpacing, document.Paragraphs[0].Style.LineSpacing);
        Assert.Equal(LineHeightRule.AtLeast, document.Paragraphs[0].Style.LineHeightRule);
    }

    [Theory]
    [InlineData("{\\info{\\author Me}}")]
    [InlineData("{\\stylesheet{\\s0 Normal;}}")]
    [InlineData("{\\*\\generator App;}")]
    [InlineData("{\\*\\somethingunknown data}")]
    public void Skipped_Destinations_Contribute_No_Text(string destination)
    {
        Assert.Equal("Body", Read("{\\rtf1 " + destination + "Body}").PlainText);
    }

    [Theory]
    [InlineData("{\\header a header}")]
    [InlineData("{\\footer a footer}")]
    public void A_Header_Or_Footer_Contributes_No_Body_Text(string destination)
    {
        // These are read now rather than skipped, but they belong to the page
        // rather than to the flow: none of their text may reach the body.
        Assert.Equal("Body", Read("{\\rtf1 " + destination + "Body}").PlainText);
    }

    [Theory]
    [InlineData("\\qc", TextAlignment.Center)]
    [InlineData("\\qr", TextAlignment.Right)]
    [InlineData("\\ql", TextAlignment.Left)]
    [InlineData("\\qj", TextAlignment.Justify)]
    public void Alignment_Control_Words_Map_As_Documented(string word, TextAlignment expected)
    {
        RichTextDocument document = Read("{\\rtf1\\pard" + word + " text\\par}");

        Assert.Equal(expected, document.Paragraphs[0].Style.Alignment);
    }

    [Fact]
    public void Info_Group_Populates_Metadata_With_Unicode_Escapes_And_Feeds_Empty_Fields()
    {
        string rtf =
            "{\\rtf1\\ansi\\uc2{\\info{\\title B\\u228??r Report}{\\author Ada \\u214??.}{\\subject Q3}}" +
            "{\\field{\\*\\fldinst TITLE}{\\fldrslt }} body}";

        DocumentReadResult result = RtfReader.Read(Encoding.ASCII.GetBytes(rtf));
        Assert.Equal("Bär Report", result.Metadata.Title);
        Assert.Equal(["Ada Ö."], result.Metadata.Authors);
        Assert.Equal("Q3", result.Metadata.Subject);
        Assert.Equal("Bär Report body", result.Document.PlainText);
    }

    [Fact]
    public void Writer_Emits_Source_Pixel_Dimensions_And_Maps_Alphabetic_Lists_To_Letter_Nfc()
    {
        byte[] onePixelPng =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
            0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
            0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
            0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
            0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
            0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
            0x42, 0x60, 0x82,
        ];
        var resBuilder = new Broiler.Documents.Resources.DocumentConversionContextBuilder(DocumentResourcePolicy.AllowOwnDocuments);
        InlineImage img = resBuilder.AdmitImage(
            new InlineImage(onePixelPng, "image/png", 36, 36, "px"),
            Broiler.Documents.Resources.DocumentResourceProvenance.CallerSupplied,
            Broiler.Documents.Resources.DocumentResourceDisposition.Embedded);

        var alphaDef = new ListDefinition([new ListLevel { Format = ListNumberFormat.LowerAlphabetic, Template = "%1." }]);
        var item = RichTextParagraph.Create(
            InlineImage.PlaceholderText,
            InlineStyle.Default with { Image = img },
            ParagraphStyle.Default with { ListKind = ListKind.Numbered, List = new ListReference(alphaDef, 0) });

        using var outStream = new MemoryStream();
        DocumentWriteResult write = new RtfDocumentCodec().Write(
            RichTextDocument.FromParagraphs([item]),
            outStream,
            new DocumentWriteOptions(resources: resBuilder.Build()));

        Assert.Contains(write.Diagnostics, d => d.Code == "rtf.list.export");
        string rtf = Encoding.ASCII.GetString(outStream.ToArray());
        Assert.Contains("\\picw1\\pich1\\picwgoal720\\pichgoal720", rtf);
        Assert.Contains("\\levelnfc4", rtf);
    }

    [Fact]
    public void Legacy_Paragraph_Numbering_Decodes_Uc_Fallbacks_And_Unsupported_CodePages_Stay_Unretained()
    {
        for (int cp = 700_000; cp < 700_500; cp++)
            Assert.False(RtfCodePage.IsFullySupported(cp));

        string rtf = "{\\rtf1\\ansi{\\*\\pn\\pnlvlbody\\pndec{\\pntxtb\\uc2(\\u167??}{\\pntxta )} }Item\\par}";
        RichTextDocument doc = Read(rtf);
        ListReference list = Assert.IsType<ListReference>(doc.Paragraphs[0].Style.List);
        Assert.Equal("(§%1)", list.LevelStyle.Template);
    }
}
