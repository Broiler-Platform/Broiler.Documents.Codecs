using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Ods;

/// <summary>
/// The page a sheet is printed on, read from the page style its table names:
/// the paper, the margins, and the header and footer Calc draws on it.
/// </summary>
/// <remarks>
/// <para>
/// A sheet's table style names a master page (<c>style:master-page-name</c>,
/// <c>Default</c> when it names none), which names a page layout. A layout
/// that leaves the paper or a margin unstated keeps Calc's own: the system
/// paper, A4 for the references this suite compares with, and 2 cm margins
/// (<c>ScStyleSheetPool::CreateStandardStyles</c>, <c>TWO_CM</c>).
/// </para>
/// <para>
/// Calc's header band is its <c>fo:min-height</c> tall, measured down from the
/// top margin, with the header's spacing (<c>fo:margin-bottom</c>) inside it:
/// LibreOffice 24.2 starts the cells of a sheet on the <c>Default</c> page style
/// (2 cm margin, 7.5 mm band, 2.5 mm spacing) 2.75 cm from the top of the page
/// and sets the header's line at the top margin. The footer mirrors it, its
/// line at the bottom margin. Writer, by contrast, adds the spacing to the
/// band, which is what the ODT reader reads.
/// </para>
/// <para>
/// A band that states its <c>svg:height</c> does not grow with the header: the cells
/// stay where they are, as in an XLSX, for which LibreOffice states it.
/// </para>
/// </remarks>
internal sealed class OdsPrintSetup
{
    /// <summary>Calc's default page margin, 2 cm.</summary>
    internal const double DefaultMargin = 2 * 72 / 2.54;

    /// <summary>Calc's default header and footer height, 7.5 mm including its spacing.</summary>
    internal const double DefaultBandHeight = 7.5 * 72 / 25.4;

    private readonly Dictionary<string, XElement> _masters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _layouts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InlineStyle> _textStyles = new(StringComparer.Ordinal);
    private readonly int _maxGroupDepth;

    public bool DepthLimitExceeded { get; private set; }

    /// <summary>Whether a sheet is printed smaller or larger than it is, or made to fit its pages.</summary>
    public bool Scaled { get; private set; }

    public OdsPrintSetup(XElement? shared, XElement? content, OdsCellStyles cellStyles, int maxGroupDepth = DocumentLimits.DefaultMaxGroupDepth)
    {
        _maxGroupDepth = Math.Max(1, maxGroupDepth);
        foreach (XElement? root in new[] { shared, content })
        {
            if (root is null)
                continue;
            foreach (XElement master in root.Elements(OdsNamespaces.Office + "master-styles").Elements(OdsNamespaces.Style + "master-page"))
            {
                if ((string?)master.Attribute(OdsNamespaces.Style + "name") is string name)
                    _masters[name] = master;
            }

            foreach (XElement layout in root.Elements(OdsNamespaces.Office + "automatic-styles").Elements(OdsNamespaces.Style + "page-layout"))
            {
                if ((string?)layout.Attribute(OdsNamespaces.Style + "name") is string name)
                    _layouts[name] = layout;
            }
        }

        // A header's styles stand beside it, and the content may have others of the same name.
        foreach (XElement style in (shared ?? content)?.Elements()
            .Where(group => group.Name == OdsNamespaces.Office + "styles" || group.Name == OdsNamespaces.Office + "automatic-styles")
            .Elements(OdsNamespaces.Style + "style") ?? [])
        {
            if ((string?)style.Attribute(OdsNamespaces.Style + "family") == "text" && (string?)style.Attribute(OdsNamespaces.Style + "name") is string name)
                _textStyles[name] = cellStyles.ReadText(style);
        }
    }

