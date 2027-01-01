using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Docx;

/// <summary>
/// The parts of a DOCX that decide where text lands rather than what it says:
/// the document's defaults, the page's grid and line numbers, breaks that a
/// property cannot state, drop caps, and objects set in a line of text.
/// </summary>
public static partial class DocxWriter
{
    /// <summary>
    /// The <c>w:docDefaults</c>, or null where there is nothing to state: the font
    /// and size of text that has none of its own, and the widow and orphan control
    /// a <c>w:pPrDefault</c> turns on by being there
    /// (<see cref="DocxStyles.HasParagraphDefaults"/>).
    /// </summary>
    /// <remarks>
    /// A DOCX that leaves them out falls back to one of two fonts: 10 point Times
    /// New Roman with a <c>w:rPrDefault</c> and 11 point Calibri without. Text
    /// read from a DOCX that relied on one relies on the same one again, since a
    /// value stated here comes back as the text's own. Any other default is
    /// stated: the text of an RTF or ODT would otherwise open in a font and size
    /// it never had.
    /// </remarks>
    private static XElement? BuildDocumentDefaults(RichTextDocument document, DocxWriteContext context)
    {
        DocumentStyleDefaults defaults = document.StyleDefaults;
        XNamespace w = DocxNamespaces.Wordprocessing;
        XElement? runs = NamesNoFont(defaults) || FallsBackToCalibri(document)
            ? null
            : new XElement(w + "rPrDefault", BuildDefaultRunProperties(defaults, "Times New Roman", 10, context));
        XElement? paragraphs = defaults.WidowOrphanLines >= 2 ? new XElement(w + "pPrDefault") : null;
        return runs is null && paragraphs is null ? null : new XElement(w + "docDefaults", runs, paragraphs);
    }

    /// <summary>Whether a document says nothing about fonts, as Markdown or a CSV does, and the program may choose.</summary>
    private static bool NamesNoFont(DocumentStyleDefaults defaults) =>
        string.IsNullOrWhiteSpace(defaults.FontFamily) && defaults.FontSizePoints == DocumentStyleDefaults.FallbackFontSizePoints;

    /// <summary>
    /// Whether the document is written without a <c>w:rPrDefault</c> and so falls
    /// back to 11 point Calibri: no text relies on another font or size, and the
    /// family is Calibri or some text relies on the 11 points. A family or size
    /// that differs is every text's own then, and is stated in the default
    /// paragraph style (<see cref="BuildDefaultParagraphStyle"/>).
    /// </summary>
    private static bool FallsBackToCalibri(RichTextDocument document)
    {
        DocumentStyleDefaults defaults = document.StyleDefaults;
        bool calibri = string.IsNullOrWhiteSpace(defaults.FontFamily) || defaults.FontFamily == "Calibri";
        bool eleven = Math.Abs(defaults.FontSizePoints - 11) < 0.001f;
        bool familyImplied = AnyText(document, style => string.IsNullOrWhiteSpace(style.FontFamily));
        bool sizeImplied = AnyText(document, style => style.FontSize is null);
        return (calibri || !familyImplied) && (eleven || !sizeImplied) && (calibri || sizeImplied);
    }

    /// <summary>Whether any body text's formatting meets <paramref name="condition"/>.</summary>
    private static bool AnyText(RichTextDocument document, Func<InlineStyle, bool> condition) =>
        document.Paragraphs.Any(paragraph => paragraph.Runs.Any(run => condition(run.Style)));

    /// <summary>The default font and size as run properties, without what the document falls back to anyway; null for neither.</summary>
    private static XElement? BuildDefaultRunProperties(
        DocumentStyleDefaults defaults, string fallbackFamily, float fallbackSize, DocxWriteContext context)
    {
        XNamespace w = DocxNamespaces.Wordprocessing;
        var properties = new XElement(w + "rPr");
        string family = defaults.FontFamily is null ? string.Empty : XmlText(defaults.FontFamily, context);
        if (!string.IsNullOrWhiteSpace(family) && family != fallbackFamily)
            properties.Add(new XElement(w + "rFonts", WordAttribute("ascii", family), WordAttribute("hAnsi", family)));
        if (Math.Abs(defaults.FontSizePoints - fallbackSize) > 0.001f)
        {
            int halfPoints = Math.Max(1, (int)Math.Round(defaults.FontSizePoints * 2));
            properties.Add(new XElement(w + "sz", WordAttribute("val", halfPoints.ToString(CultureInfo.InvariantCulture))));
            context.UnstatedFontSize = halfPoints / 2f;
        }

        return properties.HasElements ? properties : null;
    }

