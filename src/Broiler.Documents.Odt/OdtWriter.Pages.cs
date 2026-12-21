using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Odt;

/// <summary>
/// The page styles a document is written with: a <c>style:master-page</c> and
/// <c>style:page-layout</c> for each page the model says the text is set on.
/// </summary>
/// <remarks>
/// ODF has no section that carries a page. A page style belongs to a paragraph
/// or table, whose style names it as <c>style:master-page-name</c>, and lasts
/// until the next block that names one; what follows its first page is the
/// master page's <c>style:next-style-name</c>. So the model's sections are
/// turned round here: each one that starts a page gives its first block a page
/// style, and its <see cref="PageStyleSequence"/> becomes a chain of them.
/// </remarks>
public static partial class OdtWriter
{
    /// <summary>One page style to write.</summary>
    private sealed class MasterPage(string name, string layout, PageGeometry? page, RunningContent running, ShapeFill? background, string? usage)
    {
        public string Name { get; } = name;
        public string Layout { get; } = layout;
        public PageGeometry? Page { get; } = page;
        public RunningContent Running { get; } = running;
        public ShapeFill? Background { get; } = background;

        /// <summary>The layout's <c>style:page-usage</c>: the pages it may stand on, or null for all.</summary>
        public string? Usage { get; } = usage;

        /// <summary>The page style of the page after one in this style, or null where it is this one.</summary>
        public MasterPage? Next { get; set; }
    }