    /// <summary>
    /// The paper and the header and footer of the sheet whose table style is
    /// <paramref name="tableStyle"/>, with the sheet's name and the document's
    /// title for the fields that show them.
    /// </summary>
    public SheetPage For(XElement? tableStyle, string sheetName, string? title)
    {
        string masterName = (string?)tableStyle?.Attribute(OdsNamespaces.Style + "master-page-name") is { Length: > 0 } named
            ? named
            : "Default";
        XElement? master = _masters.GetValueOrDefault(masterName);
        XElement? layout = (string?)master?.Attribute(OdsNamespaces.Style + "page-layout-name") is string layoutName
            ? _layouts.GetValueOrDefault(layoutName)
            : null;
        XElement? properties = layout?.Element(OdsNamespaces.Style + "page-layout-properties");

        double Length(XElement? element, string attribute, double fallback) =>
            OdsReader.TryParseLength((string?)element?.Attribute(OdsNamespaces.Fo + attribute), out double points) &&
            double.IsFinite(points) && points >= 0
                ? points
                : fallback;

        double width = Length(properties, "page-width", PageGeometry.A4.Width);
        double height = Length(properties, "page-height", PageGeometry.A4.Height);
        double margin = Length(properties, "margin", DefaultMargin);
        double top = Length(properties, "margin-top", margin);
        double bottom = Length(properties, "margin-bottom", margin);
        double left = Length(properties, "margin-left", margin);
        double right = Length(properties, "margin-right", margin);

        // "left" are the even pages. A band of their own or of the first page is there, but hidden, where they share the one of the others.
        double contentWidth = Math.Max(1, width - left - right);
        RunningContent running = RunningContent.Empty;
        bool hasHeader = false;
        bool hasFooter = false;
        foreach ((PageSelection selection, string suffix) in new[] { (PageSelection.Default, ""), (PageSelection.Even, "-left"), (PageSelection.First, "-first") })
        {
            SheetBand? header = Band(master, "header" + suffix, sheetName, title);
            SheetBand? footer = Band(master, "footer" + suffix, sheetName, title);
            // One without text takes its room as well.
            hasHeader |= header is not null;
            hasFooter |= footer is not null;
            if (selection == PageSelection.First && (header ?? footer) is not null)
                running = running.WithDifferentFirstPage(true);
            if (header?.ToParagraphs(contentWidth) is { Count: > 0 } headerLines)
                running = running.WithHeader(selection, headerLines);
            if (footer?.ToParagraphs(contentWidth) is { Count: > 0 } footerLines)
                running = running.WithFooter(selection, footerLines);
        }

        (double headerBand, bool headerFixed) = hasHeader ? BandHeight(layout, "header-style", top) : default;
        (double footerBand, bool footerFixed) = hasFooter ? BandHeight(layout, "footer-style", bottom) : default;
        Scaled |= properties?.Attributes().Any(attribute => attribute.Name.Namespace == OdsNamespaces.Style &&
            (attribute.Name.LocalName is "scale-to-pages" or "scale-to-X" or "scale-to-Y" || (attribute.Name.LocalName == "scale-to" && attribute.Value != "100%"))) == true;

        var page = new PageGeometry(width, height, left, right, top + headerBand, bottom + footerBand,
            HeaderDistance: hasHeader ? top : 0, FooterDistance: hasFooter ? bottom : 0,
            FixedHeaderHeight: headerFixed, FixedFooterHeight: footerFixed);
        if (!page.IsUsable)
            page = new PageGeometry(PageGeometry.A4.Width, PageGeometry.A4.Height, DefaultMargin, DefaultMargin, DefaultMargin, DefaultMargin);
        return new SheetPage(page, running);

        (double Height, bool Fixed) BandHeight(XElement? pageLayout, string band, double margin)
        {
            XElement? bandProperties = pageLayout?.Element(OdsNamespaces.Style + band)?
                .Element(OdsNamespaces.Style + "header-footer-properties");
            if (bandProperties is null)
                return (DefaultBandHeight, false);
            double stated = Length(bandProperties, "min-height", -1);
            if (stated >= 0)
                return (stated, false);
            // A header that stands lower than the cells, which an XLSX can have, leaves less than nothing.
            return OdsReader.TryParseLength((string?)bandProperties.Attribute(OdsNamespaces.Svg + "height"), out double height) && margin + height >= 0
                ? (height, true)
                : (DefaultBandHeight, false);
        }
    }