    /// <summary>The default paragraph style stating what a document without a <c>w:rPrDefault</c> does not fall back to, or null.</summary>
    private static XElement? BuildDefaultParagraphStyle(RichTextDocument document, DocxWriteContext context)
    {
        if (NamesNoFont(document.StyleDefaults) || !FallsBackToCalibri(document) ||
            BuildDefaultRunProperties(document.StyleDefaults, "Calibri", 11, context) is not XElement properties)
            return null;

        XNamespace w = DocxNamespaces.Wordprocessing;
        return new XElement(w + "style", WordAttribute("type", "paragraph"), WordAttribute("default", "1"), WordAttribute("styleId", "Default"),
            new XElement(w + "name", WordAttribute("val", context.ParagraphStyles.ContainsKey("Normal") ? "Default" : "Normal")),
            properties);
    }

    /// <summary>
    /// The compatibility switches the layout depends on. Collapsed paragraph
    /// spacing is a DOCX's default, so only a document laid out the way a DOCX
    /// is and without it turns it off.
    /// </summary>
    private static void AddCompatibility(RichTextDocument document, DocxWriteContext context)
    {
        DocumentStyleDefaults defaults = document.StyleDefaults;
        if (defaults.ShrinksJustifiedLines)
            context.AddSettings(shrinksJustifiedLines: true);
        if (defaults.ConsolidatesSpaceAboveAtPageTop && !defaults.CollapsesParagraphSpacing)
            context.AddSettings(noParagraphSpacingCollapse: true);
        if (document.Sections.Count > 0 && document.Sections.All(section => section.DontBalanceColumns) &&
            document.Sections.Any(section => section.ColumnCount > 1))
            context.AddSettings(noColumnBalance: true);
    }

    /// <summary>The page's <c>w:lnNumType</c>, the reverse of <see cref="DocxSections.ReadLineNumbering"/>.</summary>
    private static XElement? BuildLineNumbering(LineNumbering? numbering)
    {
        if (numbering is null || numbering.CountBy < 1)
            return null;

        var element = new XElement(DocxNamespaces.Wordprocessing + "lnNumType",
            WordAttribute("countBy", numbering.CountBy.ToString(CultureInfo.InvariantCulture)));
        if (numbering.Start > 1)
            element.Add(WordAttribute("start", (numbering.Start - 1).ToString(CultureInfo.InvariantCulture)));
        if (numbering.Distance is double distance && distance > 0)
            element.Add(WordAttribute("distance", Twips(distance)));
        element.Add(WordAttribute("restart", numbering.Restart switch
        {
            LineNumberRestart.NewSection => "newSection",
            LineNumberRestart.Continuous => "continuous",
            _ => "newPage",
        }));
        return element;
    }

    /// <summary>
    /// The page's <c>w:docGrid</c>. DOCX states a pitch; the lines and their
    /// centring follow from the page. A character grid keeps its rows only.
    /// </summary>
    private static XElement? BuildDocumentGrid(TextGrid? grid) =>
        grid is not { IsUsable: true }
            ? null
            : new XElement(DocxNamespaces.Wordprocessing + "docGrid",
                WordAttribute("type", "lines"), WordAttribute("linePitch", Twips(grid.Pitch)));

