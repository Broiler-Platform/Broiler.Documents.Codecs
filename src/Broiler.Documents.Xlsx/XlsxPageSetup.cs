using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Xlsx;

/// <summary>
/// The page a worksheet is printed on: <c>pageMargins</c>, <c>pageSetup</c> and <c>headerFooter</c>.
/// </summary>
/// <remarks>
/// The cells start at the top margin, however tall the header is that stands above them, and end
/// at the bottom one. Excel lets the two overlap, and LibreOffice does the same with an XLSX.
/// </remarks>
internal static class XlsxPageSetup
{
    private static readonly XNamespace Ns = XlsxNamespaces.Spreadsheet;

    // What LibreOffice takes, in inches, where a worksheet has a page setup but no margins.
    private const double DefaultSide = 0.748;
    private const double DefaultEnd = 0.984;
    private const double DefaultBand = 0.512;

    /// <param name="font">What the workbook is set in, and with it a header.</param>
    /// <param name="picture">Set where a header shows a picture, which is left out.</param>
    public static SheetPage Read(XElement worksheet, string sheetName, InlineStyle font, XElement? theme, ref bool picture)
    {
        XElement? margins = worksheet.Element(Ns + "pageMargins");
        XElement? setup = worksheet.Element(Ns + "pageSetup");
        XElement? bands = worksheet.Element(Ns + "headerFooter");
        if (margins is null && setup is null && bands is null)
            return SheetPage.Unstated;

        double Margin(string name, double fallback) =>
            (double.TryParse((string?)margins?.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double inches) &&
             double.IsFinite(inches) && inches >= 0 ? inches : fallback) * 72;

        (double width, double height) = Paper(setup);
        var page = new PageGeometry(width, height, Margin("left", DefaultSide), Margin("right", DefaultSide),
            Margin("top", DefaultEnd), Margin("bottom", DefaultEnd), Margin("header", DefaultBand), Margin("footer", DefaultBand),
            FixedHeaderHeight: true, FixedFooterHeight: true);
        if (!page.IsUsable)
            page = PageGeometry.A4 with { Width = width, Height = height };

        RunningContent running = RunningContent.Empty;
        bool pictured = false;
        foreach ((PageSelection selection, string name) in new[] { (PageSelection.Default, "odd"), (PageSelection.First, "first"), (PageSelection.Even, "even") })
        {
            if ((selection == PageSelection.First && !IsOn(bands, "differentFirst")) || (selection == PageSelection.Even && !IsOn(bands, "differentOddEven")))
                continue;

            IReadOnlyList<RichTextParagraph> Band(string kind) => (string?)bands?.Element(Ns + (name + kind)) is { Length: > 0 } codes
                ? XlsxHeaderFooter.Read(codes, sheetName, font, theme, ref pictured).ToParagraphs(page.ContentWidth)
                : [];

            if (Band("Header") is { Count: > 0 } header)
                running = running.WithHeader(selection, header);
            if (Band("Footer") is { Count: > 0 } footer)
                running = running.WithFooter(selection, footer);
        }

        picture |= pictured;
        return new SheetPage(page, IsOn(bands, "differentFirst") ? running.WithDifferentFirstPage(true) : running);
    }

