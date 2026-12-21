using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Docx;

/// <summary>
/// The shapes and fills only VML states the way the model holds them: a box
/// turned about its centre, WordArt stretched over its box, and the page
/// background's picture or gradient. The reverse of what
/// <see cref="DocxVml"/> and the reader's VML path take in.
/// </summary>
public static partial class DocxWriter
{
    private static readonly XNamespace OfficeVml = "urn:schemas-microsoft-com:office:office";

    private static bool NeedsVml(DocumentShape shape) =>
        shape.Geometry is ShapeGeometry.Rectangle or ShapeGeometry.Ellipse &&
        shape.OutlinePaths is null &&
        (shape.Image is InlineImage image
            ? !image.IsMissingPayload && Math.Abs(shape.RotationRadians) <= 0.0001 && (shape.HasText || IsWashout(image) || WrapsBehindText(shape))
            : shape.StretchesTextToBox || WrapsBehindText(shape) || Math.Abs(shape.RotationRadians) > 0.0001);

    /// <summary>
    /// Whether the text runs round a shape painted below it. A DrawingML
    /// anchor cannot say so: a wrapped one is in front whatever its
    /// <c>behindDoc</c>, as LibreOffice reads it (tdf123163-1.docx).
    /// </summary>
    private static bool WrapsBehindText(DocumentShape shape) =>
        shape.BehindText && shape.Wrap != ShapeWrap.None && !shape.DrawsInFront;

    /// <summary>The recolouring of Word's picture watermarks, which only a <c>v:imagedata</c> states.</summary>
    private static bool IsWashout(InlineImage image) =>
        Math.Abs(image.Presentation.Brightness - 0.5) < 0.001 && Math.Abs(image.Presentation.Contrast + 0.7) < 0.001;

    /// <summary>A shape as a floating VML one in a <c>w:pict</c>.</summary>
    private static XElement BuildVmlRun(DocumentShape shape, DocxWriteContext context, bool pageAnchored)
    {
        double? bandOffset = pageAnchored ? shape.OffsetFromBandParagraph : null;
        double top = bandOffset ?? shape.OffsetY;
        double angle = shape.RotationRadians;

        // VML places the unturned box and turns it about its centre; the model
        // places the corner the turn starts from.
        double x = shape.OffsetX - ((shape.Width * (1 - Math.Cos(angle)) + shape.Height * Math.Sin(angle)) / 2);
        double y = top - ((shape.Height * (1 - Math.Cos(angle)) - shape.Width * Math.Sin(angle)) / 2);

        // A negative z-index is behind the text, counted up from the lowest.
        long order = shape.BehindText ? Math.Min(-1, (long)shape.ZOrder + int.MinValue) : Math.Max(0, shape.ZOrder);
        var style = new List<string>
        {
            "position:absolute",
            "margin-left:" + VmlPoints(x),
            "margin-top:" + VmlPoints(y),
            "width:" + VmlPoints(shape.Width),
            "height:" + VmlPoints(shape.Height),
        };
        if (Math.Abs(angle) > 0.0001)
            style.Add("rotation:" + VmlNumber(angle * 180 / Math.PI));
        style.Add("z-index:" + order.ToString(CultureInfo.InvariantCulture));
        style.Add("mso-position-horizontal-relative:" + (shape.OffsetXFromColumn || shape.OffsetXFromCell ? "text" : "margin"));
        if (pageAnchored && bandOffset is null)
            style.Add("mso-position-vertical-relative:page");
        if (shape.Wrap != ShapeWrap.None && (shape.WrapDistance > 0 || shape.WrapMargins is not null))
        {
            style.Add("mso-wrap-distance-left:" + VmlPoints(shape.WrapMargins?.Left ?? shape.WrapDistance));
            style.Add("mso-wrap-distance-top:" + VmlPoints(shape.WrapMargins?.Top ?? shape.WrapDistance));
            style.Add("mso-wrap-distance-right:" + VmlPoints(shape.WrapMargins?.Right ?? shape.WrapDistance));
            style.Add("mso-wrap-distance-bottom:" + VmlPoints(shape.WrapMargins?.Bottom ?? shape.WrapDistance));
        }
        if (!shape.StretchesTextToBox && shape.TextVerticalAlignment != CellVerticalAlignment.Top)
            style.Add("v-text-anchor:" + (shape.TextVerticalAlignment == CellVerticalAlignment.Bottom ? "bottom" : "middle"));

        string id = context.NextDrawingId().ToString(CultureInfo.InvariantCulture);
        var pict = new XElement(DocxNamespaces.Wordprocessing + "pict",
            new XAttribute(XNamespace.Xmlns + "v", DocxNamespaces.Vml.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "o", OfficeVml.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "w10", DocxNamespaces.VmlWord.NamespaceName));
        XElement element;
        if (shape.StretchesTextToBox)
        {
            pict.Add(WordArtType());
            element = BuildVmlWordArt(shape, context);
        }
        else if (shape.Image is InlineImage image && !shape.HasText)
        {
            element = BuildVmlPicture(image, context);
        }
        else
        {
            element = new XElement(DocxNamespaces.Vml + (shape.Geometry == ShapeGeometry.Ellipse ? "oval" : "rect"));

            // A DrawingML picture has no text of its own, so a box that holds
            // both is one filled with the picture.
            ShapeFill? fill = shape.Image is InlineImage picture
                ? ShapeFill.Solid(BColor.White) with { Image = new ImageFill(picture, ImageFillRepeat.Stretch) }
                : shape.Fill;
            AddVmlPaint(element, fill, shape.Outline, shape.OutlineWidth, context);
            if (shape.HasText)
                element.Add(BuildVmlTextBox(shape, context));
        }

        element.Add(new XAttribute("id", "Shape" + id), new XAttribute("style", string.Join(';', style)));
        if (shape.Wrap != ShapeWrap.None)
        {
            element.Add(new XElement(DocxNamespaces.VmlWord + "wrap",
                new XAttribute("type", shape.Wrap == ShapeWrap.TopAndBottom ? "topAndBottom" : "square"),
                shape.WrapSide switch
                {
                    WrapSide.Left => new XAttribute("side", "left"),
                    WrapSide.Right => new XAttribute("side", "right"),
                    _ => null,
                }));
        }

        pict.Add(element);
        return new XElement(DocxNamespaces.Wordprocessing + "r", pict);
    }

