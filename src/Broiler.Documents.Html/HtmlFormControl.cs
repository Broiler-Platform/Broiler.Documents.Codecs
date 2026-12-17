using System;
using System.Drawing;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;
using Broiler.Dom;
using Broiler.Graphics.Color;
using Broiler.Graphics.Imaging;

namespace Broiler.Documents.Html;

/// <summary>
/// The picture of a radio button or check box form control, drawn where the
/// <c>input</c> stands in its line as LibreOffice draws it.
/// </summary>
/// <remarks>
/// <para>
/// Writer's HTML import turns an <c>input</c> into a form control anchored as a
/// character, and its PDF export draws an unchecked one as a black outline on
/// white, in the control's top-left corner whether or not the document checks
/// it: a circle 8.4 pt across for a radio button, a square 8.5 pt across for a
/// check box, both outlined 0.6 pt wide (soffice 24.2). The control's box is
/// the toolkit's preferred size, which on the reference renderer is about
/// 0.35 cm square for both (tdf155011.html: the circle at the cell's left and
/// the following space 9.9 pt to its right; a local Windows build makes it
/// 15 pt), and it sits on the baseline (<c>SwHTMLParser::InsertInput</c> sizes
/// a radio button or check box by <c>getPreferredSize</c>).
/// </para>
/// <para>
/// A control is made only inside a <c>form</c>: Writer's import inserts one
/// into the form it is reading and leaves an <c>input</c> outside every form
/// out of the document (soffice 24.2 draws nothing for one). The control is
/// a picture rather than text, as in Writer, whose text export leaves it out.
/// Other input types draw buttons and fields with text in them and are still
/// skipped.
/// </para>
/// </remarks>
internal static class HtmlFormControl
{
    private const double PreferredSize = 9.9;

    private static readonly Lazy<BImageResource> RadioPicture = new(() => Picture(round: true));

    private static readonly Lazy<BImageResource> CheckBoxPicture = new(() => Picture(round: false));

    /// <summary>
    /// The control's picture, or null for an element this codec does not draw.
    /// </summary>
    public static InlineImage? Read(DomElement element, DocumentConversionContextBuilder resources)
    {
        string type = element.GetAttribute("type")?.Trim() ?? string.Empty;
        Lazy<BImageResource>? picture =
            type.Equals("radio", StringComparison.OrdinalIgnoreCase) ? RadioPicture :
            type.Equals("checkbox", StringComparison.OrdinalIgnoreCase) ? CheckBoxPicture : null;
        if (picture is null || !InForm(element))
            return null;

        BImageResource resource = picture.Value;
        var request = new DocumentResourceRequest(
            resource,
            DocumentResourceProvenance.ReadFromSource,
            DocumentResourceDisposition.Generated,
            name: "control",
            sourceFormat: "HTML");
        if (!resources.TryAdmit(request, DocumentResourceOperations.ExtractToModel, out DocumentResourceId id, out _))
            return null;

        return new InlineImage(resource, id, PreferredSize, PreferredSize, name: "control");
    }

    private static bool InForm(DomElement element)
    {
        for (DomNode? node = element.ParentNode; node is not null; node = node.ParentNode)
        {
            if (node is DomElement ancestor && ancestor.LocalName.Equals("form", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The outline as a PNG of the preferred box, at four pixels to the point:
    /// fine enough that a page drawn at 144 dpi samples a smooth ring from it,
    /// where a much larger picture scaled down drops parts of a ring that thin.
    /// </summary>
    private static BImageResource Picture(bool round)
    {
        const float scale = 4;
        int size = (int)Math.Ceiling(PreferredSize * scale);
        float outer = (round ? 8.4f : 8.5f) * scale;
        float ring = 0.6f * scale;
        float corner = round ? outer / 2 : 0;
        float inner = outer - 2 * ring;
        using var bitmap = new BBitmap(size, size);
        using (var canvas = bitmap.OpenCanvas())
        {
            canvas.FillRoundedRect(new RectangleF(0, 0, outer, outer), new BColor(0, 0, 0), corner, corner);
            canvas.FillRoundedRect(new RectangleF(ring, ring, inner, inner), new BColor(255, 255, 255),
                round ? inner / 2 : 0, round ? inner / 2 : 0);
        }
        return BImageResource.FromEncoded(EmfRasterizer.EncodePng(bitmap), "image/png", bitmap.Width, bitmap.Height);
    }
}
