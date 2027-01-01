using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;
using Broiler.Documents.Tables;
using Broiler.Graphics.Color;
using Broiler.Graphics.Imaging;

namespace Broiler.Documents.Rtf;

/// <summary>
/// Serializes a <see cref="RichTextDocument"/> to portable, ASCII-safe RTF. Font
/// and color tables are built from the styles actually used; each styled run is
/// group-wrapped so formatting never leaks; non-ASCII characters are escaped as
/// <c>\uN?</c> with <c>\uc1</c> (surrogate-safe); hyperlinks are written as
/// <c>\field</c>. A <c>\par</c> is emitted after every paragraph, which round-trips
/// exactly through <see cref="RtfReader"/>'s terminator semantics.
/// </summary>
public static class RtfWriter
{
    public static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);

        var fonts = new ResourceTable<string>(StringComparer.Ordinal);
        var colors = new ResourceTable<BColor>(EqualityComparer<BColor>.Default);
        var diagnostics = new List<DocumentDiagnostic>();
        if (document.Sections.Any(section => section.Hidden))
            diagnostics.Add(DocumentDiagnostic.Warning("rtf.section.hidden",
                "Hidden section visibility was not written; its retained content is exported as visible paragraphs."));

        // The writer always escapes non-ASCII as \uN?; there is no raw-byte mode.
        // A caller asking for one is told, rather than silently given the escaped
        // form it did not ask for.
        if (options is { AsciiOnly: false })
        {
            diagnostics.Add(DocumentDiagnostic.Warning(
                DocumentDiagnosticCodes.CapabilityNotComposed,
                "This writer emits non-ASCII characters as \\uN? escapes only; raw high bytes are not implemented, so AsciiOnly=false was not honoured."));
        }

        DocumentWriteOptions writeOptions = options ?? DocumentWriteOptions.Default;
        DocumentConversionContext resources = writeOptions.Resources;
        DocumentMetadataReport.Describe(
            writeOptions.Metadata,
            DocumentMetadataReport.StatedFields(writeOptions.Metadata),
            diagnostics);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        if (document.PageBackground?.HasExtendedPaint == true || System.Linq.Enumerable.Any(document.Shapes, shape => shape.Fill?.HasExtendedPaint == true))
            AddOnce(diagnostics, reported, "rtf.fill.extended", "Bitmap and hatch fills, centred gradient geometry, gradient borders and page-fill bounds were approximated by their base colours or linear gradients.");

        var lists = new RtfWriteLists(document, () => AddOnce(diagnostics, reported, "rtf.list.export",
            "Some list formatting was approximated or omitted."));
        CollectResources(document, fonts, colors);
        if (document.StyleDefaults.FontFamily is string defaultFamily)
            fonts.Intern(defaultFamily);

        var sb = new StringBuilder();
        sb.Append("{\\rtf1\\ansi\\ansicpg1252\\deff")
            .Append(document.StyleDefaults.FontFamily is string family ? fonts.IndexOf(family) : 0)
            .Append("\\uc1");
        WriteFontTable(sb, fonts);
        WriteColorTable(sb, colors);
        int listTablePosition = sb.Length;

        // An RTF document that names no generator is read as Word's, with its
        // runs of spaces laid out wider. One whose spaces are their font's own
        // width says who wrote it instead, which is what LibreOffice looks for.
        if (!document.StyleDefaults.WidensSpaceRuns)
            sb.Append("{\\*\\generator Broiler.Documents;}");

        // Of the spaces after one paragraph and before the next, only the larger.
        if (document.StyleDefaults.CollapsesParagraphSpacing)
            sb.Append("\\htmautsp");

        // Two lines of every paragraph that says nothing of its own are kept together.
        if (document.StyleDefaults.WidowOrphanLines >= 2)
            sb.Append("\\widowctrl");

        WritePageGeometry(sb, document.PageGeometry);
        WritePageBackground(sb, document.PageBackground);
        // A reader draws the line above the footnotes only where the document
        // has a separator (RtfReader: \chftnsep), so one that draws it says so.
        if (document.NoteNumbering.DrawsSeparatorLine &&
            System.Linq.Enumerable.Any(document.Notes, note => note.Kind == NoteKind.Footnote))
            sb.Append("{\\*\\ftnsep\\chftnsep}");
        if (DocumentSection.Containing(document.Sections, 0) is null)
            WriteRunningContent(sb, document.RunningContent, lists, document.StyleDefaults, fonts, colors, resources, diagnostics, reported);

        if (System.Linq.Enumerable.Any(document.Sections, section =>
            section.Page is { IsUsable: false } || section.PageStyles is not null ||
            section.LeftIndent != 0 || section.RightIndent != 0 || section.DontBalanceColumns ||
            !section.Background.IsEmpty || section.PageNumberStart is not null || section.PageNumberFormat is not null ||
            section.FootnotesEnding.Count > 0))
            AddOnce(diagnostics, reported, "rtf.sections", "Some section properties were omitted.");

        Dictionary<int, List<DocumentShape>>? shapesByParagraph = null;
        if (document.Shapes.Count > 0)
        {
            shapesByParagraph = new Dictionary<int, List<DocumentShape>>();
            foreach (DocumentShape shape in document.Shapes)
            {
                if (!shapesByParagraph.TryGetValue(shape.ParagraphIndex, out List<DocumentShape>? anchored))
                    shapesByParagraph[shape.ParagraphIndex] = anchored = [];
                anchored.Add(shape);
            }
        }

        DocumentSection? currentSection = null;
        // Whether the \sect last written breaks the page before the next body
        // paragraph. A section that opens with a table has its break read onto
        // the paragraph after the table, as a page break of that paragraph, and
        // writing it again there broke the page twice.
        bool sectionBreakPending = false;
        for (int i = 0; i < document.Paragraphs.Count; i++)
        {
            DocumentSection? section = DocumentSection.Containing(document.Sections, i);
            bool sectionBoundary = !ReferenceEquals(section, currentSection);
            if (sectionBoundary)
            {
                if (i > 0)
                    sb.Append("\\sect");
                sb.Append("\\sectd").Append(section?.BreakType switch
                {
                    SectionBreakType.Continuous => "\\sbknone",
                    SectionBreakType.NextColumn => "\\sbkcol",
                    SectionBreakType.OddPage => "\\sbkodd",
                    SectionBreakType.EvenPage => "\\sbkeven",
                    _ => "\\sbkpage",
                });
                if (section?.Page is { IsUsable: true } own)
                {
                    sb.Append("\\pgwsxn").Append((int)Math.Round(own.Width * 20));
                    sb.Append("\\pghsxn").Append((int)Math.Round(own.Height * 20));
                    sb.Append("\\marglsxn").Append((int)Math.Round(own.MarginLeft * 20));
                    sb.Append("\\margrsxn").Append((int)Math.Round(own.MarginRight * 20));
                    sb.Append("\\margtsxn").Append((int)Math.Round(own.MarginTop * 20) * (own.FixedHeaderHeight ? -1 : 1));
                    sb.Append("\\margbsxn").Append((int)Math.Round(own.MarginBottom * 20) * (own.FixedFooterHeight ? -1 : 1));
                }
                sb.Append("\\cols").Append(section?.ColumnCount ?? document.PageGeometry?.ColumnCount ?? 1);
                sb.Append("\\colsx").Append((int)Math.Round((section?.ColumnGap ?? document.PageGeometry?.ColumnGap ?? 0) * 20));
                WriteRunningContent(sb, section?.RunningContent ?? document.RunningContent, lists,
                    document.StyleDefaults, fonts, colors, resources, diagnostics, reported);
                currentSection = section;
                sectionBreakPending = i > 0 && section?.BreakType != SectionBreakType.Continuous;
            }

            if (DocumentTable.StartingAt(document.Tables, i) is DocumentTable table)
            {
                WriteTable(sb, document, table, shapesByParagraph, lists, document.StyleDefaults, fonts, colors, resources, diagnostics, reported);
                i = table.ParagraphEnd - 1;
                continue;
            }

            RichTextParagraph paragraph = document.Paragraphs[i];
            sb.Append("\\pard\\plain");
            WriteParagraphProperties(sb, paragraph.Style, colors, diagnostics, reported);
            lists.WriteReference(sb, i);
            ParagraphStyle breaks = paragraph.Style;
            if (sectionBreakPending)
                breaks = breaks with { PageBreakBefore = false, ColumnBreakBefore = false };
            sectionBreakPending = false;
            List<DocumentShape>? anchoredShapes = null;
            shapesByParagraph?.TryGetValue(i, out anchoredShapes);
            WritePageBreak(sb, breaks, asProperty: i == 0 || (anchoredShapes is not null && paragraph.Length == 0));
            sb.Append(' ');
            if (anchoredShapes is not null)
            {
                foreach (DocumentShape shape in anchoredShapes)
                    WriteShape(sb, shape, lists, document.StyleDefaults, fonts, colors, resources, diagnostics, reported);
            }

            WriteRuns(sb, paragraph, lists, document.StyleDefaults, fonts, colors, resources, diagnostics, reported);
            // A paragraph mark takes the formatting in effect at its \par, so
            // an inserted or deleted one is a \par in a group stating the change.
            string markRevision = paragraph.MarkStyle.Revision is TextRevision mark
                ? RevisionWords(mark, lists, diagnostics, reported)
                : string.Empty;
            WriteMarkFormat(sb, paragraph, document.StyleDefaults, fonts, colors);
            if (markRevision.Length > 0)
                sb.Append('{').Append(markRevision).Append("\\par}\n");
            else
                sb.Append("\\par\n");
        }

        sb.Append('}');
        var listTables = new StringBuilder();
        lists.WriteCharacterStyles(listTables, (output, name) => AppendEscaped(output, name, fontName: true));
        lists.WriteTables(listTables);
        lists.WriteRevisionTable(listTables, (output, name) => AppendEscaped(output, name, fontName: true));
        sb.Insert(listTablePosition, listTables.ToString());

        byte[] bytes = Encoding.ASCII.GetBytes(sb.ToString());
        destination.Write(bytes, 0, bytes.Length);
        return new DocumentWriteResult(bytes.Length, diagnostics, DocumentWriteResult.StatusFrom(diagnostics));
    }

    /// <summary>Serialize to a byte array (convenience over the stream overload).</summary>
    public static byte[] WriteToArray(RichTextDocument document, DocumentWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        Write(document, stream, options);
        return stream.ToArray();
    }

    private static void CollectResources(
        RichTextDocument document,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors)
    {
        CollectParagraphResources(document.Paragraphs, fonts, colors);
        foreach (DocumentShape shape in document.Shapes)
            CollectParagraphResources(shape.Paragraphs, fonts, colors);

        CollectRunningResources(document.RunningContent, fonts, colors);

        foreach (DocumentSection section in document.Sections)
        {
            if (section.RunningContent is { } running)
                CollectRunningResources(running, fonts, colors);
        }

        foreach (DocumentTable table in document.Tables)
        {
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (!cell.Shading.IsEmpty && cell.Shading.A > 0)
                        colors.Intern(cell.Shading);
                    if (cell.Borders.Top.IsVisible && !cell.Borders.Top.Color.IsEmpty && cell.Borders.Top.Color.A > 0)
                        colors.Intern(cell.Borders.Top.Color);
                    if (cell.Borders.Bottom.IsVisible && !cell.Borders.Bottom.Color.IsEmpty && cell.Borders.Bottom.Color.A > 0)
                        colors.Intern(cell.Borders.Bottom.Color);
                    if (cell.Borders.Left.IsVisible && !cell.Borders.Left.Color.IsEmpty && cell.Borders.Left.Color.A > 0)
                        colors.Intern(cell.Borders.Left.Color);
                    if (cell.Borders.Right.IsVisible && !cell.Borders.Right.Color.IsEmpty && cell.Borders.Right.Color.A > 0)
                        colors.Intern(cell.Borders.Right.Color);
                }
            }
        }
    }

    private static void CollectParagraphResources(
        IReadOnlyList<RichTextParagraph> paragraphs,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors)
    {
        foreach (RichTextParagraph paragraph in paragraphs)
        {
            if (!paragraph.Style.Background.IsEmpty && paragraph.Style.Background.A > 0)
                colors.Intern(paragraph.Style.Background);

            foreach (StyleRun run in paragraph.Runs)
            {
                if (run.Style.Note is DocumentNote note)
                    CollectParagraphResources(note.Paragraphs, fonts, colors);
                CollectInlineResources(run.Style, fonts, colors);
            }

            CollectInlineResources(paragraph.MarkStyle, fonts, colors);
        }
    }

    private static void CollectInlineResources(InlineStyle style, ResourceTable<string> fonts, ResourceTable<BColor> colors)
    {
        if (style.FontFamily is not null)
            fonts.Intern(style.FontFamily);
        if (!style.Foreground.IsEmpty)
            colors.Intern(style.Foreground);
        if (!style.Background.IsEmpty)
            colors.Intern(style.Background);
    }

    private static void CollectRunningResources(RunningContent running, ResourceTable<string> fonts, ResourceTable<BColor> colors)
    {
        foreach ((_, bool isHeader, PageSelection selection) in RunningDestinations)
        {
            CollectParagraphResources(isHeader ? running.Header(selection) : running.Footer(selection), fonts, colors);
            foreach (DocumentShape shape in isHeader ? running.HeaderShapes(selection) : running.FooterShapes(selection))
                CollectParagraphResources(shape.Paragraphs, fonts, colors);
        }
    }

    /// <summary>
    /// Writes one anchored shape.
    /// </summary>
    /// <remarks>
    /// RTF states a shape's box in twips against the column and the paragraph,
    /// and everything about how it is painted as {\sp{\sn name}{\sv value}}
    /// pairs. A colour there is one integer holding blue, green and red in that
    /// order - the reverse of how the rest of the format writes one.
    /// </remarks>
    private static void WriteShape(
        StringBuilder sb,
        DocumentShape shape,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported,
        bool running = false)
    {
        if (shape.OffsetXFromCell)
            AddOnce(diagnostics, reported, "rtf.shape.cell-anchor",
                "A cell-relative line was written from the text column; cell-relative horizontal placement is not retained.");
        if (shape.Fill?.HasExtendedPaint == true)
            AddOnce(diagnostics, reported, "rtf.fill.extended", "Bitmap and hatch fills, centred gradient geometry, gradient borders and page-fill bounds were approximated by their base colours or linear gradients.");
        string? picture = null;
        if (shape.Image is InlineImage image)
        {
            picture = FloatingPicture(shape, image, resources, diagnostics, reported);
            if (picture is null)
                return;
        }

        // A header's or footer's shape is measured from the page, unless it says
        // where it stands beside its paragraph.
        double offsetY = running ? shape.OffsetFromBandParagraph ?? shape.OffsetY : shape.OffsetY;
        bool fromPage = running ? shape.OffsetFromBandParagraph is null : shape.IsPageAnchored || shape.OffsetFromPage;
        sb.Append("{\\shp{\\*\\shpinst");
        AppendTwips(sb, "shpleft", shape.OffsetX);
        AppendTwips(sb, "shptop", offsetY);
        AppendTwips(sb, "shpright", shape.OffsetX + shape.Width);
        AppendTwips(sb, "shpbottom", offsetY + shape.Height);
        // \shpz is the shape against the other shapes, and it is written from the
        // model rather than left out: a letterhead read with its logo box on top
        // of its stripe and saved without one would come back stacked whichever
        // way the reader happened to walk them.
        sb.Append("\\shpz").Append(shape.ZOrder.ToString(CultureInfo.InvariantCulture));
        // Against the column and the paragraph, which is what the offsets mean -
        // or the page, for a shape standing on one, which RTF can say but cannot
        // number.
        if (shape.IsPageAnchored && !running)
        {
            AddOnce(
                diagnostics,
                reported,
                "rtf.shape.page",
                "A shape anchored to a page by number was written beside its paragraph, measured from the page; RTF cannot name the page.");
        }

        sb.Append(fromPage
            ? "\\shpbxcolumn\\shpbypage"
            : "\\shpbxcolumn\\shpbypara");
        sb.Append("\\shpfblwtxt").Append(shape.BehindText ? '1' : '0');
        sb.Append("\\shpwr").Append(shape.Wrap switch { ShapeWrap.TopAndBottom => 1, ShapeWrap.Square => 2, _ => 3 });
        sb.Append("\\shpwrk").Append(shape.WrapSide switch { WrapSide.Left => 1, WrapSide.Right => 2, _ => 3 });
        foreach (string edge in new[] { "dxWrapDistLeft", "dxWrapDistRight", "dyWrapDistTop", "dyWrapDistBottom" })
            AppendShapeProperty(sb, edge, ((long)Math.Round(shape.WrapDistance * 12700)).ToString(CultureInfo.InvariantCulture));
        AppendShapeProperty(sb, "dxTextLeft", ShapeEmu(shape.TextPadding.Left));
        AppendShapeProperty(sb, "dyTextTop", ShapeEmu(shape.TextPadding.Top));
        AppendShapeProperty(sb, "dxTextRight", ShapeEmu(shape.TextPadding.Right));
        AppendShapeProperty(sb, "dyTextBottom", ShapeEmu(shape.TextPadding.Bottom));
        AppendShapeProperty(sb, "anchorText", shape.TextVerticalAlignment switch { CellVerticalAlignment.Center => "1", CellVerticalAlignment.Bottom => "2", _ => "0" });
        AppendShapeProperty(sb, "shapeType", picture is not null ? "75" : shape.Geometry == ShapeGeometry.Ellipse ? "3" : shape.Geometry is ShapeGeometry.Line or ShapeGeometry.LineAscending ? "20" : "1");
        if (picture is not null)
            AppendShapeProperty(sb, "pib", picture);
        if (shape.Geometry == ShapeGeometry.LineAscending) AppendShapeProperty(sb, "fFlipV", "1");

        if (shape.Fill is ShapeFill fill)
        {
            AppendFill(sb, fill);
        }
        else
        {
            AppendShapeProperty(sb, "fFilled", "0");
        }

        if (shape.Outline.IsEmpty)
        {
            AppendShapeProperty(sb, "fLine", "0");
        }
        else
        {
            AppendShapeProperty(sb, "fLine", "1");
            AppendShapeProperty(sb, "lineColor", ShapeColor(shape.Outline));
            AppendShapeProperty(sb, "lineOpacity", ShapeAlpha(shape.Outline));
            AppendShapeProperty(sb, "lineWidth", ((long)Math.Round(shape.OutlineWidth * 12700)).ToString(CultureInfo.InvariantCulture));
        }

        // A box sized by its text, as a frame is that leaves its height to its
        // lines; the height written is the least it is.
        if (shape.GrowsToText)
            AppendShapeProperty(sb, "fFitShapeToText", "1");

        if (shape.NextFrameName is not null || shape.GrowsWidthToText || shape.TextOverflow)
            AddOnce(diagnostics, reported, "rtf.shape.flow", "Linked text frames, minimum-width sizing and explicit overflow were not written; frame text is retained.");

        if (shape.HasText)
        {
            if (shape.Tables.Count > 0)
                AddOnce(diagnostics, reported, "rtf.shape.table", "Tables inside a text box were written as paragraphs; their text is kept but their cell layout is not written.");
            sb.Append("{\\shptxt ");
            var references = lists.RegisterFlow(shape.Paragraphs);
            int index = 0;
            foreach (RichTextParagraph paragraph in shape.Paragraphs)
            {
                sb.Append("\\pard\\plain");
                WriteParagraphProperties(sb, paragraph.Style, colors, diagnostics, reported);
                RtfWriteLists.WriteReference(sb, references, index++);
                ReportBreakOutsideTheBody(paragraph.Style, diagnostics, reported);
                sb.Append(' ');
                WriteRuns(sb, paragraph, lists, defaults, fonts, colors, resources, diagnostics, reported);
                WriteMarkFormat(sb, paragraph, defaults, fonts, colors);
                sb.Append("\\par");
            }

            sb.Append('}');
        }

        sb.Append("}}");
    }

    private static string ShapeEmu(double points) => ((long)Math.Round(Math.Clamp(points, 0, 20000) * 12700)).ToString(CultureInfo.InvariantCulture);
    private static string ShapeAlpha(BColor color) => ((long)Math.Round(color.A / 255d * 65536)).ToString(CultureInfo.InvariantCulture);

    private static void AppendShapeProperty(StringBuilder sb, string name, string value) =>
        sb.Append("{\\sp{\\sn ").Append(name).Append("}{\\sv ").Append(value).Append("}}");

    /// <summary>The shape properties that paint a box with <paramref name="fill"/>.</summary>
    private static void AppendFill(StringBuilder sb, ShapeFill fill)
    {
        AppendShapeProperty(sb, "fFilled", "1");
        AppendShapeProperty(sb, "fillColor", ShapeColor(fill.Start));
        AppendShapeProperty(sb, "fillOpacity", ShapeAlpha(fill.Start));
        if (fill.IsGradient)
        {
            AppendShapeProperty(sb, "fillBackColor", ShapeColor(fill.End));
            AppendShapeProperty(sb, "fillBackOpacity", ShapeAlpha(fill.End));
            AppendShapeProperty(sb, "fillType", "1");
            AppendShapeProperty(
                sb,
                "fillAngle",
                ((long)Math.Round(fill.AngleDegrees * 65536)).ToString(CultureInfo.InvariantCulture));
            if (fill.Axial)
                AppendShapeProperty(sb, "fillFocus", "50");
        }
        else
        {
            AppendShapeProperty(sb, "fillType", "0");
        }
    }

    /// <summary>
    /// The page background, as the shape in <c>{\*\background}</c> Word writes
    /// it with, shown by <c>\viewbksp1</c>; without that LibreOffice reads the
    /// shape and does not draw it.
    /// </summary>
    private static void WritePageBackground(StringBuilder sb, ShapeFill? background)
    {
        if (background is null)
            return;

        sb.Append("\\viewbksp1{\\*\\background{\\shp{\\*\\shpinst");
        AppendShapeProperty(sb, "shapeType", "1");
        AppendFill(sb, background);
        sb.Append("}}}");
    }

    /// <summary>A shape colour: blue, green and red packed in that order.</summary>
    private static string ShapeColor(BColor color) =>
        (color.R | (color.G << 8) | (color.B << 16)).ToString(CultureInfo.InvariantCulture);

    private static void AppendTwips(StringBuilder sb, string word, double points) =>
        sb.Append('\\').Append(word)
            .Append(((long)Math.Round(points * 20)).ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Writes the page the document states, in twips, before anything that
    /// belongs to a section. A document that states no page writes none rather
    /// than inventing one.
    /// </summary>
    private static void WritePageGeometry(StringBuilder sb, PageGeometry? geometry)
    {
        if (geometry is null || !geometry.IsUsable)
            return;

        AppendTwips(sb, "paperw", geometry.Width);
        AppendTwips(sb, "paperh", geometry.Height);
        AppendTwips(sb, "margl", geometry.MarginLeft);
        AppendTwips(sb, "margr", geometry.MarginRight);
        AppendTwips(sb, "margt", geometry.MarginTop);
        AppendTwips(sb, "margb", geometry.MarginBottom);
        if (geometry.HeaderDistance > 0)
            AppendTwips(sb, "headery", geometry.HeaderDistance);
        if (geometry.FooterDistance > 0)
            AppendTwips(sb, "footery", geometry.FooterDistance);
        if (geometry.HasColumns)
        {
            sb.Append("\\cols").Append(geometry.ColumnCount.ToString(CultureInfo.InvariantCulture));
            AppendTwips(sb, "colsx", geometry.ColumnGap);
        }
    }

    /// <summary>
    /// Writes the header and footer destinations, before the body.
    /// </summary>
    /// <remarks>
    /// RTF puts them in the section they belong to, and a reader takes them as
    /// section properties, so they precede the first paragraph. \\headerl is the
    /// left - even - page and \\headerf the first; a document that wants one header
    /// everywhere writes \\header alone.
    /// </remarks>
    private static void WriteRunningContent(
        StringBuilder sb,
        RunningContent running,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (running is null || running.IsEmpty)
            return;

        // Before the destinations it governs. Without it a reader takes \headerf
        // as a header nobody asked for and draws the default over it, and a first
        // page that carries no footer gets the default one back.
        if (running.DifferentFirstPage)
            sb.Append("\\titlepg");

        foreach ((string word, bool isHeader, PageSelection selection) in RunningDestinations)
        {
            IReadOnlyList<RichTextParagraph> paragraphs =
                isHeader ? running.Header(selection) : running.Footer(selection);
            IReadOnlyList<DocumentShape> shapes =
                isHeader ? running.HeaderShapes(selection) : running.FooterShapes(selection);
            if (paragraphs.Count == 0 && shapes.Count == 0)
                continue;
            if (paragraphs.Count == 0)
                paragraphs = [RichTextParagraph.Empty];

            sb.Append('{').Append('\\').Append(word);
            var references = lists.RegisterFlow(paragraphs);
            int index = 0;
            foreach (RichTextParagraph paragraph in paragraphs)
            {
                sb.Append("\\pard\\plain");
                WriteParagraphProperties(sb, paragraph.Style, colors, diagnostics, reported);
                RtfWriteLists.WriteReference(sb, references, index++);
                ReportBreakOutsideTheBody(paragraph.Style, diagnostics, reported);
                sb.Append(' ');
                foreach (DocumentShape shape in shapes)
                {
                    // An anchor outside the band is its first paragraph's.
                    int anchor = shape.ParagraphIndex >= 0 && shape.ParagraphIndex < paragraphs.Count ? shape.ParagraphIndex : 0;
                    if (anchor == index - 1)
                        WriteShape(sb, shape, lists, defaults, fonts, colors, resources, diagnostics, reported, running: true);
                }

                WriteRuns(sb, paragraph, lists, defaults, fonts, colors, resources, diagnostics, reported);
                WriteMarkFormat(sb, paragraph, defaults, fonts, colors);
                sb.Append("\\par");
            }

            sb.Append('}');
        }
    }

    private static readonly (string Word, bool IsHeader, PageSelection Selection)[] RunningDestinations =
    [
        ("header", true, PageSelection.Default),
        ("headerf", true, PageSelection.First),
        ("headerl", true, PageSelection.Even),
        ("footer", false, PageSelection.Default),
        ("footerf", false, PageSelection.First),
        ("footerl", false, PageSelection.Even),
    ];

    private static void WriteTable(
        StringBuilder sb,
        RichTextDocument document,
        DocumentTable table,
        Dictionary<int, List<DocumentShape>>? shapesByParagraph,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        // RTF has only cells to say where a row starts and ends: LibreOffice passes
        // over a row's own \trleft, and stretches a row that ends before a later
        // one does to the width of that.
        var rowCells = new TableRowCells(table, wholeRows: true);
        int leftTwips = (int)Math.Round(table.LeftIndent * 20);
        double[]? prefixWidths = null;
        if (rowCells.Widths.Count > 0)
        {
            prefixWidths = new double[rowCells.Widths.Count + 1];
            for (int i = 0; i < rowCells.Widths.Count; i++)
                prefixWidths[i + 1] = prefixWidths[i] + rowCells.Widths[i];
        }

        // The cells in the order their text is in, how many of them have been
        // written, and the end of the last paragraph one of them wrote.
        TableCell[] order = [.. table.Rows.SelectMany(row => row.Cells.OrderBy(cell => cell.ColumnIndex))];
        int done = 0;
        int written = table.ParagraphIndex;
        foreach (TableRow row in table.Rows)
        {
            IReadOnlyList<RowCell> cells = rowCells.Next(row);
            sb.Append("\\trowd");
            if (row.IsHeader) sb.Append("\\trhdr");
            if (!row.CanSplit) sb.Append("\\trkeep");
            if (row.MinHeight > 0)
            {
                int twipsH = (int)Math.Round(row.MinHeight * 20);
                if (row.ExactHeight) twipsH = -twipsH;
                sb.Append($"\\trrh{twipsH}");
            }
            if (leftTwips != 0) sb.Append($"\\trleft{leftTwips}");
            if (table.CellPadding > 0)
            {
                int gapTwips = (int)Math.Round(table.CellPadding * 20);
                sb.Append($"\\trgaph{gapTwips}");
            }

            if (table.Position is TablePosition pos)
            {
                switch (pos.HorizontalAnchor)
                {
                    case TableAnchor.Page: sb.Append("\\tphpg"); break;
                    case TableAnchor.Margin: sb.Append("\\tphmrg"); break;
                    default: sb.Append("\\tphcol"); break;
                }
                switch (pos.VerticalAnchor)
                {
                    case TableAnchor.Page: sb.Append("\\tpvpg"); break;
                    case TableAnchor.Margin: sb.Append("\\tpvmrg"); break;
                    default: sb.Append("\\tpvpara"); break;
                }
                switch (pos.HorizontalAlignment)
                {
                    case TableAlignment.Start: sb.Append("\\tposxl"); break;
                    case TableAlignment.Center: sb.Append("\\tposxc"); break;
                    case TableAlignment.End: sb.Append("\\tposxr"); break;
                    case TableAlignment.Inside: sb.Append("\\tposxi"); break;
                    case TableAlignment.Outside: sb.Append("\\tposxo"); break;
                    default: sb.Append($"\\tposx{(int)Math.Round(pos.X * 20)}"); break;
                }
                switch (pos.VerticalAlignment)
                {
                    case TableAlignment.Start: sb.Append("\\tposyt"); break;
                    case TableAlignment.Center: sb.Append("\\tposyc"); break;
                    case TableAlignment.End: sb.Append("\\tposyb"); break;
                    case TableAlignment.Inside: sb.Append("\\tposyin"); break;
                    case TableAlignment.Outside: sb.Append("\\tposyout"); break;
                    default: sb.Append($"\\tposy{(int)Math.Round(pos.Y * 20)}"); break;
                }
                if (pos.LeftFromText > 0) sb.Append($"\\tdfrmtxtl{(int)Math.Round(pos.LeftFromText * 20)}");
                if (pos.RightFromText > 0) sb.Append($"\\tdfrmtxtr{(int)Math.Round(pos.RightFromText * 20)}");
                if (pos.TopFromText > 0) sb.Append($"\\tdfrmtxtt{(int)Math.Round(pos.TopFromText * 20)}");
                if (pos.BottomFromText > 0) sb.Append($"\\tdfrmtxtb{(int)Math.Round(pos.BottomFromText * 20)}");
                if (!pos.AllowOverlap) sb.Append("\\ttbloverlap0");
            }

            // Cell definitions
            foreach ((TableCell cell, bool added) in cells)
            {
                // However many columns it stands for, one cell ends where they do.
                if (added && !cell.IsRowSpanContinuation)
                {
                    sb.Append($"\\cellx{CalculateRightTwips(prefixWidths, leftTwips, cell.ColumnIndex + cell.ColumnSpan)}");
                    continue;
                }

                if (cell.RowSpan > 1 && !cell.IsRowSpanContinuation) sb.Append("\\clvmgf");
                else if (cell.IsRowSpanContinuation) sb.Append("\\clvmrg");
                if (cell.ColumnSpan > 1) sb.Append("\\clmgf");

                if (!cell.Shading.IsEmpty && cell.Shading.A > 0)
                    sb.Append($"\\clcbpat{colors.IndexOf(cell.Shading)}");

                WriteCellBorder(sb, "clbrdrt", cell.Borders.Top, colors, diagnostics, reported);
                WriteCellBorder(sb, "clbrdrb", cell.Borders.Bottom, colors, diagnostics, reported);
                WriteCellBorder(sb, "clbrdrl", cell.Borders.Left, colors, diagnostics, reported);
                WriteCellBorder(sb, "clbrdrr", cell.Borders.Right, colors, diagnostics, reported);

                if (cell.Padding is TableCellPadding p)
                {
                    sb.Append($"\\clpadt{(int)Math.Round(p.Top * 20)}\\clpadft3");
                    sb.Append($"\\clpadb{(int)Math.Round(p.Bottom * 20)}\\clpadfb3");
                    sb.Append($"\\clpadl{(int)Math.Round(p.Left * 20)}\\clpadfl3");
                    sb.Append($"\\clpadr{(int)Math.Round(p.Right * 20)}\\clpadfr3");
                }

                int rightTwips = CalculateRightTwips(prefixWidths, leftTwips, cell.ColumnIndex + (cell.ColumnSpan > 1 ? 1 : cell.ColumnSpan));
                sb.Append($"\\cellx{rightTwips}");

                if (cell.ColumnSpan > 1)
                {
                    for (int i = 1; i < cell.ColumnSpan; i++)
                    {
                        sb.Append("\\clmrg");
                        int colRight = CalculateRightTwips(prefixWidths, leftTwips, cell.ColumnIndex + i + 1);
                        sb.Append($"\\cellx{colRight}");
                    }
                }
            }

            // Cell contents
            foreach ((TableCell cell, bool added) in cells)
            {
                int cellStart = cell.ParagraphIndex;
                int cellEnd = cell.ParagraphEnd;
                if (!added)
                {
                    // A cell under a vertical merge counts no paragraphs, but those
                    // its \cell closed are still in the document, between the cells
                    // around it, and are written with their formatting: written bare
                    // they came back without it. They end where the next cell starts,
                    // and there are none if that is at the same paragraph, as in a
                    // table the model merged: the next cell's text came out twice.
                    done++;
                    if (cell.ParagraphCount == 0 && cell.IsRowSpanContinuation && cellStart >= written)
                    {
                        cellEnd = Math.Min(table.ParagraphEnd, order.Skip(done).Select(next => next.ParagraphIndex)
                            .FirstOrDefault(start => start >= cellStart, table.ParagraphEnd));
                    }

                    if (cellEnd > cellStart)
                        written = cellEnd;
                }

                // A cell the table does not have, and one under a merge that has no
                // paragraph, say so in a group every other reader has to skip, and
                // RtfReader leaves the paragraph out again.
                if (added || (cell.IsRowSpanContinuation && cellEnd <= cellStart))
                {
                    for (int i = 0; i < (cell.IsRowSpanContinuation ? cell.ColumnSpan : 1); i++)
                    {
                        sb.Append("\\pard\\plain\\intbl ");
                        WriteMarkFormat(sb, RichTextParagraph.Empty, defaults, fonts, colors);
                        sb.Append("{\\*\\").Append(RtfTableBuilder.AbsentCellWord).Append("}\\cell\n");
                    }
                    continue;
                }

                if (cellEnd <= cellStart)
                {
                    sb.Append("\\pard\\plain\\intbl \\cell\n");
                }
                else
                {
                    if (cell.Tables.Count > 0)
                    {
                        AddOnce(diagnostics, reported, "rtf.table.nested",
                            "Nested table text was written in the outer cell. The nested table grid was not written.");
                    }

                    for (int p = cellStart; p < cellEnd; p++)
                    {
                        RichTextParagraph paragraph = document.Paragraphs[p];
                        sb.Append("\\pard\\plain\\intbl");
                        WriteParagraphProperties(sb, paragraph.Style, colors, diagnostics, reported);
                        lists.WriteReference(sb, p);
                        sb.Append(' ');
                        if (shapesByParagraph is not null && shapesByParagraph.TryGetValue(p, out List<DocumentShape>? cellShapes))
                        {
                            foreach (DocumentShape shape in cellShapes)
                                WriteShape(sb, shape, lists, defaults, fonts, colors, resources, diagnostics, reported);
                        }
                        WriteRuns(sb, paragraph, lists, defaults, fonts, colors, resources, diagnostics, reported);
                        WriteMarkFormat(sb, paragraph, defaults, fonts, colors);
                        if (p < cellEnd - 1)
                            sb.Append("\\par\n");
                        else
                            sb.Append("\\cell\n");
                    }
                }

                if (cell.ColumnSpan > 1)
                {
                    for (int i = 1; i < cell.ColumnSpan; i++)
                        sb.Append("\\pard\\plain\\intbl \\cell\n");
                }
            }

            sb.Append("\\row\n");
        }
    }

    private static void WriteCellBorder(
        StringBuilder sb,
        string sideWord,
        TableBorder border,
        ResourceTable<BColor> colors,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (!border.IsVisible)
        {
            sb.Append($"\\{sideWord}\\brdrnone");
            return;
        }

        string styleWord = border.Style switch
        {
            TableBorderStyle.Dashed => "\\brdrdash",
            TableBorderStyle.Dotted => "\\brdrdot",
            TableBorderStyle.Double => "\\brdrdb",
            _ => "\\brdrs",
        };
        int requestedTwips = (int)Math.Round(border.Width * 20);
        if (requestedTwips > 75)
            AddOnce(diagnostics, reported, "rtf.border.width", "A cell border wider than 75 twips (3.75 pt) was clamped to RTF's maximum border width.");
        int widthTwips = Math.Clamp(requestedTwips, 1, 75);
        sb.Append($"\\{sideWord}{styleWord}\\brdrw{widthTwips}");
        if (!border.Color.IsEmpty && border.Color.A > 0)
            sb.Append($"\\brdrcf{colors.IndexOf(border.Color)}");
    }

    /// <remarks>
    /// A table that states no column widths ends every cell where its row
    /// begins, the <c>\cellx0</c> tdf103956.rtf and tdf99498.rtf write, which
    /// LibreOffice and the reader both take as a row that gives its cells no
    /// width - as DOCX's empty grid and ODF's unstyled columns do. Boundaries
    /// 100 points apart came back as a table of 100-point columns.
    /// </remarks>
    private static int CalculateRightTwips(double[]? prefixWidths, int leftTwips, int columnEnd)
    {
        if (prefixWidths is null)
            return leftTwips;

        int idx = Math.Clamp(columnEnd, 0, prefixWidths.Length - 1);
        return leftTwips + (int)Math.Round(prefixWidths[idx] * 20);
    }

    private static void WriteFontTable(StringBuilder sb, ResourceTable<string> fonts)
    {
        sb.Append("{\\fonttbl{\\f0\\fnil ;}");
        IReadOnlyList<string> families = fonts.Ordered;
        for (int i = 0; i < families.Count; i++)
        {
            sb.Append("{\\f").Append(i + 1).Append("\\fnil ");
            AppendEscaped(sb, families[i], fontName: true);
            sb.Append(";}");
        }

        sb.Append('}');
    }

    private static void WriteColorTable(StringBuilder sb, ResourceTable<BColor> colors)
    {
        sb.Append("{\\colortbl;");
        foreach (BColor color in colors.Ordered)
        {
            sb.Append("\\red").Append(color.R)
              .Append("\\green").Append(color.G)
              .Append("\\blue").Append(color.B)
              .Append(';');
        }

        sb.Append('}');
    }

    private static void WriteParagraphProperties(StringBuilder sb, ParagraphStyle style, ResourceTable<BColor> colors,
        List<DocumentDiagnostic> diagnostics, HashSet<string> reported)
    {
        // The paragraph's shading: \cbpat names the colour behind a pattern, and
        // with no \shading the pattern is clear and the colour is all there is.
        if (!style.Background.IsEmpty && style.Background.A > 0)
            sb.Append("\\cbpat").Append(colors.IndexOf(style.Background));

        // A height in twips, negative where it is exact, with \slmult0 saying
        // it is not a multiple.
        if (style.LineHeightRule == LineHeightRule.Leading && style.LineHeight != 0)
            AddOnce(diagnostics, reported, "rtf.linespacing.leading", "Fixed extra line spacing was omitted.");

        if ((style.LineHeightRule is LineHeightRule.Exact or LineHeightRule.AtLeast) &&
            float.IsFinite(style.LineHeight) && style.LineHeight > 0)
        {
            int twips = (int)Math.Clamp(Math.Round(style.LineHeight * 20.0), 1, 31680);
            sb.Append("\\sl").Append(style.LineHeightRule == LineHeightRule.Exact ? -twips : twips).Append("\\slmult0");
        }
        else if (float.IsFinite(style.LineSpacing) && style.LineSpacing > 0 && style.LineSpacing != 1f)
            sb.Append("\\sl").Append((int)Math.Clamp(Math.Round(style.LineSpacing * 240.0), 1, int.MaxValue))
                .Append("\\slmult1");

        switch (style.Alignment)
        {
            case TextAlignment.Center: sb.Append("\\qc"); break;
            case TextAlignment.Right: sb.Append("\\qr"); break;
            case TextAlignment.Justify: sb.Append("\\qj"); break;
            default: break; // Left is the \pard default.
        }

        if (style.LeftIndent.HasValue || style.IndentLevel > 0)
            sb.Append("\\li").Append(Twips((float)style.LeftIndentIn()));

        // The rest of the indents and the keep flags. The writer names no
        // stylesheet, so whatever the source's paragraph style supplied - a
        // list style's hanging indent, a heading's keep-with-next - has to be
        // spelled on the paragraph itself or \pard's defaults replace it.
        if (style.FirstLineIndent is float firstLine && Twips(firstLine) != 0)
            sb.Append("\\fi").Append(Twips(firstLine));
        if (style.RightIndent is float right && Twips(right) != 0)
            sb.Append("\\ri").Append(Twips(right));
        if (style.KeepWithNext)
            sb.Append("\\keepn");
        if (style.KeepTogether)
            sb.Append("\\keep");
        if (style.OrphanLines is not null || style.WidowLines is not null)
        {
            sb.Append(style.OrphanLines is > 0 || style.WidowLines is > 0 ? "\\widctlpar" : "\\nowidctlpar");
            if (style.OrphanLines is not (null or 0 or 2) || style.WidowLines is not (null or 0 or 2) ||
                (style.OrphanLines ?? style.WidowLines) != (style.WidowLines ?? style.OrphanLines))
                AddOnce(diagnostics, reported, "rtf.paragraph.pagination",
                    "RTF widow control keeps two lines on both sides; other widow and orphan counts were reduced to on or off.");
        }
        WriteTabStops(sb, style.TabStops);

        if (style.SpacingBefore != 0f)
            sb.Append("\\sb").Append(Twips(style.SpacingBefore));
        if (style.SpacingAfter != 0f)
            sb.Append("\\sa").Append(Twips(style.SpacingAfter));
    }

    /// <summary>
    /// Writes a paragraph's tab stops, each as its kind and leader words closed
    /// by <c>\tx</c> at its position from the left margin.
    /// </summary>
    private static void WriteTabStops(StringBuilder sb, ParagraphTabStops? stops)
    {
        if (stops is null)
            return;

        for (int i = 0; i < stops.Count; i++)
        {
            ParagraphTabStop stop = stops[i];
            int position = (int)Math.Round(stop.Position * 20d);
            if (position is <= 0 or > 400000)
                continue;

            switch (stop.Alignment)
            {
                case TabAlignment.Right: sb.Append("\\tqr"); break;
                case TabAlignment.Center: sb.Append("\\tqc"); break;
                case TabAlignment.Decimal: sb.Append("\\tqdec"); break;
            }

            switch (stop.Leader)
            {
                case ".": sb.Append("\\tldot"); break;
                case "-": sb.Append("\\tlhyph"); break;
                case "_": sb.Append("\\tlul"); break;
                case "·": sb.Append("\\tlmdot"); break;
            }

            sb.Append("\\tx").Append(position);
        }
    }

    /// <summary>
    /// Writes a paragraph's page break: <c>\page</c> in the text, or
    /// <c>\pagebb</c> when the paragraph is the first in the document or holds
    /// nothing but the shapes anchored to it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// RTF spells the same break both ways and Word and Writer honour both, but
    /// <c>\page</c> is the one a small reader is likeliest to know. It lives in
    /// the character stream, which any reader has to walk to get the text out at
    /// all, where <c>\pagebb</c> is a paragraph property that a reader not
    /// modelling paragraph properties steps over without a word. Emitting both
    /// was the other option and it is worse: a reader honouring both would be
    /// told to break twice for one break.
    /// </para>
    /// <para>
    /// The first paragraph takes <c>\pagebb</c> instead, because a <c>\page</c>
    /// at the head of the body is not a break between two things - there is
    /// nothing before it - and a reader that meets one draws a blank page the
    /// document never asked for. That is measured, not assumed: the same one-line
    /// document renders on two pages in Writer with <c>\page</c> and on one with
    /// <c>\pagebb</c>, because a break before the first paragraph is already
    /// satisfied. This codec's own layout ignores it there for the same reason,
    /// and its reader reads the word back, so the flag still survives the round
    /// trip rather than being quietly dropped.
    /// </para>
    /// <para>
    /// A paragraph of shapes alone takes <c>\pagebb</c> too: Writer keeps a
    /// <c>\page</c> waiting until text follows it, so the shapes stayed on the
    /// page before the break (<c>n818997.rtf</c>).
    /// </para>
    /// </remarks>
    private static void WritePageBreak(StringBuilder sb, ParagraphStyle style, bool asProperty)
    {
        if (style.PageBreakBefore)
        {
            sb.Append(asProperty ? "\\pagebb" : "\\page");
            return;
        }

        // RTF has no paragraph property for a column break, only the control
        // word, which a reader carries to the paragraph that follows it.
        if (style.ColumnBreakBefore)
            sb.Append("\\column");
    }

    /// <summary>
    /// Notes a page break on a paragraph that is not in the body flow: one in a
    /// header, a footer, or a shape's text.
    /// </summary>
    /// <remarks>
    /// There is no page for such a break to start. Running content is drawn on
    /// whatever page the body reached, and a shape's text is laid out inside the
    /// shape, so neither the format nor this codec's layout has anywhere to put
    /// one. The flag is dropped, and this note is what keeps the drop from being
    /// silent - a model can carry the bit there even though nothing can honour it.
    /// </remarks>
    private static void ReportBreakOutsideTheBody(
        ParagraphStyle style,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (!style.PageBreakBefore && !style.ColumnBreakBefore)
            return;

        AddOnce(
            diagnostics,
            reported,
            "rtf.pagebreak.dropped",
            "A page break on a header, footer, or shape paragraph was not written: " +
            "there is no page for it to start.");
    }

    /// <summary>
    /// Puts the paragraph mark's formatting in effect for the <c>\par</c> or
    /// <c>\cell</c> written next, which is what RTF formats a mark by. An empty
    /// paragraph is as tall as its mark: without it every blank line of a
    /// document set in 9 points came back 12 points tall
    /// (<c>tdf158978.rtf</c>).
    /// </summary>
    private static void WriteMarkFormat(
        StringBuilder sb,
        RichTextParagraph paragraph,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors)
    {
        InlineStyle mark = paragraph.MarkStyle;
        if (defaults.FontSizePoints != DocumentStyleDefaults.FallbackFontSizePoints &&
            (mark.FontSize is not float size || !float.IsFinite(size) || size <= 0))
            mark = mark with { FontSize = defaults.FontSizeOf(mark) };
        sb.Append(FormatControlWords(mark, fonts, colors));
    }

    private static void WriteRuns(
        StringBuilder sb,
        RichTextParagraph paragraph,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported,
        bool inNote = false)
    {
        int offset = 0;
        bool markWritten = false;
        IReadOnlyList<StyleRun> runs = paragraph.Runs;
        for (int index = 0; index < runs.Count; index++)
        {
            StyleRun run = runs[index];
            if (run.Style.Capitalization is TextCapitalization.Lowercase or TextCapitalization.Capitalize)
                AddOnce(diagnostics, reported, "rtf.text.transform", "Lowercase or capitalize display formatting was omitted.");
            string text = paragraph.Text.Substring(offset, run.Length);
            offset += run.Length;
            InlineStyle style = run.Style;
            // RTF's \plain resets the size to 12pt. Materialize a different
            // inherited size so it survives in every text destination.
            if (defaults.FontSizePoints != DocumentStyleDefaults.FallbackFontSizePoints &&
                (style.FontSize is not float size || !float.IsFinite(size) || size <= 0))
                style = style with { FontSize = defaults.FontSizeOf(style) };
            if (style.Note is not null && inNote)
            {
                AddOnce(diagnostics, reported, "rtf.note.nested", "A note inside a note was dropped: RTF cannot nest them.");
                continue;
            }

            // A tracked change is a group around the changed text stating it.
            string revision = style.Revision is TextRevision change
                ? RevisionWords(change, lists, diagnostics, reported)
                : string.Empty;
            bool markAsText = markWritten;
            markWritten = false;
            if (!inNote && index + 1 < runs.Count && EndsWithNoteMark(text, run.Style, runs[index + 1].Style) is int markLength)
            {
                text = text[..^markLength];
                markWritten = true;
            }

            if (text.Length == 0)
                continue;
            if (revision.Length > 0)
                sb.Append('{').Append(revision).Append(' ');
            WriteRunText(sb, text, style, lists, defaults, fonts, colors, resources, diagnostics, reported, markAsText);
            if (revision.Length > 0)
                sb.Append('}');
        }
    }

    /// <summary>
    /// The length of the custom mark <paramref name="text"/> ends with, when the
    /// run after it is a note citing that mark in the same raised formatting.
    /// </summary>
    /// <remarks>
    /// That is how a reader models raised text a <c>\footnote</c> follows without
    /// <c>\chftn</c>, as LibreOffice reads it: the text stays, and is the note's
    /// mark as well (tdf130817.rtf: "$" draws "$$"). Written as text and then
    /// again as the label, it came back twice; written once, in the note's own
    /// group just in front of it, it comes back as both.
    /// </remarks>
    private static int? EndsWithNoteMark(string text, InlineStyle style, InlineStyle next) =>
        next.Note is { CustomMark: { Length: > 0 } mark } &&
        text.EndsWith(mark, StringComparison.Ordinal) &&
        style.Note is null && style.Revision is null && next.Revision is null &&
        IsRaised(style) && style == next with { Note = null }
            ? mark.Length
            : null;

    private static bool IsRaised(InlineStyle style) =>
        style.Shift is { } shift && (shift.Position == BaselinePosition.AutoSuperscript ||
            shift.Position == BaselinePosition.Offset && shift.Offset > 0);

    /// <summary>
    /// The control words stating a tracked change. RTF has no word for a move
    /// or a formatting change: a move is written as the deletion or insertion it
    /// is made of, and a formatting change as accepted.
    /// </summary>
    private static string RevisionWords(
        TextRevision revision,
        RtfWriteLists lists,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (revision.Kind == RevisionKind.Format)
            AddOnce(diagnostics, reported, "rtf.revision.format", "Tracked formatting changes were written accepted: RTF states only insertions and deletions.");
        else if (revision.Moved)
            AddOnce(diagnostics, reported, "rtf.revision.move", "Tracked moves were written as deletions and insertions: RTF has no word for a move.");
        return lists.RevisionWords(revision);
    }

    private static void WriteRunText(
        StringBuilder sb,
        string text,
        InlineStyle style,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported,
        bool markAsText = false)
    {
        if (style.Note is DocumentNote note)
        {
            // The citation's character style wraps the note, which takes
            // the citation's formatting from the group it stands in.
            int noteStyleId = CanWriteCharacterStyle(style.CharacterStyle) ? lists.CharacterStyle(style.CharacterStyle!) : 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (noteStyleId != 0)
                    sb.Append("{\\cs").Append(noteStyleId).Append(' ');
                WriteNote(sb, note, style, lists, defaults, fonts, colors, resources, diagnostics, reported, markAsText && i == 0);
                if (noteStyleId != 0)
                    sb.Append('}');
            }
            return;
        }

        int styleId = CanWriteCharacterStyle(style.CharacterStyle) ? lists.CharacterStyle(style.CharacterStyle!) : 0;
        if (styleId != 0)
            sb.Append("{\\cs").Append(styleId).Append(' ');
        if (style.StyleReference is { ParagraphStyle: false } reference && CanWriteCharacterStyle(reference.StyleName))
        {
            lists.CharacterStyle(reference.StyleName);
            sb.Append("{\\field{\\*\\fldinst STYLEREF \"");
            AppendEscaped(sb, reference.StyleName);
            sb.Append('"');
            if (reference.FromBottom)
                sb.Append(" \\\\l");
            sb.Append("}{\\fldrslt ");
            WriteRun(sb, text, style with { StyleReference = null }, fonts, colors, resources, diagnostics, reported);
            sb.Append("}}");
        }
        else
        {
            if (style.StyleReference is not null)
                AddOnce(diagnostics, reported, "rtf.style-reference", "A style reference with an unsupported style name was written as saved text.");
            WriteRun(sb, text, style, fonts, colors, resources, diagnostics, reported);
        }
        if (styleId != 0)
            sb.Append('}');
    }

    private static bool CanWriteCharacterStyle(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == name.Trim() &&
        !System.Linq.Enumerable.Any(name, c => char.IsControl(c) || c is '"' or ';' or ',');

    /// <summary>
    /// Writes a citation as Word does: the label as a raised <c>\chftn</c>, then
    /// the <c>\footnote</c> group holding the note's paragraphs, each opened
    /// with <c>\pard\plain</c>, the first with its label again.
    /// <c>\ftnalt</c> makes it an endnote.
    /// </summary>
    /// <remarks>
    /// RTF has no word for a label the author typed. Word writes such a label as
    /// text in front of the group, without <c>\chftn</c>, and so does this, which
    /// a reader takes as text and a numbered note.
    /// </remarks>
    private static void WriteNote(
        StringBuilder sb,
        DocumentNote note,
        InlineStyle style,
        RtfWriteLists lists,
        DocumentStyleDefaults defaults,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported,
        bool markAsText = false)
    {
        string label = note.CustomMark is string mark ? EscapedText(mark) : "\\chftn";
        string format = FormatControlWords(style with { Note = null }, fonts, colors);

        // The note's group goes inside one carrying the citation's formatting,
        // as LibreOffice writes it: a reader takes the citation's formatting
        // from the group the note stands in, and with the note beside the label
        // the citation came back unraised and uncoloured. A raised citation's
        // label is drawn in that formatting; any other is raised on its own.
        // A custom mark that is also the text in front of the note is written
        // once, as that text (see EndsWithNoteMark).
        bool raisedCitation = (note.CustomMark is null || markAsText) && IsRaised(style);
        sb.Append('{').Append(format);
        if (raisedCitation)
            sb.Append(' ').Append(label);
        else
            sb.Append("{\\super ").Append(label).Append('}');
        sb.Append("{\\footnote");
        if (note.Kind == NoteKind.Endnote)
            sb.Append("\\ftnalt");

        var references = lists.RegisterFlow(note.Paragraphs);
        for (int i = 0; i < note.Paragraphs.Count; i++)
        {
            RichTextParagraph paragraph = note.Paragraphs[i];
            if (i > 0)
                sb.Append("\\par");
            sb.Append("\\pard\\plain");
            WriteParagraphProperties(sb, paragraph.Style, colors, diagnostics, reported);
            RtfWriteLists.WriteReference(sb, references, i);
            sb.Append(' ');
            // A label the author typed is the note's own text, which a reader
            // keeps: only a numbered note's is left out on reading.
            if (i == 0 && note.CustomMark is null)
                sb.Append("{\\super ").Append(label).Append("} ");
            WriteRuns(sb, paragraph, lists, defaults, fonts, colors, resources, diagnostics, reported, inNote: true);
        }

        sb.Append("}}");
    }

    private static string EscapedText(string text)
    {
        var escaped = new StringBuilder();
        AppendEscaped(escaped, text);
        return escaped.ToString();
    }

    private static void WriteRun(
        StringBuilder sb,
        string text,
        InlineStyle style,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (style.PageField is { } page)
        {
            if (page.Kind != PageFieldKind.SectionPageCount && page.Adjust == 0 && page.Format == ListNumberFormat.Decimal && !page.FollowsPageFormat)
            {
                sb.Append("{\\field{\\*\\fldinst ")
                    .Append(page.Kind == PageFieldKind.PageNumber ? "PAGE" : "NUMPAGES")
                    .Append("}{\\fldrslt ");
                WriteStyledText(sb, text, style with { PageField = null }, fonts, colors);
                sb.Append("}}");
                return;
            }
            AddOnce(diagnostics, reported, "rtf.page-field", "A page field with an unsupported format or adjustment was written as its saved text.");
        }

        if (style.Shift is { } shift &&
            shift.Scale != (shift.Position == BaselinePosition.Offset ? 1 : BaselineShift.DefaultScale))
            AddOnce(diagnostics, reported, "rtf.text.position", "A custom baseline scale was approximated by native RTF baseline formatting.");

        if (style.Image is InlineImage image)
        {
            WriteImageRun(sb, text, image, style, fonts, colors, resources, diagnostics, reported);
            return;
        }

        // The reader's rule, applied on the way out as well. Without it a
        // javascript: or file: target reached the HYPERLINK field and
        // nothing said so.
        if (!string.IsNullOrEmpty(style.LinkHref) && !DocumentLinkTarget.IsAllowed(style.LinkHref))
        {
            AddOnce(
                diagnostics,
                reported,
                "rtf.link",
                "A hyperlink with a disallowed or relative target was written as plain text.");
            WriteStyledText(sb, text, style, fonts, colors);
            return;
        }

        if (!string.IsNullOrEmpty(style.LinkHref))
        {
            // A fragment is not a URL, and RTF does not spell it as one: the
            // field takes the \l switch and a bookmark name. Writing "#name"
            // into the quotes instead would produce a target a word processor
            // reads as an address, which is how this codec used to emit one and
            // why its own reader could not recognise Word's.
            bool local = style.LinkHref[0] == '#';
            string target = local ? style.LinkHref[1..] : style.LinkHref;

            sb.Append("{\\field{\\*\\fldinst{HYPERLINK ");
            if (local)
                sb.Append("\\\\l ");
            sb.Append('\"');
            AppendEscaped(sb, target);
            sb.Append("\"}}{\\fldrslt ");
            WriteStyledText(sb, text, style, fonts, colors);
            sb.Append("}}");
            return;
        }

        WriteStyledText(sb, text, style, fonts, colors);
    }

    /// <summary>
    /// Writes an image run as an RTF <c>\pict</c> destination. RTF names only a
    /// few picture encodings; bytes in any other format are dropped with a
    /// diagnostic rather than written under a label that would misdescribe them.
    /// </summary>
    private static void WriteImageRun(
        StringBuilder sb,
        string text,
        InlineImage image,
        InlineStyle style,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image,
                resources,
                DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data,
                out string? contentType,
                out string? denial))
        {
            AddOnce(
                diagnostics,
                reported,
                "rtf.image.omitted",
                "A picture was left out of the RTF output because " + denial + ".");
            WriteStyledText(sb, text.Replace(InlineImage.PlaceholderText, string.Empty, StringComparison.Ordinal), style, fonts, colors);
            return;
        }

        ReadOnlyMemory<byte> original = data;
        string? blip = PictureControlWord(ref data, contentType);
        bool converted = blip is not null && PictureControlWord(contentType) is null;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != InlineImage.Placeholder)
                continue;

            if (i > start)
                WriteStyledText(sb, text[start..i], style, fonts, colors);

            if (blip is null)
            {
                AddOnce(
                    diagnostics,
                    reported,
                    "rtf.image.format",
                    "RTF carries only PNG and JPEG pictures; an image in another format was dropped.");
            }
            else
            {
                // The picture's run keeps the formatting it stands in - its
                // font, its raise - which a reader takes from the group around it.
                string format = FormatControlWords(style with { Image = null }, fonts, colors);
                if (format.Length > 0)
                    sb.Append('{').Append(format).Append(' ');
                // A converted picture keeps its own bytes as the alternative that
                // readers of \shppict skip, so nothing of it is lost.
                if (converted)
                    sb.Append("{\\*\\shppict");
                WritePicture(sb, image, data, blip);
                if (converted)
                {
                    sb.Append("}{\\nonshppict");
                    WritePicture(sb, image, original, blip);
                    sb.Append('}');
                }
                if (format.Length > 0)
                    sb.Append('}');
            }

            start = i + 1;
        }

        if (start < text.Length)
            WriteStyledText(sb, text[start..], style, fonts, colors);
    }

    /// <summary>
    /// The <c>\pict</c> a floating picture's shape carries as its <c>pib</c>
    /// property, or null when the picture cannot be written.
    /// </summary>
    /// <remarks>
    /// The picture used to be written into its paragraph's text, which kept it
    /// but not where it stood: read back, it was an inline picture, one more
    /// character in a paragraph that had none. As the shape's blip it stays a
    /// shape, which is how Word and LibreOffice write one.
    /// </remarks>
    private static string? FloatingPicture(
        DocumentShape shape,
        InlineImage image,
        DocumentConversionContext resources,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported)
    {
        if (!DocumentResourceGate.TryTakeEncodedBytes(
                image,
                resources,
                DocumentResourceOperations.ByteTransfer,
                out ReadOnlyMemory<byte> data,
                out string? contentType,
                out string? denial))
        {
            AddOnce(
                diagnostics,
                reported,
                "rtf.image.omitted",
                "A picture was left out of the RTF output because " + denial + ".");
            return null;
        }

        string? blip = PictureControlWord(ref data, contentType);
        if (blip is null)
        {
            AddOnce(
                diagnostics,
                reported,
                "rtf.image.format",
                "RTF carries only PNG and JPEG pictures; an image in another format was dropped.");
            return null;
        }

        // The frame's box is the size it draws at, which is what the shape holds
        // rather than the image.
        var picture = new StringBuilder();
        WritePicture(picture, image.WithSize(shape.Width, shape.Height), data, blip);
        return picture.ToString();
    }

    private static void WritePicture(
        StringBuilder sb,
        InlineImage image,
        ReadOnlyMemory<byte> payload,
        string blip)
    {
        sb.Append("{\\pict").Append(blip);
        if (DocumentImageFormats.ReadPixelDimensions(payload.Span) is (int pixelWidth, int pixelHeight) &&
            pixelWidth > 0 && pixelHeight > 0)
        {
            sb.Append("\\picw").Append(pixelWidth);
            sb.Append("\\pich").Append(pixelHeight);
        }

        // Only the dimensions the picture states. A missing goal is RTF's way
        // of saying "the picture's own size" (\picw and \pich, which are just
        // above), and it is how a picture sized automatically came in: writing
        // the resolved size instead fixed it at that size on the way back.
        if (image.Width is double width && double.IsFinite(width) && width > 0)
            AppendGoal(sb, "\\picwgoal", "\\picscalex", width);
        if (image.Height is double height && double.IsFinite(height) && height > 0)
            AppendGoal(sb, "\\pichgoal", "\\picscaley", height);

        sb.Append(' ');
        ReadOnlySpan<byte> data = payload.Span;
        foreach (byte value in data)
            sb.Append(HexDigits[value >> 4]).Append(HexDigits[value & 0x0F]);

        sb.Append('}');
    }

    /// <summary>
    /// Writes a picture dimension as a goal in twips and, where whole twips
    /// cannot say it, a scale in percent beside it.
    /// </summary>
    /// <remarks>
    /// A reader draws a picture at goal × scale / 100 twips, so a size a source
    /// gave through a scale (473.258 points: 22012 twips at 43 %) is no whole
    /// number of twips, and a re-save moved it. The pair nearest the size is kept,
    /// preferring the plain goal at 100 % whenever that is already exact.
    /// </remarks>
    private static void AppendGoal(StringBuilder sb, string goalWord, string scaleWord, double points)
    {
        // The size in units of goal × scale: twentieths of a point, hundredths.
        double target = points * 2000d;
        int bestGoal = (int)Math.Clamp(Math.Round(points * 20d), 1, 31680);
        int bestScale = 100;
        double bestError = Math.Abs(bestGoal * 100d - target);
        for (int scale = 1; scale <= 1000 && bestError > 0.5; scale++)
        {
            double goal = Math.Round(target / scale);
            if (goal is < 1 or > 31680)
                continue;
            double error = Math.Abs(goal * scale - target);
            if (error < bestError - 1e-9)
                (bestGoal, bestScale, bestError) = ((int)goal, scale, error);
        }

        sb.Append(goalWord).Append(bestGoal);
        if (bestScale != 100)
            sb.Append(scaleWord).Append(bestScale);
    }

    private static string? PictureControlWord(string contentType) =>
        contentType.ToLowerInvariant() switch
        {
            "image/png" => "\\pngblip",
            "image/jpeg" or "image/jpg" => "\\jpegblip",
            _ => null,
        };

    /// <summary>
    /// The blip a picture is written under, converting <paramref name="data"/> to
    /// PNG when its own format is one RTF has no blip for.
    /// </summary>
    /// <remarks>
    /// A GIF or BMP used to be dropped. LibreOffice writes any bitmap it cannot
    /// name as a PNG, and so does this, through the image codecs the host
    /// registered; without them, or when the bytes do not decode, the picture is
    /// still dropped.
    /// </remarks>
    private static string? PictureControlWord(ref ReadOnlyMemory<byte> data, string contentType)
    {
        if (PictureControlWord(contentType) is string blip)
            return blip;
        if (!BImageCodecs.IsRegistered)
            return null;

        try
        {
            using BBitmap bitmap = BBitmap.Decode(data.Span);
            if (bitmap.Width <= 0 || bitmap.Height <= 0)
                return null;
            data = EmfRasterizer.EncodePng(bitmap);
            return "\\pngblip";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static void AddOnce(
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> reported,
        string code,
        string message)
    {
        if (reported.Add(code))
            diagnostics.Add(DocumentDiagnostic.Warning(code, message));
    }

    private const string HexDigits = "0123456789abcdef";

    private static void WriteStyledText(
        StringBuilder sb,
        string text,
        InlineStyle style,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors)
    {
        string format = FormatControlWords(style, fonts, colors);
        if (format.Length == 0)
        {
            AppendEscaped(sb, text);
            return;
        }

        sb.Append('{').Append(format).Append(' ');
        AppendEscaped(sb, text);
        sb.Append('}');
    }

    private static string FormatControlWords(
        InlineStyle style,
        ResourceTable<string> fonts,
        ResourceTable<BColor> colors)
    {
        var b = new StringBuilder();
        if (style.Bold) b.Append("\\b");
        if (style.Italic) b.Append("\\i");
        if (style.Underline) b.Append("\\ul");
        if (style.Strikethrough) b.Append("\\strike");
        if (style.Hidden) b.Append("\\v");
        if (style.Capitalization == TextCapitalization.AllCaps) b.Append("\\caps");
        else if (style.Capitalization == TextCapitalization.SmallCaps) b.Append("\\scaps");
        if (style.FontFamily is not null)
            b.Append("\\f").Append(fonts.IndexOf(style.FontFamily));
        if (style.FontSize.HasValue)
            b.Append("\\fs").Append((int)Math.Round(style.FontSize.Value * 2f));
        if (style.Shift is { } shift)
        {
            if (shift.Position == BaselinePosition.AutoSuperscript)
                b.Append("\\super");
            else if (shift.Position == BaselinePosition.AutoSubscript)
                b.Append("\\sub");
            else if (double.IsFinite(shift.Offset))
            {
                double halfPoints = Math.Round(shift.Offset * (style.FontSize ?? 12f) * 2);
                b.Append(halfPoints < 0 ? "\\dn" : "\\up")
                    .Append((int)Math.Clamp(Math.Abs(halfPoints), 0, 31680));
            }
        }
        if (!style.Foreground.IsEmpty)
            b.Append("\\cf").Append(colors.IndexOf(style.Foreground));
        if (!style.Background.IsEmpty)
            b.Append("\\highlight").Append(colors.IndexOf(style.Background));
        return b.ToString();
    }

    private static void AppendEscaped(StringBuilder sb, string text, bool fontName = false)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case ';' when fontName: sb.Append("\\u59?"); break;
                case '\\': sb.Append("\\\\"); break;
                case '{': sb.Append("\\{"); break;
                case '}': sb.Append("\\}"); break;
                case '\t': sb.Append("\\tab "); break;
                case (char)0x2028: sb.Append("\\line "); break;
                default:
                    if (c is >= (char)0x20 and <= (char)0x7E)
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        int n = c > 32767 ? c - 65536 : c;
                        sb.Append("\\u").Append(n.ToString(CultureInfo.InvariantCulture)).Append('?');
                    }

                    break;
            }
        }
    }

    private static int Twips(float points) => (int)Math.Round(points * 20f);

    private sealed class ResourceTable<T>(IEqualityComparer<T> comparer)
        where T : notnull
    {
        // Index 0 is reserved (default font / auto color); interned entries start at 1.
        private readonly Dictionary<T, int> _index = new(comparer);
        private readonly List<T> _ordered = [];

        public IReadOnlyList<T> Ordered => _ordered;

        public void Intern(T value)
        {
            if (_index.ContainsKey(value))
                return;
            _ordered.Add(value);
            _index[value] = _ordered.Count; // 1-based (0 reserved)
        }

        public int IndexOf(T value) => _index.TryGetValue(value, out int i) ? i : 0;
    }
}
