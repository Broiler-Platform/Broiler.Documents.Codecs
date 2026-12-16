using System.Text;
using Broiler.Documents.Resources;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Html.Tests;

/// <summary>
/// The page colour an HTML document states on its <c>&lt;body&gt;</c> or root,
/// which CSS paints over the whole canvas.
/// </summary>
/// <remarks>
/// Found by the ranking of LibreOffice's own test documents: <c>fdo86857.html</c>
/// is a red page that LibreOffice drew red and this codec drew white.
/// </remarks>
public sealed class HtmlPageBackgroundTests
{
    private static readonly BColor Red = BColor.FromArgb(255, 0, 0);

    /// <summary>A one-pixel PNG.</summary>
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41, 0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82,
    ];

    [Theory]
    [InlineData("<body bgcolor=\"#ff0000\">")]
    [InlineData("<body style=\"background: #ff0000\">")]
    [InlineData("<body style=\"background-color: red\">")]
    [InlineData("<body bgcolor=\"#0000ff\" style=\"background: url(x.png) #ff0000 repeat\">")]
    public void The_Body_Colour_Is_The_Page_Background(string body)
    {
        RichTextDocument document = Read("<html>" + body + "<p>text</p></body></html>");

        Assert.Equal(ShapeFill.Solid(Red), document.PageBackground);
    }

    [Fact]
    public void A_Stylesheet_Rule_For_The_Body_Counts()
    {
        RichTextDocument document = Read(
            "<html><head><style>body { background-color: #ff0000 }</style></head><body><p>text</p></body></html>");

        Assert.Equal(ShapeFill.Solid(Red), document.PageBackground);
    }

    [Fact]
    public void The_Root_Background_Wins_Over_The_Body()
    {
        // CSS 2.1 §14.2: the canvas takes the root's background, and the
        // body's only where the root has none.
        RichTextDocument document = Read(
            "<html style=\"background: #ff0000\"><body bgcolor=\"#0000ff\"><p>text</p></body></html>");

        Assert.Equal(ShapeFill.Solid(Red), document.PageBackground);
    }

    [Theory]
    [InlineData("<body background=\"{0}\">")]
    [InlineData("<body style=\"background: url('{0}') repeat scroll\">")]
    public void The_Body_Picture_Tiles_The_Page_From_Its_Corner(string body)
    {
        // PageAndParagraphFilled.html: LibreOffice tiles a body's background
        // picture over the whole page from its top-left corner, at the
        // picture's own size in CSS pixels.

        string uri = "data:image/png;base64," + Convert.ToBase64String(Png);

        string html = "<html>" + string.Format(body, uri) + "<p>text</p></body></html>";
        RichTextDocument document = Read(html, new DocumentReadOptions(new DocumentLimits(maxBinBytes: Png.Length)));

        ImageFill picture = Assert.IsType<ImageFill>(document.PageBackground?.Image);
        Assert.Equal(ImageFillRepeat.Tile, picture.Repeat);
        Assert.Equal(0.75, picture.Width);
        Assert.Equal(0.75, picture.Height);
        Assert.Equal(0, picture.AlignX);
        Assert.Equal(0, picture.AlignY);
        Assert.Equal(Png, picture.Picture.Data.ToArray());

        RichTextDocument below = Read(html, new DocumentReadOptions(new DocumentLimits(maxBinBytes: Png.Length - 1)));
        Assert.Null(below.PageBackground?.Image);
    }

    [Theory]
    [InlineData("<body bgcolor=\"#ff0000\">")]
    [InlineData("<body style=\"background-color: #ff0000\">")]
    [InlineData("<body><table><tr><td style=\"background-color: #ff0000\">")]
    public void The_Page_Colour_Does_Not_Highlight_The_Text(string body)
    {
        RichTextDocument document = Read("<html>" + body + "<p>text</p></body></html>");

        Assert.All(document.Paragraphs[0].Runs, run => Assert.True(run.Style.Background.IsEmpty));
    }

    [Theory]
    [InlineData("<body>")]
    [InlineData("<body style=\"background: transparent\">")]
    public void A_Page_With_No_Colour_Has_No_Background(string body)
    {
        Assert.Null(Read("<html>" + body + "<p>text</p></body></html>").PageBackground);
    }

    [Fact]
    public void A_Background_Is_Written_On_The_Body_And_Read_Back()
    {
        RichTextDocument source = RichTextDocument.FromPlainText("text").WithPageBackground(ShapeFill.Solid(Red));

        Assert.Equal(ShapeFill.Solid(Red), Read(Write(source)).PageBackground);
    }

    [Theory]
    [InlineData("repeat", ImageFillRepeat.Tile)]
    [InlineData("no-repeat", ImageFillRepeat.Single)]
    public void A_Background_Picture_Is_Written_On_The_Body_And_Read_Back(string repeat, ImageFillRepeat expected)
    {
        // PageAndParagraphFilled.html: the picture used to leave as a black
        // page colour, which the body's text came back highlighted in.
        string uri = "data:image/png;base64," + Convert.ToBase64String(Png);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(
            "<html><body style=\"background: url('" + uri + "') " + repeat + "\"><p>text</p></body></html>"));
        var options = new DocumentReadOptions(new DocumentLimits(maxBinBytes: Png.Length), resourcePolicy: DocumentResourcePolicy.AllowOwnDocuments);
        DocumentReadResult read = new HtmlDocumentCodec().Read(input, options);
        RichTextDocument source = read.Document;
        using var output = new MemoryStream();
        new HtmlDocumentCodec().Write(source, output, new DocumentWriteOptions(resources: read.Resources));

        RichTextDocument resaved = Read(Encoding.UTF8.GetString(output.ToArray()), options);

        ImageFill picture = Assert.IsType<ImageFill>(resaved.PageBackground?.Image);
        Assert.Equal(expected, picture.Repeat);
        Assert.Equal(source.PageBackground!.Image!.Picture.Data.ToArray(), picture.Picture.Data.ToArray());
        Assert.All(resaved.Paragraphs[0].Runs, run => Assert.True(run.Style.Background.IsEmpty));
    }

    [Fact]
    public void A_Gradient_Is_Written_As_Its_Middle_Colour_And_Reported()
    {
        RichTextDocument source = RichTextDocument.FromPlainText("text")
            .WithPageBackground(new ShapeFill(BColor.FromArgb(0, 0, 0), BColor.FromArgb(200, 100, 50), 0));

        using var stream = new MemoryStream();
        DocumentWriteResult result = new HtmlDocumentCodec().Write(source, stream);

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "html.background.gradient");
        Assert.Equal(
            ShapeFill.Solid(BColor.FromArgb(100, 50, 25)),
            Read(Encoding.UTF8.GetString(stream.ToArray())).PageBackground);
    }

    private static RichTextDocument Read(string html, DocumentReadOptions? options = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
        return new HtmlDocumentCodec().Read(stream, options).Document;
    }

    private static string Write(RichTextDocument document) =>
        Encoding.UTF8.GetString(HtmlWriter.WriteToArray(document));
}