    /// <summary>The elements that state a page, in the order a worksheet has them. None for a page nobody stated.</summary>
    /// <param name="font">What text that states no font is set in.</param>
    /// <param name="written">What the workbook is written in.</param>
    /// <param name="shortened">Set where a header had more than an XLSX takes.</param>
    /// <param name="leftOut">Set where a header had something that one in an XLSX cannot have.</param>
    public static IEnumerable<XElement> Write(
        SheetPage page, string sheetName, InlineStyle font, InlineStyle written, Func<string, string> clean, ref bool shortened, ref bool leftOut)
    {
        if (page.IsUnstated)
            return [];

        PageGeometry geometry = page.Geometry;
        XAttribute Margin(string name, double points) => new(name, (points / 72).ToString("0.######", CultureInfo.InvariantCulture));
        // Where there is no header, most formats say nothing of its distance. Excel's own leaves room for one that is added.
        double Distance(double stated, bool used) => used || stated > 0 ? stated : 0.3 * 72;
        var elements = new List<XElement>
        {
            new(Ns + "pageMargins",
                Margin("left", geometry.MarginLeft), Margin("right", geometry.MarginRight),
                Margin("top", geometry.MarginTop), Margin("bottom", geometry.MarginBottom),
                Margin("header", Distance(geometry.HeaderDistance, page.Running.HasAnyHeader)),
                Margin("footer", Distance(geometry.FooterDistance, Enum.GetValues<PageSelection>().Any(selection => page.Running.Footer(selection).Count > 0)))),
        };

        if (page.StatesPaper)
        {
            bool landscape = geometry.IsLandscape;
            (double width, double height) = landscape ? (geometry.Height, geometry.Width) : (geometry.Width, geometry.Height);
            XAttribute Length(string name, double points) => new(name, (points / 72 * 25.4).ToString("0.##", CultureInfo.InvariantCulture) + "mm");
            elements.Add(new XElement(Ns + "pageSetup",
                XlsxPaper.Number(width, height) is int number
                    ? new XAttribute("paperSize", number)
                    : new object[] { Length("paperHeight", height), Length("paperWidth", width) },
                new XAttribute("orientation", landscape ? "landscape" : "portrait")));
        }

        RunningContent running = page.Running;
        bool different = running.DifferentFirstPage;
        bool even = running.Header(PageSelection.Even).Count > 0 || running.Footer(PageSelection.Even).Count > 0;
        var bands = new XElement(Ns + "headerFooter",
            different ? new XAttribute("differentFirst", 1) : null,
            even ? new XAttribute("differentOddEven", 1) : null);
        foreach ((PageSelection selection, string name) in new[] { (PageSelection.Default, "odd"), (PageSelection.Even, "even"), (PageSelection.First, "first") })
        {
            if (selection == PageSelection.First ? !different : selection == PageSelection.Even && !even)
                continue;

            foreach ((string kind, IReadOnlyList<RichTextParagraph> paragraphs, bool drawn) in new[]
            {
                ("Header", running.Header(selection), running.HeaderShapes(selection).Count > 0),
                ("Footer", running.Footer(selection), running.FooterShapes(selection).Count > 0),
            })
            {
                SheetBand band = SheetBand.From(paragraphs);
                leftOut |= band.LeftOut || drawn;
                if (band.IsEmpty)
                    continue;
                bands.Add(new XElement(Ns + (name + kind), clean(XlsxHeaderFooter.Write(band, sheetName, font, written, out bool shorter))));
                shortened |= shorter;
            }
        }

        if (bands.HasElements || different)
            elements.Add(bands);
        return elements;
    }

    /// <summary>
    /// The paper in points. A page setup without a number means the first one, Letter, and one with a
    /// number that says nothing leaves the paper open, which is then the model's own.
    /// </summary>
    private static (double Width, double Height) Paper(XElement? setup)
    {
        if (setup is null)
            return (PageGeometry.A4.Width, PageGeometry.A4.Height);

        (double Width, double Height)? size = null;
        if (XlsxPaper.Length((string?)setup.Attribute("paperWidth")) is double width && XlsxPaper.Length((string?)setup.Attribute("paperHeight")) is double height)
            size = (width, height);
        else if (int.TryParse((string?)setup.Attribute("paperSize") ?? "1", NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            size = XlsxPaper.Size(number);
        (double Width, double Height) paper = size ?? (PageGeometry.A4.Width, PageGeometry.A4.Height);
        return (string?)setup.Attribute("orientation") == "landscape" ? (paper.Height, paper.Width) : paper;
    }

    /// <summary>Whether a worksheet is printed smaller or larger than it is, or made to fit its pages.</summary>
    public static bool IsScaled(XElement worksheet) =>
        IsOn(worksheet.Element(Ns + "sheetPr")?.Element(Ns + "pageSetUpPr"), "fitToPage") ||
        (string?)worksheet.Element(Ns + "pageSetup")?.Attribute("scale") is not (null or "100");

    private static bool IsOn(XElement? element, string name) => (string?)element?.Attribute(name) is "1" or "true";
}