    /// <summary>
    /// A header or footer, or null where it is hidden or not there. Calc's band has three areas;
    /// one that writes its paragraphs directly has them in the centre, which is how LibreOffice
    /// reads a plain <c>style:header</c>.
    /// </summary>
    private SheetBand? Band(XElement? master, string name, string sheetName, string? title)
    {
        // The first page's came with ODF 1.3, and before that in a namespace of LibreOffice's own.
        XElement? element = master?.Elements().FirstOrDefault(child => child.Name.LocalName == name);
        if (element is null || (string?)element.Attribute(OdsNamespaces.Style + "display") == "false")
            return null;

        var band = new SheetBand();
        void Fill(SheetBandArea area, XElement? region)
        {
            bool first = true;
            foreach (XElement paragraph in region?.Elements(OdsNamespaces.Text + "p") ?? [])
            {
                if (!first)
                    band.Break(area, InlineStyle.Default);
                first = false;
                foreach ((string text, InlineStyle style) in Runs(paragraph, sheetName, title))
                    band.Add(area, text, style);
            }
        }

        XElement? left = element.Element(OdsNamespaces.Style + "region-left");
        XElement? centre = element.Element(OdsNamespaces.Style + "region-center");
        XElement? right = element.Element(OdsNamespaces.Style + "region-right");
        Fill(SheetBandArea.Left, left);
        Fill(SheetBandArea.Centre, (left ?? centre ?? right) is null ? element : centre);
        Fill(SheetBandArea.Right, right);
        return band;
    }

    /// <summary>
    /// A band paragraph's text, with Calc's header fields as Calc prints them:
    /// the sheet's name, the page's number and the page count worked out on
    /// each page. The date, the time and the file stay fields (<see cref="SheetFields"/>),
    /// since Calc saves <c>00/00/0000</c> and <c>???</c> for them.
    /// </summary>
    private List<(string Text, InlineStyle Style)> Runs(XElement paragraph, string sheetName, string? title)
    {
        var runs = new List<(string Text, InlineStyle Style)>();
        var text = new StringBuilder();
        InlineStyle style = InlineStyle.Default;

        void Flush()
        {
            if (text.Length > 0)
                runs.Add((text.ToString(), style));
            text.Clear();
        }

        void Walk(XElement element, int depth)
        {
            foreach (XNode node in element.Nodes())
            {
                if (node is XText plain)
                {
                    text.Append(plain.Value);
                    continue;
                }

                if (node is not XElement child)
                    continue;

                if (depth >= _maxGroupDepth)
                {
                    DepthLimitExceeded = true;
                    continue;
                }

                if (child.Name.Namespace != OdsNamespaces.Text)
                {
                    Walk(child, depth + 1);
                    continue;
                }

                switch (child.Name.LocalName)
                {
                    case "sheet-name":
                        text.Append(sheetName);
                        break;
                    case "title":
                        text.Append(title);
                        break;
                    case "page-number":
                    case "page-count":
                        Flush();
                        PageFieldKind kind = child.Name.LocalName == "page-count" ? PageFieldKind.PageCount : PageFieldKind.PageNumber;
                        string saved = child.Value.Length > 0 ? child.Value : "1";
                        int.TryParse((string?)child.Attribute(OdsNamespaces.Text + "page-adjust"), out int adjust);
                        runs.Add((saved, style with { PageField = new PageField(kind) { Adjust = adjust } }));
                        break;
                    case "date" when !IsFixed(child):
                        text.Append(SheetFields.Date);
                        break;
                    case "time" when !IsFixed(child):
                        text.Append(SheetFields.Time);
                        break;
                    case "file-name" when !IsFixed(child):
                        text.Append((string?)child.Attribute(OdsNamespaces.Text + "display") switch
                        {
                            null or "full" => SheetFields.Path + SheetFields.File,
                            "path" => SheetFields.Path,
                            _ => SheetFields.File,
                        });
                        break;
                    case "span" when _textStyles.TryGetValue((string?)child.Attribute(OdsNamespaces.Text + "style-name") ?? string.Empty, out InlineStyle own):
                        Flush();
                        (InlineStyle outer, style) = (style, own);
                        Walk(child, depth + 1);
                        Flush();
                        style = outer;
                        break;
                    case "s":
                        int count = int.TryParse((string?)child.Attribute(OdsNamespaces.Text + "c"), out int c) ? Math.Clamp(c, 1, 1000) : 1;
                        text.Append(' ', count);
                        break;
                    case "tab":
                        text.Append('\t');
                        break;
                    case "line-break":
                        text.Append(' ');
                        break;
                    default:
                        Walk(child, depth + 1);
                        break;
                }
            }
        }

        Walk(paragraph, 0);
        Flush();
        return runs;

        static bool IsFixed(XElement field) => (string?)field.Attribute(OdsNamespaces.Text + "fixed") == "true";
    }
}
