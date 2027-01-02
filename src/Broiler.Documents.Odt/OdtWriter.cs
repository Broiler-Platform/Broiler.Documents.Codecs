using Broiler.Documents.Resources;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Odt;

/// <summary>Serializes the rich-text document model to a minimal ODT package.</summary>
public static partial class OdtWriter
{
    /// <summary>The size an image with no stated display size is written at: one inch square.</summary>
    private const double DefaultImagePoints = 72.0;

    /// <summary>The deepest list nesting a written package uses, which is what the list styles declare.</summary>
    private const int MaxListLevels = 10;

    public static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null) =>
        Write(document, destination, options, default);

    internal static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options,
        System.Threading.CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);

        using MemoryStream package = StagePackage(document, options, cancellationToken, out List<DocumentDiagnostic> diagnostics);
        cancellationToken.ThrowIfCancellationRequested();
        int byteCount = (int)package.Length;
        destination.Write(package.GetBuffer(), 0, byteCount);
        return new DocumentWriteResult(
            byteCount,
            diagnostics,
            DocumentWriteResult.StatusFrom(diagnostics));
    }

    public static byte[] WriteToArray(RichTextDocument document, DocumentWriteOptions? options = null)
    {
        using MemoryStream package = StagePackage(document, options, default, out _);
        return package.ToArray();
    }

    private static MemoryStream StagePackage(
        RichTextDocument document,
        DocumentWriteOptions? options,
        System.Threading.CancellationToken cancellationToken,
        out List<DocumentDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        DocumentWriteOptions writeOptions = options ?? DocumentWriteOptions.Default;
        RichTextDocument unjoined = document;
        document = RevisionDisplay.JoinDeletedBreaks(document);
        var context = new OdtWriteContext(writeOptions.Resources)
        {
            Notes = new NoteNumberer(document.NoteNumbering),
            CancellationToken = cancellationToken,
            StyleDefaults = document.StyleDefaults,
        };
        // Deleted headings count: a document whose numbered headings were all
        // deleted (fdo66304-1.odt) still has its outline, and they are written
        // in it, from the paragraphs as they were before the join.
        context.Outline = OutlineDefinition(unjoined.Paragraphs);
        document = RecordJoinedParts(unjoined, document, context);
        document = PlanDeletedStretches(unjoined, document, context);
        foreach (NamedParagraphStyle style in document.StyleDefaults.NamedParagraphStyles)
            context.AddNamedParagraphStyle(style);

        document = PlanPages(document, context);
        context.BodyTables = document.Tables;

        // The caller's metadata, never the source document's.
        DocumentMetadata metadata = writeOptions.Metadata;

        // The body is built first because it is what discovers the automatic
        // styles, and ODF requires those to be declared ahead of it.
        XElement body = BuildBody(document, context);
        cancellationToken.ThrowIfCancellationRequested();
        XDocument content = BuildContent(body, context);
        XDocument stylesXml = BuildStyles(document.NoteNumbering, context);
        XDocument metaXml = BuildMeta(metadata, context);
        cancellationToken.ThrowIfCancellationRequested();

        var package = new MemoryStream();
        try
        {
            using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
            {
                // ODF 1.3 part 2 section 3.3: the mimetype entry comes first and is
                // stored uncompressed, so a consumer can identify the package by
                // reading its first bytes without inflating anything.
                AddStoredEntry(
                    archive,
                    OdtNamespaces.MimeTypePart,
                    Encoding.ASCII.GetBytes(OdtNamespaces.PackageMediaType));
                AddXmlEntry(archive, OdtNamespaces.ContentPart, content);
                AddXmlEntry(archive, OdtNamespaces.StylesPart, stylesXml);
                AddXmlEntry(archive, OdtNamespaces.MetaPart, metaXml);
                // Writer sets endnotes on pages of their own unless ContinuousEndnotes
                // says otherwise, so a document whose endnotes run on under its body
                // states it.
                bool continuousEndnotes = !document.NoteNumbering.EndnotesStartOnNewPage &&
                    DocumentNote.CitedIn(document.Paragraphs).Any(note => note.Kind == NoteKind.Endnote);
                XDocument settings = BuildSettings(!document.ShowsRevisions, document.StyleDefaults, continuousEndnotes);
                if (settings.Descendants(OdtNamespaces.Config + "config-item").Any())
                {
                    context.HasSettings = true;
                    AddXmlEntry(archive, OdtNamespaces.SettingsPart, settings);
                }

                foreach (OdtPicturePart picture in context.Pictures)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AddDeflatedEntry(archive, picture.PartPath, picture.Data.Span);
                }

                AddXmlEntry(archive, OdtNamespaces.ManifestPart, BuildManifest(context));
            }

            diagnostics = new List<DocumentDiagnostic>(context.Diagnostics);
            DocumentMetadataReport.Describe(
                metadata,
                OdtMetadata.UnsupportedFields(metadata),
                OdtMetadata.NarrowedFields(metadata),
                diagnostics);
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    /// <summary>
    /// One anchored shape, as ODF draws it: a custom-shape carrying its box, with
    /// the paint in a graphic style it names and, for a gradient, a name beyond
    /// that.
    /// </summary>
    private static XElement? BuildShape(DocumentShape shape, OdtWriteContext context)
    {
        if (shape.TextOverflow)
            context.AddDiagnosticOnce("odt.shape.overflow", "Explicit text-box overflow was not written; the frame and its text are retained.");
        if (shape.NextFrameName is not null)
            context.AddDiagnosticOnce("odt.shape.linked", "Text-frame chain names were retained, but clipping of linked frame text differs between applications; verify the exported document's rendering.");
        // A floating picture is a frame, not a custom shape: draw:image belongs to
        // draw:frame, and the box it is given is the box it draws in.
        if (shape.Image is InlineImage image)
            return BuildShapeFrame(shape, image, context);

        if (shape.Geometry is ShapeGeometry.Line or ShapeGeometry.LineAscending)
            return new XElement(OdtNamespaces.Draw + "line", AnchorAttributes(shape),
                new XAttribute(OdtNamespaces.Draw + "style-name", context.GetShapeStyleName(shape)),
                new XAttribute(OdtNamespaces.Draw + "z-index", shape.ZOrder),
                new XAttribute(OdtNamespaces.Svg + "x1", OdtUnits.FormatPoints(shape.OffsetX)),
                new XAttribute(OdtNamespaces.Svg + "x2", OdtUnits.FormatPoints(shape.OffsetX + shape.Width)),
                new XAttribute(OdtNamespaces.Svg + "y1", OdtUnits.FormatPoints(shape.OffsetY + (shape.Geometry == ShapeGeometry.LineAscending ? shape.Height : 0))),
                new XAttribute(OdtNamespaces.Svg + "y2", OdtUnits.FormatPoints(shape.OffsetY + (shape.Geometry == ShapeGeometry.LineAscending ? 0 : shape.Height))));

        if (shape.Geometry == ShapeGeometry.Rectangle &&
            shape.OutlinePaths is not { Count: > 0 } &&
            (shape.FrameName is not null || shape.NextFrameName is not null || ((shape.GrowsToText || shape.GrowsWidthToText || shape.Tables.Count > 0 || shape.TextPadding != default) && shape.HasText)))
            return BuildTextFrame(shape, context);

        var element = new XElement(
            OdtNamespaces.Draw + (shape.Geometry == ShapeGeometry.Ellipse ? "ellipse" : "custom-shape"),
            AnchorAttributes(shape),
            new XAttribute(
                OdtNamespaces.Draw + "z-index",
                shape.ZOrder.ToString(CultureInfo.InvariantCulture)),
            new XAttribute(OdtNamespaces.Draw + "style-name", context.GetShapeStyleName(shape)),
            new XAttribute(OdtNamespaces.Svg + "x", OdtUnits.FormatPoints(shape.OffsetX)),
            new XAttribute(OdtNamespaces.Svg + "y", OdtUnits.FormatPoints(shape.OffsetY)),
            new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatPoints(shape.Width)),
            new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatPoints(shape.Height)));

        // A custom shape carries its paragraphs directly. draw:text-box belongs to
        // draw:frame, and putting one here is a shape a reader cannot parse -
        // LibreOffice refuses the whole document rather than just the shape.
        if (shape.HasText)
        {
            RichTextDocument shapeDocument = RichTextDocument.FromParagraphs(shape.Paragraphs).WithTables(shape.Tables);
            foreach (XElement block in BuildBlocks(shapeDocument, shape.Tables, 0, shapeDocument.ParagraphCount, context))
                element.Add(block);
        }

        // ODF says what a custom shape is with an enhanced geometry, and a reader
        // that finds none has been given a shape with no form. LibreOffice keeps
        // the box and drops the text it holds, which is the worse half to lose.
        if (shape.Geometry != ShapeGeometry.Ellipse)
            element.Add(BuildEnhancedGeometry(shape, context));

        return element;
    }

    private static XElement BuildEnhancedGeometry(DocumentShape shape, OdtWriteContext context)
    {
        if (shape.OutlinePaths is { Count: > 0 } contours && TryFormatEnhancedPath(contours, out string enhancedPath))
        {
            return new XElement(
                OdtNamespaces.Draw + "enhanced-geometry",
                new XAttribute(OdtNamespaces.Draw + "type", "non-primitive"),
                new XAttribute(OdtNamespaces.Svg + "viewBox", "0 0 21600 21600"),
                new XAttribute(OdtNamespaces.Draw + "enhanced-path", enhancedPath));
        }

        if (shape.Geometry != ShapeGeometry.Rectangle)
        {
            context.AddDiagnosticOnce(
                "odt.shape.geometry",
                "A shape geometry without explicit outline paths was written as a rectangle.");
        }

        return new XElement(
            OdtNamespaces.Draw + "enhanced-geometry",
            new XAttribute(OdtNamespaces.Draw + "type", "rectangle"),
            new XAttribute(OdtNamespaces.Svg + "viewBox", "0 0 21600 21600"),
            new XAttribute(OdtNamespaces.Draw + "enhanced-path", "M 0 0 L 21600 0 21600 21600 0 21600 Z N"));
    }

    private static bool TryFormatEnhancedPath(
        IReadOnlyList<IReadOnlyList<(double X, double Y)>> contours,
        out string enhancedPath)
    {
        var sb = new StringBuilder();
        int written = 0;
        foreach (IReadOnlyList<(double X, double Y)> contour in contours)
        {
            if (contour.Count < 3 || written >= 64 || contour.Count > 512)
                continue;

            bool valid = true;
            for (int i = 0; i < contour.Count; i++)
            {
                if (!double.IsFinite(contour[i].X) || !double.IsFinite(contour[i].Y))
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
                continue;

            if (sb.Length > 0)
                sb.Append(' ');
            int x0 = (int)Math.Round(contour[0].X * 21600);
            int y0 = (int)Math.Round(contour[0].Y * 21600);
            sb.Append("M ").Append(x0.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(y0.ToString(CultureInfo.InvariantCulture)).Append(" L");
            for (int i = 1; i < contour.Count; i++)
            {
                int xi = (int)Math.Round(contour[i].X * 21600);
                int yi = (int)Math.Round(contour[i].Y * 21600);
                sb.Append(' ').Append(xi.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(yi.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append(" Z N");
            written++;
        }

        enhancedPath = sb.ToString();
        return written > 0;
    }

    /// <summary>
    /// A box that grows to its text, as LibreOffice writes one: a frame that
    /// states its width and no height, around a text box whose
    /// <c>fo:min-height</c> is the least it is.
    /// </summary>
    private static XElement BuildTextFrame(DocumentShape shape, OdtWriteContext context)
    {
        var textBox = new XElement(
            OdtNamespaces.Draw + "text-box",
            shape.NextFrameName is not null ? new XAttribute(OdtNamespaces.Draw + "chain-next-name", shape.NextFrameName) : null,
            shape.GrowsToText ? new XAttribute(OdtNamespaces.Fo + "min-height", OdtUnits.FormatPoints(Math.Max(0, shape.Height))) : null,
            shape.GrowsWidthToText ? new XAttribute(OdtNamespaces.Fo + "min-width", OdtUnits.FormatPoints(Math.Max(0, shape.Width))) : null);
        RichTextDocument shapeDocument = RichTextDocument.FromParagraphs(shape.Paragraphs).WithTables(shape.Tables);
        if (shape.HasText)
            foreach (XElement block in BuildBlocks(shapeDocument, shape.Tables, 0, shapeDocument.ParagraphCount, context))
                textBox.Add(block);

        return new XElement(
            OdtNamespaces.Draw + "frame",
            shape.FrameName is not null ? new XAttribute(OdtNamespaces.Draw + "name", shape.FrameName) : null,
            new XAttribute(OdtNamespaces.Draw + "style-name", context.GetShapeStyleName(shape)),
            new XAttribute(
                OdtNamespaces.Draw + "z-index",
                shape.ZOrder.ToString(CultureInfo.InvariantCulture)),
            AnchorAttributes(shape),
            new XAttribute(OdtNamespaces.Svg + "x", OdtUnits.FormatPoints(shape.OffsetX)),
            new XAttribute(OdtNamespaces.Svg + "y", OdtUnits.FormatPoints(shape.OffsetY)),
            !shape.GrowsWidthToText ? new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatPoints(shape.Width)) : null,
            !shape.GrowsToText ? new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatPoints(shape.Height)) : null,
            textBox);
    }

    /// <summary>
    /// One floating picture, as a paragraph-anchored frame at the shape's own
    /// box. It keeps the shape's graphic style, so a bordered picture is written
    /// with its border rather than losing it on the way out.
    /// </summary>
    private static XElement? BuildShapeFrame(DocumentShape shape, InlineImage image, OdtWriteContext context)
    {
        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image,
                context.Resources,
                DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data,
                out string? contentType,
                out string? denial))
        {
            context.AddDiagnosticOnce(
                "odt.image.omitted",
                "A floating picture was left out of the ODT output because " + denial + ".");
            return null;
        }

        OdtPicturePart part = context.GetPicturePart(image, data, contentType);
        var frame = new XElement(
            OdtNamespaces.Draw + "frame",
            new XAttribute(OdtNamespaces.Draw + "style-name", context.GetShapeStyleName(shape)),
            new XAttribute(
                OdtNamespaces.Draw + "z-index",
                shape.ZOrder.ToString(CultureInfo.InvariantCulture)),
            new XAttribute(
                OdtNamespaces.Draw + "name",
                "Image" + part.Index.ToString(CultureInfo.InvariantCulture)),
            AnchorAttributes(shape),
            new XAttribute(OdtNamespaces.Svg + "x", OdtUnits.FormatPoints(shape.OffsetX)),
            new XAttribute(OdtNamespaces.Svg + "y", OdtUnits.FormatPoints(shape.OffsetY)),
            new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatPoints(shape.Width)),
            new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatPoints(shape.Height)),
            new XElement(
                OdtNamespaces.Draw + "image",
                new XAttribute(OdtNamespaces.XLink + "href", part.PartPath),
                new XAttribute(OdtNamespaces.XLink + "type", "simple"),
                new XAttribute(OdtNamespaces.XLink + "show", "embed"),
                new XAttribute(OdtNamespaces.XLink + "actuate", "onLoad")));

        string description = XmlText(image.AltText, context);
        if (description.Length > 0)
            frame.Add(new XElement(OdtNamespaces.Svg + "title", description));

        return frame;
    }

    /// <summary>
    /// How a shape is anchored: to its paragraph, or to a page by number. The
    /// graphic style a page-anchored shape is written with says the offsets are
    /// measured from the page's content area across and from its top edge down,
    /// which is how the model measures them.
    /// </summary>
    private static XAttribute[] AnchorAttributes(DocumentShape shape) => shape.IsPageAnchored
        ?
        [
            new XAttribute(OdtNamespaces.Text + "anchor-type", "page"),
            new XAttribute(
                OdtNamespaces.Text + "anchor-page-number",
                shape.AnchorPage.ToString(CultureInfo.InvariantCulture)),
        ]
        : [new XAttribute(OdtNamespaces.Text + "anchor-type", shape.IsAsCharacter ? "as-char" : "paragraph")];

    private static XDocument BuildContent(XElement body, OdtWriteContext context)
    {
        var automaticStyles = new XElement(OdtNamespaces.Office + "automatic-styles");
        foreach (XElement style in context.AutomaticStyles)
            automaticStyles.Add(style);
        foreach (XElement style in context.ShapeStyles)
            automaticStyles.Add(style);
        foreach (XElement style in context.TableStyles)
            automaticStyles.Add(style);
        foreach (XElement gradient in context.Gradients)
            automaticStyles.Add(gradient);
        foreach (XElement listStyle in BuildListStyles(context))
            automaticStyles.Add(listStyle);
        if (context.Pictures.Count > 0)
            automaticStyles.Add(BuildFrameStyle());

        var root = new XElement(
            OdtNamespaces.Office + "document-content",
            new XAttribute(XNamespace.Xmlns + "office", OdtNamespaces.Office.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "text", OdtNamespaces.Text.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "style", OdtNamespaces.Style.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "fo", OdtNamespaces.Fo.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "svg", OdtNamespaces.Svg.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "draw", OdtNamespaces.Draw.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "table", OdtNamespaces.Table.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xlink", OdtNamespaces.XLink.NamespaceName),
            context.Regions.Count > 0 ? new XAttribute(XNamespace.Xmlns + "dc", OdtNamespaces.DublinCore.NamespaceName) : null,
            new XAttribute(OdtNamespaces.Office + "version", OdtNamespaces.WrittenVersion),
            automaticStyles,
            new XElement(OdtNamespaces.Office + "body", body));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    private static XElement BuildBody(RichTextDocument document, OdtWriteContext context)
    {
        var text = new XElement(OdtNamespaces.Office + "text");

        // A drawing anchored to a page belongs to no paragraph, so it is written
        // where LibreOffice writes one: in the body, ahead of the text.
        foreach (DocumentShape shape in document.Shapes)
        {
            if (shape.IsPageAnchored)
                text.Add(BuildShape(shape, context));
        }

        // A section with columns of its own is a text:section around its
        // paragraphs, named after the columns it states; the stretches between
        // sections are the body as it always was.
        if (document.Sections.Any(section => section.PageStyles is null && !StartsPageStyle(section) &&
            HasUnsupportedPageGeometry(section, SectionFrame(section, document))))
        {
            context.AddDiagnosticOnce(
                "odt.section.page",
                "A section's own page size and top/bottom margins were not written; its text is written within the document's page.");
        }
        if (document.Sections.Any(section => section.PageNumberStart is not null && section.ParagraphIndex > 0 && !StartsPageStyle(section)))
        {
            context.AddDiagnosticOnce(
                "odt.section.page-number",
                "A section's page-number restart was not written; its pages are numbered on from the pages before it.");
        }
        if (document.Paragraphs.Any(paragraph => paragraph.Style.List is ListReference list &&
            !ReferenceEquals(list.Definition, list.Definition.CounterGroup)))
            context.AddDiagnosticOnce("odt.list.shared-counter", "A list restart that also resets another list's shared counters was written as an independent list restart.");

        int index = 0;
        int written = 0;
        var numbering = new PlainNumbering();
        foreach (DocumentSection section in WrittenSections(document))
        {
            foreach (XElement block in BuildBlocks(document, document.Tables, index, section.ParagraphIndex, context, bodyFlow: true,
                numbering: numbering))
                text.Add(block);

            var element = new XElement(
                OdtNamespaces.Text + "section",
                new XAttribute(
                    OdtNamespaces.Text + "style-name",
                    context.GetSectionStyleName(section, SectionFrame(section, document), SectionNoteConfigurations(section, document, context))),
                new XAttribute(
                    OdtNamespaces.Text + "name",
                    "Section" + (++written).ToString(CultureInfo.InvariantCulture)));
            if (section.Hidden)
                element.Add(new XAttribute(OdtNamespaces.Text + "display", "none"));
            foreach (XElement block in BuildBlocks(document, document.Tables, section.ParagraphIndex, section.ParagraphEnd, context,
                bodyFlow: !section.Hidden, numbering: numbering))
                element.Add(block);

            text.Add(element);
            index = section.ParagraphEnd;
        }

        foreach (XElement block in BuildBlocks(document, document.Tables, index, document.ParagraphCount, context, bodyFlow: true,
            numbering: numbering))
            text.Add(block);

        if (context.SoftPageNumber > 1)
            text.SetAttributeValue(OdtNamespaces.Text + "use-soft-page-breaks", "true");
        if (context.WrittenSoftHints != document.Paragraphs.Count(paragraph => paragraph.Style.SoftPageBreakBefore > 0) ||
            context.SoftPageNumber - 1 - context.WrittenSoftHints != document.Paragraphs.Sum(paragraph =>
                paragraph.Style.SoftPageMarkerOffsets.IsDefault ? 0 : paragraph.Style.SoftPageMarkerOffsets.Length))
            context.AddDiagnosticOnce("odt.page.soft-break", "Some saved page hints could not be represented at their original positions.");

        ContinueLists(context.Regions, [text], context);

        // The tracked changes the body's marks name, listed ahead of all of it.
        if (context.Regions.Count > 0)
            text.AddFirst(new XElement(OdtNamespaces.Text + "tracked-changes", context.Regions));

        return text;
    }

    /// <summary>
    /// A deleted paragraph break inside a joined paragraph: ODF's body holds the
    /// text with its deletions taken out, so two paragraphs whose break was
    /// deleted are one <c>text:p</c> there, and the break is a paragraph
    /// boundary inside the deletion's region. See
    /// <see cref="RevisionDisplay.JoinDeletedBreaks"/>.
    /// </summary>
    private const char DeletedBreak = RevisionDisplay.DeletedBreak;

    /// <summary>
    /// Records the paragraph styles of the paragraphs each joined paragraph was
    /// made of, one per part between its <see cref="DeletedBreak"/>s, and
    /// returns <paramref name="joined"/> with each paragraph whose text before
    /// its first deleted break was all deleted in its last part's style.
    /// </summary>
    /// <remarks>
    /// The join keeps only the first paragraph's properties, so a deleted list
    /// item written in them came back out of its list. And the body paragraph
    /// holding the deletion's mark is the paragraph the text after the mark
    /// goes on in: where nothing is kept before the mark, a reader gives the
    /// first deleted paragraph its own style and the rest the body's
    /// (<see cref="OdtReader"/>'s ReadDeletion), so the body's is the last's.
    /// </remarks>
    private static RichTextDocument RecordJoinedParts(RichTextDocument unjoined, RichTextDocument joined, OdtWriteContext context)
    {
        if (joined.ParagraphCount == unjoined.ParagraphCount)
            return joined;

        // A paragraph separator the text itself held would put the parts out of
        // step with the paragraphs; then nothing is recorded.
        var recorded = new List<(int Index, ParagraphStyle[] Styles)>();
        int original = 0;
        for (int index = 0; index < joined.ParagraphCount; index++)
        {
            RichTextParagraph paragraph = joined.Paragraphs[index];
            int parts = 1 + paragraph.Text.AsSpan().Count(DeletedBreak);
            if (original + parts > unjoined.ParagraphCount)
                return joined;
            if (parts > 1)
            {
                var styles = new ParagraphStyle[parts];
                for (int i = 0; i < parts; i++)
                    styles[i] = unjoined.Paragraphs[original + i].Style;
                recorded.Add((index, styles));
            }
            original += parts;
        }

        if (original != unjoined.ParagraphCount)
            return joined;
        RichTextParagraph[] paragraphs = [.. joined.Paragraphs];
        bool restyled = false;
        foreach (var (index, styles) in recorded)
        {
            if (DeletedBeforeFirstBreak(paragraphs[index]))
            {
                // The breaks a reader leaves with the paragraph it finds.
                paragraphs[index] = paragraphs[index].WithParagraphStyle(JoinedStyle(styles[^1], styles[0], context) with
                {
                    PageBreakBefore = styles[0].PageBreakBefore,
                    ColumnBreakBefore = styles[0].ColumnBreakBefore,
                    PageBreakBeforeInDeletion = styles[0].PageBreakBeforeInDeletion,
                    SoftPageBreakBefore = styles[0].SoftPageBreakBefore,
                });
                restyled = true;
            }
            context.JoinedParts[paragraphs[index]] = styles;
        }

        return restyled ? WithParagraphs(joined, paragraphs) : joined;
    }

    /// <summary>True when every character before the paragraph's first deleted break was deleted.</summary>
    private static bool DeletedBeforeFirstBreak(RichTextParagraph paragraph)
    {
        int breakAt = paragraph.Text.IndexOf(DeletedBreak);
        int offset = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            if (offset >= breakAt)
                break;
            if (run.Length > 0 && run.Style.Revision?.IsDeletion != true)
                return false;
            offset += run.Length;
        }
        return true;
    }

    /// <summary>
    /// The settings part, written only to say what LibreOffice keeps there:
    /// that the document's changes are not shown (<c>ShowRedlineChanges</c> in
    /// the view settings) or that its justified lines shrink their spaces
    /// (<c>JustifyLinesWithShrinking</c> in the configuration settings), or how
    /// the space above and below paragraphs is counted.
    /// </summary>
    private static XDocument BuildSettings(bool hideRevisions, DocumentStyleDefaults defaults, bool continuousEndnotes)
    {
        static XElement Set(string name, params XElement[] items) =>
            new(
                OdtNamespaces.Config + "config-item-set",
                new XAttribute(OdtNamespaces.Config + "name", name),
                items);

        static XElement Flag(string name, bool value) =>
            new(
                OdtNamespaces.Config + "config-item",
                new XAttribute(OdtNamespaces.Config + "name", name),
                new XAttribute(OdtNamespaces.Config + "type", "boolean"),
                value ? "true" : "false");

        var settings = new XElement(OdtNamespaces.Office + "settings");
        if (hideRevisions)
            settings.Add(Set("ooo:view-settings", Flag("ShowRedlineChanges", false)));

        var configuration = new List<XElement>();
        if (defaults.ShrinksJustifiedLines)
            configuration.Add(Flag("JustifyLinesWithShrinking", true));
        if (defaults.TabsOverMargin)
            configuration.Add(Flag("TabOverMargin", true));
        // Off is the statement here: both are on where a document says nothing.
        if (!defaults.IsDefault && !defaults.PreserveOpeningParagraphSpacing)
            configuration.Add(Flag("AddParaTableSpacingAtStart", false));
        if (defaults.CollapsesParagraphSpacing)
            configuration.Add(Flag("AddParaTableSpacing", false));
        if (defaults.ConsolidatesSpaceAboveAtPageTop && !defaults.TabsOverMargin)
            configuration.Add(Flag("TabOverSpacing", true));
        if (continuousEndnotes)
            configuration.Add(Flag("ContinuousEndnotes", true));
        if (configuration.Count > 0)
        {
            // LibreOffice takes a flag these settings leave out for one an old
            // version did not know, and lays the text out as that version did.
            configuration.AddRange(CurrentLayoutFlags.Select(flag => Flag(flag.Name, flag.Value)));
            settings.Add(Set("ooo:configuration-settings", [.. configuration]));
        }

        return new(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                OdtNamespaces.Office + "document-settings",
                new XAttribute(XNamespace.Xmlns + "office", OdtNamespaces.Office.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "config", OdtNamespaces.Config.NamespaceName),
                // The sets' names are prefixed, and LibreOffice skips a set
                // whose prefix is not declared.
                new XAttribute(XNamespace.Xmlns + "ooo", "http://openoffice.org/2004/office"),
                new XAttribute(OdtNamespaces.Office + "version", OdtNamespaces.WrittenVersion),
                settings));
    }

    /// <summary>
    /// The layout flags of a document LibreOffice 24.2 makes itself, for those
    /// the model does not hold.
    /// </summary>
    private static readonly (string Name, bool Value)[] CurrentLayoutFlags =
    [
        ("AddExternalLeading", true),
        ("AddParaLineSpacingToTableCells", true),
        ("AddParaSpacingToTableCells", true),
        ("BackgroundParaOverDrawings", false),
        ("ClipAsCharacterAnchoredWriterFlyFrames", false),
        ("CollapseEmptyCellPara", true),
        ("ConsiderTextWrapOnObjPos", false),
        ("DoNotCaptureDrawObjsOnPage", false),
        ("DoNotJustifyLinesWithManualBreak", false),
        ("DoNotResetParaAttrsForNumFont", false),
        ("IgnoreFirstLineIndentInNumbering", false),
        ("InvertBorderSpacing", false),
        ("PropLineSpacingShrinksFirstLine", true),
        ("SmallCapsPercentage66", false),
        ("SurroundTextWrapSmall", false),
        ("TabOverflow", true),
        ("TabsRelativeToIndent", true),
        ("UnbreakableNumberings", false),
        ("UnxForceZeroExtLeading", false),
        ("UseFormerLineSpacing", false),
        ("UseFormerObjectPositioning", false),
        ("UseFormerTextWrapping", false),
        ("UseOldNumbering", false),
        ("UseOldPrinterMetrics", false),
    ];

    /// <summary>
    /// The sections written as <c>text:section</c>, in order: each of the
    /// document's that has columns, and, where the page has columns and the
    /// document has sections, each stretch between them with the page's.
    /// </summary>
    /// <remarks>
    /// The model lets a section's columns stand in for the page's, and ODF lays
    /// a section's columns out inside the page's, so a one-column section on a
    /// two-column page would come back laid out in two. Such a document's page
    /// is written with one column (see <see cref="PageOf"/>) and the page's
    /// columns go on the stretches no section holds, which a read takes back as
    /// sections of those columns: what is laid out in which columns survives,
    /// though the page then states one.
    /// </remarks>
    private static List<DocumentSection> WrittenSections(RichTextDocument document)
    {
        var written = new List<DocumentSection>();
        PageGeometry? page = PageColumnsGoOnSections(document) ? document.PageGeometry : null;
        int index = 0;
        foreach (DocumentSection section in document.Sections.OrderBy(section => section.ParagraphIndex))
        {
            if (section.ParagraphIndex < index || section.ParagraphEnd > document.ParagraphCount)
                continue;

            if (page is not null && section.ParagraphIndex > index)
                written.Add(new DocumentSection(index, section.ParagraphIndex - index, page.ColumnCount, page.ColumnGap));

            written.Add(section);
            index = section.ParagraphEnd;
        }

        if (page is not null && index < document.ParagraphCount)
            written.Add(new DocumentSection(index, document.ParagraphCount - index, page.ColumnCount, page.ColumnGap));

        // A section inside a cell belongs inside the cell, not around a slice of
        // its containing table: doing the latter would write the cell's text a
        // second time after the table. A hidden one is written in its cell
        // (BuildCellBlocks); a visible one there is ordinary cell text.
        written.RemoveAll(section => InsideTable(section, document.Tables));
        written.RemoveAll(section => !section.Hidden && !HasOwnColumns(section, document) &&
            (section.Background.IsEmpty || section.Background.A == 0) &&
            !HasSectionMargins(section, SectionFrame(section, document)) && !section.DontBalanceColumns &&
            section.FootnotesEnding.Count == 0);
        return written;
    }

    /// <summary>
    /// Whether the section's columns have to be said on a <c>text:section</c>.
    /// Where the page style it is on is written with the page's columns, a
    /// section with the same ones is that page's text and nothing more.
    /// </summary>
    private static bool HasOwnColumns(DocumentSection section, RichTextDocument document) =>
        section.ColumnCount > 1 &&
        (!StatesPageStyles(document) || SectionFrame(section, document) is not PageGeometry page ||
         page.ColumnCount != section.ColumnCount || Math.Abs(page.ColumnGap - section.ColumnGap) > 0.001);

    /// <summary>
    /// The page a section's margins are measured from: the one the last section
    /// to start a page style at or before it is on, the document's where none does.
    /// </summary>
    private static PageGeometry? SectionFrame(DocumentSection section, RichTextDocument document) =>
        document.Sections
            .Where(start => start.ParagraphIndex <= section.ParagraphIndex && (start.ParagraphIndex == 0 || StartsPageStyle(start)))
            .MaxBy(start => start.ParagraphIndex)?.Page ?? document.PageGeometry;

    private static bool HasUnsupportedPageGeometry(DocumentSection section, PageGeometry? docPage)
    {
        if (section.Page is not PageGeometry page)
            return false;
        if (docPage is null)
            return true;
        return Math.Abs(page.Width - docPage.Width) > 0.01 ||
               Math.Abs(page.Height - docPage.Height) > 0.01 ||
               Math.Abs(page.MarginTop - docPage.MarginTop) > 0.01 ||
               Math.Abs(page.MarginBottom - docPage.MarginBottom) > 0.01;
    }

    private static bool HasSectionMargins(DocumentSection section, PageGeometry? docPage) =>
        section.LeftIndent > 0 || section.RightIndent > 0 ||
        (section.Page is PageGeometry page && docPage is not null &&
        (page.MarginLeft > docPage.MarginLeft + 0.01 || page.MarginRight > docPage.MarginRight + 0.01));

    private static bool InsideTable(DocumentSection section, IReadOnlyList<DocumentTable> tables) =>
        tables.Any(table => section.ParagraphIndex >= table.ParagraphIndex && section.ParagraphEnd <= table.ParagraphEnd &&
            (section.ParagraphIndex > table.ParagraphIndex || section.ParagraphEnd < table.ParagraphEnd));

    private static IEnumerable<XElement> BuildCellBlocks(RichTextDocument document, TableCell cell, OdtWriteContext context,
        bool bodyFlow, int? softTableStart)
    {
        int index = cell.ParagraphIndex;
        var numbering = new PlainNumbering();
        foreach (DocumentSection section in document.Sections.Where(section => section.Hidden &&
            section.ParagraphIndex >= cell.ParagraphIndex && section.ParagraphEnd <= cell.ParagraphEnd &&
            !InsideTable(section, cell.Tables)).OrderBy(section => section.ParagraphIndex))
        {
            if (section.ParagraphIndex < index) continue;
            foreach (XElement block in BuildBlocks(document, cell.Tables, index, section.ParagraphIndex, context, bodyFlow, softTableStart, numbering))
                yield return block;
            var hidden = new XElement(OdtNamespaces.Text + "section",
                new XAttribute(OdtNamespaces.Text + "name", "Hidden" + section.ParagraphIndex.ToString(CultureInfo.InvariantCulture)),
                new XAttribute(OdtNamespaces.Text + "display", "none"));
            foreach (XElement block in BuildBlocks(document, cell.Tables, section.ParagraphIndex, section.ParagraphEnd, context,
                numbering: numbering))
                hidden.Add(block);
            yield return hidden;
            index = section.ParagraphEnd;
        }
        foreach (XElement block in BuildBlocks(document, cell.Tables, index, cell.ParagraphEnd, context, bodyFlow, softTableStart, numbering))
            yield return block;
    }

    private static bool PageColumnsGoOnSections(RichTextDocument document) =>
        document.Sections.Count > 0 && document.PageGeometry is { HasColumns: true } && !StatesPageStyles(document);

    /// <summary>The page the styles state: the document's, with one column where its sections carry the columns.</summary>
    private static PageGeometry? PageOf(RichTextDocument document) =>
        PageColumnsGoOnSections(document)
            ? document.PageGeometry! with { ColumnCount = 1, ColumnGap = 0 }
            : document.PageGeometry;

    /// <summary>
    /// The block-level content of a paragraph range: lists, paragraphs, and a
    /// table wherever one starts. A cell's content goes through here too, so a
    /// table inside a cell is written by the walk that wrote the one around it.
    /// A flow written in several ranges hands each the same
    /// <paramref name="numbering"/>.
    /// </summary>
    private static IEnumerable<XElement> BuildBlocks(
        RichTextDocument document,
        IReadOnlyList<DocumentTable> tables,
        int from,
        int to,
        OdtWriteContext context,
        bool bodyFlow = false,
        int? softTableStart = null,
        PlainNumbering? numbering = null)
    {
        numbering ??= new PlainNumbering();
        IReadOnlyList<RichTextParagraph> paragraphs = document.Paragraphs;
        int index = Math.Max(0, from);
        int end = Math.Min(to, paragraphs.Count);

        while (index < end)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (StretchAt(index) is DeletedStretch stretch)
            {
                // The paragraph the text goes on in is counted with the stretch,
                // which has it in its own list, and not where it is written.
                object before = numbering.Series;
                bool startsAgain = !stretch.OpensWithTable &&
                    numbering.WouldStartAgain(stretch.Marked.Paragraphs[stretch.From].Style);
                List<XElement> changes = BuildDeletedStretch(stretch, numbering, context);
                object after = numbering.CountJoined(paragraphs[stretch.End], context)?.List ?? numbering.Series;
                context.AfterStretch = true;
                XElement host = StretchHost(stretch.End, stretch.OpensWithTable ? after : before);
                context.AfterStretch = false;
                if (startsAgain)
                    host.Descendants(OdtNamespaces.Text + "list-item").LastOrDefault()?.SetAttributeValue(OdtNamespaces.Text + "start-value", "1");
                host.DescendantsAndSelf().First(element =>
                    element.Name == OdtNamespaces.Text + "p" || element.Name == OdtNamespaces.Text + "h").AddFirst(changes);
                yield return host;
                index = stretch.End + 1;
                continue;
            }

            if (DocumentTable.StartingAt(tables, index) is DocumentTable table)
            {
                bool tableFlow = bodyFlow && table.Position is null;
                yield return BuildTable(document, table, context, tableFlow, softTableStart);
                index = table.ParagraphEnd;
                continue;
            }

            JoinedItem? joined = numbering.CountJoined(paragraphs[index], context);
            if (paragraphs[index].Style.List is ListReference defined && !context.IsOutlineHeading(paragraphs[index]))
            {
                // One text:list per run of paragraphs in the same list; a later
                // run of it carries its count on.
                int definedEnd = index + 1;
                while (definedEnd < end &&
                    paragraphs[definedEnd].Style.List is ListReference next &&
                    ReferenceEquals(next.Definition, defined.Definition) &&
                    !context.IsOutlineHeading(paragraphs[definedEnd]) &&
                    !EndsRun(definedEnd))
                {
                    numbering.CountJoined(paragraphs[definedEnd], context);
                    definedEnd++;
                }

                yield return BuildDefinedList(document, index, definedEnd, defined.Definition, context, bodyFlow, softTableStart);
                index = definedEnd;
                continue;
            }

            ListKind kind = paragraphs[index].Style.ListKind;
            if (kind == ListKind.None || context.IsOutlineHeading(paragraphs[index]))
            {
                if (joined is null && paragraphs[index].Style is { List: null, ListKind: ListKind.None })
                    numbering.Restart();
                yield return PlainParagraph(index, followed: index + 1 < end || index == softTableStart);
                index++;
                continue;
            }

            // One text:list per maximal run of same-kind list paragraphs. Starting
            // a fresh list for every item would restart the numbering at each one.
            // A deletion can join a paragraph in no list to an item, and the next
            // one is in another series then.
            object series = joined?.List ?? numbering.Series;
            bool continues = kind == ListKind.Numbered && numbering.Begun;
            int listEnd = index + 1;
            while (listEnd < end && ReferenceEquals(series, numbering.Series) &&
                paragraphs[listEnd].Style.ListKind == kind && paragraphs[listEnd].Style.List is null &&
                !context.IsOutlineHeading(paragraphs[listEnd]) && !EndsRun(listEnd) &&
                !context.JoinedParts.ContainsKey(paragraphs[listEnd]))
                listEnd++;

            yield return BuildList(document, index, listEnd, context.UseListStyle(kind), context, bodyFlow, softTableStart,
                continueNestedAtStart: continues, kind == ListKind.Numbered ? series : null, numbering);
            index = listEnd;
        }

        XElement StretchHost(int at, object series)
        {
            ParagraphStyle style = paragraphs[at].Style;
            if (style is { List: null, ListKind: ListKind.None } || context.IsOutlineHeading(style))
                return PlainParagraph(at, followed: false);

            return style.List is ListReference reference
                ? BuildDefinedList(document, at, at + 1, reference.Definition, context, bodyFlow, softTableStart)
                : BuildList(document, at, at + 1, context.UseListStyle(style.ListKind), context, bodyFlow, softTableStart,
                    continueNestedAtStart: true, style.ListKind == ListKind.Numbered ? series : null);
        }

        XElement PlainParagraph(int at, bool followed)
        {
            string? headerStyle = ListHeaderStyle(paragraphs[at].Style, context);
            XElement element = BuildParagraph(paragraphs[at], context, inList: headerStyle is not null, bodyFlow, headerStyle);
            AddAnchoredShapes(element, document, at, context);
            if (bodyFlow)
                AddSoftPageBreak(element, paragraphs[at], context,
                    allowLeading: softTableStart is null || at == softTableStart,
                    hasFollowingBlock: followed);
            return headerStyle is null ? element : BuildListHeader(element, headerStyle, paragraphs[at].Style.IndentLevel);
        }

        // A table or a deleted stretch is written on its own, even where the
        // paragraph it starts at is one more item of the run before it.
        bool EndsRun(int at) => DocumentTable.StartingAt(tables, at) is not null || StretchAt(at) is not null;

        DeletedStretch? StretchAt(int at) =>
            ReferenceEquals(tables, context.BodyTables) && context.DeletedStretches.TryGetValue(at, out DeletedStretch? found) &&
            found.End < end ? found : null;
    }

    private static void AddSoftPageBreak(XElement element, RichTextParagraph paragraph, OdtWriteContext context,
        bool allowLeading, bool hasFollowingBlock = false)
    {
        if (allowLeading && paragraph.Style.SoftPageBreakBefore == context.SoftPageNumber + 1 &&
            (element.FirstNode is not null || hasFollowingBlock))
        {
            element.AddFirst(new XElement(OdtNamespaces.Text + "soft-page-break"));
            context.SoftPageNumber++;
            context.WrittenSoftHints++;
        }
        if (!paragraph.Style.SoftPageMarkerOffsets.IsDefault)
            context.SoftPageNumber += paragraph.Style.SoftPageMarkerOffsets.Length;
    }

    /// <summary>
    /// One table, as the <c>table:table</c> ODF writes: a column per column, then
    /// a row per row holding a cell per cell.
    /// </summary>
    /// <remarks>
    /// A merge is stated on the cell that opens it, and every grid position it
    /// covers is written as a <c>table:covered-table-cell</c> - which is what ODF
    /// requires, and what keeps every row the same number of columns wide.
    /// </remarks>
    private static XElement BuildTable(RichTextDocument document, DocumentTable table, OdtWriteContext context,
        bool bodyFlow = false, int? softTableStart = null)
    {
        var element = new XElement(
            OdtNamespaces.Table + "table",
            new XAttribute(OdtNamespaces.Table + "name", context.NextTableName()));
        context.PageStartTables.TryGetValue(table, out PageStart? pageStart);
        if (context.GetTableStyleName(table, pageStart) is string tableStyle)
            element.Add(new XAttribute(OdtNamespaces.Table + "style-name", tableStyle));

        int columns = ColumnCount(table);
        for (int i = 0; i < columns; i++)
        {
            double width = i < table.ColumnWidths.Count ? table.ColumnWidths[i] : 0;
            var column = new XElement(OdtNamespaces.Table + "table-column");
            if (width > 0)
                column.Add(new XAttribute(OdtNamespaces.Table + "style-name", context.GetColumnStyleName(width)));

            element.Add(column);
        }

        XElement? headers = null;
        bool inHeader = true;
        bool hasMergedCells = false;
        int[] coveredUntilRow = new int[columns];
        int rowIndex = 0;
        foreach (TableRow row in table.Rows)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            int? softRowStart = softTableStart ?? TableSoftPageBreaks.FirstParagraph(row);
            var tr = new XElement(OdtNamespaces.Table + "table-row");
            if (row.MinHeight > 0 || !row.CanSplit || row.KeepWithNext)
            {
                tr.Add(new XAttribute(
                    OdtNamespaces.Table + "style-name", context.GetRowStyleName(row.MinHeight, row.CanSplit, row.ExactHeight, row.KeepWithNext)));
            }

            int column = 0;
            IEnumerable<TableCell> orderedCells = row.Cells.Count <= 1 ? row.Cells : row.Cells.OrderBy(static c => c.ColumnIndex);
            foreach (TableCell cell in orderedCells)
            {
                while (column < cell.ColumnIndex && column < columns)
                {
                    tr.Add(new XElement(OdtNamespaces.Table + (coveredUntilRow[column] > rowIndex ? "covered-table-cell" : "table-cell")));
                    column++;
                }

                int span = Math.Max(1, cell.ColumnSpan);
                // The cells a merge above covers are written as covered ones, so
                // an empty placeholder from another format is not written twice.
                if (cell.IsRowSpanContinuation)
                {
                    for (int i = 0; i < span; i++)
                        tr.Add(new XElement(OdtNamespaces.Table + "covered-table-cell"));
                    column = Math.Max(column, cell.ColumnIndex) + span;
                    continue;
                }

                hasMergedCells |= span > 1 || cell.RowSpan > 1;
                if (cell.RowSpan > 1)
                {
                    int endCol = Math.Min(columns, Math.Max(column, cell.ColumnIndex) + span);
                    for (int c = Math.Max(0, Math.Max(column, cell.ColumnIndex)); c < endCol; c++)
                        coveredUntilRow[c] = Math.Max(coveredUntilRow[c], rowIndex + cell.RowSpan);
                }

                tr.Add(BuildTableCell(document, table, cell, context, bodyFlow, softRowStart));
                column = Math.Max(column, cell.ColumnIndex) + span;

                // ODF wants a covered cell for every position a span swallowed.
                for (int i = 1; i < span; i++)
                    tr.Add(new XElement(OdtNamespaces.Table + "covered-table-cell"));
            }

            // A row the model ends early is written short: an empty cell to fill
            // it would read back as a cell holding an empty paragraph the source
            // never had. Only the cells a span from above still covers are owed.
            int lastCovered = columns;
            while (lastCovered > column && coveredUntilRow[lastCovered - 1] <= rowIndex)
                lastCovered--;
            for (; column < lastCovered; column++)
                tr.Add(new XElement(OdtNamespaces.Table + (coveredUntilRow[column] > rowIndex ? "covered-table-cell" : "table-cell")));

            // ODF wants a cell in every row. A sheet's blank ones have none.
            if (!tr.HasElements)
                tr.Add(new XElement(OdtNamespaces.Table + "table-cell"));

            if (inHeader && row.IsHeader)
            {
                if (headers is null)
                {
                    headers = new XElement(OdtNamespaces.Table + "table-header-rows");
                    element.Add(headers);
                }
                headers.Add(tr);
            }
            else
            {
                inHeader = false;
                element.Add(tr);
            }

            rowIndex++;
        }

        if (hasMergedCells)
        {
            // Word needs named column styles to import a merged grid. Leave
            // automatic column widths unspecified in the compatibility style.
            XName styleName = OdtNamespaces.Table + "style-name";
            foreach (XElement column in element.Elements(OdtNamespaces.Table + "table-column"))
            {
                if (column.Attribute(styleName) is null)
                    column.SetAttributeValue(styleName, context.GetColumnStyleName(0));
            }
        }

        if (table.Position is TablePosition pos)
        {
            string frameStyle = context.GetTableFrameStyleName(pos);
            string anchorType = pos.VerticalAnchor == TableAnchor.Page ? "page" : "paragraph";
            double totalWidth = table.ColumnWidths.Count > 0 ? table.ColumnWidths.Sum() : (table.PreferredWidth ?? 200);
            var frame = new XElement(
                OdtNamespaces.Draw + "frame",
                new XAttribute(OdtNamespaces.Draw + "style-name", frameStyle),
                new XAttribute(OdtNamespaces.Draw + "name", "TableFrame" + context.NextTableName()),
                new XAttribute(OdtNamespaces.Text + "anchor-type", anchorType),
                new XAttribute(OdtNamespaces.Draw + "z-index", pos.ZOrder.ToString(CultureInfo.InvariantCulture)),
                new XAttribute(OdtNamespaces.Svg + "x", OdtUnits.FormatPoints(pos.X)),
                new XAttribute(OdtNamespaces.Svg + "y", OdtUnits.FormatPoints(pos.Y)),
                new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatPoints(totalWidth)),
                element);
            return frame;
        }

        return element;
    }

    private static XElement BuildTableCell(RichTextDocument document, DocumentTable table, TableCell cell, OdtWriteContext context,
        bool bodyFlow, int? softTableStart)
    {
        var element = new XElement(OdtNamespaces.Table + "table-cell");
        if (context.GetCellStyleName(cell, cell.PaddingFor(table)) is string styleName)
            element.Add(new XAttribute(OdtNamespaces.Table + "style-name", styleName));

        if (cell.ColumnSpan > 1)
        {
            element.Add(new XAttribute(
                OdtNamespaces.Table + "number-columns-spanned",
                cell.ColumnSpan.ToString(CultureInfo.InvariantCulture)));
        }

        if (cell.RowSpan > 1)
        {
            element.Add(new XAttribute(
                OdtNamespaces.Table + "number-rows-spanned",
                cell.RowSpan.ToString(CultureInfo.InvariantCulture)));
        }

        bool empty = true;
        foreach (XElement block in BuildCellBlocks(document, cell, context, bodyFlow, softTableStart))
        {
            element.Add(block);
            empty = false;
        }

        // A cell that holds nothing is written with an empty paragraph, which is
        // what every producer writes and what keeps the row's height. A cell
        // the model gives no paragraph at all is one whose paragraphs a field
        // hid, which take no line box in Writer: it is written with a hidden
        // paragraph, or it would read back with an empty one the source never
        // showed and its row would no longer fit in the height it states
        // (table-0-height-rows.fodt).
        if (empty)
        {
            element.Add(cell.ParagraphCount == 0 && cell.Tables.Count == 0
                ? new XElement(OdtNamespaces.Text + "p",
                    new XElement(OdtNamespaces.Text + "hidden-paragraph",
                        new XAttribute(OdtNamespaces.Text + "condition", "ooow:TRUE"),
                        new XAttribute(OdtNamespaces.Text + "is-hidden", "true")))
                : new XElement(OdtNamespaces.Text + "p"));
        }

        return element;
    }

    /// <summary>How many columns the grid has: what it states, or what its widest row uses.</summary>
    private static int ColumnCount(DocumentTable table)
    {
        int columns = table.ColumnWidths.Count;
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
                columns = Math.Max(columns, cell.ColumnIndex + cell.ColumnSpan);
        }

        return Math.Max(1, columns);
    }

    /// <summary>
    /// The shapes anchored to one paragraph. A shape whose anchor is out of range
    /// - a document edited after it was read - is dropped rather than moved onto
    /// a paragraph it does not belong to.
    /// </summary>
    /// <summary>
    /// Writes the shapes anchored to a paragraph into it. ODF anchors a shape
    /// to a paragraph by putting it inside one, so they go first and the text
    /// follows them.
    /// </summary>
    private static void AddAnchoredShapes(XElement paragraph, RichTextDocument document, int index, OdtWriteContext context)
    {
        foreach (DocumentShape shape in ShapesAnchoredTo(document, index).Reverse())
            paragraph.AddFirst(BuildShape(shape, context));
    }

    private static IEnumerable<DocumentShape> ShapesAnchoredTo(RichTextDocument document, int paragraphIndex)
    {
        foreach (DocumentShape shape in document.Shapes)
        {
            if (!shape.IsPageAnchored && shape.ParagraphIndex == paragraphIndex)
                yield return shape;
        }
    }

    /// <summary>
    /// Builds one <c>text:list</c> from a run of list paragraphs. ODF nests a
    /// deeper level inside the <c>text:list-item</c> it belongs to, so a level
    /// change is a push or a pop rather than a new sibling list.
    /// </summary>
    /// <summary>
    /// Builds one <c>text:list</c> from a run of paragraphs numbered in
    /// <paramref name="definition"/>, nested by their list level. An item that
    /// restarts the count says where (<c>text:start-value</c>).
    /// </summary>
    private static XElement BuildDefinedList(
        RichTextDocument document,
        int start,
        int end,
        ListDefinition definition,
        OdtWriteContext context,
        bool bodyFlow,
        int? softTableStart)
    {
        bool continues = context.HasListStyle(definition);
        return BuildList(document, start, end, context.UseListStyle(definition), context, bodyFlow, softTableStart,
            continueNestedAtStart: continues, definition);
    }

    private static XElement BuildList(
        RichTextDocument document,
        int start,
        int end,
        string styleName,
        OdtWriteContext context,
        bool bodyFlow,
        int? softTableStart,
        bool continueNestedAtStart,
        object? series,
        PlainNumbering? numbering = null)
    {
        var root = new XElement(
            OdtNamespaces.Text + "list",
            new XAttribute(OdtNamespaces.Text + "style-name", styleName));
        if (series is not null)
            root.AddAnnotation(new ListSeries(series));

        var open = new List<XElement> { root };
        for (int i = start; i < end; i++)
        {
            RichTextParagraph paragraph = document.Paragraphs[i];
            int level = ItemLevel(paragraph.Style);

            while (open.Count > level)
                open.RemoveAt(open.Count - 1);

            while (open.Count < level)
            {
                XElement parent = open[^1];
                XElement? host = parent.Elements(OdtNamespaces.Text + "list-item").LastOrDefault();
                if (host is null)
                {
                    // A list that starts below its own first level still needs an
                    // item to hang the nested list from.
                    host = new XElement(OdtNamespaces.Text + "list-item");
                    parent.Add(host);
                }

                var nested = new XElement(OdtNamespaces.Text + "list");
                // A resumed run that begins at a deeper level has no new parent
                // item to reset that level, and nor has an item after one the
                // body has at the level of what was deleted before it. Explicit
                // restarts still win below.
                if (i == start ? continueNestedAtStart : context.JoinedParts.ContainsKey(document.Paragraphs[i - 1]))
                    nested.Add(new XAttribute(OdtNamespaces.Text + "continue-numbering", "true"));
                host.Add(nested);
                open.Add(nested);
            }

            if (paragraph.Style.LeftIndent.HasValue || paragraph.Style.FirstLineIndent.HasValue)
                context.RecordListLevelIndent(styleName, level, paragraph.Style.LeftIndent, paragraph.Style.FirstLineIndent);

            // An item whose text is deleted takes its list from the deletion.
            bool startsAgain = numbering?.CountItem(paragraph, context).StartsAgain == true;
            if (AllDeleted(paragraph) && !context.JoinedParts.ContainsKey(paragraph))
                context.JoinedItems[paragraph] = [new JoinedItem(series, startsAgain)];
            XElement text = BuildParagraph(paragraph, context, inList: true, bodyFlow, styleName);
            AddAnchoredShapes(text, document, i, context);
            if (bodyFlow)
                AddSoftPageBreak(text, paragraph, context, allowLeading: softTableStart is null || i == softTableStart);
            var item = new XElement(
                OdtNamespaces.Text + "list-item",
                text);
            if (paragraph.Style.List is { RestartAt: int restart })
                item.Add(new XAttribute(OdtNamespaces.Text + "start-value", restart.ToString(CultureInfo.InvariantCulture)));
            else if (startsAgain)
                item.Add(new XAttribute(OdtNamespaces.Text + "start-value", "1"));

            open[^1].Add(item);
        }

        return root;
    }

    /// <summary>The level, from one, a list paragraph is written at.</summary>
    private static int ItemLevel(ParagraphStyle style) => Math.Clamp(
        style.List is ListReference reference ? reference.Level + 1 : Math.Max(1, style.IndentLevel),
        1,
        MaxListLevels);

    /// <summary>
    /// Says that <paramref name="list"/> carries on <paramref name="earlier"/>.
    /// It is named by its id, as <c>text:continue-numbering</c> would carry on
    /// the last list in the same style, which a cell's may be.
    /// </summary>
    private static void ContinueList(XElement list, XElement earlier, OdtWriteContext context)
    {
        XName id = OdtNamespaces.Xml + "id";
        if (earlier.Attribute(id) is null)
            earlier.SetAttributeValue(id, context.NextListId());
        list.SetAttributeValue(OdtNamespaces.Text + "continue-list", (string?)earlier.Attribute(id));
    }

    /// <summary>
    /// How a paragraph that a deletion joined to others, or an item whose text is
    /// all deleted, was counted: what it counts in, or null, and whether its
    /// number is stated as one.
    /// </summary>
    private sealed record JoinedItem(object? List, bool StartsAgain);

    /// <summary>
    /// What the items of a <c>text:list</c> count in: a list definition, or a
    /// <see cref="PlainNumbering.Series"/>. <see cref="LosesLevel"/> is set for a
    /// deleted item LibreOffice shows at the top level, whatever level it has:
    /// one in front of a kept paragraph that is in no list.
    /// </summary>
    private sealed record ListSeries(object Key, bool LosesLevel = false);

    /// <summary>
    /// Has each list carry on the one before it that counts in the same series,
    /// which ODF starts again otherwise. That one is named
    /// (<c>text:continue-list</c>). The lists of a definition have a style of
    /// their own and also say <c>text:continue-numbering</c>, which is enough
    /// where nothing comes between: LibreOffice follows it only to the list
    /// straight before.
    /// </summary>
    /// <remarks>
    /// This goes by the order of the file, and so after it is built. LibreOffice
    /// starts a list again that names one it has not met, and it meets those of
    /// the deletions, which stand ahead of the body, first. Shapes are not built
    /// in the order they stand either. Only an item that loses its level names a
    /// list of the body: a reader that goes back to it counts it there, and
    /// LibreOffice does not, where it would move every number after it.
    /// </remarks>
    private static void ContinueLists(IEnumerable<XElement> regions, IEnumerable<XElement> content, OdtWriteContext context)
    {
        var met = new Dictionary<object, XElement>(ReferenceEqualityComparer.Instance);
        string? before = null;
        Dictionary<XElement, XElement> apart = ListsToSetApart();
        foreach (XElement list in regions.Descendants(OdtNamespaces.Text + "list"))
            Link(list, deleted: true);
        foreach (XElement list in content.DescendantsAndSelf(OdtNamespaces.Text + "list"))
            Link(list, deleted: false);
        foreach ((XElement list, XElement inBody) in apart)
            ContinueList(list, inBody, context);

        // The lists of items that lose their level, by the body's list before their mark.
        Dictionary<XElement, XElement> ListsToSetApart()
        {
            var found = new Dictionary<XElement, XElement>();
            ILookup<string?, XElement> losing = regions
                .SelectMany(static region => region.Descendants(OdtNamespaces.Text + "list")
                    .Where(static list => list.Annotation<ListSeries>()?.LosesLevel == true)
                    .Select(list => (Id: (string?)region.Attribute(OdtNamespaces.Text + "id"), List: list)))
                .ToLookup(static entry => entry.Id, static entry => entry.List);
            if (losing.Count == 0)
                return found;

            var latest = new Dictionary<object, XElement>(ReferenceEqualityComparer.Instance);
            foreach (XElement element in content.DescendantsAndSelf())
            {
                if (element.Name == OdtNamespaces.Text + "change")
                {
                    foreach (XElement list in losing[(string?)element.Attribute(OdtNamespaces.Text + "change-id")])
                    {
                        if (latest.TryGetValue(list.Annotation<ListSeries>()!.Key, out XElement? inBody))
                            found[list] = inBody;
                    }
                }
                else if (element.Annotation<ListSeries>()?.Key is object series)
                {
                    latest[series] = element;
                }
            }

            return found;
        }

        void Link(XElement list, bool deleted)
        {
            // A list without a style is a level of the one it is in.
            if ((string?)list.Attribute(OdtNamespaces.Text + "style-name") is not string style)
                return;

            if (list.Annotation<ListSeries>()?.Key is object series && !apart.ContainsKey(list))
            {
                bool carriesOn = met.TryGetValue(series, out XElement? earlier);
                bool defined = series is ListDefinition;

                // A reader meets a deletion's list at its mark, after the one it
                // is cut from, and that only through the style.
                if (defined && (carriesOn || deleted))
                    list.SetAttributeValue(OdtNamespaces.Text + "continue-numbering", "true");
                if (carriesOn && (!defined || style != before))
                    ContinueList(list, earlier!, context);

                // The body's lists name each other, and a deletion's its first.
                if (!carriesOn || !deleted)
                    met[series] = list;
            }

            before = style;
        }
    }

    /// <summary>
    /// The count of the list items that name no list, in one flow: the body, or
    /// a cell. The model (<see cref="ListNumberer"/>) counts their numbers on
    /// past bullets, other lists and tables, until a paragraph in no list. ODF
    /// starts every <c>text:list</c> again, so each run of them has to carry on
    /// the one before by name.
    /// </summary>
    private sealed class PlainNumbering
    {
        private static readonly ListDefinition Levels = ListDefinition.PlainNumbers.Copy();
        private ListNumberer _model = new();
        private ListNumberer _written = new();

        /// <summary>
        /// What the numbered items up to the next paragraph in no list count in:
        /// an object of no content, told apart by reference.
        /// </summary>
        public object Series { get; private set; } = new();

        /// <summary>True once the series has a numbered item.</summary>
        public bool Begun { get; private set; }

        /// <summary>A paragraph in no list: the next number is one.</summary>
        public void Restart()
        {
            Series = new object();
            Begun = false;
            _model = new ListNumberer();
            _written = new ListNumberer();
        }

        /// <summary>
        /// Counts the paragraphs a deletion joined in <paramref name="paragraph"/>,
        /// once, and returns how the first was, which is the one the body has it as
        /// (<see cref="JoinedStyle"/>). Null for any other paragraph.
        /// </summary>
        public JoinedItem? CountJoined(RichTextParagraph paragraph, OdtWriteContext context)
        {
            if (!context.JoinedParts.TryGetValue(paragraph, out ParagraphStyle[]? parts))
                return null;

            if (!context.JoinedItems.TryGetValue(paragraph, out JoinedItem[]? items))
                context.JoinedItems[paragraph] = items = [.. parts.Select(Count)];
            return items[0];

            JoinedItem Count(ParagraphStyle part)
            {
                if (part.List is ListReference reference)
                    return new JoinedItem(reference.Definition, false);
                if (part.ListKind == ListKind.None)
                    Restart();
                bool startsAgain = part.ListKind != ListKind.None && StartsAgain(part);
                return new JoinedItem(part.ListKind == ListKind.Numbered ? Series : null, startsAgain);
            }
        }

        /// <summary>What <see cref="StartsAgain"/> would return for an item counted next.</summary>
        public bool WouldStartAgain(ParagraphStyle style) =>
            style is { List: null, ListKind: ListKind.Numbered } &&
            new PlainNumbering { _model = _model.Snapshot(), _written = _written.Snapshot() }.StartsAgain(style);

        /// <summary>Counts an item of no joined paragraph, or returns how the joined one was counted.</summary>
        public JoinedItem CountItem(RichTextParagraph paragraph, OdtWriteContext context) =>
            CountJoined(paragraph, context) ?? new JoinedItem(Series, StartsAgain(paragraph.Style));

        /// <summary>
        /// Counts an item, and returns whether its number has to be stated as
        /// one. The model starts a level again at a bullet above it, and at its
        /// own first item; a list carried on does neither.
        /// </summary>
        public bool StartsAgain(ParagraphStyle style)
        {
            int level = ItemLevel(style);
            string? label = _model.Advance(style with { IndentLevel = level });
            if (style.ListKind != ListKind.Numbered)
                return false;
            Begun = true;
            if (level > ListDefinition.MaxLevels)
                return false;

            var item = new ListReference(Levels, level - 1);
            ParagraphStyle first = style with { List = item with { RestartAt = 1 } };
            if (_written.Advance(style with { List = item }) == label || label != new ListNumberer().Advance(first))
                return false;

            _written.Advance(first);
            return true;
        }
    }

    /// <summary>
    /// The list style an unlabelled paragraph is written in as a list header,
    /// or null to write it as a plain paragraph. A paragraph without a label
    /// inside a list - a list header, or an item's second paragraph - keeps the
    /// list's nesting as its indent level and the list level's position as its
    /// indent, and those two need not agree: a level nested once can sit at
    /// 36 pt. A plain paragraph's margin would read back as the level its
    /// width suggests, so such a paragraph goes in a list again, as a
    /// <c>text:list-header</c> nested as deep as it was, in a list style whose
    /// level is placed where the paragraph is.
    /// </summary>
    private static string? ListHeaderStyle(ParagraphStyle style, OdtWriteContext context)
    {
        if (style is not { ListKind: ListKind.None, List: null, IndentLevel: >= 1 and <= MaxListLevels, LeftIndent: float left } ||
            !float.IsFinite(left) || style.FirstLineIndent is float first && first != 0)
        {
            return null;
        }

        return IndentAgreesWithMargin(style) ? null : context.UseListHeaderStyle(style.IndentLevel, left, style.FirstLineIndent);
    }

    /// <summary>
    /// True when a paragraph written outside any list reads back at its own
    /// indent level: a reader takes that level from the left margin, a quarter
    /// inch a level, so a paragraph whose level came from a list's nesting
    /// rather than its margin does not.
    /// </summary>
    private static bool IndentAgreesWithMargin(ParagraphStyle style) =>
        style.LeftIndent is not float left || !float.IsFinite(left) ||
        Math.Max(0, (int)Math.Round(left / OdtUnits.PointsPerIndentLevel, MidpointRounding.AwayFromZero)) == style.IndentLevel;

    /// <summary>
    /// A <c>text:list</c> holding <paramref name="paragraph"/> as a list header
    /// at <paramref name="level"/>, each level above it an empty header the next
    /// list nests in.
    /// </summary>
    private static XElement BuildListHeader(XElement paragraph, string styleName, int level)
    {
        XElement content = paragraph;
        for (int depth = level; depth >= 1; depth--)
        {
            var list = new XElement(OdtNamespaces.Text + "list", new XElement(OdtNamespaces.Text + "list-header", content));
            if (depth == 1)
                list.SetAttributeValue(OdtNamespaces.Text + "style-name", styleName);
            content = list;
        }

        return content;
    }

    /// <summary>
    /// What the body has a kept paragraph as where a deletion joined others to
    /// the front of it, the first of them in <paramref name="first"/>. A list
    /// item keeps its list whatever is joined to it, and hands it to that first
    /// one, which was then counted in it and stayed an item when the deletion
    /// was rejected. So the body has the kept item where the first deleted
    /// paragraph was, and the deletion's last paragraph puts it back in its own
    /// list. A paragraph in no list hands the first one nothing, and stays.
    /// </summary>
    private static ParagraphStyle JoinedStyle(ParagraphStyle kept, ParagraphStyle first, OdtWriteContext context)
    {
        if (kept is { List: null, ListKind: ListKind.None } || context.IsOutlineHeading(kept))
            return kept;

        return first is { List: null, ListKind: ListKind.None } || context.IsOutlineHeading(first)
            ? kept with { List = null, ListKind = ListKind.None, IndentLevel = 0, LeftIndent = null, FirstLineIndent = null }
            : kept with
            {
                List = first.List,
                ListKind = first.ListKind,
                IndentLevel = first.IndentLevel,
                LeftIndent = first.LeftIndent,
                FirstLineIndent = first.FirstLineIndent,
            };
    }

    /// <summary>
    /// The list definition the document's headings are numbered in by their
    /// outline level, written as its <c>text:outline-style</c>: the one most
    /// headings are numbered in at the level of their heading. ODF numbers a
    /// heading outside any list by that style (ODF 1.3 section 5.1.2), so
    /// writing such headings as list items would nest them a level deeper than
    /// they are. Null when no heading is numbered so, or the definition cannot
    /// be an outline style (it has a bullet level, or numbers nothing).
    /// </summary>
    private static ListDefinition? OutlineDefinition(IReadOnlyList<RichTextParagraph> paragraphs)
    {
        var counts = new Dictionary<ListDefinition, int>(ReferenceEqualityComparer.Instance);
        foreach (RichTextParagraph paragraph in paragraphs)
        {
            if (paragraph.Style is { HeadingLevel: int heading, List: ListReference reference } &&
                heading is >= 1 and <= ListDefinition.MaxLevels && reference.Level == heading - 1 &&
                IndentAgreesWithMargin(paragraph.Style))
            {
                counts[reference.Definition] = counts.GetValueOrDefault(reference.Definition) + 1;
            }
        }

        ListDefinition? best = null;
        int bestCount = 0;
        foreach ((ListDefinition definition, int count) in counts)
        {
            if (count > bestCount && CanBeOutline(definition))
            {
                best = definition;
                bestCount = count;
            }
        }

        return best;

        static bool CanBeOutline(ListDefinition definition)
        {
            bool numbers = false;
            for (int level = 0; level < ListDefinition.MaxLevels; level++)
            {
                ListNumberFormat format = definition.LevelAt(level).Format;
                if (format == ListNumberFormat.Bullet)
                    return false;
                numbers |= format != ListNumberFormat.None;
            }

            return numbers;
        }
    }

    /// <summary>
    /// How a heading written outside a list stands in the outline numbering: a
    /// heading numbered by it restates a restart, and one that is not says it is
    /// a list header, which ODF leaves unnumbered.
    /// </summary>
    private static void AddOutlineNumbering(XElement heading, ParagraphStyle style, OdtWriteContext context)
    {
        if (!context.IsOutlineHeading(style))
        {
            heading.Add(new XAttribute(OdtNamespaces.Text + "is-list-header", "true"));
            return;
        }

        if (style.List is { RestartAt: int restart })
        {
            heading.Add(
                new XAttribute(OdtNamespaces.Text + "restart-numbering", "true"),
                new XAttribute(OdtNamespaces.Text + "start-value", restart.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static XElement BuildParagraph(
        RichTextParagraph paragraph,
        OdtWriteContext context,
        bool inList,
        bool bodyFlow = false,
        string? listStyleName = null)
    {
        NamedParagraphStyle? previous = context.ActiveParagraphStyle;
        context.ActiveParagraphStyle = context.FindNamedParagraphStyle(paragraph.Style.StyleName);
        int? level = paragraph.Style.HeadingLevel;
        var element = level is >= 1 and <= 9
            ? new XElement(OdtNamespaces.Text + "h", new XAttribute(OdtNamespaces.Text + "outline-level", level.Value))
            : new XElement(OdtNamespaces.Text + "p");
        int listLevel = Math.Clamp(paragraph.Style.List is ListReference reference ? reference.Level + 1 :
            Math.Max(1, paragraph.Style.IndentLevel), 1, MaxListLevels);
        bool matchesListIndent = listStyleName is not null &&
            context.TryGetListLevelIndent(listStyleName, listLevel, out (float? Left, float? First) recorded) &&
            NullableClose(paragraph.Style.LeftIndent, recorded.Left) &&
            NullableClose(paragraph.Style.FirstLineIndent, recorded.First);
        static bool NullableClose(float? a, float? b) =>
            (a is null && b is null) || (a is float av && b is float bv && Math.Abs(av - bv) < 0.001f);
        bool defaultListPosition = Math.Abs(paragraph.Style.LeftIndentIn() - listLevel * OdtUnits.PointsPerIndentLevel) < 0.001 &&
            paragraph.Style.FirstLineIndentIn == 0;
        if (inList && !matchesListIndent && !defaultListPosition && (paragraph.Style.LeftIndent.HasValue || paragraph.Style.FirstLineIndent.HasValue))
            context.AddDiagnosticOnce("odt.list.indent", "Exact list offsets were written using the list level's default positioning; non-list paragraph indents are preserved.");
        XElement paragraphProperties = BuildParagraphProperties(paragraph.Style, inList);
        if (context.BreaksAfter.Contains(paragraph))
            paragraphProperties.Add(new XAttribute(OdtNamespaces.Fo + "break-after", "page"));
        if (context.PageStarts.TryGetValue(paragraph, out PageStart? pageStart))
            pageStart.Describe(paragraphProperties);
        string? styleName = context.GetParagraphStyleName(paragraphProperties, paragraph.Style.StyleName, pageStart?.MasterPage,
            EmptyParagraphText(paragraph, context)) ??
            context.NoteDefaultStyleName;
        if (styleName is not null)
            element.Add(new XAttribute(OdtNamespaces.Text + "style-name", styleName));
        if (level is not null && !inList && context.Outline is not null)
            AddOutlineNumbering(element, paragraph.Style, context);

        // The body holds the paragraph as it reads with its deletions taken out;
        // each deletion is a mark there and its text is in its region.
        var state = new ParagraphState(BodyText(paragraph));
        int offset = 0;
        int bodyOffset = 0;
        var markers = paragraph.Style.SoftPageMarkerOffsets;
        int markerIndex = 0;
        int markerCount = bodyFlow && !markers.IsDefault ? markers.Length : 0;
        IReadOnlyList<StyleRun> runs = paragraph.Runs;
        for (int i = 0; i < runs.Count;)
        {
            TextRevision? revision = runs[i].Style.Revision;
            int end = i + 1;
            while (end < runs.Count && Equals(runs[end].Style.Revision, revision))
                end++;

            int length = 0;
            for (int k = i; k < end; k++)
                length += runs[k].Length;

            if (revision is { Kind: RevisionKind.Deletion })
            {
                // Text written outside content.xml - a header's - cannot name a
                // region the body lists, so there a deletion is left out, as
                // accepting it would leave it.
                if (!context.InRunning)
                {
                    XElement[] deleted = BuildDeletedParagraphs(paragraph, styleName, offset, runs, i, end, context);
                    element.Add(new XElement(
                        OdtNamespaces.Text + "change",
                        new XAttribute(OdtNamespaces.Text + "change-id", context.AddRegion(revision, deleted))));
                }

                offset += length;
                i = end;
                continue;
            }

            string? id = revision is null || context.InRunning ? null : context.AddRegion(revision, []);
            if (id is not null)
                element.Add(new XElement(OdtNamespaces.Text + "change-start", new XAttribute(OdtNamespaces.Text + "change-id", id)));

            for (int k = i; k < end; k++)
            {
                int runEnd = offset + runs[k].Length;
                while (markerIndex < markerCount && markers[markerIndex] < runEnd)
                {
                    int cut = Math.Max(offset, markers[markerIndex]);
                    WriteText(cut, runs[k].Style);
                    AddMarker();
                }
                WriteText(runEnd, runs[k].Style);
            }

            if (id is not null)
                element.Add(new XElement(OdtNamespaces.Text + "change-end", new XAttribute(OdtNamespaces.Text + "change-id", id)));

            i = end;
        }

        while (markerIndex < markerCount)
            AddMarker();
        context.ActiveParagraphStyle = previous;
        return element;

        void WriteText(int end, InlineStyle style)
        {
            int length = end - offset;
            if (length == 0)
                return;
            AddRun(element, paragraph.Text.Substring(offset, length), bodyOffset, style with { Revision = null }, state, context);
            offset = end;
            bodyOffset += length;
        }

        void AddMarker()
        {
            var marker = new XElement(OdtNamespaces.Text + "soft-page-break");
            // Keep a retained inline marker distinct from a paragraph-leading hint.
            element.Add(element.FirstNode is null ? new XElement(OdtNamespaces.Text + "span", marker) : marker);
            markerIndex++;
        }
    }

    /// <summary>
    /// The text formatting an empty paragraph's style states, or null for a
    /// paragraph that has text or whose mark is formatted as its named style
    /// already is. An empty line is as tall as its mark's font, and ODF has only
    /// the paragraph's style to say that in: left out, a table of 11 pt text came
    /// back with 12 pt gaps. A paragraph with text leaves its style alone,
    /// because every run would inherit from it.
    /// </summary>
    private static XElement? EmptyParagraphText(RichTextParagraph paragraph, OdtWriteContext context)
    {
        if (paragraph.Text.Length > 0)
            return null;

        XElement text = BuildTextProperties(paragraph.MarkStyle, context);
        if (!text.HasAttributes || context.ActiveParagraphStyle is NamedParagraphStyle named &&
            XNode.DeepEquals(text, BuildTextProperties(named.Text, context)))
            return null;
        return text;
    }

    /// <summary>The paragraph's text without the runs a change deleted.</summary>
    private static string BodyText(RichTextParagraph paragraph)
    {
        var text = new StringBuilder(paragraph.Length);
        int offset = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            if (!run.Style.IsDeleted)
                text.Append(paragraph.Text, offset, run.Length);
            offset += run.Length;
        }

        return text.ToString();
    }

    /// <summary>
    /// A deletion's text as the paragraphs its region holds: one, or one more
    /// for each deleted paragraph break in it (see <see cref="DeletedBreak"/>).
    /// </summary>
    private static XElement[] BuildDeletedParagraphs(
        RichTextParagraph paragraph,
        string? styleName,
        int offset,
        IReadOnlyList<StyleRun> runs,
        int first,
        int end,
        OdtWriteContext context)
    {
        int length = 0;
        for (int k = first; k < end; k++)
            length += runs[k].Length;

        string[] parts = paragraph.Text.Substring(offset, length).Split(DeletedBreak);
        var written = new List<XElement>(parts.Length);
        context.JoinedParts.TryGetValue(paragraph, out ParagraphStyle[]? partStyles);
        context.JoinedItems.TryGetValue(paragraph, out JoinedItem[]? items);
        int firstPart = paragraph.Text.AsSpan(0, offset).Count(DeletedBreak);

        // An item whose text is all deleted is empty in the body, and a reader
        // gives it the formatting of what was deleted: the item it was.
        if (partStyles is null && AllDeleted(paragraph) && paragraph.Style.ListKind != ListKind.None)
            partStyles = [paragraph.Style];

        // A part's runs are written against its own named style, as a body
        // paragraph's are: a run that is not bold in a bold heading's style
        // says so, where it came back bold.
        NamedParagraphStyle? outer = context.ActiveParagraphStyle;

        // Each part is written as the paragraph it was, in its list where it
        // was in one: the joined paragraph has only the first one's properties.
        XElement NewParagraph()
        {
            int index = firstPart + written.Count;
            if (partStyles is null || index >= partStyles.Length)
            {
                context.ActiveParagraphStyle = outer;
                XElement plain = styleName is null
                    ? new XElement(OdtNamespaces.Text + "p")
                    : new XElement(OdtNamespaces.Text + "p", new XAttribute(OdtNamespaces.Text + "style-name", styleName));
                written.Add(plain);
                return plain;
            }

            ParagraphStyle style = partStyles[index];
            bool heading = style.HeadingLevel is >= 1 and <= 9;
            string? listStyle = heading && (context.IsOutlineHeading(style) || style.ListKind == ListKind.None) ? null
                : style.List is ListReference reference ? context.UseListStyle(reference.Definition)
                : style.ListKind != ListKind.None ? context.UseListStyle(style.ListKind)
                : null;
            // An unlabelled paragraph nested in a list goes in one again, as a
            // header, as it does in the body: its margin alone read back as
            // another level.
            string? headerStyle = heading || listStyle is not null ? null : ListHeaderStyle(style, context);
            context.ActiveParagraphStyle = context.FindNamedParagraphStyle(style.StyleName);
            XElement properties = BuildParagraphProperties(style, listStyle is not null || headerStyle is not null);
            // A page break between deleted paragraphs is read from the one above it.
            if (index + 1 < partStyles.Length && partStyles[index + 1].PageBreakBefore)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "break-after", "page"));
            string? partStyleName = context.GetParagraphStyleName(properties, style.StyleName) ??
                context.NoteDefaultStyleName;

            XElement text = heading
                ? new XElement(OdtNamespaces.Text + "h", new XAttribute(OdtNamespaces.Text + "outline-level", style.HeadingLevel!.Value))
                : new XElement(OdtNamespaces.Text + "p");
            if (partStyleName is not null)
                text.Add(new XAttribute(OdtNamespaces.Text + "style-name", partStyleName));
            if (heading && listStyle is null && context.Outline is not null)
                AddOutlineNumbering(text, style, context);
            if (headerStyle is not null)
            {
                written.Add(BuildListHeader(text, headerStyle, style.IndentLevel));
                return text;
            }
            if (listStyle is null)
            {
                // After a deleted stretch the paragraph is in the list the
                // stretch ends in by now, and one in no list has to say so.
                if (!heading && (context.AfterStretch || WithBreaks(style, paragraph.Style) != paragraph.Style))
                    StateFormatting(text, style.StyleName, context);
                written.Add(text);
                return text;
            }

            int level = ItemLevel(style);
            if (style.LeftIndent.HasValue || style.FirstLineIndent.HasValue)
                context.RecordListLevelIndent(listStyle, level, style.LeftIndent, style.FirstLineIndent);
            JoinedItem? counted = items is not null && index < items.Length ? items[index] : null;
            XElement block = new XElement(OdtNamespaces.Text + "list-item", text);
            if ((style.List?.RestartAt ?? (counted?.StartsAgain == true ? 1 : null)) is int start)
                block.Add(new XAttribute(OdtNamespaces.Text + "start-value", start.ToString(CultureInfo.InvariantCulture)));
            for (int nesting = level; nesting > 1; nesting--)
            {
                block = new XElement(OdtNamespaces.Text + "list-item", new XElement(OdtNamespaces.Text + "list",
                    new XAttribute(OdtNamespaces.Text + "continue-numbering", "true"), block));
            }
            var list = new XElement(
                OdtNamespaces.Text + "list",
                new XAttribute(OdtNamespaces.Text + "style-name", listStyle),
                block);
            if (counted?.List is not null)
            {
                list.AddAnnotation(new ListSeries(counted.List, LosesLevel: index == 0 && level > 1 &&
                    paragraph.Style is { List: null, ListKind: ListKind.None } && DeletedBeforeFirstBreak(paragraph)));
            }
            written.Add(list);
            return text;
        }

        int part = 0;
        XElement current = NewParagraph();
        var state = new ParagraphState(parts[0]);
        int partOffset = 0;
        for (int k = first; k < end; k++)
        {
            string text = paragraph.Text.Substring(offset, runs[k].Length);
            offset += runs[k].Length;
            InlineStyle style = runs[k].Style with { Revision = null };
            string[] pieces = text.Split(DeletedBreak);
            for (int p = 0; p < pieces.Length; p++)
            {
                if (p > 0)
                {
                    part++;
                    current = NewParagraph();
                    state = new ParagraphState(parts[part]);
                    partOffset = 0;
                }

                if (pieces[p].Length > 0)
                    AddRun(current, pieces[p], partOffset, style, state, context);
                partOffset += pieces[p].Length;
            }
        }

        context.ActiveParagraphStyle = outer;
        return [.. written];
    }

    /// <summary>
    /// Writes one run, wrapping it in the <c>text:span</c> its formatting needs
    /// and the <c>text:a</c> its link needs. An unformatted run with no link goes
    /// straight into the paragraph, which is what keeps a plain document plain.
    /// </summary>
    private static void AddRun(
        XElement paragraph,
        string text,
        int offset,
        InlineStyle style,
        ParagraphState state,
        OdtWriteContext context)
    {
        XElement host = paragraph;
        XElement? imageAnchor = null;

        if (!string.IsNullOrEmpty(style.LinkHref))
        {
            XElement? anchor = BuildAnchor(style.LinkHref, context);
            if (anchor is not null)
            {
                if (style.Image is not null)
                {
                    anchor.Name = OdtNamespaces.Draw + "a";
                    imageAnchor = anchor;
                }
                else
                {
                    paragraph.Add(anchor);
                    host = anchor;
                }
            }
        }

        string? styleName = context.GetTextStyleName(BuildTextProperties(style, context));
        if (styleName is not null)
        {
            var span = new XElement(
                OdtNamespaces.Text + "span",
                new XAttribute(OdtNamespaces.Text + "style-name", styleName));
            host.Add(span);
            host = span;
        }

        if (imageAnchor is not null)
        {
            host.Add(imageAnchor);
            host = imageAnchor;
        }

        // A page field holds its last value as its text, as ODF writes one. A
        // count of the section's pages is LibreOffice's loext:page-count-range,
        // and its format, as any page field's, is a list's (1st, One, First);
        // either used to leave as a plain decimal page field or not at all.
        if (style.PageField is PageField field)
        {
            var element = field.Kind switch
            {
                PageFieldKind.SectionPageCount => new XElement(OdtNamespaces.LibreOffice + "page-count-range",
                    new XAttribute(XNamespace.Xmlns + "loext", OdtNamespaces.LibreOffice.NamespaceName)),
                PageFieldKind.PageCount => new XElement(OdtNamespaces.Text + "page-count"),
                _ => new XElement(OdtNamespaces.Text + "page-number"),
            };
            element.Add(new XAttribute(OdtNamespaces.Style + "num-format", NumberFormat(field.Format, context)));
            if (field.Kind == PageFieldKind.PageNumber)
            {
                element.Add(new XAttribute(OdtNamespaces.Text + "select-page", "current"));
                if (field.Adjust != 0)
                    element.Add(new XAttribute(OdtNamespaces.Text + "page-adjust", field.Adjust.ToString(CultureInfo.InvariantCulture)));
            }
            host.Add(element);
            host = element;
        }
        AddInlineContent(host, text, offset, style, state, context);
    }

    /// <summary>
    /// Whether nothing but spaces stands between <paramref name="from"/> and the
    /// end of the paragraph.
    /// </summary>
    /// <remarks>
    /// A reader drops a trailing run of spaces entirely, so every space in one
    /// has to be written as <c>text:s</c> - and whether the run is trailing is a
    /// fact about the paragraph, not about the style run that happens to hold
    /// this part of it. Asking <c>offset + run >= state.Text.Length</c> answered
    /// the run-local question and missed a trailing run split across a boundary.
    /// </remarks>
    private static bool ReachesParagraphEnd(string text, int from)
    {
        for (int i = from; i < text.Length; i++)
        {
            if (text[i] != ' ')
                return false;
        }

        return true;
    }


    /// <summary>
    /// Text as XML can carry it: the characters XML 1.0 cannot represent are
    /// dropped, and a valid surrogate pair is kept whole.
    /// </summary>
    /// <remarks>
    /// The run-text path has always done this inline. It is a method because run
    /// text is not the only string that comes from the model - a picture's
    /// description reaches an element too, and did so unguarded, so a document
    /// this reader accepted could not be written back and the tool reported exit
    /// 70 rather than a diagnostic.
    /// </remarks>
    private static string XmlText(string value, OdtWriteContext context)
    {
        string clean = Broiler.Documents.Packaging.DocumentPackage.SanitizeXmlText(value, out bool dropped);
        if (dropped)
        {
            context.AddDiagnosticOnce(
                "odt.text.control",
                "A control character that XML cannot represent was dropped.");
        }
        return clean;
    }

    private static XElement? BuildAnchor(string href, OdtWriteContext context)
    {
        if (!DocumentLinkTarget.IsAllowed(href))
        {
            context.AddDiagnosticOnce(
                "odt.link",
                "A hyperlink with a disallowed or relative target was written as plain text.");
            return null;
        }

        return new XElement(
            OdtNamespaces.Text + "a",
            new XAttribute(OdtNamespaces.XLink + "href", href),
            new XAttribute(OdtNamespaces.XLink + "type", "simple"));
    }

    /// <summary>
    /// Writes a run's characters, turning the ones ODF does not keep in a text
    /// node back into their own elements: tabs, line breaks, the object
    /// replacement character that carries a picture, and every space a reader
    /// would otherwise collapse away.
    /// </summary>
    private static void AddInlineContent(
        XElement host,
        string text,
        int offset,
        InlineStyle style,
        ParagraphState state,
        OdtWriteContext context)
    {
        var pending = new StringBuilder();

        void Flush()
        {
            if (pending.Length == 0)
                return;

            host.Add(new XText(pending.ToString()));
            pending.Clear();
            state.HasContent = true;
        }

        int i = 0;
        while (i < text.Length)
        {
            char character = text[i];

            if (character == ' ')
            {
                int run = i;
                while (run < text.Length && text[run] == ' ')
                    run++;

                // A reader drops a space at either edge of a paragraph and folds
                // a run of them into one, so those spaces have to be written as
                // text:s to survive a round trip.
                //
                // Every question here is asked of the paragraph rather than of
                // the run being written, because a run of spaces does not have
                // to lie inside one style run. Split across a boundary, each
                // half used to see a single space with nothing either side of
                // it, write it out bare, and leave two adjacent literal spaces
                // in two text nodes - which a reader folds back into one, one
                // character short and with nothing reported. It is the mirror of
                // the reader defect in OdtDocumentBuilder.Append: a decision
                // that needs the neighbouring run's context, taken from a
                // run-local view.
                int start = offset + i;
                int count = run - i;

                // The paragraph's run of spaces began before this one did, so
                // the literal space that stands for the whole run has already
                // been written and these are the ones that need protecting.
                bool continuesRun = start > 0 && state.Text[start - 1] == ' ';
                bool atParagraphStart = start == 0;
                bool atParagraphEnd = ReachesParagraphEnd(state.Text, start + count);

                if (atParagraphStart || atParagraphEnd || continuesRun)
                {
                    Flush();
                    AddSpaces(host, count, state);
                }
                else
                {
                    pending.Append(' ');
                    if (count > 1)
                    {
                        Flush();
                        AddSpaces(host, count - 1, state);
                    }
                }

                i = run;
                continue;
            }

            if (character == '\t')
            {
                Flush();
                host.Add(new XElement(OdtNamespaces.Text + "tab"));
                state.HasContent = true;
                i++;
                continue;
            }

            if (character is (char)0x2028 or '\n' or '\r')
            {
                Flush();
                host.Add(new XElement(OdtNamespaces.Text + "line-break"));
                state.HasContent = true;
                i++;
                continue;
            }

            if (character == InlineImage.Placeholder)
            {
                Flush();
                if (style.Note is DocumentNote note)
                    AddNote(host, note, state, context);
                else
                    AddPicture(host, style.Image, state, context);
                i++;
                continue;
            }

            if (char.IsHighSurrogate(character) &&
                i + 1 < text.Length &&
                char.IsLowSurrogate(text[i + 1]))
            {
                pending.Append(character).Append(text[i + 1]);
                i += 2;
                continue;
            }

            if (!XmlConvert.IsXmlChar(character))
            {
                // XML 1.0 has no representation for most control characters, not
                // even an escape, so there is nothing to write but a diagnostic.
                context.AddDiagnosticOnce(
                    "odt.text.control",
                    "A control character that XML cannot represent was dropped.");
                i++;
                continue;
            }

            pending.Append(character);
            i++;
        }

        Flush();
    }

    /// <summary>
    /// Writes a citation as the <c>text:note</c> that holds its note: the label
    /// LibreOffice would draw in <c>text:note-citation</c>, and the note's
    /// paragraphs in <c>text:note-body</c>.
    /// </summary>
    /// <remarks>
    /// A note inside a note is not valid ODF, and the model only holds one when
    /// a caller built it; it is dropped and reported.
    /// </remarks>
    private static void AddNote(XElement host, DocumentNote note, ParagraphState state, OdtWriteContext context)
    {
        if (context.InNote)
        {
            context.AddDiagnosticOnce("odt.note.nested", "A note inside a note was dropped: ODF cannot nest them.");
            return;
        }

        string label = context.Notes.Label(note);
        string id = (note.Kind == NoteKind.Endnote ? "edn" : "ftn") +
            (++context.NoteCount).ToString(CultureInfo.InvariantCulture);

        var citation = new XElement(OdtNamespaces.Text + "note-citation", label);
        if (note.CustomMark is not null)
            citation.Add(new XAttribute(OdtNamespaces.Text + "label", note.CustomMark));

        // The note's paragraphs are blocks as the body's are, so a list in a
        // note is a text:list there too and a table a table:table: written one
        // paragraph at a time, a list item read back out of its list.
        context.InNote = true;
        RichTextDocument noteText = RichTextDocument.FromParagraphs(note.Paragraphs);
        var body = new XElement(
            OdtNamespaces.Text + "note-body",
            BuildBlocks(noteText, note.Tables, 0, noteText.ParagraphCount, context).ToList());
        context.InNote = false;

        host.Add(new XElement(
            OdtNamespaces.Text + "note",
            new XAttribute(OdtNamespaces.Text + "id", id),
            new XAttribute(OdtNamespaces.Text + "note-class", note.Kind == NoteKind.Endnote ? "endnote" : "footnote"),
            citation,
            body));
        state.HasContent = true;
    }

    /// <summary>
    /// The <c>text:notes-configuration</c> of each class, written only where the
    /// document numbers that class differently from what a reader assumes.
    /// </summary>
    /// <remarks>
    /// A document whose notes raise the label at their head names a raised
    /// character style for it, which is how ODF says so.
    /// </remarks>
    private static IEnumerable<XElement> BuildNotesConfigurations(NoteNumbering numbering, OdtWriteContext context)
    {
        NoteNumbering standard = NoteNumbering.Default;
        if (numbering.RaisedLabels)
        {
            yield return new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", RaisedNoteLabelStyle),
                new XAttribute(OdtNamespaces.Style + "family", "text"),
                new XElement(
                    OdtNamespaces.Style + "text-properties",
                    new XAttribute(OdtNamespaces.Style + "text-position", "super 58%")));
        }

        if (numbering.FootnoteFormat != standard.FootnoteFormat || numbering.FootnoteStart != standard.FootnoteStart ||
            numbering.RaisedLabels || numbering.FootnoteRestart != standard.FootnoteRestart || numbering.FootnotePosition != standard.FootnotePosition)
        {
            yield return NotesConfiguration("footnote", numbering.FootnoteFormat, numbering.FootnoteStart, numbering.RaisedLabels, context, numbering.FootnoteRestart, numbering.FootnotePosition);
        }

        if (numbering.EndnoteFormat != standard.EndnoteFormat || numbering.EndnoteStart != standard.EndnoteStart ||
            numbering.RaisedLabels || numbering.EndnotesStartOnNewPage)
        {
            XElement endnote = NotesConfiguration("endnote", numbering.EndnoteFormat, numbering.EndnoteStart, numbering.RaisedLabels, context);
            if (numbering.EndnotesStartOnNewPage)
                endnote.SetAttributeValue(OdtNamespaces.Text + "master-page-name", EndnoteMasterPage);

            yield return endnote;
        }
    }

    private const string EndnoteMasterPage = "Endnote";
    private const string EndnotePageLayout = "pmEndnote";
    private const string RaisedNoteLabelStyle = "Raised_20_Note_20_Label";

    private static XElement NotesConfiguration(
        string noteClass,
        ListNumberFormat format,
        int start,
        bool raised,
        OdtWriteContext context,
        NoteNumberingRestart restart = NoteNumberingRestart.Continuous,
        FootnotePosition position = FootnotePosition.PageBottom) =>
        new(
            OdtNamespaces.Text + "notes-configuration",
            new XAttribute(OdtNamespaces.Text + "note-class", noteClass),
            raised ? new XAttribute(OdtNamespaces.Text + "citation-style-name", RaisedNoteLabelStyle) : null,
            restart != NoteNumberingRestart.Continuous ? new XAttribute(OdtNamespaces.Text + "start-numbering-at", restart == NoteNumberingRestart.EachPage ? "page" : "chapter") : null,
            position == FootnotePosition.DocumentEnd ? new XAttribute(OdtNamespaces.Text + "footnotes-position", "document") : null,
            new XAttribute(OdtNamespaces.Style + "num-format", NumberFormat(format, context)),
            new XAttribute(OdtNamespaces.Text + "start-value", Math.Max(0, start - 1).ToString(CultureInfo.InvariantCulture)));

    private static void AddSpaces(XElement host, int count, ParagraphState state)
    {
        if (count <= 0)
            return;

        var spaces = new XElement(OdtNamespaces.Text + "s");
        if (count > 1)
        {
            spaces.Add(new XAttribute(
                OdtNamespaces.Text + "c",
                count.ToString(CultureInfo.InvariantCulture)));
        }

        host.Add(spaces);
        state.HasContent = true;
    }

    /// <summary>
    /// Writes one picture as a character-anchored frame and registers its
    /// package entry. A placeholder character whose run carries no image is
    /// dropped rather than written through: a consumer would draw it as a
    /// missing-glyph box.
    /// </summary>
    private static void AddPicture(
        XElement host,
        InlineImage? image,
        ParagraphState state,
        OdtWriteContext context)
    {
        if (image is null)
        {
            context.AddDiagnosticOnce(
                "odt.image.placeholder",
                "An object replacement character with no image attached was dropped.");
            return;
        }

        if (image.IsMissingPayload && !image.Resource.TryGetPixels(out _))
        {
            AddMissingPicture(host, image, state, context);
            return;
        }

        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image,
                context.Resources,
                DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data,
                out string? contentType,
                out string? denial))
        {
            context.AddDiagnosticOnce(
                "odt.image.omitted",
                "An image was left out of the ODT output because " + denial + ".");
            return;
        }

        OdtPicturePart part = context.GetPicturePart(image, data, contentType);
        if (!image.TryGetDisplaySize(out double width, out double height))
        {
            width = DefaultImagePoints;
            height = DefaultImagePoints;
            context.AddDiagnosticOnce(
                "odt.image.size",
                "An image carried no display size and was written one inch square.");
        }

        var frame = new XElement(
            OdtNamespaces.Draw + "frame",
            new XAttribute(OdtNamespaces.Draw + "style-name", context.GetInlineImageStyleName(image)),
            new XAttribute(
                OdtNamespaces.Draw + "name",
                "Image" + part.Index.ToString(CultureInfo.InvariantCulture)),
            new XAttribute(OdtNamespaces.Text + "anchor-type", "as-char"),
            new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatInches(width)),
            new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatInches(height)),
            new XElement(
                OdtNamespaces.Draw + "image",
                new XAttribute(OdtNamespaces.XLink + "href", part.PartPath),
                new XAttribute(OdtNamespaces.XLink + "type", "simple"),
                new XAttribute(OdtNamespaces.XLink + "show", "embed"),
                new XAttribute(OdtNamespaces.XLink + "actuate", "onLoad")));

        string description = XmlText(image.AltText, context);
        if (description.Length > 0)
            frame.Add(new XElement(OdtNamespaces.Svg + "title", description));

        host.Add(frame);
        state.HasContent = true;
    }

    /// <summary>
    /// Writes a picture whose payload the source did not hold - an entry its
    /// package lacked, a link that was not followed, a format this codec does
    /// not carry - as the frame it was: its box, holding a picture element that
    /// names nothing. A reader keeps the box and its place in the line, as it
    /// did from the source, where leaving the frame out would lose both.
    /// </summary>
    private static void AddMissingPicture(XElement host, InlineImage image, ParagraphState state, OdtWriteContext context)
    {
        if (!image.TryGetDisplaySize(out double width, out double height))
        {
            width = DefaultImagePoints;
            height = DefaultImagePoints;
            context.AddDiagnosticOnce(
                "odt.image.size",
                "An image carried no display size and was written one inch square.");
        }

        context.AddDiagnosticOnce(
            "odt.image.missing-payload",
            "A picture whose content the source did not hold was written as an empty frame of its size.");
        var frame = new XElement(
            OdtNamespaces.Draw + "frame",
            new XAttribute(OdtNamespaces.Draw + "style-name", context.GetInlineImageStyleName(image)),
            new XAttribute(OdtNamespaces.Text + "anchor-type", "as-char"),
            new XAttribute(OdtNamespaces.Svg + "width", OdtUnits.FormatInches(width)),
            new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatInches(height)),
            new XElement(OdtNamespaces.Draw + "image"));

        string description = XmlText(image.AltText, context);
        if (description.Length > 0)
            frame.Add(new XElement(OdtNamespaces.Svg + "title", description));

        host.Add(frame);
        state.HasContent = true;
    }

    private static XElement BuildParagraphProperties(ParagraphStyle style, bool inList)
    {
        var properties = new XElement(OdtNamespaces.Style + "paragraph-properties");
        if (style.Border is { } border)
        {
            AddEdge("left", border.Edges.Left, border.Spacing.Left);
            AddEdge("top", border.Edges.Top, border.Spacing.Top);
            AddEdge("right", border.Edges.Right, border.Spacing.Right);
            AddEdge("bottom", border.Edges.Bottom, border.Spacing.Bottom);

            void AddEdge(string side, TableBorder edge, double spacing)
            {
                OdtWriteContext.AddBorder(properties, "border-" + side, edge);
                if (spacing > 0)
                    properties.Add(new XAttribute(OdtNamespaces.Fo + "padding-" + side, OdtUnits.FormatPoints(spacing)));
            }
        }
        if (style.TabStops is ParagraphTabStops tabs)
            properties.Add(new XElement(OdtNamespaces.Style + "tab-stops", tabs.Select(tab =>
                new XElement(OdtNamespaces.Style + "tab-stop",
                    new XAttribute(OdtNamespaces.Style + "position", OdtUnits.FormatPoints(tab.Position)),
                    new XAttribute(OdtNamespaces.Style + "type", tab.Alignment switch
                    { TabAlignment.Center => "center", TabAlignment.Right => "right", TabAlignment.Decimal => "char", _ => "left" }),
                    tab.Alignment == TabAlignment.Decimal ? new XAttribute(OdtNamespaces.Style + "char", tab.DecimalCharacter) : null,
                    tab.Leader is null ? null : new XAttribute(OdtNamespaces.Style + "leader-text", tab.Leader)))));
        if (style.KeepWithNext)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-with-next", "always"));
        if (style.KeepTogether)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-together", "always"));
        if (style.OrphanLines is int orphanLines)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "orphans", Math.Max(0, orphanLines)));
        if (style.WidowLines is int widowLines)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "widows", Math.Max(0, widowLines)));
        if (style.RegisterTrue)
            properties.Add(new XAttribute(OdtNamespaces.Style + "register-true", "true"));
        if (style.IgnoresTextGrid)
            properties.Add(new XAttribute(OdtNamespaces.Style + "snap-to-layout-grid", "false"));


        if (style.Alignment == TextAlignment.Center)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-align", "center"));
        else if (style.Alignment == TextAlignment.Right)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-align", "end"));
        else if (style.Alignment == TextAlignment.Justify)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-align", "justify"));
        else if (style.HeadingLevel is >= 1 and <= 9)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-align", "start"));

        if (Math.Abs(style.SpacingBefore) > 0.001f)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "margin-top",
                OdtUnits.FormatPoints(style.SpacingBefore)));
        }

        if (Math.Abs(style.SpacingAfter) > 0.001f)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "margin-bottom",
                OdtUnits.FormatPoints(style.SpacingAfter)));
        }

        // Inside a list the nesting is the indent; adding a margin as well would
        // indent every item twice.
        if ((style.LeftIndent.HasValue || style.IndentLevel > 0) && !inList)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "margin-left",
                OdtUnits.FormatPoints(style.LeftIndentIn(OdtUnits.PointsPerIndentLevel))));
        }
        if (style.RightIndent.HasValue)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-right", OdtUnits.FormatPoints(style.RightIndentIn)));
        if (style.FirstLineIndent.HasValue && !inList)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-indent", OdtUnits.FormatPoints(style.FirstLineIndentIn)));

        if (style.LineHeightRule == LineHeightRule.Exact && style.LineHeight > 0)
        {
            properties.Add(new XAttribute(OdtNamespaces.Fo + "line-height", OdtUnits.FormatPoints(style.LineHeight)));
        }
        else if (style.LineHeightRule == LineHeightRule.AtLeast && style.LineHeight > 0)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Style + "line-height-at-least",
                OdtUnits.FormatPoints(style.LineHeight)));
        }
        else if (style.LineHeightRule == LineHeightRule.Leading && float.IsFinite(style.LineHeight))
        {
            properties.Add(new XAttribute(OdtNamespaces.Style + "line-spacing", OdtUnits.FormatPoints(style.LineHeight)));
        }
        else if (Math.Abs(style.LineSpacing - 1f) > 0.001f && style.LineSpacing > 0)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "line-height",
                OdtUnits.FormatPercentage(style.LineSpacing)));
        }

        // Written only when the model asks for a break, never as fo:break-before
        // "auto" to say there is none: an automatic style here inherits from
        // Standard, which states no break, so absence already says it. Emitting
        // auto would add an attribute to every ordinary paragraph in the document
        // and give each of them its own automatic style. And it is written at a
        // fixed point in this method, after the properties that were here before
        // it, because the attribute order is the byte order and two writes of one
        // document have to agree.
        if (style.PageBreakBefore)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "break-before", "page"));
        else if (style.ColumnBreakBefore)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "break-before", "column"));

        if (!style.Background.IsEmpty && style.Background.A > 0)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "background-color", OdtUnits.FormatColor(style.Background)));

        return properties;
    }

    /// <summary>A baseline shift as ODF's <c>style:text-position</c>, the form the reader reads.</summary>
    private static string TextPosition(BaselineShift shift)
    {
        string position = shift.Position switch
        {
            BaselinePosition.AutoSuperscript => "super",
            BaselinePosition.AutoSubscript => "sub",
            _ => (shift.Offset * 100).ToString("0.###", CultureInfo.InvariantCulture) + "%",
        };
        return position + " " + (shift.Scale * 100).ToString("0.###", CultureInfo.InvariantCulture) + "%";
    }

    private static XElement BuildTextProperties(InlineStyle style, OdtWriteContext context)
    {
        var properties = new XElement(OdtNamespaces.Style + "text-properties");

        if (style.Bold || context.ActiveParagraphStyle?.Text.Bold == true)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "font-weight", style.Bold ? "bold" : "normal"));
        if (style.Italic || context.ActiveParagraphStyle?.Text.Italic == true)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "font-style", style.Italic ? "italic" : "normal"));
        if (style.Underline)
        {
            properties.Add(new XAttribute(OdtNamespaces.Style + "text-underline-style", "solid"));
            properties.Add(new XAttribute(OdtNamespaces.Style + "text-underline-width", "auto"));
            properties.Add(new XAttribute(OdtNamespaces.Style + "text-underline-color", "font-color"));
        }

        if (style.Strikethrough)
            properties.Add(new XAttribute(OdtNamespaces.Style + "text-line-through-style", "solid"));

        if (style.Hidden)
            properties.Add(new XAttribute(OdtNamespaces.Text + "display", "none"));

        if (style.Language is { Length: > 0 } language)
        {
            string[] parts = language.Split('-', 2);
            if (parts[0].Length is >= 2 and <= 3 && parts[0].All(char.IsAsciiLetter))
                properties.Add(new XAttribute(OdtNamespaces.Fo + "language", parts[0]));
            if (parts.Length == 2 && parts[1].Length == 2 && parts[1].All(char.IsAsciiLetter))
                properties.Add(new XAttribute(OdtNamespaces.Fo + "country", parts[1]));
        }

        if (style.Capitalization == TextCapitalization.AllCaps)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-transform", "uppercase"));
        else if (style.Capitalization == TextCapitalization.Lowercase)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-transform", "lowercase"));
        else if (style.Capitalization == TextCapitalization.Capitalize)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "text-transform", "capitalize"));
        else if (style.Capitalization == TextCapitalization.SmallCaps)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "font-variant", "small-caps"));

        if (style.Shift is BaselineShift shift && !shift.IsNone)
            properties.Add(new XAttribute(OdtNamespaces.Style + "text-position", TextPosition(shift)));

        if (!string.IsNullOrWhiteSpace(style.FontFamily))
        {
            // A family name is a model string and reaches an attribute, so it
            // needs the same filter run text and a description do.
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "font-family",
                QuoteFontFamily(XmlText(style.FontFamily, context))));
        }

        if (style.FontSize is { } size && size > 0)
            properties.Add(new XAttribute(OdtNamespaces.Fo + "font-size", OdtUnits.FormatPoints(size)));

        if (!style.Foreground.IsEmpty)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "color",
                FormatColor(style.Foreground, context)));
        }

        if (!style.Background.IsEmpty)
        {
            properties.Add(new XAttribute(
                OdtNamespaces.Fo + "background-color",
                FormatColor(style.Background, context)));
        }

        return properties;
    }

    /// <summary>
    /// Quotes a family name for the CSS syntax <c>fo:font-family</c> uses. A name
    /// with a space in it is a syntax error unquoted, which is most of the names
    /// anyone actually types.
    /// </summary>
    private static string QuoteFontFamily(string family) =>
        family.AsSpan().IndexOfAny(" ,'\"") >= 0
            ? "'" + family.Replace("'", string.Empty, StringComparison.Ordinal) + "'"
            : family;

    private static string FormatColor(BColor color, OdtWriteContext context)
    {
        if (color.A != 255)
            context.AddDiagnosticOnce("odt.color.alpha", "ODT colors do not preserve alpha; RGB channels were written.");

        return OdtUnits.FormatColor(color);
    }

    /// <summary>
    /// The list styles the content refers to: one per kind of list that names
    /// no definition, and one per list definition the paragraphs are numbered
    /// in. Every level is declared, because a list style that stops short of the
    /// level a document reaches leaves that level undecorated.
    /// </summary>
    private static IEnumerable<XElement> BuildListStyles(OdtWriteContext context)
    {
        foreach (ListKind kind in context.ListKinds)
        {
            yield return BuildListStyle(
                OdtWriteContext.ListStyleName(kind),
                kind == ListKind.Numbered ? ListDefinition.PlainNumbers : ListDefinition.PlainBullets,
                context);
        }

        foreach ((ListDefinition definition, string name) in context.DefinedListStyles)
            yield return BuildListStyle(name, definition, context);

        foreach (string name in context.ListHeaderStyles)
            yield return BuildListStyle(name, ListDefinition.PlainBullets, context);
    }

    /// <summary>
    /// One <c>text:list-style</c> (ODF 1.3 §16.30). A numbered level's label is
    /// written as ODF states one: a prefix, the numbers of the
    /// <c>text:display-levels</c> levels ending at this one joined by full stops,
    /// and a suffix. A label that is not of that form keeps its numbers and loses
    /// the text between them, and says so.
    /// </summary>
    private static XElement BuildListStyle(string name, ListDefinition definition, OdtWriteContext context)
    {
        var listStyle = new XElement(
            OdtNamespaces.Text + "list-style",
            new XAttribute(OdtNamespaces.Style + "name", name));

        for (int level = 1; level <= MaxListLevels; level++)
        {
            ListLevel style = definition.LevelAt(level - 1);
            XElement levelStyle;
            if (style.Format == ListNumberFormat.Bullet)
            {
                levelStyle = new XElement(
                    OdtNamespaces.Text + "list-level-style-bullet",
                    new XAttribute(OdtNamespaces.Text + "bullet-char", BulletChar(style.Template, context)));
            }
            else
            {
                levelStyle = new XElement(OdtNamespaces.Text + "list-level-style-number");
                // ODF has a tenth level the model does not; it is written as
                // the ninth, showing its own number only.
                (string prefix, int display, string suffix) = level <= ListDefinition.MaxLevels
                    ? SplitLabel(style.Template, level, context)
                    : SplitLabel(style.Template, ListDefinition.MaxLevels, context) with { Display = 1 };
                if (prefix.Length > 0)
                    levelStyle.Add(new XAttribute(OdtNamespaces.Style + "num-prefix", prefix));
                if (suffix.Length > 0)
                    levelStyle.Add(new XAttribute(OdtNamespaces.Style + "num-suffix", suffix));
                levelStyle.Add(new XAttribute(OdtNamespaces.Style + "num-format", NumberFormat(style.Format, context)));
                if (display > 1)
                    levelStyle.Add(new XAttribute(OdtNamespaces.Text + "display-levels", display.ToString(CultureInfo.InvariantCulture)));
                if (style.Start != 1)
                    levelStyle.Add(new XAttribute(OdtNamespaces.Text + "start-value", style.Start.ToString(CultureInfo.InvariantCulture)));
                if (style.Legal)
                {
                    context.AddDiagnosticOnce(
                        "odt.list.legal",
                        "A list level that writes every number in decimal was written with each level's own format; ODF has no such switch.");
                }
            }

            levelStyle.Add(new XAttribute(
                OdtNamespaces.Text + "level",
                level.ToString(CultureInfo.InvariantCulture)));
            if (context.TryGetListLevelIndent(name, level, out (float? Left, float? First) indent) &&
                (indent.Left.HasValue || indent.First.HasValue))
            {
                var alignment = new XElement(
                    OdtNamespaces.Style + "list-level-label-alignment",
                    new XAttribute(OdtNamespaces.Text + "label-followed-by", "listtab"));
                if (indent.Left is float left)
                    alignment.Add(new XAttribute(OdtNamespaces.Fo + "margin-left", OdtUnits.FormatPoints(left)));
                if (indent.First is float first)
                    alignment.Add(new XAttribute(OdtNamespaces.Fo + "text-indent", OdtUnits.FormatPoints(first)));
                levelStyle.Add(new XElement(
                    OdtNamespaces.Style + "list-level-properties",
                    new XAttribute(OdtNamespaces.Text + "list-level-position-and-space-mode", "label-alignment"),
                    alignment));
            }
            else
            {
                levelStyle.Add(new XElement(
                    OdtNamespaces.Style + "list-level-properties",
                    new XAttribute(
                        OdtNamespaces.Text + "space-before",
                        OdtUnits.FormatInches(level * OdtUnits.PointsPerIndentLevel)),
                    new XAttribute(OdtNamespaces.Text + "min-label-width", "0pt"),
                    new XAttribute(OdtNamespaces.Text + "min-label-distance", "6pt")));
            }
            listStyle.Add(levelStyle);
        }

        return listStyle;
    }

    /// <summary>
    /// The document's <c>text:outline-style</c> (ODF 1.3 section 16.34): the
    /// levels of <paramref name="definition"/> as a list style states them,
    /// each an outline level style.
    /// </summary>
    private static XElement BuildOutlineStyle(ListDefinition definition, OdtWriteContext context)
    {
        XElement outline = BuildListStyle("Outline", definition, context);
        outline.Name = OdtNamespaces.Text + "outline-style";
        foreach (XElement level in outline.Elements())
            level.Name = OdtNamespaces.Text + "outline-level-style";
        return outline;
    }

    /// <summary>ODF's <c>text:bullet-char</c> is one character.</summary>
    private static string BulletChar(string template, OdtWriteContext context)
    {
        if (string.IsNullOrEmpty(template))
            return ((char)0x2022).ToString();

        int length = char.IsSurrogatePair(template, 0) ? 2 : 1;
        if (template.Length > length)
        {
            context.AddDiagnosticOnce(
                "odt.list.label",
                "A list label ODF cannot state was written in the nearest form it can; the text around its numbers or bullet was dropped.");
        }

        return template[..length];
    }

    /// <summary>
    /// Splits a label template into ODF's prefix, number of displayed levels and
    /// suffix: "(%1)" is "(", 1, ")"; "%1.%2." at the second level is "", 2, ".".
    /// </summary>
    private static (string Prefix, int Display, string Suffix) SplitLabel(string template, int level, OdtWriteContext context)
    {
        int first = -1;
        int last = -1;
        var levels = new List<int>();
        for (int i = 0; i + 1 < template.Length; i++)
        {
            if (template[i] == '%' && template[i + 1] is >= '1' and <= '9')
            {
                if (first < 0)
                    first = i;
                last = i + 2;
                levels.Add(template[i + 1] - '0');
                i++;
            }
        }

        if (first < 0)
            return (template, 1, string.Empty);

        // ODF can state the numbers of the levels just above this one, ending at
        // this one, joined by full stops - and nothing else between them.
        string middle = template[first..last];
        var expected = new System.Text.StringBuilder();
        for (int i = 0; i < levels.Count; i++)
        {
            if (i > 0)
                expected.Append('.');
            expected.Append('%').Append((level - levels.Count + 1 + i).ToString(CultureInfo.InvariantCulture));
        }

        if (!string.Equals(middle, expected.ToString(), StringComparison.Ordinal))
        {
            context.AddDiagnosticOnce(
                "odt.list.label",
                "A list label ODF cannot state was written in the nearest form it can; the text around its numbers or bullet was dropped.");
        }

        return (template[..first], Math.Clamp(levels.Count, 1, level), template[last..]);
    }

    private static string NumberFormat(ListNumberFormat format, OdtWriteContext context)
    {
        if (format == ListNumberFormat.OldHungarian)
            return OdtStyles.OldHungarianNumberFormat;

        switch (format)
        {
            case ListNumberFormat.None:
                return string.Empty;
            case ListNumberFormat.Decimal:
                return "1";
            case ListNumberFormat.LowerLetter:
                return "a";
            case ListNumberFormat.UpperLetter:
                return "A";
            case ListNumberFormat.LowerAlphabetic:
                context.AddDiagnosticOnce(
                    "odt.list.format",
                    "A list number format without a distinct ODT representation was written in its nearest ODF form.");
                return "a";
            case ListNumberFormat.UpperAlphabetic:
                context.AddDiagnosticOnce(
                    "odt.list.format",
                    "A list number format without a distinct ODT representation was written in its nearest ODF form.");
                return "A";
            case ListNumberFormat.LowerRoman:
                return "i";
            case ListNumberFormat.UpperRoman:
                return "I";
            case ListNumberFormat.Ordinal:
                return "1st";
            case ListNumberFormat.CardinalText:
                return "One";
            case ListNumberFormat.OrdinalText:
                return "First";
            case ListNumberFormat.Chicago:
                return "*, †, ‡, §, **, ††, ...";
            case ListNumberFormat.DecimalZero:
                return "01, 02, 03, ...";
            case ListNumberFormat.DecimalZero3:
                return "001, 002, 003, ...";
            case ListNumberFormat.DecimalZero4:
                return "0001, 0002, 0003, ...";
            case ListNumberFormat.DecimalZero5:
                return "00001, 00002, 00003, ...";
            case ListNumberFormat.CircledNumber:
                return "①, ②, ③, ...";
            case ListNumberFormat.IdeographCounting:
                return "一, 二, 三, ...";
            case ListNumberFormat.TianGan:
                return "甲, 乙, 丙, ...";
            case ListNumberFormat.DiZi:
                return "子, 丑, 寅, ...";
            case ListNumberFormat.HangulCircledJamo:
                return "㉠, ㉡, ㉢, ...";
            case ListNumberFormat.HangulCircledSyllable:
                return "㉮, ㉯, ㉰, ...";
            case ListNumberFormat.ArabicAlpha:
                return "أ, ب, ت, ...";
            case ListNumberFormat.ArabicAbjad:
                return "ا, ب, ج, ...";
            case ListNumberFormat.Persian:
                return "آ, ب, پ, ...";
            case ListNumberFormat.Thai:
                return "ก, ข, ค, ...";
            case ListNumberFormat.HebrewAlphabetic:
                return "א, ב, ג, ...";
            case ListNumberFormat.HebrewNumber:
                return "א, י, ק, ...";
            case ListNumberFormat.GreekUpper:
                return "Α, Β, ... (gr)";
            case ListNumberFormat.GreekLower:
                return "α, β, ... (gr)";
            case ListNumberFormat.CyrillicUpperBulgarian:
                return "А, Б, .., Аа, Аб, ... (bg)";
            case ListNumberFormat.CyrillicLowerBulgarian:
                return "а, б, .., аа, аб, ... (bg)";
            case ListNumberFormat.CyrillicUpperBulgarianRepeated:
                return "А, Б, .., Аа, Бб, ... (bg)";
            case ListNumberFormat.CyrillicLowerBulgarianRepeated:
                return "а, б, .., аа, бб, ... (bg)";
            case ListNumberFormat.CyrillicUpperRussian:
                return "А, Б, .., Аа, Аб, ... (ru)";
            case ListNumberFormat.CyrillicLowerRussian:
                return "а, б, .., аа, аб, ... (ru)";
            case ListNumberFormat.CyrillicUpperRussianRepeated:
                return "А, Б, .., Аа, Бб, ... (ru)";
            case ListNumberFormat.CyrillicLowerRussianRepeated:
                return "а, б, .., аа, бб, ... (ru)";
            case ListNumberFormat.CyrillicUpperSerbian:
                return "А, Б, .., Аа, Аб, ... (sr)";
            case ListNumberFormat.CyrillicLowerSerbian:
                return "а, б, .., аа, аб, ... (sr)";
            case ListNumberFormat.CyrillicUpperSerbianRepeated:
                return "А, Б, .., Аа, Бб, ... (sr)";
            case ListNumberFormat.CyrillicLowerSerbianRepeated:
                return "а, б, .., аа, бб, ... (sr)";
            case ListNumberFormat.CyrillicUpperUkrainian:
                return "А, Б, .., Аа, Аб, ... (uk)";
            case ListNumberFormat.CyrillicLowerUkrainian:
                return "а, б, .., аа, аб, ... (uk)";
            case ListNumberFormat.CyrillicUpperUkrainianRepeated:
                return "А, Б, .., Аа, Бб, ... (uk)";
            case ListNumberFormat.CyrillicLowerUkrainianRepeated:
                return "а, б, .., аа, бб, ... (uk)";
            default:
                context.AddDiagnosticOnce(
                    "odt.list.format",
                    "A list number format without a direct ODT representation was written as plain decimal.");
                return "1";
        }
    }

    /// <summary>The graphic style every written frame uses: an inline picture with no border or padding.</summary>
    private static XElement BuildFrameStyle() =>
        new(
            OdtNamespaces.Style + "style",
            new XAttribute(OdtNamespaces.Style + "name", "fr1"),
            new XAttribute(OdtNamespaces.Style + "family", "graphic"),
            new XElement(
                OdtNamespaces.Style + "graphic-properties",
                new XAttribute(OdtNamespaces.Style + "vertical-pos", "middle"),
                new XAttribute(OdtNamespaces.Style + "vertical-rel", "text"),
                new XAttribute(OdtNamespaces.Fo + "padding", "0in"),
                new XAttribute(OdtNamespaces.Fo + "border", "none")));

    /// <summary>ODF §16.10: a master page's header and footer elements, left being the even page.</summary>
    private static readonly (string Element, bool IsHeader, PageSelection Selection)[] RunningParts =
    [
        ("header", true, PageSelection.Default),
        ("header-first", true, PageSelection.First),
        ("header-left", true, PageSelection.Even),
        ("footer", false, PageSelection.Default),
        ("footer-first", false, PageSelection.First),
        ("footer-left", false, PageSelection.Even),
    ];

    /// <summary>
    /// The header and footer elements for the master page, in the order ODF
    /// declares them. An unset selection contributes nothing, so a document with
    /// one header everywhere writes one element.
    /// </summary>
    /// <remarks>
    /// The exception is a first page that deliberately carries nothing, which is
    /// the arrangement a letterhead makes: a header of its own, no footer, and a
    /// page number from the second page on. Left out entirely, ODF's rule is
    /// "same as the rest" and the number comes back under the letterhead. Written
    /// as an empty element, LibreOffice drops the band from every page rather than
    /// from the first - measured, not assumed. Written holding one empty
    /// paragraph, it says what the document meant and reads back the same way, so
    /// that is what an explicitly empty first band becomes.
    /// </remarks>
    private static IEnumerable<XElement> BuildRunningParts(RunningContent running, OdtWriteContext context)
    {
        if (running is null || running.IsEmpty)
            yield break;

        foreach ((string element, bool isHeader, PageSelection selection) in RunningParts)
        {
            IReadOnlyList<RichTextParagraph> paragraphs =
                isHeader ? running.Header(selection) : running.Footer(selection);
            IReadOnlyList<DocumentShape> shapes =
                isHeader ? running.HeaderShapes(selection) : running.FooterShapes(selection);
            IReadOnlyList<DocumentTable> tables =
                isHeader ? running.HeaderTables(selection) : running.FooterTables(selection);
            if (paragraphs.Count == 0 && shapes.Count == 0 && tables.Count == 0)
            {
                if (!IsDeliberatelyEmptyFirstPart(running, selection, isHeader))
                    continue;

                paragraphs = [RichTextParagraph.Empty];
            }

            var part = new XElement(OdtNamespaces.Style + element);

            // The drawings first: ODF puts a header's shapes in the part beside
            // its paragraphs, and a part that carries only a stripe is still a
            // part rather than nothing.
            context.InRunning = true;
            foreach (DocumentShape shape in shapes)
                part.Add(BuildShape(shape, context));

            if (paragraphs.Count > 0)
            {
                RichTextDocument partDocument = RichTextDocument.FromParagraphs(paragraphs).WithTables(tables);
                foreach (XElement block in BuildBlocks(partDocument, tables, 0, partDocument.ParagraphCount, context, bodyFlow: false))
                    part.Add(block);
            }
            context.InRunning = false;

            yield return part;
        }
    }

    /// <summary>
    /// Whether this first-page band is empty because the document said so rather
    /// than because it said nothing.
    /// </summary>
    /// <remarks>
    /// Only when the rest of the document has one to inherit: a document with no
    /// footer anywhere needs no element saying the first page has none either, and
    /// writing one would be noise in every ODT this codec produces.
    /// </remarks>
    private static bool IsDeliberatelyEmptyFirstPart(
        RunningContent running, PageSelection selection, bool isHeader)
    {
        if (selection != PageSelection.First || !running.DifferentFirstPage)
            return false;

        return isHeader
            ? running.Header(PageSelection.Default).Count > 0 ||
              running.HeaderShapes(PageSelection.Default).Count > 0 ||
              running.HeaderTables(PageSelection.Default).Count > 0
            : running.Footer(PageSelection.Default).Count > 0 ||
              running.FooterShapes(PageSelection.Default).Count > 0 ||
              running.FooterTables(PageSelection.Default).Count > 0;
    }

    /// <summary>
    /// The page the document states, or the letter-sized default for one that
    /// states none. Writing a page a document never asked for is a guess; keeping
    /// the previous default for documents that carry no geometry keeps that guess
    /// exactly where it already was.
    /// </summary>
    private static XElement BuildPageLayoutProperties(PageGeometry? geometry, ShapeFill? background, OdtWriteContext context,
        string gradientName, List<XElement> registerStyles)
    {
        PageGeometry page = geometry is not null && geometry.IsUsable
            ? geometry
            : new PageGeometry(612, 792, 72, 72, 72, 72);

        var properties = new XElement(
            OdtNamespaces.Style + "page-layout-properties",
            new XAttribute(OdtNamespaces.Fo + "page-width", OdtUnits.FormatExactPoints(page.Width)),
            new XAttribute(OdtNamespaces.Fo + "page-height", OdtUnits.FormatExactPoints(page.Height)),
            new XAttribute(
                OdtNamespaces.Style + "print-orientation",
                page.IsLandscape ? "landscape" : "portrait"),
            new XAttribute(OdtNamespaces.Fo + "margin-top", OdtUnits.FormatExactPoints(page.MarginTop)),
            new XAttribute(OdtNamespaces.Fo + "margin-bottom", OdtUnits.FormatExactPoints(page.MarginBottom)),
            new XAttribute(OdtNamespaces.Fo + "margin-left", OdtUnits.FormatExactPoints(page.MarginLeft)),
            new XAttribute(OdtNamespaces.Fo + "margin-right", OdtUnits.FormatExactPoints(page.MarginRight)));

        if (page.Borders != default || page.BorderPadding != default)
        {
            AddPageEdge("left", page.BorderInsets.Left, page.BorderPadding.Left, page.Borders.Left);
            AddPageEdge("right", page.BorderInsets.Right, page.BorderPadding.Right, page.Borders.Right);
            AddPageEdge("top", page.BorderInsets.Top, page.BorderPadding.Top, page.Borders.Top);
            AddPageEdge("bottom", page.BorderInsets.Bottom, page.BorderPadding.Bottom, page.Borders.Bottom);
        }

        void AddPageEdge(string side, double inset, double padding, TableBorder border)
        {
            properties.SetAttributeValue(OdtNamespaces.Fo + "margin-" + side, OdtUnits.FormatExactPoints(inset));
            if (padding > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "padding-" + side, OdtUnits.FormatExactPoints(padding)));
            OdtWriteContext.AddBorder(properties, "border-" + side, border);
        }

        // Equal columns need nothing but the count and the gap; listing each
        // column is for widths that differ, which the model does not hold.
        if (page.HasColumns)
        {
            properties.Add(new XElement(
                OdtNamespaces.Style + "columns",
                new XAttribute(
                    OdtNamespaces.Fo + "column-count",
                    page.ColumnCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute(OdtNamespaces.Fo + "column-gap", OdtUnits.FormatExactPoints(page.ColumnGap))));
        }

        if (page.TextGrid is TextGrid grid)
            AddTextGrid(properties, grid);
        if (page.LineRegister is LineRegister register)
        {
            string name = "Register" + (registerStyles.Count + 1).ToString(CultureInfo.InvariantCulture);
            registerStyles.Add(new XElement(OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", OdtStyles.ParagraphFamily),
                BuildParagraphProperties(ParagraphStyle.Default with
                {
                    LineHeightRule = register.Rule,
                    LineSpacing = register.LineSpacing,
                    LineHeight = register.LineHeight,
                }, inList: false),
                BuildTextProperties(register.Text, context)));
            properties.Add(new XAttribute(OdtNamespaces.Style + "register-truth-ref-style-name", name));
        }

        // Stated twice, as LibreOffice states it: draw:fill for a reader of ODF
        // 1.2 and later, and fo:background-color - a gradient's middle colour -
        // for one that only knows the page colour.
        if (background is not null)
        {
            if (background.Image is null && background.Hatch is null && background.Start.A > 0)
                properties.SetAttributeValue(OdtNamespaces.Fo + "background-color", OdtUnits.FormatColor(background.ColorAt(0.5)));
            WriteFill(properties, background, context, gradientName);
        }

        return properties;
    }

    private const string PageGradientName = "pageGradient";

    /// <summary>
    /// A <c>draw:gradient</c> for a model fill. An axial one is written with its
    /// middle colour as the start, which is the colour LibreOffice draws along
    /// the middle of an ODF axial gradient; the reader exchanges them back.
    /// </summary>
    private static XElement BuildGradient(string name, ShapeFill fill) =>
        new(
            OdtNamespaces.Draw + "gradient",
            new XAttribute(OdtNamespaces.Draw + "name", name),
            new XAttribute(OdtNamespaces.Draw + "style", fill.Geometry != GradientGeometry.Linear ? fill.Geometry.ToString().ToLowerInvariant() : fill.Axial ? "axial" : "linear"),
            new XAttribute(OdtNamespaces.Draw + "cx", (Math.Clamp(fill.CenterX, 0, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%"),
            new XAttribute(OdtNamespaces.Draw + "cy", (Math.Clamp(fill.CenterY, 0, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%"),
            new XAttribute(OdtNamespaces.Draw + "border", (Math.Clamp(fill.Border, 0, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%"),
            new XAttribute(OdtNamespaces.Draw + "start-color", OdtUnits.FormatColor(fill.Axial ? fill.End : fill.Start)),
            new XAttribute(OdtNamespaces.Draw + "end-color", OdtUnits.FormatColor(fill.Axial ? fill.Start : fill.End)),
            // Converted rather than written straight, and with the unit
            // ODF 1.3 asks for. The model measures a gradient along the
            // page and ODF measures it down the page, so the two are a
            // quarter turn apart; writing the model's number under ODF's
            // name would turn every gradient this codec round-trips.
            new XAttribute(
                OdtNamespaces.Draw + "angle",
                OdtUnits.FormatAngle(OdtGradientAngle.ToOdf(fill.AngleDegrees))));

    private static void WriteFill(XElement properties, ShapeFill fill, OdtWriteContext context, string? gradientName = null)
    {
        if (fill.IsGradient && fill.Start.A != fill.End.A)
            context.AddDiagnosticOnce("odt.fill.opacity", "Different gradient endpoint opacities were written using the start opacity for both endpoints.");
        properties.SetAttributeValue(OdtNamespaces.Draw + "background-size", fill.ContentOnly ? "border" : "full");
        byte alpha = fill.Image is not null ? (byte)255 : fill.Hatch is HatchFill pattern && fill.Start.A == 0 ? pattern.Color.A : fill.Start.A;
        properties.SetAttributeValue(OdtNamespaces.Draw + "opacity", (alpha / 255d * 100).ToString(CultureInfo.InvariantCulture) + "%");
        if (fill.Image is ImageFill image)
        {
            // A pattern image uses the same admission and byte-transfer gate as a picture.
            if (!DocumentResourceGate.TryTakeEncodedBytes(image.Picture, context.Resources, DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data, out string? type, out string? denial))
            {
                context.AddDiagnosticOnce("odt.image.omitted", "A bitmap fill was not written because " + denial + ".");
                properties.SetAttributeValue(OdtNamespaces.Draw + "fill", "none");
                return;
            }
            OdtPicturePart part = context.GetPicturePart(image.Picture, data, type!);
            string name = "pattern" + (context.PatternDefinitions.Count + 1).ToString(CultureInfo.InvariantCulture);
            context.PatternDefinitions.Add(new XElement(OdtNamespaces.Draw + "fill-image", new XAttribute(OdtNamespaces.Draw + "name", name),
                new XAttribute(OdtNamespaces.XLink + "href", part.PartPath), new XAttribute(OdtNamespaces.XLink + "type", "simple")));
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill", "bitmap");
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-image-name", name);
            properties.SetAttributeValue(OdtNamespaces.Style + "repeat", image.Repeat switch { ImageFillRepeat.Stretch => "stretch", ImageFillRepeat.Single => "no-repeat", _ => "repeat" });
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-image-width", OdtUnits.FormatPoints(Math.Max(0, image.Width)));
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-image-height", OdtUnits.FormatPoints(Math.Max(0, image.Height)));
            string horizontal = image.AlignX < 0.25 ? "left" : image.AlignX > 0.75 ? "right" : "center";
            string vertical = image.AlignY < 0.25 ? "top" : image.AlignY > 0.75 ? "bottom" : "center";
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-image-ref-point", vertical == "center" ? horizontal : horizontal == "center" ? vertical : vertical + "-" + horizontal);
            return;
        }
        if (fill.Hatch is HatchFill hatch)
        {
            string name = "pattern" + (context.PatternDefinitions.Count + 1).ToString(CultureInfo.InvariantCulture);
            context.PatternDefinitions.Add(new XElement(OdtNamespaces.Draw + "hatch", new XAttribute(OdtNamespaces.Draw + "name", name),
                new XAttribute(OdtNamespaces.Draw + "style", hatch.Directions switch { 2 => "double", 3 => "triple", _ => "single" }),
                new XAttribute(OdtNamespaces.Draw + "color", OdtUnits.FormatColor(hatch.Color)),
                new XAttribute(OdtNamespaces.Draw + "distance", OdtUnits.FormatExactPoints(hatch.Distance)),
                new XAttribute(OdtNamespaces.Draw + "rotation", OdtUnits.FormatAngle(-hatch.AngleDegrees))));
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill", "hatch");
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-hatch-name", name);
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-hatch-solid", !fill.Start.IsEmpty && fill.Start.A > 0 ? "true" : "false");
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-color", OdtUnits.FormatColor(fill.Start));
            return;
        }
        properties.SetAttributeValue(OdtNamespaces.Draw + "fill", fill.IsGradient ? "gradient" : fill.Start.IsEmpty ? "none" : "solid");
        if (fill.IsGradient)
        {
            if (gradientName is null)
            {
                gradientName = "gradient" + (context.Gradients.Count + 1).ToString(CultureInfo.InvariantCulture);
                context.AddGradient(BuildGradient(gradientName, fill));
            }
            properties.SetAttributeValue(OdtNamespaces.Draw + "fill-gradient-name", gradientName);
        }
        else properties.SetAttributeValue(OdtNamespaces.Draw + "fill-color", OdtUnits.FormatColor(fill.Start));
    }

    /// <summary>
    /// The paragraph family's <c>style:default-style</c> with the font and size of
    /// text that states none, or null where an ODT falls back to them anyway.
    /// </summary>
    private static XElement? BuildDefaultStyle(OdtWriteContext context)
    {
        // Writer's own, where a document states none (OdtReader.ReadStyleDefaults).
        const string WriterFamily = "Liberation Serif";
        DocumentStyleDefaults defaults = context.StyleDefaults;
        string familyName = defaults.FontFamily is null ? string.Empty : XmlText(defaults.FontFamily, context);
        bool family = !string.IsNullOrWhiteSpace(familyName) && familyName != WriterFamily;
        bool size = Math.Abs(defaults.FontSizePoints - DocumentStyleDefaults.FallbackFontSizePoints) > 0.001f;
        if (!family && !size)
            return null;

        return new XElement(
            OdtNamespaces.Style + "default-style",
            new XAttribute(OdtNamespaces.Style + "family", "paragraph"),
            new XElement(
                OdtNamespaces.Style + "text-properties",
                family ? new XAttribute(OdtNamespaces.Fo + "font-family", QuoteFontFamily(familyName)) : null,
                size ? new XAttribute(OdtNamespaces.Fo + "font-size", OdtUnits.FormatPoints(defaults.FontSizePoints)) : null));
    }

    private static XDocument BuildStyles(
        NoteNumbering noteNumbering,
        OdtWriteContext context)
    {
        // Built before the tree, not inside it. BuildRunningParts registers the
        // automatic styles its paragraphs use, and the automatic-styles element
        // below is constructed first - so left lazy, it would be written before
        // those styles existed and the header would name styles this part does
        // not define.
        //
        // A shape's paint is in a graphic style and its gradient in a name beyond
        // that, and those go to content.xml. Only the ones a running part
        // registered are copied here, so a header's stripe resolves in the part
        // that carries it rather than arriving unpainted - which, since an
        // unpainted shape holding no text is not read as a shape at all, dropped
        // it outright.
        int shapesBefore = context.ShapeStyles.Count;
        int gradientsBefore = context.Gradients.Count;
        List<XElement> pageLayouts = [];
        List<XElement> masterPages = [];
        List<XElement> pagePaints = [];
        List<XElement> pageGradients = [];
        List<XElement> registerStyles = [];

        // Writer sets endnotes in the Endnote page style, whose page need not be
        // the body's: a landscape A6 body can carry its endnotes on a page a few
        // hundredths of an inch shorter. Pointing that master at the body's
        // layout re-sized every endnote page on a re-save.
        MasterPage opening = context.MasterPages[0];
        MasterPage? endnotes = null;
        string? sharedEndnoteLayout = null;
        if (noteNumbering.EndnotesStartOnNewPage)
        {
            bool ownPage = noteNumbering.EndnotePage is { IsUsable: true } endnotePage && endnotePage != opening.Page;
            endnotes = new MasterPage(EndnoteMasterPage, EndnotePageLayout,
                ownPage ? noteNumbering.EndnotePage : opening.Page, noteNumbering.EndnoteRunningContent ?? RunningContent.Empty, null, null);
            if (!ownPage && endnotes.Running.IsEmpty)
                sharedEndnoteLayout = opening.Layout;
        }

        foreach (MasterPage master in endnotes is null ? context.MasterPages : context.MasterPages.Append(endnotes))
        {
            List<XElement> parts = [.. BuildRunningParts(master.Running, context)];
            string suffix = ReferenceEquals(master, opening) ? string.Empty : master.Layout;
            string? layout = ReferenceEquals(master, endnotes) ? sharedEndnoteLayout : null;
            if (layout is null)
            {
                layout = master.Layout;
                XElement properties = BuildPageLayoutProperties(master.Page, master.Background, context, PageGradientName + suffix, registerStyles);
                if (master.Background is { IsGradient: true } gradient)
                    pageGradients.Add(BuildGradient(PageGradientName + suffix, gradient));
                if (master.Background is not null)
                {
                    pagePaints.Add(new XElement(OdtNamespaces.Style + "style",
                        new XAttribute(OdtNamespaces.Style + "name", "pagePaint" + suffix), new XAttribute(OdtNamespaces.Style + "family", "drawing-page"),
                        new XElement(OdtNamespaces.Style + "drawing-page-properties", properties.Attributes().Where(attribute =>
                            attribute.Name.Namespace == OdtNamespaces.Draw || attribute.Name == OdtNamespaces.Style + "repeat"))));
                }
                pageLayouts.Add(new XElement(
                    OdtNamespaces.Style + "page-layout",
                    new XAttribute(OdtNamespaces.Style + "name", layout),
                    master.Usage is null ? null : new XAttribute(OdtNamespaces.Style + "page-usage", master.Usage),
                    properties,
                    BuildBandStyle(master.Page, parts, properties, isHeader: true),
                    BuildBandStyle(master.Page, parts, properties, isHeader: false)));
            }

            masterPages.Add(new XElement(
                OdtNamespaces.Style + "master-page",
                new XAttribute(OdtNamespaces.Style + "name", master.Name),
                new XAttribute(OdtNamespaces.Style + "page-layout-name", layout),
                master.Next is null ? null : new XAttribute(OdtNamespaces.Style + "next-style-name", master.Next.Name),
                master.Background is null ? null : new XAttribute(OdtNamespaces.Draw + "style-name", "pagePaint" + suffix),
                parts));
        }

        ContinueLists([], masterPages, context);

        var runningStyles = new List<XElement>();
        for (int i = shapesBefore; i < context.ShapeStyles.Count; i++)
            runningStyles.Add(context.ShapeStyles[i]);
        for (int i = gradientsBefore; i < context.Gradients.Count; i++)
            runningStyles.Add(context.Gradients[i]);
        bool hasRunningTables = masterPages.Any(part => part.Descendants(OdtNamespaces.Table + "table").Any());
        bool hasRunningLists = masterPages.Any(part => part.Descendants(OdtNamespaces.Text + "list").Any());
        bool hasRunningDraw = masterPages.Any(part => part.Descendants().Any(element => element.Name.Namespace == OdtNamespaces.Draw));
        bool hasRunningInlineFrame = masterPages.Any(part =>
            part.Descendants(OdtNamespaces.Draw + "frame")
                .Any(frame => (string?)frame.Attribute(OdtNamespaces.Draw + "style-name") == "fr1"));
        bool hasBackground = context.MasterPages.Any(master => master.Background is not null);

        var root = new XElement(
            OdtNamespaces.Office + "document-styles",
            new XAttribute(XNamespace.Xmlns + "office", OdtNamespaces.Office.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "style", OdtNamespaces.Style.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "text", OdtNamespaces.Text.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "fo", OdtNamespaces.Fo.NamespaceName),
            new XAttribute(OdtNamespaces.Office + "version", OdtNamespaces.WrittenVersion),
            hasBackground || hasRunningDraw ? new XAttribute(XNamespace.Xmlns + "draw", OdtNamespaces.Draw.NamespaceName) : null,
            hasRunningDraw ? new XAttribute(XNamespace.Xmlns + "svg", OdtNamespaces.Svg.NamespaceName) : null,
            hasRunningDraw ? new XAttribute(XNamespace.Xmlns + "xlink", OdtNamespaces.XLink.NamespaceName) : null,
            hasRunningTables ? new XAttribute(XNamespace.Xmlns + "table", OdtNamespaces.Table.NamespaceName) : null,
            new XElement(
                OdtNamespaces.Office + "styles",
                new XElement(
                    OdtNamespaces.Style + "style",
                    new XAttribute(OdtNamespaces.Style + "name", "Standard"),
                    new XAttribute(OdtNamespaces.Style + "family", "paragraph"),
                    new XAttribute(OdtNamespaces.Style + "class", "text")),
                BuildDefaultStyle(context),
                context.HasTextFrames
                    ? new XElement(OdtNamespaces.Style + "style",
                        new XAttribute(OdtNamespaces.Style + "name", OdtWriteContext.TextFrameStyle),
                        new XAttribute(OdtNamespaces.Style + "family", "graphic"))
                    : null,
                pageGradients,
                context.NamedParagraphStyleElements,
                registerStyles,
                context.Outline is ListDefinition outline ? BuildOutlineStyle(outline, context) : null,
                context.PatternDefinitions,
                BuildNotesConfigurations(noteNumbering, context)),
            new XElement(
                OdtNamespaces.Office + "automatic-styles",
                pagePaints,
                pageLayouts,
                // A header lives in this part, and a style reference only resolves
                // within the part that carries it. Without these the footer's
                // paragraphs name styles that exist in content.xml alone, and a
                // reader - ours included - reports them undefined and falls back to
                // the defaults, losing the alignment and font the footer asked for.
                context.AutomaticStyles,
                hasRunningTables ? context.TableStyles : null,
                hasRunningLists ? BuildListStyles(context) : null,
                hasRunningInlineFrame ? BuildFrameStyle() : null,
                runningStyles),
            new XElement(
                OdtNamespaces.Office + "master-styles",
                masterPages));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    /// <summary>
    /// The metadata part. It names the generator and nothing else: a creation
    /// date would make two writes of the same document differ, and any other
    /// field would be information this codec was never given.
    /// </summary>
    private static XDocument BuildMeta(DocumentMetadata metadata, OdtWriteContext context)
    {
        XElement meta = OdtMetadata.Build(metadata, out bool droppedControlCharacters);
        if (droppedControlCharacters)
            context.AddDiagnosticOnce("odt.text.control", "A control character that XML cannot represent was dropped.");

        return new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                OdtNamespaces.Office + "document-meta",
                new XAttribute(XNamespace.Xmlns + "office", OdtNamespaces.Office.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "meta", OdtNamespaces.Meta.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "dc", OdtNamespaces.DublinCore.NamespaceName),
                new XAttribute(OdtNamespaces.Office + "version", OdtNamespaces.WrittenVersion),
                meta));
    }

    private static XDocument BuildManifest(OdtWriteContext context)
    {
        var root = new XElement(
            OdtNamespaces.Manifest + "manifest",
            new XAttribute(XNamespace.Xmlns + "manifest", OdtNamespaces.Manifest.NamespaceName),
            new XAttribute(OdtNamespaces.Manifest + "version", OdtNamespaces.WrittenVersion),
            ManifestEntry("/", OdtNamespaces.PackageMediaType, OdtNamespaces.WrittenVersion),
            ManifestEntry(OdtNamespaces.ContentPart, "text/xml"),
            ManifestEntry(OdtNamespaces.StylesPart, "text/xml"),
            ManifestEntry(OdtNamespaces.MetaPart, "text/xml"),
            context.HasSettings ? ManifestEntry(OdtNamespaces.SettingsPart, "text/xml") : null);

        foreach (OdtPicturePart picture in context.Pictures)
            root.Add(ManifestEntry(picture.PartPath, picture.ContentType));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    private static XElement ManifestEntry(string path, string mediaType, string? version = null)
    {
        var entry = new XElement(
            OdtNamespaces.Manifest + "file-entry",
            new XAttribute(OdtNamespaces.Manifest + "full-path", path),
            new XAttribute(OdtNamespaces.Manifest + "media-type", mediaType));
        if (version is not null)
            entry.Add(new XAttribute(OdtNamespaces.Manifest + "version", version));

        return entry;
    }

    private static void AddXmlEntry(ZipArchive archive, string path, XDocument document) =>
        Broiler.Documents.Packaging.DocumentPackage.WriteXmlEntry(archive, path, document, CompressionLevel.Fastest);

    private static void AddDeflatedEntry(ZipArchive archive, string path, ReadOnlySpan<byte> data) =>
        Broiler.Documents.Packaging.DocumentPackage.WriteBinaryEntry(archive, path, data, CompressionLevel.Fastest);

    private static void AddStoredEntry(ZipArchive archive, string path, ReadOnlySpan<byte> data) =>
        Broiler.Documents.Packaging.DocumentPackage.WriteStoredEntry(archive, path, data);

    /// <summary>
    /// What the space rules need to know while a paragraph is being written: its
    /// full text, so the end can be recognized, and whether anything has been
    /// written into it yet.
    /// </summary>
    private sealed class ParagraphState(string text)
    {
        public string Text { get; } = text;

        public bool HasContent { get; set; }
    }

    private sealed class OdtWriteContext(DocumentConversionContext resources)
    {
        public DocumentStyleDefaults StyleDefaults { get; init; } = DocumentStyleDefaults.Default;

        /// <summary>The deleted stretches holding tables, by the body paragraph each starts at.</summary>
        public Dictionary<int, DeletedStretch> DeletedStretches { get; } = [];

        /// <summary>The tables of the body being written, whose paragraph indexes <see cref="DeletedStretches"/> uses.</summary>
        public IReadOnlyList<DocumentTable>? BodyTables { get; set; }

        /// <summary>The deleted paragraphs the next deleted one starts a page after.</summary>
        public HashSet<RichTextParagraph> BreaksAfter { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Writer's own style for text frames.</summary>
        public const string TextFrameStyle = "Frame";

        /// <summary>Whether a style written derives from <see cref="TextFrameStyle"/>.</summary>
        public bool HasTextFrames { get; private set; }

        public int SoftPageNumber { get; set; } = 1;
        public int WrittenSoftHints { get; set; }
        public System.Threading.CancellationToken CancellationToken { get; init; }
        private readonly Dictionary<string, string> _paragraphStyleNames = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _textStyleNames = new(StringComparer.Ordinal);
        private readonly List<XElement> _automaticStyles = [];
        private readonly Dictionary<InlineImage, OdtPicturePart> _pictures =
            new(ReferenceEqualityComparer.Instance);
        private readonly List<OdtPicturePart> _pictureOrder = [];
        private readonly List<ListKind> _listKinds = [];
        private readonly List<DocumentDiagnostic> _diagnostics = [];
        private readonly HashSet<string> _diagnosticOnce = new(StringComparer.Ordinal);
        private readonly List<XElement> _shapeStyles = [];
        private readonly List<XElement> _tableStyles = [];
        private readonly Dictionary<string, string> _columnStyleNames = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _rowStyleNames = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _sectionStyleNames = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _cellStyleNames = new(StringComparer.Ordinal);
        private int _tableCount;
        private int _listCount;
        private readonly List<XElement> _gradients = [];

        /// <summary>Labels the notes as they are written, in the order they are cited.</summary>
        public NoteNumberer Notes { get; init; } = new();

        /// <summary>How many notes have been written, which their ids count.</summary>
        public int NoteCount { get; set; }

        /// <summary>True while a note's own paragraphs are being written.</summary>
        public bool InNote { get; set; }

        /// <summary>
        /// The style a note's paragraph at the defaults names, or null outside a
        /// note. Elsewhere naming no style says "default", but a note's paragraph
        /// that names none is in Writer's Footnote or Endnote style, 10 pt with
        /// a hanging indent, so it has to name <c>Standard</c> to stay plain.
        /// </summary>
        public string? NoteDefaultStyleName => InNote ? "Standard" : null;

        /// <summary>True while a header's or footer's paragraphs are written, into <c>styles.xml</c>.</summary>
        public bool InRunning { get; set; }

        /// <summary>True while the paragraph the text goes on in after a deleted stretch is written.</summary>
        public bool AfterStretch { get; set; }

        /// <summary>True when the package carries a settings part.</summary>
        public bool HasSettings { get; set; }

        private readonly List<XElement> _regions = [];

        /// <summary>
        /// The paragraph styles of the paragraphs a deleted break joined, by the
        /// joined paragraph (see <see cref="RecordJoinedParts"/>).
        /// </summary>
        public Dictionary<RichTextParagraph, ParagraphStyle[]> JoinedParts { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// How the paragraphs of <see cref="JoinedParts"/> were counted, in the same
        /// order, and the items whose text is all deleted.
        /// </summary>
        public Dictionary<RichTextParagraph, JoinedItem[]> JoinedItems { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The <c>text:changed-region</c> of every change written so far.</summary>
        public IReadOnlyList<XElement> Regions => _regions;

        /// <summary>
        /// Lists a change's region and returns its id: who made it and when, and
        /// for a deletion the paragraphs it deleted. ODF has no form for a move,
        /// so each side is written as the insertion or deletion it is.
        /// </summary>
        public string AddRegion(TextRevision revision, IEnumerable<XElement> deleted)
        {
            string id = "ct" + (_regions.Count + 1).ToString(CultureInfo.InvariantCulture);
            var info = new XElement(OdtNamespaces.Office + "change-info");
            if (revision.Author is string author)
                info.Add(new XElement(OdtNamespaces.DublinCore + "creator", XmlText(author, this)));
            // With the fraction of a second it has, which LibreOffice writes to
            // the nanosecond: cut to the second, the change read back as made
            // at another time than the one it was.
            if (revision.Date is DateTimeOffset date)
            {
                info.Add(new XElement(
                    OdtNamespaces.DublinCore + "date",
                    date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)));
            }

            string kind = revision.Kind switch
            {
                RevisionKind.Deletion => "deletion",
                RevisionKind.Format => "format-change",
                _ => "insertion",
            };
            _regions.Add(new XElement(
                OdtNamespaces.Text + "changed-region",
                new XAttribute(OdtNamespaces.Xml + "id", id),
                new XAttribute(OdtNamespaces.Text + "id", id),
                new XElement(OdtNamespaces.Text + kind, info, deleted)));
            return id;
        }

        /// <summary>
        /// What the caller's policy decided about this document's resources. A
        /// picture is not written unless this says it may be.
        /// </summary>
        public DocumentConversionContext Resources { get; } = resources;

        /// <summary>The graphic styles the document's shapes are painted by.</summary>
        public IReadOnlyList<XElement> ShapeStyles => _shapeStyles;

        /// <summary>The named gradients those graphic styles refer to.</summary>
        public IReadOnlyList<XElement> Gradients => _gradients;
        public List<XElement> PatternDefinitions { get; } = [];
        public void AddGradient(XElement gradient) => _gradients.Add(gradient);

        /// <summary>
        /// The graphic style for one shape, created on first use. ODF puts the
        /// paint in a named style rather than on the drawing, and a gradient in a
        /// name beyond that, so a shape needs one or two declarations behind it.
        /// </summary>
        /// <remarks>
        /// <c>style:run-through</c> is stated either way rather than left off the
        /// shapes that sit behind the text. The reader treats an absent one as
        /// behind, which is not what ODF says, so writing it is what keeps a round
        /// trip from resting on that reading - and what tells a consumer which
        /// side of the text the shape was authored on.
        /// </remarks>
        public string GetTableFrameStyleName(TablePosition pos)
        {
            string name = "gr" + (_shapeStyles.Count + 1).ToString(CultureInfo.InvariantCulture);
            var properties = new XElement(
                OdtNamespaces.Style + "graphic-properties",
                new XAttribute(OdtNamespaces.Style + "run-through", pos.BehindText ? "background" : "foreground"),
                new XAttribute(OdtNamespaces.Style + "wrap", pos.AllowOverlap ? "parallel" : "none"));

            string hRel = pos.HorizontalAnchor switch
            {
                TableAnchor.Page => "page",
                TableAnchor.Margin => "page-content",
                _ => "paragraph"
            };
            string vRel = pos.VerticalAnchor switch
            {
                TableAnchor.Page => "page",
                TableAnchor.Margin => "page-content",
                _ => "paragraph"
            };

            string hPos = pos.HorizontalAlignment switch
            {
                TableAlignment.Start => "left",
                TableAlignment.Center => "center",
                TableAlignment.End => "right",
                TableAlignment.Inside => "inside",
                TableAlignment.Outside => "outside",
                _ => "from-left"
            };
            string vPos = pos.VerticalAlignment switch
            {
                TableAlignment.Start => "top",
                TableAlignment.Center => "middle",
                TableAlignment.End => "bottom",
                TableAlignment.Inside => "inside",
                TableAlignment.Outside => "outside",
                _ => "from-top"
            };

            properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-pos", hPos));
            properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-rel", hRel));
            properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-pos", vPos));
            properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-rel", vRel));

            if (pos.LeftFromText > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-left", OdtUnits.FormatPoints(pos.LeftFromText)));
            if (pos.RightFromText > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-right", OdtUnits.FormatPoints(pos.RightFromText)));
            if (pos.TopFromText > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-top", OdtUnits.FormatPoints(pos.TopFromText)));
            if (pos.BottomFromText > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-bottom", OdtUnits.FormatPoints(pos.BottomFromText)));

            _shapeStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "graphic"),
                properties));

            return name;
        }

        public string GetInlineImageStyleName(InlineImage image)
        {
            if (!image.Presentation.HasColorAdjustments)
                return "fr1";
            XElement style = BuildFrameStyle();
            XElement properties = style.Element(OdtNamespaces.Style + "graphic-properties")!;
            AddImageAdjustments(properties, image.Presentation);

            string name = "gr" + (_shapeStyles.Count + 1).ToString(CultureInfo.InvariantCulture);
            style.SetAttributeValue(OdtNamespaces.Style + "name", name);
            _shapeStyles.Add(style);
            return name;
        }

        private static void AddImageAdjustments(XElement properties, ImagePresentation presentation)
        {
            Write("luminance", presentation.Brightness);
            Write("contrast", presentation.Contrast);
            Write("red", presentation.RedAdjustment);
            Write("green", presentation.GreenAdjustment);
            Write("blue", presentation.BlueAdjustment);

            void Write(string name, double value)
            {
                if (value != 0 && double.IsFinite(value))
                    properties.Add(new XAttribute(OdtNamespaces.Draw + name,
                        (Math.Clamp(value, -1, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%"));
            }
        }

        public string GetShapeStyleName(DocumentShape shape)
        {
            string name = "gr" + (_shapeStyles.Count + 1).ToString(CultureInfo.InvariantCulture);
            var properties = new XElement(
                OdtNamespaces.Style + "graphic-properties",
                new XAttribute(
                    OdtNamespaces.Style + "run-through",
                    shape.BehindText ? "background" : "foreground"),
                // ODF's names read backwards: run-through is text through the
                // shape, and none is no text beside it at all.
                new XAttribute(OdtNamespaces.Style + "wrap", shape.Wrap switch
                {
                    ShapeWrap.TopAndBottom => "none",
                    ShapeWrap.Square => shape.WrapSide switch
                    {
                        WrapSide.Left => "left",
                        WrapSide.Right => "right",
                        _ => "parallel",
                    },
                    _ => "run-through",
                }));

            TableCellPadding margins = shape.WrapMargins ??
                (shape.Wrap == ShapeWrap.None ? default : new TableCellPadding(shape.WrapDistance, 0, shape.WrapDistance, 0));
            foreach ((string side, double margin) in new[]
                { ("left", margins.Left), ("top", margins.Top), ("right", margins.Right), ("bottom", margins.Bottom) })
            {
                if (margin > 0)
                    properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-" + side, OdtUnits.FormatPoints(margin)));
            }

            if (!shape.Printable)
                properties.Add(new XAttribute(OdtNamespaces.Style + "print-content", "false"));
            if (shape.Image is { } image)
                AddImageAdjustments(properties, image.Presentation);

            if (shape.IsPageAnchored)
            {
                properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-pos", "from-left"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-rel", "page-content"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-pos", "from-top"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-rel", "page"));
            }
            else if (shape.OffsetFromPage || InRunning)
            {
                // Still the paragraph's frame, and still across from its column,
                // but down from the top of the page the paragraph is on.
                properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-pos", "from-left"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "horizontal-rel", "paragraph"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-pos", "from-top"));
                properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-rel", "page"));
            }

            if (shape.OffsetXFromCell)
            {
                properties.SetAttributeValue(OdtNamespaces.Style + "horizontal-pos", shape.CellHorizontalAlignment switch
                {
                    TextAlignment.Left => "left",
                    TextAlignment.Center => "center",
                    TextAlignment.Right => "right",
                    _ => "from-left",
                });
                properties.SetAttributeValue(OdtNamespaces.Style + "horizontal-rel", "paragraph");
            }

            if (shape.Fill is ShapeFill fill)
                WriteFill(properties, fill, this);
            else
            {
                properties.Add(new XAttribute(OdtNamespaces.Draw + "fill", "none"));
            }

            if (shape.Outline.IsEmpty)
            {
                properties.Add(new XAttribute(OdtNamespaces.Draw + "stroke", "none"));
                if (shape.IsTextFrame)
                    properties.Add(new XAttribute(OdtNamespaces.Fo + "border", "none"));
            }
            else
            {
                properties.Add(new XAttribute(OdtNamespaces.Draw + "stroke", "solid"));
                properties.Add(new XAttribute(
                    OdtNamespaces.Svg + "stroke-color",
                    OdtUnits.FormatColor(shape.Outline)));
                properties.Add(new XAttribute(OdtNamespaces.Svg + "stroke-width", OdtUnits.FormatPoints(shape.OutlineWidth)));
                if (shape.HasText || shape.Image is not null)
                    properties.Add(new XAttribute(OdtNamespaces.Fo + "border", OdtUnits.FormatPoints(shape.OutlineWidth) + " solid " + OdtUnits.FormatColor(shape.Outline)));
            }

            properties.Add(
                new XAttribute(OdtNamespaces.Draw + "auto-grow-width", shape.GrowsWidthToText ? "true" : "false"),
                new XAttribute(OdtNamespaces.Draw + "auto-grow-height", shape.GrowsToText ? "true" : "false"),
                new XAttribute(OdtNamespaces.Fo + "wrap-option", shape.GrowsWidthToText ? "no-wrap" : "wrap"),
                new XAttribute(OdtNamespaces.Draw + "textarea-vertical-align", shape.TextVerticalAlignment switch { CellVerticalAlignment.Center => "middle", CellVerticalAlignment.Bottom => "bottom", _ => "top" }),
                new XAttribute(OdtNamespaces.Fo + "padding-left", OdtUnits.FormatPoints(shape.TextPadding.Left)),
                new XAttribute(OdtNamespaces.Fo + "padding-top", OdtUnits.FormatPoints(shape.TextPadding.Top)),
                new XAttribute(OdtNamespaces.Fo + "padding-right", OdtUnits.FormatPoints(shape.TextPadding.Right)),
                new XAttribute(OdtNamespaces.Fo + "padding-bottom", OdtUnits.FormatPoints(shape.TextPadding.Bottom)));
            _shapeStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "graphic"),
                // Without a parent it is a drawing object to Writer, not a
                // text frame of the text's own.
                shape.IsTextFrame ? new XAttribute(OdtNamespaces.Style + "parent-style-name", TextFrameStyle) : null,
                properties));
            HasTextFrames |= shape.IsTextFrame;
            return name;
        }

        /// <summary>The page styles to write, in the order they were first needed; the first is the document's.</summary>
        public List<MasterPage> MasterPages { get; } = [];

        /// <summary>The paragraphs that start a page style, and the style each one starts.</summary>
        public Dictionary<RichTextParagraph, PageStart> PageStarts { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The tables that start a page style, and the style each one starts.</summary>
        public Dictionary<DocumentTable, PageStart> PageStartTables { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The styles a table's columns and cells are written with.</summary>
        public IReadOnlyList<XElement> TableStyles => _tableStyles;

        /// <summary>
        /// The section style for one set of columns, created on first use and
        /// kept with the table styles in the automatic styles.
        /// </summary>
        public string GetSectionStyleName(DocumentSection section, PageGeometry? docPage, IEnumerable<XElement> noteConfigurations)
        {
            double extraLeft = Math.Max(0, section.LeftIndent) +
                ((section.Page is not null && docPage is not null && section.Page.MarginLeft > docPage.MarginLeft + 0.01)
                    ? section.Page.MarginLeft - docPage.MarginLeft : 0);
            double extraRight = Math.Max(0, section.RightIndent) +
                ((section.Page is not null && docPage is not null && section.Page.MarginRight > docPage.MarginRight + 0.01)
                    ? section.Page.MarginRight - docPage.MarginRight : 0);

            XElement[] notes = [.. noteConfigurations];
            string key = string.Concat(notes.Select(note => note.ToString(SaveOptions.DisableFormatting))) + "|" +
                         section.ColumnCount.ToString(CultureInfo.InvariantCulture) + "|" +
                         OdtUnits.FormatPoints(section.ColumnGap) + "|" +
                         section.Background + "|" +
                         OdtUnits.FormatPoints(extraLeft) + "|" +
                         OdtUnits.FormatPoints(extraRight) + "|" +
                         section.DontBalanceColumns;

            if (_sectionStyleNames.TryGetValue(key, out string? existing))
                return existing;

            string name = "Sect" + (_sectionStyleNames.Count + 1).ToString(CultureInfo.InvariantCulture);
            var properties = new XElement(OdtNamespaces.Style + "section-properties");

            if (!section.Background.IsEmpty && section.Background.A > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "background-color", OdtUnits.FormatColor(section.Background)));

            if (extraLeft > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-left", OdtUnits.FormatPoints(extraLeft)));

            if (extraRight > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-right", OdtUnits.FormatPoints(extraRight)));

            if (section.DontBalanceColumns)
                properties.Add(new XAttribute(OdtNamespaces.Text + "dont-balance-text-columns", "true"));

            if (section.ColumnCount > 1)
            {
                properties.Add(new XElement(
                    OdtNamespaces.Style + "columns",
                    new XAttribute(OdtNamespaces.Fo + "column-count", section.ColumnCount.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute(OdtNamespaces.Fo + "column-gap", OdtUnits.FormatPoints(section.ColumnGap))));
            }

            properties.Add(notes);
            _tableStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "section"),
                properties));

            _sectionStyleNames[key] = name;
            return name;
        }

        public string GetSectionStyleName(int count, double gap, BColor background) =>
            GetSectionStyleName(new DocumentSection(0, 1, count, gap, background: background), null, []);

        private readonly Dictionary<string, string> _tableStyleNames = new(StringComparer.Ordinal);

        public string? GetTableStyleName(DocumentTable table, PageStart? pageStart = null)
        {
            var properties = new XElement(OdtNamespaces.Style + "table-properties");
            if (table.PageBreakBefore || table.ColumnBreakBefore)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "break-before", table.PageBreakBefore ? "page" : "column"));
            if (table.KeepWithNext)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-with-next", "always"));
            if (table.KeepTogether)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-together", "always"));
            double fixedWidth = table.PreferredWidth ??
                (table.Alignment != TableAlignment.Start || table.LeftIndent != 0 || table.WidthPercent is > 0 ? table.TotalWidth : 0);
            if (fixedWidth > 0)
                properties.Add(new XAttribute(OdtNamespaces.Style + "width", OdtUnits.FormatPoints(fixedWidth)));
            if (table.WidthPercent is > 0)
                properties.Add(new XAttribute(OdtNamespaces.Style + "rel-width", table.WidthPercent.Value.ToString("0.####", CultureInfo.InvariantCulture) + "%"));
            if (table.Alignment != TableAlignment.Start || table.PreferredWidth is > 0 || table.WidthPercent is > 0 || table.LeftIndent != 0)
                properties.Add(new XAttribute(OdtNamespaces.Table + "align", table.Alignment switch
                {
                    TableAlignment.Center => "center",
                    TableAlignment.End or TableAlignment.Outside => "right",
                    _ => "left",
                }));
            if (table.LeftIndent != 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-left", OdtUnits.FormatPoints(table.LeftIndent)));
            if (table.SpacingBefore > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-top", OdtUnits.FormatPoints(table.SpacingBefore)));
            if (table.SpacingAfter > 0)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "margin-bottom", OdtUnits.FormatPoints(table.SpacingAfter)));
            pageStart?.Describe(properties);
            if (!properties.HasAttributes && pageStart is null)
                return null;
            string key = pageStart?.MasterPage + "|" + properties.ToString(SaveOptions.DisableFormatting);
            if (_tableStyleNames.TryGetValue(key, out string? existing))
                return existing;
            string name = "ta" + (_tableStyleNames.Count + 1).ToString(CultureInfo.InvariantCulture);
            _tableStyles.Add(new XElement(OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "table"),
                pageStart is null ? null : new XAttribute(OdtNamespaces.Style + "master-page-name", pageStart.MasterPage),
                properties));
            _tableStyleNames[key] = name;
            return name;
        }

        /// <summary>A name per table, which ODF requires and uses as its identity.</summary>
        public string NextTableName() =>
            "Table" + (++_tableCount).ToString(CultureInfo.InvariantCulture);

        /// <summary>An id for a list that a later one carries on.</summary>
        public string NextListId() =>
            "list" + (++_listCount).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The column style for one width, created on first use. ODF puts a
        /// column's width in a named style rather than on the column.
        /// </summary>
        public string GetColumnStyleName(double width)
        {
            string key = width > 0 ? OdtUnits.FormatPoints(width) : string.Empty;
            if (_columnStyleNames.TryGetValue(key, out string? existing))
                return existing;

            string name = "co" + (_columnStyleNames.Count + 1).ToString(CultureInfo.InvariantCulture);
            _tableStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "table-column"),
                new XElement(
                    OdtNamespaces.Style + "table-column-properties",
                    width > 0 ? new XAttribute(OdtNamespaces.Style + "column-width", key) : null)));

            _columnStyleNames[key] = name;
            return name;
        }

        /// <summary>
        /// The row style for one height, and for a row that must stay on one page,
        /// created on first use. As with a column, ODF puts the measurement in a
        /// named style rather than on the row.
        /// </summary>
        /// <remarks>
        /// Written as <c>style:min-row-height</c> or <c>style:row-height</c>
        /// according to the row's height rule. A row that may break says nothing,
        /// because <c>fo:keep-together</c>'s default lets it.
        /// </remarks>
        public string GetRowStyleName(double height, bool canSplit = true, bool exactHeight = false, bool keepWithNext = false)
        {
            string key = (height > 0 ? OdtUnits.FormatPoints(height) : string.Empty) + (canSplit ? string.Empty : "|keep") + (exactHeight ? "|exact" : "") + (keepWithNext ? "|keepnext" : "");
            if (_rowStyleNames.TryGetValue(key, out string? existing))
                return existing;

            var properties = new XElement(OdtNamespaces.Style + "table-row-properties");
            if (height > 0)
                properties.Add(new XAttribute(OdtNamespaces.Style + (exactHeight ? "row-height" : "min-row-height"), OdtUnits.FormatPoints(height)));
            if (!canSplit)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-together", "always"));
            if (keepWithNext)
                properties.Add(new XAttribute(OdtNamespaces.Fo + "keep-with-next", "always"));

            string name = "ro" + (_rowStyleNames.Count + 1).ToString(CultureInfo.InvariantCulture);
            _tableStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "table-row"),
                properties));

            _rowStyleNames[key] = name;
            return name;
        }

        /// <summary>
        /// The cell style for paint and effective padding, including inherited
        /// table padding, created on first use.
        /// </summary>
        public string? GetCellStyleName(TableCell cell, TableCellPadding padding)
        {
            var properties = new XElement(OdtNamespaces.Style + "table-cell-properties");
            if (!cell.Shading.IsEmpty && cell.Shading.A > 0)
            {
                properties.Add(new XAttribute(
                    OdtNamespaces.Fo + "background-color",
                    OdtUnits.FormatColor(cell.Shading)));
            }

            if (cell.VerticalAlignment != CellVerticalAlignment.Top)
                properties.Add(new XAttribute(OdtNamespaces.Style + "vertical-align",
                    cell.VerticalAlignment == CellVerticalAlignment.Center ? "middle" : "bottom"));

            properties.Add(new XAttribute(OdtNamespaces.Fo + "padding-left", OdtUnits.FormatPoints(padding.Left)),
                new XAttribute(OdtNamespaces.Fo + "padding-top", OdtUnits.FormatPoints(padding.Top)),
                new XAttribute(OdtNamespaces.Fo + "padding-right", OdtUnits.FormatPoints(padding.Right)),
                new XAttribute(OdtNamespaces.Fo + "padding-bottom", OdtUnits.FormatPoints(padding.Bottom)));

            AddBorder(properties, "border-left", cell.Borders.Left);
            AddBorder(properties, "border-top", cell.Borders.Top);
            AddBorder(properties, "border-right", cell.Borders.Right);
            AddBorder(properties, "border-bottom", cell.Borders.Bottom);

            if (!properties.HasAttributes)
                return null;

            string key = string.Join(
                "",
                properties.Attributes().Select(attribute => attribute.Name + "=" + attribute.Value));
            if (_cellStyleNames.TryGetValue(key, out string? existing))
                return existing;

            string name = "ce" + (_cellStyleNames.Count + 1).ToString(CultureInfo.InvariantCulture);
            _tableStyles.Add(new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", "table-cell"),
                properties));

            _cellStyleNames[key] = name;
            return name;
        }

        /// <summary>
        /// One border edge, as the CSS shorthand ODF states it in: a width, a
        /// style, and a colour. An edge that draws nothing is written as
        /// <c>none</c>, so a cell that turns a border off keeps it off.
        /// </summary>
        internal static void AddBorder(XElement properties, string attribute, TableBorder border)
        {
            if (!border.IsVisible)
                return;

            string styleName = border.Style switch
            {
                TableBorderStyle.Dashed => "dashed",
                TableBorderStyle.Dotted => "dotted",
                TableBorderStyle.Double => "double",
                TableBorderStyle.Groove => "groove",
                TableBorderStyle.Ridge => "ridge",
                TableBorderStyle.Inset => "inset",
                TableBorderStyle.Outset => "outset",
                _ => "solid",
            };

            properties.Add(new XAttribute(
                OdtNamespaces.Fo + attribute,
                OdtUnits.FormatExactPoints(border.Width) + " " + styleName + " " + OdtUnits.FormatColor(border.Color)));
        }

        /// <summary>The <c>style:style</c> elements to declare, in the order they were first needed.</summary>
        public IReadOnlyList<XElement> AutomaticStyles => _automaticStyles;

        /// <summary>The pictures to write, in the order they were first used.</summary>
        public IReadOnlyList<OdtPicturePart> Pictures => _pictureOrder;

        /// <summary>The list kinds the document used, so only those get a list style.</summary>
        public IReadOnlyList<ListKind> ListKinds => _listKinds;

        public IReadOnlyList<DocumentDiagnostic> Diagnostics => _diagnostics;

        /// <summary>
        /// The automatic paragraph style for these properties, created on first
        /// use. Null when there are no properties at all: a paragraph that names
        /// no style is the shortest and the most faithful way to say "default".
        /// </summary>
        private readonly Dictionary<string, (string Id, NamedParagraphStyle Definition)> _namedParagraphStyles = new(StringComparer.OrdinalIgnoreCase);
        public List<XElement> NamedParagraphStyleElements { get; } = [];
        public NamedParagraphStyle? ActiveParagraphStyle { get; set; }

        public NamedParagraphStyle? FindNamedParagraphStyle(string? name) =>
            name is not null && _namedParagraphStyles.TryGetValue(name, out var entry) ? entry.Definition : null;

        public void AddNamedParagraphStyle(NamedParagraphStyle definition)
        {
            string id = "NamedParagraph" + (_namedParagraphStyles.Count + 1).ToString(CultureInfo.InvariantCulture);
            if (!_namedParagraphStyles.TryAdd(definition.Name, (id, definition)))
                return;

            XElement paragraph = BuildParagraphProperties(definition.Paragraph, inList: false);
            NamedParagraphStyleElements.Add(new XElement(OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", id),
                new XAttribute(OdtNamespaces.Style + "display-name", definition.Name),
                new XAttribute(OdtNamespaces.Style + "family", OdtStyles.ParagraphFamily),
                definition.Paragraph.HeadingLevel is >= 1 and <= 9
                    ? new XAttribute(OdtNamespaces.Style + "default-outline-level", definition.Paragraph.HeadingLevel.Value) : null,
                paragraph, BuildTextProperties(definition.Text, this)));
        }

        /// <summary>
        /// An automatic style that adds nothing to the named one: it states a
        /// default, which marks the paragraph as formatted itself.
        /// </summary>
        public string? GetStatedParagraphStyleName(string? namedStyle) =>
            GetStyleName(
                new XElement(OdtNamespaces.Style + "paragraph-properties", new XAttribute(OdtNamespaces.Style + "justify-single-word", "false")),
                _paragraphStyleNames, "P", OdtStyles.ParagraphFamily,
                namedStyle is not null && _namedParagraphStyles.TryGetValue(namedStyle, out var entry) ? entry.Id : "Standard");

        public bool IsNamedParagraphStyle(string id) => _namedParagraphStyles.Values.Any(entry => entry.Id == id);

        public string? GetParagraphStyleName(XElement properties, string? namedStyle = null, string? masterPage = null,
            XElement? text = null)
        {
            if (namedStyle is null || !_namedParagraphStyles.TryGetValue(namedStyle, out var entry))
                return GetStyleName(properties, _paragraphStyleNames, "P", OdtStyles.ParagraphFamily, "Standard", masterPage, text);

            XElement inherited = BuildParagraphProperties(entry.Definition.Paragraph, inList: false);
            foreach (XAttribute attribute in inherited.Attributes())
            {
                if (properties.Attribute(attribute.Name) is not null)
                    continue;
                string? reset = attribute.Name.LocalName switch
                {
                    "text-align" => "start",
                    "margin-top" or "margin-bottom" or "margin-left" or "margin-right" or "text-indent" => "0pt",
                    "background-color" => "transparent",
                    "border-left" or "border-top" or "border-right" or "border-bottom" => "none",
                    "padding-left" or "padding-top" or "padding-right" or "padding-bottom" => "0pt",
                    _ => null,
                };
                if (reset is not null)
                    properties.SetAttributeValue(attribute.Name, reset);
            }
            if (inherited.Element(OdtNamespaces.Style + "tab-stops") is not null && properties.Element(OdtNamespaces.Style + "tab-stops") is null)
                properties.Add(new XElement(OdtNamespaces.Style + "tab-stops"));
            // Single spacing is written as no attribute at all, so a paragraph at
            // single spacing under a named style that states any other line
            // height has to say 100% or it reads back with the style's.
            bool inheritsLineHeight = inherited.Attribute(OdtNamespaces.Fo + "line-height") is not null ||
                inherited.Attribute(OdtNamespaces.Style + "line-height-at-least") is not null ||
                inherited.Attribute(OdtNamespaces.Style + "line-spacing") is not null;
            if ((inheritsLineHeight || entry.Definition.Paragraph.LineHeightRule != LineHeightRule.Proportional) &&
                properties.Attribute(OdtNamespaces.Fo + "line-height") is null &&
                properties.Attribute(OdtNamespaces.Style + "line-height-at-least") is null &&
                properties.Attribute(OdtNamespaces.Style + "line-spacing") is null)
                properties.SetAttributeValue(OdtNamespaces.Fo + "line-height", "100%");
            return GetStyleName(properties, _paragraphStyleNames, "P", OdtStyles.ParagraphFamily, entry.Id, masterPage, text) ?? entry.Id;
        }

        /// <summary>The automatic text style for these properties, created on first use.</summary>
        public string? GetTextStyleName(XElement properties) =>
            GetStyleName(properties, _textStyleNames, "T", OdtStyles.TextFamily, parentStyleName: null);

        private string? GetStyleName(
            XElement properties,
            Dictionary<string, string> names,
            string prefix,
            string family,
            string? parentStyleName,
            string? masterPage = null,
            XElement? text = null)
        {
            if (!properties.HasAttributes && !properties.HasElements && masterPage is null && text is null)
                return null;

            string key = (masterPage is null ? "" : masterPage + "\u0002") + (parentStyleName ?? "") + "\u0001" + string.Join(
                "",
                properties.Attributes().Select(attribute => attribute.Name + "=" + attribute.Value));
            if (properties.HasElements)
                key += "\u0001" + string.Concat(properties.Elements().Select(element => element.ToString(SaveOptions.DisableFormatting)));
            if (text is not null)
                key += "\u0003" + text.ToString(SaveOptions.DisableFormatting);
            if (names.TryGetValue(key, out string? existing))
                return existing;

            string name = prefix + (names.Count + 1).ToString(CultureInfo.InvariantCulture);
            names[key] = name;

            var style = new XElement(
                OdtNamespaces.Style + "style",
                new XAttribute(OdtNamespaces.Style + "name", name),
                new XAttribute(OdtNamespaces.Style + "family", family));
            if (parentStyleName is not null)
                style.Add(new XAttribute(OdtNamespaces.Style + "parent-style-name", parentStyleName));
            if (masterPage is not null)
                style.Add(new XAttribute(OdtNamespaces.Style + "master-page-name", masterPage));

            style.Add(properties, text);
            _automaticStyles.Add(style);
            return name;
        }

        /// <summary>
        /// Names the list style for <paramref name="kind"/> and records that the
        /// document needs it declared.
        /// </summary>
        public string UseListStyle(ListKind kind)
        {
            if (!_listKinds.Contains(kind))
                _listKinds.Add(kind);

            return ListStyleName(kind);
        }

        /// <summary>The name of a list style, without asking for it to be declared.</summary>
        public static string ListStyleName(ListKind kind) => kind == ListKind.Numbered ? "L2" : "L1";

        private readonly Dictionary<ListDefinition, string> _definedListStyles = new(ReferenceEqualityComparer.Instance);
        private readonly List<(ListDefinition Definition, string Name)> _definedListOrder = [];
        private readonly Dictionary<(string StyleName, int Level), (float? Left, float? First)> _listLevelIndents = [];

        public void RecordListLevelIndent(string styleName, int level, float? leftIndent, float? firstLineIndent)
        {
            var key = (styleName, level);
            if (!_listLevelIndents.ContainsKey(key))
                _listLevelIndents[key] = (leftIndent, firstLineIndent);
        }

        public bool TryGetListLevelIndent(string styleName, int level, out (float? Left, float? First) indent) =>
            _listLevelIndents.TryGetValue((styleName, level), out indent);

        private readonly Dictionary<(int Level, float Left, float? First), string> _listHeaderStyles = [];
        private readonly List<string> _listHeaderOrder = [];

        /// <summary>The list styles list headers are written in, in the order first used.</summary>
        public IReadOnlyList<string> ListHeaderStyles => _listHeaderOrder;

        /// <summary>
        /// Names the list style a list header at <paramref name="level"/> is
        /// written in, one whose level is placed at <paramref name="left"/>.
        /// </summary>
        public string UseListHeaderStyle(int level, float left, float? first)
        {
            var key = (level, left, first);
            if (_listHeaderStyles.TryGetValue(key, out string? name))
                return name;

            name = "LH" + (_listHeaderOrder.Count + 1).ToString(CultureInfo.InvariantCulture);
            _listHeaderStyles[key] = name;
            _listHeaderOrder.Add(name);
            RecordListLevelIndent(name, level, left, first);
            return name;
        }

        /// <summary>The definition written as the document's outline style, if any.</summary>
        public ListDefinition? Outline { get; set; }

        /// <summary>True for a heading the outline style numbers, which is written outside any list.</summary>
        public bool IsOutlineHeading(RichTextParagraph paragraph) => IsOutlineHeading(paragraph.Style);

        /// <summary>True for a heading in <paramref name="style"/> that the outline style numbers.</summary>
        public bool IsOutlineHeading(ParagraphStyle style) =>
            Outline is not null &&
            style is { HeadingLevel: int heading, List: ListReference reference } &&
            ReferenceEquals(reference.Definition, Outline) && reference.Level == heading - 1 &&
            IndentAgreesWithMargin(style);

        /// <summary>The list styles written for list definitions, in the order first used.</summary>
        public IReadOnlyList<(ListDefinition Definition, string Name)> DefinedListStyles => _definedListOrder;

        /// <summary>True once a list style has been named for <paramref name="definition"/>.</summary>
        public bool HasListStyle(ListDefinition definition) => _definedListStyles.ContainsKey(definition);

        /// <summary>
        /// Names the list style for a list definition, one per definition, and
        /// records that the document needs it declared.
        /// </summary>
        public string UseListStyle(ListDefinition definition)
        {
            if (_definedListStyles.TryGetValue(definition, out string? name))
                return name;

            name = "LD" + (_definedListOrder.Count + 1).ToString(CultureInfo.InvariantCulture);
            _definedListStyles[definition] = name;
            _definedListOrder.Add((definition, name));
            return name;
        }

        /// <summary>
        /// The package entry for <paramref name="image"/>, created on first use.
        /// Keyed by identity, so a document that shows the same image object in
        /// several places stores its bytes once.
        /// </summary>
        public OdtPicturePart GetPicturePart(InlineImage image, ReadOnlyMemory<byte> data, string contentType)
        {
            if (_pictures.TryGetValue(image, out OdtPicturePart? existing))
                return existing;

            int index = _pictureOrder.Count + 1;
            string extension = DocumentImageFormats.ExtensionForContentType(contentType);
            var part = new OdtPicturePart(
                index,
                OdtNamespaces.PicturesDirectory + "image" +
                    index.ToString(CultureInfo.InvariantCulture) + "." + extension,
                contentType,
                data);
            _pictures[image] = part;
            _pictureOrder.Add(part);
            return part;
        }

        public void AddDiagnosticOnce(string code, string message)
        {
            if (_diagnosticOnce.Add(code))
                _diagnostics.Add(DocumentDiagnostic.Warning(code, message));
        }
    }

    /// <summary>One <c>Pictures</c> entry: where it lives and how the frame refers to it.</summary>
    private sealed record OdtPicturePart(
        int Index,
        string PartPath,
        string ContentType,
        ReadOnlyMemory<byte> Data);
}
