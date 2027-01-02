using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

/// <summary>The page style of a sheet, as it is written and as it is read.</summary>
public sealed class OdsPageSetupTests
{
    private static readonly XNamespace Style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly XNamespace Fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace Svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    private static readonly XNamespace Words = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private static readonly PageGeometry Landscape = new(842, 595.3, 30, 40, 90, 80, 25, 20, FixedHeaderHeight: true, FixedFooterHeight: true);
    private static readonly PageGeometry Letter = new(612, 792, 50, 50, 60, 70);

    private readonly OdsDocumentCodec _codec = new();

    [Fact]
    public void Every_Sheet_Keeps_A_Page_Of_Its_Own()
    {
        RunningContent running = RunningContent.Empty
            .WithHeader(PageSelection.Default, [Aligned("Top", TextAlignment.Right)])
            .WithFooter(PageSelection.Default, [Aligned("Bottom", TextAlignment.Left)]);
        RichTextDocument source = Workbook((Landscape, running), (Letter, RunningContent.Empty), (Landscape, running));

        RichTextDocument read = Read(Write(source));
        Assert.Equal([Landscape, Letter, Landscape], read.Sections.Select(section => Rounded(section.Page!)));
        Assert.Equal(["Top|Bottom", "|", "Top|Bottom"], read.Sections.Select(section =>
            Text(section.RunningContent!.Header(PageSelection.Default)) + "|" + Text(section.RunningContent.Footer(PageSelection.Default))));
        Assert.Equal(TextAlignment.Right, read.RunningContent.Header(PageSelection.Default)[0].Style.Alignment);
        Assert.Equal(read.PageGeometry, read.Sections[0].Page);
    }

    [Fact]
    public void Sheets_With_The_Same_Page_Share_Its_Style()
    {
        RunningContent Named(string sheet) => RunningContent.Empty.WithHeader(PageSelection.Default, [Aligned(sheet, TextAlignment.Center)]);
        (XElement styles, XElement content) = Parts(Write(Workbook((Landscape, Named("Sheet1")), (Landscape, Named("Sheet2")), (Letter, Named("Sheet3")), (Letter, Named("Sheet4")))));

        // The name of the sheet is a field, or each of them would need a style.
        Assert.Equal(["Default", "Page2"], styles.Descendants(Style + "master-page").Select(master => (string?)master.Attribute(Style + "name")));
        Assert.Equal(2, styles.Descendants(Words + "sheet-name").Count());
        Assert.Equal([null, null, "ta2", "ta2"], content.Descendants(Table + "table").Select(table => (string?)table.Attribute(Table + "style-name")));
        Assert.Equal("Page2", (string?)content.Descendants(Style + "style").Single(style => (string?)style.Attribute(Style + "name") == "ta2").Attribute(Style + "master-page-name"));
    }