    /// <summary>The page style a block starts, and the number its first page takes.</summary>
    private sealed record PageStart(string MasterPage, int? Number)
    {
        /// <summary>
        /// States the start on the block's properties. Naming a page style is
        /// the page break, so the block states no other.
        /// </summary>
        public void Describe(XElement properties)
        {
            properties.Attribute(OdtNamespaces.Fo + "break-before")?.Remove();
            if (Number is int number)
                properties.SetAttributeValue(OdtNamespaces.Style + "page-number", number.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>True when the document was laid out on page styles, as every ODT is that uses more than one.</summary>
    private static bool StatesPageStyles(RichTextDocument document) =>
        document.Sections.Any(section => section.PageStyles is not null);

    /// <summary>True for a section whose first block starts a page style: it opens a page after the document's first.</summary>
    private static bool StartsPageStyle(DocumentSection section) =>
        section.ParagraphIndex > 0 && !section.Hidden && section.Page is not null &&
        section.BreakType is SectionBreakType.NextPage or SectionBreakType.EvenPage or SectionBreakType.OddPage;

    private static string? PageUsage(SectionBreakType breakType) => breakType switch
    {
        SectionBreakType.EvenPage => "left",
        SectionBreakType.OddPage => "right",
        _ => null,
    };

    /// <summary>
    /// Settles the page styles to write and the blocks that start them, and
    /// returns the document with each paragraph that starts one as an instance
    /// of its own: the body is written paragraph by paragraph, and the same
    /// instance can stand in several places.
    /// </summary>
    private static RichTextDocument PlanPages(RichTextDocument document, OdtWriteContext context)
    {
        DocumentSection[] sections = [.. document.Sections.OrderBy(section => section.ParagraphIndex)];
        var written = new Dictionary<string, MasterPage>(StringComparer.Ordinal);
        var styles = new Dictionary<PageStyle, int>(ReferenceEqualityComparer.Instance);

        DocumentSection? first = sections.FirstOrDefault(section => section.ParagraphIndex == 0);
        MasterPage opening = first?.PageStyles is PageStyleSequence { Styles.Count: > 0 } chain
            ? MasterFor(chain, 0, PageUsage(first.BreakType), first.Page)
            : Add(OnColumn(first?.Page) ?? PageOf(document),
                first is null ? document.RunningContent : document.RunningContentFor(first), document.PageBackground, null);

        RichTextParagraph[] paragraphs = [.. document.Paragraphs];
        bool changed = false;
        if (first?.PageNumberStart is int openingNumber)
        {
            // The number belongs to the first block the reader sees on a page,
            // which is the first one outside a hidden section.
            int index = 0;
            while (index < paragraphs.Length && DocumentSection.Containing(document.Sections, index) is { Hidden: true } hidden)
                index = hidden.ParagraphEnd;
            Start(index, new PageStart(opening.Name, openingNumber));
        }

        foreach (DocumentSection section in sections)
        {
            if (!StartsPageStyle(section) || section.ParagraphIndex >= paragraphs.Length)
                continue;
            MasterPage master = section.PageStyles is PageStyleSequence { Styles.Count: > 0 } sequence
                ? MasterFor(sequence, 0, PageUsage(section.BreakType), section.Page)
                : Add(OnColumn(section.Page), document.RunningContentFor(section), document.PageBackground, PageUsage(section.BreakType));
            Start(section.ParagraphIndex, new PageStart(master.Name, section.PageNumberStart));
        }

        if (!changed)
            return document;
        return RichTextDocument.FromParagraphs(paragraphs)
            .WithRunningContent(document.RunningContent)
            .WithShapes(document.Shapes)
            .WithPageGeometry(document.PageGeometry)
            .WithTables(document.Tables)
            .WithStyleDefaults(document.StyleDefaults)
            .WithSections(document.Sections)
            .WithPageBackground(document.PageBackground)
            .WithNoteNumbering(document.NoteNumbering)
            .WithShowsRevisions(document.ShowsRevisions);

        void Start(int index, PageStart start)
        {
            if (index >= paragraphs.Length)
                return;
            if (DocumentTable.StartingAt(document.Tables, index) is DocumentTable table)
            {
                context.PageStartTables[table] = start;
                return;
            }
            // Inside a table no block can start a page style.
            if (document.Tables.Any(other => other.ParagraphIndex < index && index < other.ParagraphEnd))
                return;

            RichTextParagraph paragraph = paragraphs[index];
            RichTextParagraph own = paragraph.WithParagraphStyle(paragraph.Style with { });
            if (ReferenceEquals(own, paragraph))
                own = paragraph.WithParagraphStyle(paragraph.Style with { PageBreakBefore = !paragraph.Style.PageBreakBefore })
                    .WithParagraphStyle(paragraph.Style);
            if (context.JoinedParts.TryGetValue(paragraph, out ParagraphStyle[]? parts))
                context.JoinedParts[own] = parts;
            paragraphs[index] = own;
            context.PageStarts[own] = start;
            changed = true;
        }

        // A page the model gives no page style keeps its columns on its sections.
        PageGeometry? OnColumn(PageGeometry? page) =>
            page is { HasColumns: true } && sections.Length > 0 ? page with { ColumnCount = 1, ColumnGap = 0 } : page;

        MasterPage Add(PageGeometry? page, RunningContent running, ShapeFill? background, string? usage)
        {
            string number = context.MasterPages.Count.ToString(CultureInfo.InvariantCulture);
            var master = new MasterPage(
                context.MasterPages.Count == 0 ? "Standard" : "Page" + number,
                "pm" + (context.MasterPages.Count + 1).ToString(CultureInfo.InvariantCulture),
                page, running, background, usage);
            context.MasterPages.Add(master);
            return master;
        }

        // The master page of one link of a chain. Two chains that go on the same
        // way from a link share its master page, so a document's page styles
        // come back as many as they were rather than once per start.
        MasterPage MasterFor(PageStyleSequence sequence, int index, string? usage, PageGeometry? page)
        {
            int count = sequence.Styles.Count;
            int repeat = Math.Clamp(sequence.RepeatFrom, 0, count - 1);
            string key = (usage ?? "any") + ":" +
                string.Join(",", Enumerable.Range(index, Math.Max(0, repeat - index)).Select(Id)) + ";" +
                string.Join(",", Enumerable.Range(0, count - repeat).Select(i => Id(repeat + (Math.Max(index, repeat) - repeat + i) % (count - repeat))));
            if (written.TryGetValue(key, out MasterPage? existing))
                return existing;

            PageStyle style = sequence.Styles[index];
            MasterPage master = Add(style.Page ?? page, style.RunningContent ?? RunningContent.Empty, style.Background, usage);
            written[key] = master;
            int next = index + 1 < count ? index + 1 : repeat;
            if (next != index)
                master.Next = MasterFor(sequence, next, null, page);
            return master;

            string Id(int i)
            {
                if (!styles.TryGetValue(sequence.Styles[i], out int id))
                    styles[sequence.Styles[i]] = id = styles.Count;
                return id.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// A header's or footer's band: the room between the page's margin and the
    /// text, or null where <paramref name="parts"/> has no such band. The page's
    /// margin is moved out to the band's edge, which is where ODF measures it.
    /// </summary>
    /// <remarks>
    /// Writer keeps a growing band's spacing between its content and the text
    /// however tall the content is, and a fixed band never moves the text, so
    /// both are stated: a header one line taller than its band otherwise set the
    /// text the spacing higher after a re-save.
    /// </remarks>
    private static XElement? BuildBandStyle(PageGeometry? page, List<XElement> parts, XElement layout, bool isHeader)
    {
        string band = isHeader ? "header" : "footer";
        if (page is not { IsUsable: true } ||
            !parts.Any(part => part.Name.Namespace == OdtNamespaces.Style && part.Name.LocalName.StartsWith(band, StringComparison.Ordinal)))
            return null;

        double stated = isHeader ? page.HeaderDistance : page.FooterDistance;
        double margin = isHeader ? page.MarginTop : page.MarginBottom;
        double distance = double.IsFinite(stated) ? Math.Max(0, stated) : 0;
        if (page.Borders == default && page.BorderPadding == default)
            layout.SetAttributeValue(OdtNamespaces.Fo + (isHeader ? "margin-top" : "margin-bottom"), OdtUnits.FormatExactPoints(distance));

        double height = Math.Max(0, margin - distance);
        bool isFixed = isHeader ? page.FixedHeaderHeight : page.FixedFooterHeight;
        double statedSpacing = isHeader ? page.HeaderSpacing : page.FooterSpacing;
        double spacing = isFixed || !double.IsFinite(statedSpacing) ? 0 : Math.Clamp(statedSpacing, 0, height);
        return new XElement(OdtNamespaces.Style + (band + "-style"),
            new XElement(OdtNamespaces.Style + "header-footer-properties",
                isFixed
                    ? new XAttribute(OdtNamespaces.Svg + "height", OdtUnits.FormatExactPoints(height))
                    : new XAttribute(OdtNamespaces.Fo + "min-height", OdtUnits.FormatExactPoints(height - spacing)),
                new XAttribute(OdtNamespaces.Fo + (isHeader ? "margin-bottom" : "margin-top"), OdtUnits.FormatExactPoints(spacing))));
    }

    /// <summary>The line grid of a page, the way the reader's <c>ReadTextGrid</c> reads it.</summary>
    private static void AddTextGrid(XElement properties, TextGrid grid)
    {
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-mode", grid.CharWidth > 0 ? "both" : "line");
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-base-height", OdtUnits.FormatExactPoints(grid.BaseHeight));
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-ruby-height", OdtUnits.FormatExactPoints(grid.RubyHeight));
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-lines", grid.Lines.ToString(CultureInfo.InvariantCulture));
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-ruby-below", grid.RubyBelow ? "true" : "false");
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-print", grid.Printed ? "true" : "false");
        properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-display", grid.Printed ? "true" : "false");
        if (!grid.Color.IsEmpty)
            properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-color", OdtUnits.FormatColor(grid.Color));
        if (grid.CharWidth > 0 && Math.Abs(grid.CharWidth - grid.BaseHeight) > 0.0005)
        {
            properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-standard-mode", "true");
            properties.SetAttributeValue(OdtNamespaces.Style + "layout-grid-base-width", OdtUnits.FormatExactPoints(grid.CharWidth));
        }
    }

    /// <summary>
    /// The <c>text:notes-configuration</c>s of a section that collects its own
    /// notes at its end. The model keeps no class with a collection, but the
    /// reader puts a section's footnotes ahead of its endnotes, and one that
    /// collects a class it does not cite collects nothing.
    /// </summary>
    private static IEnumerable<XElement> SectionNoteConfigurations(DocumentSection section, RichTextDocument document, OdtWriteContext context)
    {
        if (section.FootnotesEnding.Count == 0)
            yield break;

        bool endnotesOnly = section.FootnotesEnding.Count == 1 && DocumentNote
            .CitedIn(document.Paragraphs.Skip(section.ParagraphIndex).Take(section.ParagraphCount))
            .All(note => note.Kind == NoteKind.Endnote);
        string[] classes = endnotesOnly ? ["endnote"] : ["footnote", "endnote"];
        foreach ((SectionFootnotes notes, string noteClass) in section.FootnotesEnding.Zip(classes))
        {
            var configuration = new XElement(OdtNamespaces.Text + "notes-configuration",
                new XAttribute(OdtNamespaces.Text + "note-class", noteClass));
            if (notes.Start is int start)
                configuration.Add(new XAttribute(OdtNamespaces.Text + "start-value", start.ToString(CultureInfo.InvariantCulture)));
            if (notes.Format is ListNumberFormat format)
                configuration.Add(new XAttribute(OdtNamespaces.Style + "num-format", NumberFormat(format, context)));
            yield return configuration;
        }
    }
}