    /// <summary>
    /// The plain-text WordArt type, 136, as Word defines it. The shape names
    /// it, and a reader takes the text path being on from it.
    /// </summary>
    private static XElement WordArtType() =>
        new(DocxNamespaces.Vml + "shapetype",
            new XAttribute("id", "_x0000_t136"),
            new XAttribute("coordsize", "21600,21600"),
            new XAttribute(OfficeVml + "spt", "136"),
            new XAttribute("adj", "10800"),
            new XAttribute("path", "m@7,l@8,m@5,21600l@6,21600e"),
            new XElement(DocxNamespaces.Vml + "path",
                new XAttribute("textpathok", "t"),
                new XAttribute(OfficeVml + "connecttype", "custom")),
            new XElement(DocxNamespaces.Vml + "textpath",
                new XAttribute("on", "t"),
                new XAttribute("fitshape", "t")));

    /// <summary>
    /// A text stretched over its box: its lines in a <c>v:textpath</c>, painted
    /// by the shape's fill and outlined by its stroke.
    /// </summary>
    private static XElement BuildVmlWordArt(DocumentShape shape, DocxWriteContext context)
    {
        InlineStyle glyphs = shape.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Style).FirstOrDefault(InlineStyle.Default);
        var element = new XElement(DocxNamespaces.Vml + "shape", new XAttribute("type", "#_x0000_t136"));
        AddVmlPaint(element, ShapeFill.Solid(glyphs.Foreground.IsEmpty ? BColor.Black : glyphs.Foreground), shape.TextOutline, shape.TextOutlineWidth, context);
        var style = new List<string>();
        if (!string.IsNullOrWhiteSpace(glyphs.FontFamily))
            style.Add("font-family:\"" + XmlText(glyphs.FontFamily, context).Replace("\"", string.Empty).Replace(";", string.Empty) + "\"");
        style.Add("font-size:1pt");
        if (glyphs.Bold)
            style.Add("font-weight:bold");
        if (glyphs.Italic)
            style.Add("font-style:italic");
        element.Add(new XElement(DocxNamespaces.Vml + "textpath",
            new XAttribute("style", string.Join(';', style)),
            new XAttribute("string", XmlText(string.Join('\n', shape.Paragraphs.Select(static paragraph => paragraph.Text)), context))));
        return element;
    }

    /// <summary>A picture as a <c>v:shape</c> with its <c>v:imagedata</c>, as Word writes a watermark.</summary>
    private static XElement BuildVmlPicture(InlineImage image, DocxWriteContext context)
    {
        var element = new XElement(DocxNamespaces.Vml + "shape", new XAttribute("filled", "f"), new XAttribute("stroked", "f"));
        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image, context.Resources, DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data, out string? contentType, out string? denial))
        {
            context.AddDiagnosticOnce("docx.image.omitted", "A floating picture was left out of the DOCX output because " + denial + ".");
            return element;
        }

        string description = XmlText(image.AltText, context);
        if (description.Length > 0)
            element.Add(new XAttribute("alt", description));
        element.Add(new XElement(DocxNamespaces.Vml + "imagedata",
            new XAttribute(DocxNamespaces.Relationships + "id", context.GetImagePart(image, data, contentType).RelationshipId),
            IsWashout(image) ? new XAttribute("gain", "19661f") : null,
            IsWashout(image) ? new XAttribute("blacklevel", "22938f") : null));
        return element;
    }

    private static XElement BuildVmlTextBox(DocumentShape shape, DocxWriteContext context)
    {
        context.EndLegacyList();
        bool inBand = context.InBand;
        context.InBand = false;
        var content = new XElement(DocxNamespaces.Wordprocessing + "txbxContent");
        RichTextDocument text = RichTextDocument.FromParagraphs(shape.Paragraphs).WithTables(shape.Tables);
        foreach (XElement block in BuildBlocks(text, shape.Tables, 0, text.ParagraphCount, context))
            content.Add(block);
        context.InBand = inBand;
        context.EndLegacyList();

        var style = new List<string>();
        if (shape.TextFlow != ShapeTextFlow.Horizontal)
        {
            style.Add("layout-flow:vertical");
            if (shape.TextFlow == ShapeTextFlow.BottomToTop)
                style.Add("mso-layout-flow-alt:bottom-to-top");
        }
        if (shape.GrowsToText)
            style.Add("mso-fit-shape-to-text:t");
        TableCellPadding padding = shape.TextPadding;
        return new XElement(DocxNamespaces.Vml + "textbox",
            style.Count > 0 ? new XAttribute("style", string.Join(';', style)) : null,
            new XAttribute("inset", string.Join(',', VmlPoints(padding.Left), VmlPoints(padding.Top), VmlPoints(padding.Right), VmlPoints(padding.Bottom))),
            content);
    }

    private static void AddVmlPaint(XElement element, ShapeFill? fill, BColor outline, double outlineWidth, DocxWriteContext context)
    {
        if (fill is null)
        {
            element.Add(new XAttribute("filled", "f"));
        }
        else if (BuildVmlPictureFill(fill, context) is XElement picture)
        {
            element.Add(new XAttribute("fillcolor", "#" + HexColor(fill.Start)), picture);
        }
        else if (fill.IsGradient)
        {
            (string color, XElement gradient) = BuildVmlGradient(fill);
            element.Add(new XAttribute("fillcolor", color), gradient);
        }
        else
        {
            element.Add(new XAttribute("fillcolor", "#" + HexColor(fill.Start)));
            if (fill.Start.A < 255)
                element.Add(new XElement(DocxNamespaces.Vml + "fill", new XAttribute("opacity", VmlNumber(fill.Start.A / 255d))));
        }

        if (outline.IsEmpty)
        {
            element.Add(new XAttribute("stroked", "f"));
            return;
        }
        element.Add(new XAttribute("strokecolor", "#" + HexColor(outline)), new XAttribute("strokeweight", VmlPoints(outlineWidth)));
        if (outline.A < 255)
            element.Add(new XElement(DocxNamespaces.Vml + "stroke", new XAttribute("opacity", VmlNumber(outline.A / 255d))));
    }

    /// <summary>
    /// A picture fill as a <c>v:fill</c>, <c>frame</c> stretched over the box or
    /// <c>tile</c>, or null where the fill is no picture or may not be written.
    /// </summary>
    private static XElement? BuildVmlPictureFill(ShapeFill fill, DocxWriteContext context)
    {
        if (fill.Image is not ImageFill image)
            return null;
        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image.Picture, context.Resources, DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data, out string? contentType, out string? denial))
        {
            context.AddDiagnosticOnce("docx.image.omitted", "A picture fill was left out of the DOCX output because " + denial + ".");
            return null;
        }

        DocxImagePart part = context.GetImagePart(image.Picture, data, contentType);
        return new XElement(DocxNamespaces.Vml + "fill",
            new XAttribute(DocxNamespaces.Relationships + "id", part.RelationshipId),
            new XAttribute("type", image.Repeat == ImageFillRepeat.Tile ? "tile" : "frame"));
    }

    /// <summary>
    /// A linear gradient as a <c>fillcolor</c> and its <c>v:fill</c>. VML starts
    /// one from <c>color2</c>, a focus of 50% mirrors it with
    /// <c>fillcolor</c> at the edges, and the angle runs counter-clockwise from
    /// the bottom, a quarter turn from the model's.
    /// </summary>
    private static (string Color, XElement Fill) BuildVmlGradient(ShapeFill fill)
    {
        double angle = ((90 - fill.AngleDegrees) % 360 + 360) % 360;
        var element = new XElement(
            DocxNamespaces.Vml + "fill",
            new XAttribute("color2", "#" + HexColor(fill.Axial ? fill.End : fill.Start)),
            new XAttribute("angle", Math.Round(angle, 3).ToString(CultureInfo.InvariantCulture)),
            new XAttribute("type", "gradient"));
        if (fill.Axial)
            element.Add(new XAttribute("focus", "50%"));
        return ("#" + HexColor(fill.Axial ? fill.Start : fill.End), element);
    }

    private static string VmlPoints(double points) => VmlNumber(points) + "pt";

    private static string VmlNumber(double value) =>
        Math.Round(double.IsFinite(value) ? value : 0, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