    /// <summary>
    /// Whether the page break that opens body paragraph <paramref name="index"/>
    /// is written as a break ending the paragraph before it. Word up to 2010
    /// keeps a paragraph's space above under <c>w:pageBreakBefore</c>, and the
    /// model says this one's is dropped, as it is below a break a run states
    /// (tdf153964_topMarginAfterBreak14.docx).
    /// </summary>
    private static bool BreaksInParagraphBefore(RichTextDocument document, int index, DocxWriteContext context)
    {
        if (context.InBand || context.InNote || document.StyleDefaults.ShrinksJustifiedLines ||
            index <= 0 || index >= document.ParagraphCount)
            return false;

        ParagraphStyle style = document.Paragraphs[index].Style;
        return style.PageBreakBefore && !style.PageBreakKeepsSpaceAbove && style.DropCap is null &&
            (style.SpacingBefore > 0 || EndsSection(document, index)) &&
            !(style.StyleName is { } name && context.ParagraphStyles.TryGetValue(name, out var named) && named.Style.Paragraph.PageBreakBefore) &&
            InPlainBodyFlow(document, index) && CanEndInBreak(document, index - 1);
    }

    /// <summary>
    /// The break a run at the end of body paragraph <paramref name="index"/>
    /// states for the block after it, or null: a table's, which has no property
    /// of its own to state one, or a paragraph's that
    /// <see cref="BreaksInParagraphBefore"/>.
    /// </summary>
    private static string? BreakAfter(RichTextDocument document, int index, DocxWriteContext context)
    {
        if (context.InBand || context.InNote || !InPlainBodyFlow(document, index) || !CanEndInBreak(document, index))
            return null;
        if (DocumentTable.StartingAt(document.Tables, index + 1) is not DocumentTable table)
            return BreaksInParagraphBefore(document, index + 1, context) ? "page" : null;

        // The first cell's paragraph says it already, or no break is asked for.
        if (document.Paragraphs[index + 1].Style.PageBreakBefore)
            return null;
        string? kind = table.PageBreakBefore ? "page" : table.ColumnBreakBefore && document.Paragraphs[index].Length > 0 ? "column" : null;
        if (kind is not null)
            context.WrittenTableBreaks.Add(table);
        return kind;
    }

    private static bool InPlainBodyFlow(RichTextDocument document, int index) =>
        !document.Tables.Any(table => table.ParagraphIndex <= index && index < table.ParagraphEnd);

    /// <summary>
    /// Whether a paragraph's end is a place for a break: in the body's flow, and
    /// not where a section's properties already start the page.
    /// </summary>
    private static bool CanEndInBreak(RichTextDocument document, int index) =>
        InPlainBodyFlow(document, index) &&
        (!EndsSection(document, index) ||
            DocumentSection.Containing(document.Sections, index + 1) is { BreakType: SectionBreakType.Continuous });

    /// <summary>
    /// The paragraph a drop cap is written as: its opening characters in a
    /// frame of their own (<c>w:framePr w:dropCap</c>), ahead of the paragraph
    /// they open, which is what the reader joins back together.
    /// </summary>
    private static XElement BuildDropCap(RichTextParagraph head, DropCap dropCap, DocxWriteContext context)
    {
        XElement element = BuildParagraph(
            head.WithParagraphStyle(head.Style with { DropCap = null, PageBreakBefore = false, ColumnBreakBefore = false, List = null, ListKind = ListKind.None }), context);
        XElement properties = PropertiesOf(element);
        var frame = new XElement(DocxNamespaces.Wordprocessing + "framePr",
            WordAttribute("dropCap", dropCap.InMargin ? "margin" : "drop"),
            WordAttribute("lines", dropCap.SpannedLines.ToString(CultureInfo.InvariantCulture)),
            dropCap.Distance > 0 ? WordAttribute("hSpace", Twips((double)dropCap.Distance)) : null,
            WordAttribute("wrap", "around"),
            WordAttribute("vAnchor", "text"),
            WordAttribute("hAnchor", dropCap.InMargin ? "page" : "text"));

        // w:framePr is 5th in CT_PPr, after w:pStyle, w:keepNext, w:keepLines and w:pageBreakBefore.
        XElement? before = properties.Elements().LastOrDefault(child =>
            child.Name.LocalName is "pStyle" or "keepNext" or "keepLines" or "pageBreakBefore");
        if (before is null)
            properties.AddFirst(frame);
        else
            before.AddAfterSelf(frame);
        return element;
    }