    [Fact]
    public void A_Workbook_That_States_No_Page_Is_Left_To_Calc()
    {
        RichTextDocument source = new SpreadsheetWorkbook([Sheet("Sheet1")]).ToRichTextDocument();
        (XElement styles, XElement content) = Parts(Write(source));
        Assert.Empty(styles.Descendants(Style + "page-layout").Single().Elements());
        Assert.Null(content.Descendants(Table + "table").Single().Attribute(Table + "style-name"));
        // Without a page style of that name, Calc prints the name of the sheet and the number of the page.
        XElement master = styles.Descendants(Style + "master-page").Single();
        Assert.Equal("Default", (string?)master.Attribute(Style + "name"));
        Assert.All(master.Elements(), band => Assert.Equal("false", (string?)band.Attribute(Style + "display")));

        // Margins alone say nothing about the paper.
        XElement layout = Parts(Write(source.WithPageGeometry(PageGeometry.A4 with { MarginLeft = 20 }))).Styles.Descendants(Style + "page-layout-properties").Single();
        Assert.Equal((null, "20pt"), ((string?)layout.Attribute(Fo + "page-width"), (string?)layout.Attribute(Fo + "margin-left")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Band_That_Does_Not_Grow_States_Its_Height(bool isFixed)
    {
        PageGeometry page = Landscape with { FixedHeaderHeight = isFixed };
        MemoryStream file = Write(Workbook((page, RunningContent.Empty.WithHeader(PageSelection.Default, [Aligned("x", TextAlignment.Center)]))));

        XElement band = Parts(file).Styles.Descendants(Style + "header-style").Elements(Style + "header-footer-properties").Single();
        Assert.Equal("65pt", (string?)band.Attribute(isFixed ? Svg + "height" : Fo + "min-height"));
        Assert.Equal(isFixed, Read(file).PageGeometry!.FixedHeaderHeight);
        // Nothing hangs from a footer that is not there.
        Assert.Equal((90, 25, 80, 0), Shape(Read(file).PageGeometry!));

        static (double, double, double, double) Shape(PageGeometry read) =>
            (Math.Round(read.MarginTop, 3), Math.Round(read.HeaderDistance, 3), Math.Round(read.MarginBottom, 3), Math.Round(read.FooterDistance, 3));
    }

    [Fact]
    public void A_Header_May_Stand_Lower_Than_The_Cells()
    {
        // As in an XLSX whose header margin is the larger one, for which LibreOffice states a negative height.
        PageGeometry page = Landscape with { MarginTop = 15 };
        MemoryStream file = Write(Workbook((page, RunningContent.Empty.WithHeader(PageSelection.Default, [Aligned("x", TextAlignment.Center)]))));
        Assert.Equal("-10pt", (string?)Parts(file).Styles.Descendants(Style + "header-footer-properties").Single().Attribute(Svg + "height"));
        Assert.Equal((15, 25), (Math.Round(Read(file).PageGeometry!.MarginTop, 3), Math.Round(Read(file).PageGeometry!.HeaderDistance, 3)));
    }

    [Fact]
    public void A_Header_Keeps_Its_Areas_Formatting_And_Fields()
    {
        InlineStyle big = InlineStyle.Default with { FontFamily = "Arial", FontSize = 14, Bold = true, Foreground = BColor.FromArgb(200, 0, 0) };
        InlineStyle Number(PageFieldKind kind, int adjust = 0) => InlineStyle.Default with { PageField = new PageField(kind) { Adjust = adjust } };
        var stops = new ParagraphTabStops([new ParagraphTabStop(386, TabAlignment.Center), new ParagraphTabStop(772, TabAlignment.Right)]);
        RichTextParagraph line = RichTextParagraph.Empty.InsertText(0, "Big  one ", big).InsertText(9, "\t\tPage ", InlineStyle.Default)
            .InsertText(16, "1", Number(PageFieldKind.PageNumber, 2)).InsertText(17, "/", InlineStyle.Default).InsertText(18, "1", Number(PageFieldKind.PageCount))
            .WithParagraphStyle(ParagraphStyle.Default with { TabStops = stops });
        RunningContent running = RunningContent.Empty.WithHeader(PageSelection.Default, [line, RichTextParagraph.Plain("&[Path]&[File] &[Date]")]);

        MemoryStream file = Write(Workbook((Landscape, running)));
        Assert.Equal([("file-name", "full"), ("date", null), ("page-number", null), ("page-count", null)],
            Parts(file).Styles.Descendants().Where(element => element.Name.LocalName is "file-name" or "date" or "page-number" or "page-count")
                .Select(element => (element.Name.LocalName, (string?)element.Attribute(Words + "display"))));

        IReadOnlyList<RichTextParagraph> read = Read(file).RunningContent.Header(PageSelection.Default);
        Assert.Equal("Big  one \t\tPage 1/1|&[Path]&[File] &[Date]\t\t", Text(read));
        InlineStyle style = read[0].StyleAt(0);
        Assert.Equal(("Arial", 14f, true, (byte)200), (style.FontFamily, style.FontSize!.Value, style.Bold, style.Foreground.R));
        Assert.Equal(InlineStyle.Default, read[0].StyleAt(12));
        Assert.Equal((PageFieldKind.PageNumber, 2), (read[0].StyleAt(16).PageField!.Kind, read[0].StyleAt(16).PageField!.Adjust));
        Assert.Equal(PageFieldKind.PageCount, read[0].StyleAt(18).PageField!.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void First_And_Even_Pages_Have_Their_Own_Where_The_Sheet_Says_So(bool different)
    {
        RunningContent running = RunningContent.Empty.WithHeader(PageSelection.Default, [Aligned("all", TextAlignment.Center)]);
        if (different)
        {
            running = running.WithHeader(PageSelection.Even, [Aligned("even", TextAlignment.Center)])
                .WithHeader(PageSelection.First, [Aligned("first", TextAlignment.Center)]).WithDifferentFirstPage(true);
        }

        RunningContent read = Read(Write(Workbook((Landscape, running)))).RunningContent;
        Assert.Equal(different, read.DifferentFirstPage);
        Assert.Equal(different ? ("all", "even", "first") : ("all", "", ""),
            (Text(read.Header(PageSelection.Default)), Text(read.Header(PageSelection.Even)), Text(read.Header(PageSelection.First))));
    }

    [Fact]
    public void The_Header_Calc_Saves_Is_Read_With_Its_Fields()
    {
        // As LibreOffice 24.2 writes it, with placeholders for what it works out.
        RichTextDocument document = ReadFlat("""
            <style:page-layout-properties fo:page-width="29.7cm" fo:page-height="21cm" style:print-orientation="landscape" fo:margin-top="1cm"/>
            <style:header-style><style:header-footer-properties svg:height="0.5cm" fo:margin-bottom="0cm"/></style:header-style>
            """, """
            <style:header><style:region-left><text:p><text:span text:style-name="T1"><text:file-name text:display="name-and-extension">???</text:file-name></text:span></text:p></style:region-left>
            <style:region-right><text:p><text:date text:date-value="2027-01-01">00/00/0000</text:date>, <text:time>00:00:00</text:time>, <text:date text:fixed="true">then</text:date></text:p></style:region-right></style:header>
            """);

        RichTextParagraph header = Assert.Single(document.RunningContent.Header(PageSelection.Default));
        Assert.Equal("&[File]\t\t&[Date], &[Time], then", header.Text);
        Assert.Equal(("DejaVu Sans", 9f, true), (header.StyleAt(0).FontFamily, header.StyleAt(0).FontSize!.Value, header.StyleAt(0).Italic));
        Assert.True(document.PageGeometry!.IsLandscape && document.PageGeometry.FixedHeaderHeight);
        Assert.Equal(1.5, document.PageGeometry.MarginTop / 72 * 2.54, 3);
    }

    [Theory]
    [InlineData("<style:header/>", 1.5)]
    [InlineData("<style:header style:display=\"false\"/>", 1)]
    [InlineData("", 1)]
    public void A_Header_Without_Text_Takes_Its_Room_All_The_Same(string header, double centimetres)
    {
        RichTextDocument document = ReadFlat("""
            <style:page-layout-properties fo:margin-top="1cm"/>
            <style:header-style><style:header-footer-properties fo:min-height="0.5cm"/></style:header-style>
            """, header);

        foreach (RichTextDocument read in new[] { document, Read(Write(document)) })
        {
            Assert.Equal(centimetres, read.PageGeometry!.MarginTop / 72 * 2.54, 3);
            Assert.True(read.RunningContent.IsEmpty);
        }
    }

    [Theory]
    [InlineData("style:scale-to=\"60%\"", true)]
    [InlineData("style:scale-to-X=\"1\"", true)]
    [InlineData("style:scale-to=\"100%\"", false)]
    public void A_Scaled_Sheet_Is_Reported(string scale, bool reported)
    {
        var diagnostics = new List<string>();
        ReadFlat($"<style:page-layout-properties {scale}/>", "", diagnostics);
        Assert.Equal(reported ? ["ods.page.scale"] : [], diagnostics);
    }

    private static string Text(IEnumerable<RichTextParagraph> paragraphs) => string.Join('|', paragraphs.Select(paragraph => paragraph.Text));

    private static RichTextParagraph Aligned(string text, TextAlignment alignment) =>
        RichTextParagraph.Plain(text).WithParagraphStyle(ParagraphStyle.Default with { Alignment = alignment });

    private static PageGeometry Rounded(PageGeometry page)
    {
        static double R(double value) => Math.Round(value, 3);
        return page with
        {
            Width = R(page.Width), Height = R(page.Height), MarginLeft = R(page.MarginLeft), MarginRight = R(page.MarginRight),
            MarginTop = R(page.MarginTop), MarginBottom = R(page.MarginBottom), HeaderDistance = R(page.HeaderDistance), FooterDistance = R(page.FooterDistance),
        };
    }

    private static SpreadsheetWorksheet Sheet(string name) => new(name,
        [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText(name), cachedText: name)])]);

    private static RichTextDocument Workbook(params (PageGeometry Page, RunningContent Running)[] pages)
    {
        RichTextDocument document = new SpreadsheetWorkbook([.. pages.Select((_, index) => Sheet("Sheet" + (index + 1)))]).ToRichTextDocument();
        return document.WithPageGeometry(pages[0].Page).WithRunningContent(pages[0].Running).WithSections(
            [.. document.Tables.Select((table, index) => new DocumentSection(table.ParagraphIndex, table.ParagraphCount, 1, 0, pages[index].Page, pages[index].Running))]);
    }

    private MemoryStream Write(RichTextDocument document)
    {
        var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        return stream;
    }

    private RichTextDocument Read(Stream stream)
    {
        stream.Position = 0;
        return _codec.Read(stream).Document;
    }

    private static (XElement Styles, XElement Content) Parts(Stream stream)
    {
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        XElement Load(string name)
        {
            using Stream part = zip.GetEntry(name)!.Open();
            return XDocument.Load(part).Root!;
        }

        return (Load("styles.xml"), Load("content.xml"));
    }

    private RichTextDocument ReadFlat(string layout, string bands, List<string>? diagnostics = null)
    {
        string xml = $"""
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:style="{Style}" xmlns:table="{Table}" xmlns:fo="{Fo}" xmlns:svg="{Svg}"
                xmlns:text="{Words}" office:mimetype="application/vnd.oasis.opendocument.spreadsheet">
              <office:font-face-decls><style:font-face style:name="DV" svg:font-family="&apos;DejaVu Sans&apos;"/></office:font-face-decls>
              <office:automatic-styles><style:page-layout style:name="pm1">{layout}</style:page-layout>
                <style:style style:name="T1" style:family="text"><style:text-properties style:font-name="DV" fo:font-size="9pt" fo:font-style="italic"/></style:style></office:automatic-styles>
              <office:master-styles><style:master-page style:name="Default" style:page-layout-name="pm1">{bands}</style:master-page></office:master-styles>
              <office:body><office:spreadsheet><table:table table:name="S"><table:table-row><table:table-cell><text:p>x</text:p></table:table-cell></table:table-row></table:table></office:spreadsheet></office:body>
            </office:document>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        DocumentReadResult result = _codec.Read(stream);
        diagnostics?.AddRange(result.Diagnostics.Select(diagnostic => diagnostic.Code));
        return result.Document;
    }
}
