using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Ods;

/// <summary>
/// The page styles of a workbook: a master page for every page its sheets are printed on, with
/// the layout it is set by, and the table styles by which a sheet names it.
/// </summary>
/// <remarks>
/// Calc prints a sheet that names no page style on the one called <c>Default</c>, which is the
/// first sheet's here. In a file without it Calc uses its own, and prints the name of the sheet
/// above and the number of the page below. So there is always one, and where the sheet states no
/// page it only says that there is no header and no footer.
/// </remarks>
internal sealed class OdsPageStyles
{
    private static readonly XNamespace Style = OdsNamespaces.Style;
    private static readonly XNamespace Fo = OdsNamespaces.Fo;
    private static readonly XNamespace Text = OdsNamespaces.Text;

    private readonly Func<string, string> _clean;
    private readonly List<XElement> _layouts = [];
    private readonly List<XElement> _masters = [];
    private readonly Dictionary<InlineStyle, string> _textStyles = [];
    private readonly Dictionary<string, int> _known = new(StringComparer.Ordinal);
    private readonly int[] _ofSheet;

    /// <param name="clean">Takes out of a text what XML cannot hold.</param>
    public OdsPageStyles(IReadOnlyList<SheetPage> pages, IReadOnlyList<string> sheetNames, Func<string, string> clean)
    {
        _clean = clean;
        _ofSheet = new int[pages.Count];
        for (int i = 0; i < pages.Count; i++)
        {
            XElement layout = Layout(pages[i]);
            object[] bands = [.. Bands(pages[i], sheetNames[i])];
            string key = layout + string.Concat(bands);
            if (!_known.TryGetValue(key, out int index))
            {
                index = _masters.Count;
                _known.Add(key, index);
                layout.SetAttributeValue(Style + "name", "pm" + (index + 1).ToString(CultureInfo.InvariantCulture));
                _layouts.Add(layout);
                _masters.Add(new XElement(Style + "master-page",
                    new XAttribute(Style + "name", MasterName(index)),
                    new XAttribute(Style + "page-layout-name", layout.Attribute(Style + "name")!.Value),
                    bands));
            }

            _ofSheet[i] = index;
        }
    }

    /// <summary>Whether a header or footer held something that one of a sheet cannot have.</summary>
    public bool LeftOut { get; private set; }

    /// <summary>The layouts and the text styles of the headers, for <c>styles.xml</c>.</summary>
    public XElement AutomaticStyles => new(OdsNamespaces.Office + "automatic-styles",
        _layouts,
        _textStyles.Select(style => new XElement(Style + "style",
            new XAttribute(Style + "name", style.Value), new XAttribute(Style + "family", "text"),
            (OdsCellAppearance.Read(null) with { Font = style.Key }).WriteText())));

    /// <summary>The master pages, for <c>styles.xml</c>.</summary>
    public XElement MasterStyles => new(OdsNamespaces.Office + "master-styles", _masters);

    /// <summary>The styles of the tables that are not printed on the default page, for <c>content.xml</c>.</summary>
    public IEnumerable<XElement> TableStyles => _ofSheet.Where(index => index > 0).Distinct().Order().Select(index => new XElement(Style + "style",
        new XAttribute(Style + "name", TableStyleName(index)), new XAttribute(Style + "family", "table"),
        new XAttribute(Style + "master-page-name", MasterName(index))));

    /// <summary>The style of a sheet's table, or null for one that is printed on the default page.</summary>
    public XAttribute? TableStyle(int sheet) =>
        _ofSheet[sheet] == 0 ? null : new XAttribute(OdsNamespaces.Table + "style-name", TableStyleName(_ofSheet[sheet]));

    private static string MasterName(int index) => index == 0 ? "Default" : "Page" + (index + 1).ToString(CultureInfo.InvariantCulture);

    private static string TableStyleName(int index) => "ta" + (index + 1).ToString(CultureInfo.InvariantCulture);

    private static XElement Layout(SheetPage page)
    {
        PageGeometry geometry = page.Geometry;
        if (page.IsUnstated)
            return new XElement(Style + "page-layout");

        // Calc's header starts at the top margin, and its band stands between that and the cells.
        // Only one that does not grow can be less than nothing, where a header stands lower than they do.
        bool hasHeader = HasBand(page.Running.Header), hasFooter = HasBand(page.Running.Footer);
        static double Edge(bool used, double distance, double margin, bool isFixed) => !used ? margin : isFixed ? distance : Math.Min(distance, margin);
        double top = Edge(hasHeader, geometry.HeaderDistance, geometry.MarginTop, geometry.FixedHeaderHeight);
        double bottom = Edge(hasFooter, geometry.FooterDistance, geometry.MarginBottom, geometry.FixedFooterHeight);
        return new XElement(Style + "page-layout",
            new XElement(Style + "page-layout-properties",
                !page.StatesPaper ? null : new[]
                {
                    new XAttribute(Fo + "page-width", Points(geometry.Width)), new XAttribute(Fo + "page-height", Points(geometry.Height)),
                    new XAttribute(Style + "print-orientation", geometry.IsLandscape ? "landscape" : "portrait"),
                },
                new XAttribute(Fo + "margin-top", Points(top)), new XAttribute(Fo + "margin-bottom", Points(bottom)),
                new XAttribute(Fo + "margin-left", Points(geometry.MarginLeft)), new XAttribute(Fo + "margin-right", Points(geometry.MarginRight))),
            Band("header-style", "margin-bottom", hasHeader, geometry.MarginTop - top, geometry.FixedHeaderHeight),
            Band("footer-style", "margin-top", hasFooter, geometry.MarginBottom - bottom, geometry.FixedFooterHeight));

        static XElement Band(string name, string spacing, bool used, double height, bool isFixed) => new(Style + name,
            !used ? null : new XElement(Style + "header-footer-properties",
                new XAttribute(isFixed ? OdsNamespaces.Svg + "height" : Fo + "min-height", Points(height)), new XAttribute(Fo + spacing, "0pt")));
    }

