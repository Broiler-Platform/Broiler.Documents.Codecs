using System.Text;
using Broiler.Documents.Odt;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// A paragraph that names a master page the document has already started on
/// starts that page style again: the shape of
/// <c>tdf136929_framesOfParagraph.odt</c>, issue #57's rank 7.
/// </summary>
/// <remarks>
/// The document opens on "First Page", which has no footer and is followed by
/// "Standard", which has one. Its closing paragraph names "First Page" again.
/// LibreOffice draws that last page as a first page, with no footer. Both
/// starts shared one page-style sequence, which the layout reads as a single
/// run of pages, so the last page took Standard's footer.
/// </remarks>
public sealed class OdtMasterPageRestartLayoutTests
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
        "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" " +
        "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" " +
        "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\"";

    private static string Document() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<office:document " + Namespaces + " office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.text\">" +
        "<office:automatic-styles>" +
        "<style:page-layout style:name=\"pm\"><style:page-layout-properties fo:page-width=\"420pt\" fo:page-height=\"595pt\" " +
        "fo:margin-left=\"57pt\" fo:margin-right=\"57pt\" fo:margin-top=\"57pt\" fo:margin-bottom=\"57pt\"/>" +
        "<style:footer-style><style:header-footer-properties fo:min-height=\"0pt\" fo:margin-top=\"10pt\"/></style:footer-style>" +
        "</style:page-layout>" +
        "<style:style style:name=\"first\" style:family=\"paragraph\" style:master-page-name=\"First\"/>" +
        "<style:style style:name=\"break\" style:family=\"paragraph\"><style:paragraph-properties fo:break-before=\"page\"/></style:style>" +
        "</office:automatic-styles>" +
        "<office:master-styles>" +
        "<style:master-page style:name=\"First\" style:page-layout-name=\"pm\" style:next-style-name=\"Standard\"/>" +
        "<style:master-page style:name=\"Standard\" style:page-layout-name=\"pm\">" +
        "<style:footer><text:p>footer</text:p></style:footer>" +
        "</style:master-page>" +
        "</office:master-styles>" +
        "<office:body><office:text>" +
        "<text:p text:style-name=\"first\">title</text:p>" +
        "<text:p text:style-name=\"break\">body</text:p>" +
        "<text:p text:style-name=\"first\">again</text:p>" +
        "</office:text></office:body></office:document>";

    private static string TextOf(LayoutLine line) => string.Concat(line.Pieces.Select(piece => piece.Text));

    [Fact]
    public void A_Second_Start_On_The_First_Page_Style_Draws_No_Footer()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Document()), writable: false);
        RichTextDocument document = new OdtDocumentCodec().Read(stream).Document;
        using var paginated = new DocumentPaginator().Paginate(document, DocumentPaginator.PreferredSetup(document));

        string[] footers = [.. paginated.Layout.Pages.Select(page => string.Concat(page.Lines
            .Where(line => line.ParagraphIndex < 0).Select(TextOf)))];

        Assert.Equal(["", "footer", ""], footers);
    }
}
