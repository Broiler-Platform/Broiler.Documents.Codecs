using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>The page each sheet is printed on, with its header and footer, as it is read and as it is saved.</summary>
public sealed class XlsxPageSetupTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Margins = "<pageMargins left=\"0.5\" right=\"0.6\" top=\"1.1\" bottom=\"1.2\" header=\"0.3\" footer=\"0.4\"/>";
    private readonly XlsxDocumentCodec _codec = new();

    [Theory]
    [InlineData("paperSize=\"9\"", 210, 297)]
    [InlineData("paperSize=\"9\" orientation=\"landscape\"", 297, 210)]
    [InlineData("paperSize=\"8\" orientation=\"landscape\"", 420, 297)]
    [InlineData("paperSize=\"5\" orientation=\"portrait\"", 215.9, 355.6)]
    [InlineData("paperSize=\"77\"", 297, 210)] // A4 turned has a number of its own.
    [InlineData("paperWidth=\"100mm\" paperHeight=\"20cm\" orientation=\"landscape\"", 200, 100)]
    [InlineData("orientation=\"landscape\"", 279.4, 215.9)] // The standard's default is Letter.
    public void A_Sheet_Has_The_Paper_Its_Page_Setup_States(string setup, double width, double height)
    {
        RichTextDocument document = Read(Margins + $"<pageSetup {setup}/>").Document;

        foreach (RichTextDocument read in new[] { document, ReadAgain(document) })
        {
            PageGeometry page = read.PageGeometry!;
            Assert.Equal((width, height), (Math.Round(page.Width / 72 * 25.4, 1), Math.Round(page.Height / 72 * 25.4, 1)));
            Assert.Equal([36, 43.2, 79.2, 86.4, 21.6, 28.8],
                new[] { page.MarginLeft, page.MarginRight, page.MarginTop, page.MarginBottom, page.HeaderDistance, page.FooterDistance }.Select(points => Math.Round(points, 4)));
            // The cells stay where the margin puts them, however tall the header is.
            Assert.True(page.FixedHeaderHeight && page.FixedFooterHeight);
        }
    }

    [Fact]
    public void A_Header_Of_Very_Many_Runs_Is_Not_Copied_For_Each_Of_Them()
    {
        string codes = "<headerFooter><oddHeader>&amp;L" + string.Concat(Enumerable.Repeat("a&amp;B", 5000)) + "</oddHeader></headerFooter>";

        long before = GC.GetAllocatedBytesForCurrentThread();
        RichTextDocument document = Read(codes).Document;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(5000, document.RunningContent.Header(PageSelection.Default)[0].Runs.Count);
        Assert.InRange(allocated, 0, 50_000_000);
    }

    [Fact]
    public void Every_Paper_Is_Saved_Under_A_Number_Of_Its_Size()
    {
        int sizes = 0;
        for (int number = 1; number <= 118; number++)
        {
            if (XlsxPaper.Size(number) is not var (width, height))
                continue;
            sizes++;
            Assert.Equal((width, height), XlsxPaper.Size(XlsxPaper.Number(width, height)!.Value));
        }

        Assert.Equal(80, sizes);
        Assert.Equal(9, XlsxPaper.Number(595.3, 841.9)); // As a DOCX has it.
        Assert.Equal(1, XlsxPaper.Number(612, 792));
        Assert.Null(XlsxPaper.Number(500, 500));
    }

    [Fact]
    public void A_Sheet_Is_Saved_As_Stating_What_It_Stated()
    {
        RichTextDocument none = Read("").Document;
        Assert.Equal(PageGeometry.A4, none.PageGeometry);
        Assert.Empty(Page(none));

        // Paper nobody chose is left to the program that prints it.
        foreach (string setup in new[] { "", "<pageSetup paperSize=\"0\"/>", "<pageSetup paperSize=\"300\"/>" })
            Assert.Equal(["pageMargins"], Page(Read(Margins + setup).Document).Select(element => element.Name.LocalName));

        IReadOnlyList<XElement> page = Page(Read(Margins + "<pageSetup paperSize=\"8\" orientation=\"landscape\"/>").Document);
        Assert.Equal(XElement.Parse(Margins).Attributes().Select(margin => (margin.Name.LocalName, margin.Value)),
            page[0].Attributes().Select(margin => (margin.Name.LocalName, margin.Value)));
        Assert.Equal(("8", "landscape"), ((string?)page[1].Attribute("paperSize"), (string?)page[1].Attribute("orientation")));

        page = Page(Read("<pageSetup paperWidth=\"100mm\" paperHeight=\"200mm\"/>").Document);
        Assert.Equal((null, "100mm", "200mm"),
            ((string?)page[1].Attribute("paperSize"), (string?)page[1].Attribute("paperWidth"), (string?)page[1].Attribute("paperHeight")));
    }

    [Fact]
    public void Every_Sheet_Keeps_A_Page_Of_Its_Own()
    {
        RichTextDocument document = Read(
            Margins + "<pageSetup paperSize=\"8\" orientation=\"landscape\"/><headerFooter><oddHeader>&amp;C&amp;A</oddHeader></headerFooter>",
            "",
            Margins + "<pageSetup paperSize=\"11\"/><headerFooter><oddHeader>&amp;C&amp;A</oddHeader></headerFooter>").Document;

        foreach (RichTextDocument read in new[] { document, ReadAgain(document) })
        {
            Assert.Equal([1191, 595, 420], read.Sections.Select(section => Math.Round(section.Page!.Width)));
            Assert.Equal(["Sheet1", "", "Sheet3"], read.Sections.Select(section =>
                string.Concat(section.RunningContent!.Header(PageSelection.Default).Select(paragraph => paragraph.Text))));
            Assert.Equal(read.Sections[0].Page, read.PageGeometry);
            Assert.Equal(SectionBreakType.NextPage, read.Sections[1].BreakType);
        }

        // A format without sections would report them, so there are none where all sheets agree.
        string same = Margins + "<headerFooter><oddFooter>&amp;C&amp;P</oddFooter></headerFooter>";
        Assert.Empty(Read(same, same).Document.Sections);
        Assert.Equal(2, Read(same, Margins).Document.Sections.Count);
    }

    [Theory]
    [InlineData("&Lone&Ctwo&Rthree", "one\ttwo\tthree")]
    [InlineData("&Lone&Rthree", "one\t\tthree")]
    [InlineData("no area", "no area")]
    [InlineData("&C1\n2\r\n3", "1|2|3")]
    [InlineData("&L1\n2&Cone", "1\tone\t|2\t\t")]
    [InlineData("&Ca && b", "a & b")]
    [InlineData("&C&A", "Sheet1")]
    [InlineData("&CPage &P of &N", "Page 1 of 1")]
    [InlineData("&C&D &T &Z&F", "&[Date] &[Time] &[Path]&[File]")]
    [InlineData("&C&\"Arial,Bold\"&12 2013", " 2013")]
    [InlineData("&C&122013", "2013")]
    [InlineData("&C&K04-025accent", "accent")]
    [InlineData("&C&Xup&X &Ydown&Y &Oout&O &Hshadow", "up down out shadow")]
    [InlineData("&Lprivate_x000D_&1#", "private|#")]
    [InlineData("&C&", "")]
    public void A_Header_Reads_As_Its_Codes_Say(string codes, string text) =>
        Assert.Equal(text, Text(Header(codes)));

    [Fact]
    public void An_Area_Alone_Is_Aligned_And_Several_Stand_At_Tabs()
    {
        Assert.Equal([TextAlignment.Left, TextAlignment.Center, TextAlignment.Right],
            new[] { "&Lx", "&Cx", "&Rx" }.Select(codes => Assert.Single(Header(codes)).Style.Alignment));

        ParagraphTabStops stops = Assert.Single(Header("&Lx&Ry")).Style.TabStops!;
        double width = 612 - 36 - 43.2;
        Assert.Equal([(Math.Round(width / 2, 3), TabAlignment.Center), (Math.Round(width, 3), TabAlignment.Right)],
            stops.Select(stop => (Math.Round(stop.Position, 3), stop.Alignment)));
    }

    [Fact]
    public void A_Header_Is_Formatted_As_Its_Codes_Say()
    {
        RichTextParagraph header = Assert.Single(Header("&C&\"Arial,Bold\"&14a&\"-,Italic\"b&\"Arial,Fett\"&8&Uc&U&Sd&S&KFF0000e&\"Arial,Dőlt\"f"));

        Assert.Equal(
            [("Arial", 14f, true, false), ("Calibri", 14f, false, true), ("Arial", 8f, true, false), ("Arial", 8f, true, false), ("Arial", 8f, true, false), ("Arial", 8f, false, true)],
            Enumerable.Range(0, 6).Select(header.StyleAt).Select(style => (style.FontFamily, style.FontSize!.Value, style.Bold, style.Italic)));
        Assert.True(header.StyleAt(2).Underline && !header.StyleAt(3).Underline && header.StyleAt(3).Strikethrough);
        Assert.Equal((255, 0, 0), (header.StyleAt(4).Foreground.R, header.StyleAt(4).Foreground.G, header.StyleAt(4).Foreground.B));

        // Every area starts anew, in the font of the workbook.
        header = Assert.Single(Header("&L&B&14a&Cb"));
        Assert.Equal((true, 14f), (header.StyleAt(0).Bold, header.StyleAt(0).FontSize));
        Assert.Equal(("Calibri", false, 11f), (header.StyleAt(2).FontFamily, header.StyleAt(2).Bold, header.StyleAt(2).FontSize));
    }

    [Fact]
    public void The_Page_Number_Can_Count_From_Elsewhere()
    {
        RichTextParagraph header = Assert.Single(Header("&C&P+2 &P-1"));
        Assert.Equal((2, -1), (header.StyleAt(0).PageField!.Adjust, header.StyleAt(2).PageField!.Adjust));
    }

    [Theory]
    [InlineData("&Lone&Ctwo&Rthree")]
    [InlineData("&C&A")]
    [InlineData("&CPage &P of &N&R&P+1")]
    [InlineData("&L&D &T&R&Z&F")]
    [InlineData("&C1\n2\n3&Ra && b")]
    [InlineData("&C&14&\"Arial,Bold\"a&\"Arial,Regular\"b")]
    [InlineData("&C&8&\"Calibri,Regular\"2013")] // Without a font between them, the size would be 82.
    [InlineData("&C&P&\"Calibri,Regular\"+1")] // Nor does this count on.
    [InlineData("&L&Ua&U&Sb&S&KFF0000c&K000000d")]
    public void A_Header_Is_Saved_With_Its_Codes(string codes)
    {
        RichTextDocument document = Read(Margins + Bands(("oddHeader", codes))).Document;
        Assert.Equal(codes, (string?)Page(document)[^1].Element(Main + "oddHeader"));
    }

    [Fact]
    public void First_And_Even_Pages_Have_Their_Own_Where_The_Sheet_Says_So()
    {
        (string, string)[] bands = [("oddHeader", "&Codd"), ("evenHeader", "&Ceven"), ("firstFooter", "&Cfirst")];
        RunningContent plain = Read(Margins + Bands(bands)).Document.RunningContent;
        Assert.False(plain.DifferentFirstPage);
        Assert.Empty(plain.Header(PageSelection.Even));

        RichTextDocument document = Read(Margins + Bands(bands, " differentFirst=\"1\" differentOddEven=\"1\"")).Document;
        foreach (RichTextDocument read in new[] { document, ReadAgain(document) })
        {
            RunningContent running = read.RunningContent;
            Assert.True(running.DifferentFirstPage);
            Assert.Equal(("odd", "even", "first"),
                (Text(running.Header(PageSelection.Default)), Text(running.Header(PageSelection.Even)), Text(running.Footer(PageSelection.First))));
        }
    }

    [Fact]
    public void A_Header_Gives_Up_Its_Formatting_Before_Its_Text()
    {
        InlineStyle bold = InlineStyle.Default with { FontFamily = "Liberation Sans Narrow", FontSize = 9, Bold = true };
        RichTextParagraph words = RichTextParagraph.Empty;
        for (int i = 0; i < 20; i++)
            words = words.InsertText(words.Length, "word " + (i % 10), i % 2 == 0 ? bold : InlineStyle.Default);

        (string header, DocumentWriteResult result) = Save(words);
        Assert.Equal("&L" + words.Text, header);
        Assert.Equal("xlsx.header.length", Assert.Single(result.Diagnostics).Code);

        (header, _) = Save(RichTextParagraph.Plain(new string('&', 400)));
        Assert.Equal("&L" + new string('&', 252), header); // Each of them is two, and none is cut in half.
    }

    [Fact]
    public void The_Header_Of_A_Text_Document_Fills_The_Areas()
    {
        var stops = new ParagraphTabStops([new ParagraphTabStop(225, TabAlignment.Center), new ParagraphTabStop(450, TabAlignment.Right)]);
        RichTextParagraph Tabbed(string text) => RichTextParagraph.Plain(text).WithParagraphStyle(ParagraphStyle.Default with { TabStops = stops });
        RichTextParagraph centred = RichTextParagraph.Plain("below\u2028it").WithParagraphStyle(ParagraphStyle.Default with { Alignment = TextAlignment.Center });

        Assert.Equal("&LLeft&CMiddle&RRight", Save(Tabbed("Left\tMiddle\tRight")).Header);
        Assert.Equal("&LLeft&C\nbelow\nit", Save(Tabbed("Left"), centred).Header);
        Assert.Equal("&Lno stop", Save(RichTextParagraph.Plain("no\tstop")).Header);
    }

    [Theory]
    [InlineData("", "<pageSetup paperSize=\"9\" scale=\"60\"/>", "xlsx.page.scale")]
    [InlineData("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>", "<pageSetup paperSize=\"9\"/>", "xlsx.page.scale")]
    [InlineData("", "<headerFooter><oddHeader>&amp;C&amp;G</oddHeader></headerFooter>", "xlsx.header.content")]
    public void What_The_Model_Has_No_Room_For_Is_Reported(string before, string after, string code)
    {
        XlsxReadResult result = Read([(before, after)]);
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void The_Page_Stands_Where_A_Worksheet_Has_It()
    {
        var link = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("x"), cachedText: "x") { Hyperlink = new CellHyperlink("https://example.com/"), Note = new CellNote("n", "a", null) };
        RichTextDocument document = new SpreadsheetWorkbook([new SpreadsheetWorksheet("S", [new SpreadsheetRow(0, [link])])]).ToRichTextDocument()
            .WithPageGeometry(new PageGeometry(612, 792, 36, 36, 36, 36))
            .WithRunningContent(RunningContent.Empty.WithFooter(PageSelection.Default, [RichTextParagraph.Plain("f")]));
        XElement margins = Worksheet(document).Element(Main + "pageMargins")!;
        Assert.Equal(("0.3", "0"), ((string?)margins.Attribute("header"), (string?)margins.Attribute("footer"))); // There is no header to stand at the edge.
        Assert.Equal(["sheetData", "hyperlinks", "pageMargins", "pageSetup", "headerFooter"],
            Worksheet(document).Elements().Select(element => element.Name.LocalName).Where(name => name is not ("cols" or "dimension" or "sheetFormatPr" or "sheetViews")));
    }

    private static string Text(IEnumerable<RichTextParagraph> paragraphs) => string.Join('|', paragraphs.Select(paragraph => paragraph.Text));

    private IReadOnlyList<RichTextParagraph> Header(string codes) =>
        Read(Margins + "<pageSetup paperSize=\"1\"/>" + Bands(("oddHeader", codes))).Document.RunningContent.Header(PageSelection.Default);

    private static string Bands(params (string Name, string Codes)[] bands) => Bands(bands, "");

    private static string Bands((string Name, string Codes)[] bands, string attributes) =>
        $"<headerFooter{attributes}>" + string.Concat(bands.Select(band => new XElement(band.Name, band.Codes).ToString(SaveOptions.DisableFormatting))) + "</headerFooter>";

    private (string Header, DocumentWriteResult Result) Save(params RichTextParagraph[] header)
    {
        RichTextDocument document = RichTextDocument.FromPlainText("x").WithRunningContent(RunningContent.Empty.WithHeader(PageSelection.Default, header));
        using var stream = new MemoryStream();
        DocumentWriteResult result = _codec.Write(document, stream);
        return ((string)Worksheet(stream).Element(Main + "headerFooter")!.Element(Main + "oddHeader")!, result);
    }

    private IReadOnlyList<XElement> Page(RichTextDocument document) =>
        [.. Worksheet(document).Elements().Where(element => element.Name.LocalName is "pageMargins" or "pageSetup" or "headerFooter")];

    private XElement Worksheet(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        return Worksheet(stream);
    }

    private static XElement Worksheet(Stream stream)
    {
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        using Stream sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        return XDocument.Load(sheet, LoadOptions.PreserveWhitespace).Root!;
    }

    private RichTextDocument ReadAgain(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        stream.Position = 0;
        return _codec.Read(stream).Document;
    }

    private XlsxReadResult Read(params string[] pages)
    {
        XlsxReadResult result = Read([.. pages.Select(page => ("", page))]);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        return result;
    }

    private XlsxReadResult Read((string Before, string After)[] sheets)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }

            const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            IEnumerable<int> numbers = Enumerable.Range(1, sheets.Length);
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{office}\"><sheets>" +
                string.Concat(numbers.Select(i => $"<sheet name=\"Sheet{i}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>")) + "</sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                $"<Relationship Id=\"rId0\" Type=\"{office}/styles\" Target=\"styles.xml\"/>" +
                string.Concat(numbers.Select(i => $"<Relationship Id=\"rId{i}\" Type=\"{office}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>")) + "</Relationships>");
            Add("xl/styles.xml", $"<styleSheet xmlns=\"{Main}\"><fonts><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts></styleSheet>");
            foreach (int i in numbers)
            {
                Add($"xl/worksheets/sheet{i}.xml", $"<worksheet xmlns=\"{Main}\">{sheets[i - 1].Before}<sheetData><row r=\"1\"><c r=\"A1\"><v>{i}</v></c></row></sheetData>{sheets[i - 1].After}</worksheet>");
            }
        }

        stream.Position = 0;
        return Assert.IsType<XlsxReadResult>(_codec.Read(stream));
    }
}