    private static bool HasBand(Func<PageSelection, IReadOnlyList<RichTextParagraph>> band) =>
        Enum.GetValues<PageSelection>().Any(selection => band(selection).Any(paragraph => paragraph.Length > 0));

    /// <summary>The headers, then the footers: of every page, of the even ones and of the first.</summary>
    private IEnumerable<XElement> Bands(SheetPage page, string sheetName)
    {
        RunningContent running = page.Running;
        foreach ((string name, Func<PageSelection, IReadOnlyList<RichTextParagraph>> paragraphs, Func<PageSelection, int> shapes) in
            new (string, Func<PageSelection, IReadOnlyList<RichTextParagraph>>, Func<PageSelection, int>)[]
            {
                ("header", running.Header, selection => running.HeaderShapes(selection).Count),
                ("footer", running.Footer, selection => running.FooterShapes(selection).Count),
            })
        {
            foreach ((PageSelection selection, string suffix) in new[] { (PageSelection.Default, ""), (PageSelection.Even, "-left"), (PageSelection.First, "-first") })
            {
                SheetBand band = SheetBand.From(paragraphs(selection));
                LeftOut |= band.LeftOut || shapes(selection) > 0;
                var element = new XElement(Style + (name + suffix));
                if (!band.IsEmpty)
                    Fill(element, band, sheetName);
                // One of their own is hidden where the first or the even pages share the others'.
                else if (selection != PageSelection.First || !running.DifferentFirstPage)
                    element.Add(new XAttribute(Style + "display", "false"));
                yield return element;
            }
        }
    }

    private void Fill(XElement element, SheetBand band, string sheetName)
    {
        foreach ((SheetBandArea area, string name) in new[]
            { (SheetBandArea.Left, "region-left"), (SheetBandArea.Centre, "region-center"), (SheetBandArea.Right, "region-right") })
        {
            if (band.Has(area))
                element.Add(new XElement(Style + name, band.Lines(area).Select(line => Paragraph(line, sheetName))));
        }
    }

    private XElement Paragraph(IReadOnlyList<(string Text, InlineStyle Style)> line, string sheetName)
    {
        var paragraph = new XElement(Text + "p");
        // A line that is the name of the sheet is its field: nobody writes the name out.
        bool isName = line.All(run => run.Style.PageField is null) && string.Concat(line.Select(run => run.Text)) == sheetName;
        foreach ((string text, InlineStyle style) in line.Where(run => run.Text.Length > 0))
        {
            // As Calc writes it, which works the name out: so sheets with the same page share its style.
            object[] content = isName ? [new XElement(Text + "sheet-name", "???")]
                : style.PageField is { } field ? [Number(field, text)]
                : [.. OdsHeaderText.Write(_clean(text))];
            InlineStyle font = InlineStyle.Default with
            {
                FontFamily = style.FontFamily is string family ? _clean(family) : null, FontSize = style.FontSize, Foreground = style.Foreground,
                Bold = style.Bold, Italic = style.Italic, Underline = style.Underline, Strikethrough = style.Strikethrough,
            };
            if (font == InlineStyle.Default)
            {
                paragraph.Add(content);
            }
            else
            {
                if (!_textStyles.TryGetValue(font, out string? name))
                    _textStyles.Add(font, name = "hf" + (_textStyles.Count + 1).ToString(CultureInfo.InvariantCulture));
                paragraph.Add(new XElement(Text + "span", new XAttribute(Text + "style-name", name), content));
            }

            if (isName)
                break;
        }

        return paragraph;
    }

    private static XElement Number(PageField field, string shown) => field.Kind == PageFieldKind.PageNumber
        ? new XElement(Text + "page-number", field.Adjust == 0 ? null : new XAttribute(Text + "page-adjust", field.Adjust), shown)
        : new XElement(Text + "page-count", shown);

    private static string Points(double value) => value.ToString("0.####", CultureInfo.InvariantCulture) + "pt";
}