    /// <summary>
    /// The runs of the shapes that stand in paragraph <paramref name="index"/>'s
    /// line as characters, each with the offset in its text it stands at. The
    /// members of one group share a place, so they are written as one drawing.
    /// </summary>
    private static List<(int Offset, XElement Run)> BuildSlotRuns(IEnumerable<DocumentShape> shapes, DocxWriteContext context)
    {
        var runs = new List<(int, XElement)>();
        foreach (var place in shapes
            .Where(static shape => shape.CharacterSlot is not null)
            .GroupBy(static shape => shape.GroupNumber > 0 ? (object)(shape.GroupNumber, shape.CharacterSlot!.Offset) : shape))
        {
            DocumentShape[] members = [.. place];
            ShapeCharacterSlot slot = members[0].CharacterSlot!;
            var graphics = new List<XElement>();
            foreach (DocumentShape member in members)
            {
                if (BuildShapeGraphic(member, context, grouped: members[0].GroupNumber > 0) is XElement graphic)
                    graphics.Add(graphic);
            }
            if (graphics.Count == 0)
                continue;

            XElement run = members[0].GroupNumber > 0
                ? BuildInlineRun(slot.Width, slot.Height, default, BuildGroup(graphics, slot.Width, slot.Height), context)
                : BuildInlineRun(
                    members[0].Width, members[0].Height,
                    new TableCellPadding(
                        members[0].OffsetX, members[0].OffsetY,
                        Math.Max(0, slot.Width - members[0].OffsetX - members[0].Width),
                        Math.Max(0, slot.Height - members[0].OffsetY - members[0].Height)),
                    graphics[0], context);
            runs.Add((slot.Offset, run));
        }

        return runs;
    }

    /// <summary>A <c>wpg:wgp</c> whose child space is its box in EMU, so members keep the places they were read at.</summary>
    private static XElement BuildGroup(IEnumerable<XElement> members, double width, double height) =>
        new(DocxNamespaces.WordGroup + "wgp",
            new XElement(DocxNamespaces.WordGroup + "cNvGrpSpPr"),
            new XElement(DocxNamespaces.WordGroup + "grpSpPr",
                new XElement(DocxNamespaces.Drawing + "xfrm",
                    Point("off", 0, 0), Extent("ext", width, height), Point("chOff", 0, 0), Extent("chExt", width, height))),
            members);

    private static XElement Point(string name, double x, double y) =>
        new(DocxNamespaces.Drawing + name, new XAttribute("x", PointsToEmu(x)), new XAttribute("y", PointsToEmu(y)));

    private static XElement Extent(string name, double width, double height) =>
        new(DocxNamespaces.Drawing + name, new XAttribute("cx", PointsToEmu(width)), new XAttribute("cy", PointsToEmu(height)));

    private static XElement BuildInlineRun(double width, double height, TableCellPadding effect, XElement graphic, DocxWriteContext context)
    {
        string id = context.NextDrawingId().ToString(CultureInfo.InvariantCulture);
        return new XElement(DocxNamespaces.Wordprocessing + "r",
            new XElement(DocxNamespaces.Wordprocessing + "drawing",
                new XElement(DocxNamespaces.WordDrawing + "inline",
                    new XAttribute("distT", "0"), new XAttribute("distB", "0"), new XAttribute("distL", "0"), new XAttribute("distR", "0"),
                    new XElement(DocxNamespaces.WordDrawing + "extent",
                        new XAttribute("cx", PointsToEmu(width)), new XAttribute("cy", PointsToEmu(height))),
                    BuildEffectExtent(effect),
                    new XElement(DocxNamespaces.WordDrawing + "docPr", new XAttribute("id", id), new XAttribute("name", "Shape " + id)),
                    new XElement(DocxNamespaces.Drawing + "graphic",
                        new XElement(DocxNamespaces.Drawing + "graphicData", new XAttribute("uri", graphic.Name.NamespaceName), graphic)))));
    }

    /// <summary>The room an object's effects take round its extent, or null for none.</summary>
    private static XElement? BuildEffectExtent(TableCellPadding effect) =>
        effect == default
            ? null
            : new XElement(DocxNamespaces.WordDrawing + "effectExtent",
                new XAttribute("l", PointsToEmu(effect.Left)), new XAttribute("t", PointsToEmu(effect.Top)),
                new XAttribute("r", PointsToEmu(effect.Right)), new XAttribute("b", PointsToEmu(effect.Bottom)));
}
