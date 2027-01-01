using System.Text;
using Broiler.Documents.Cli.Commands;
using Broiler.Documents.Cli.Rendering;
using Broiler.Documents.Rtf;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// Where a render keeps the lines a paragraph states together, and where it
/// must not (<see cref="WidowControl"/>). Every line is 14 points high and broken
/// by hand, so no font decides where a page ends: ten lines fill one.
/// </summary>
public sealed class WidowControlLayoutTests
{
    private const string Head = @"{\rtf1\ansi\deff0{\fonttbl{\f0\froman Times New Roman;}}" +
        @"\paperw12240\paperh5760\margl1440\margr1440\margt1440\margb1440 ";

    private const string On = @"\widctlpar";
    private const string Off = @"\nowidctlpar";

    private static RichTextDocument Read(string rtf) => RtfReader.Read(Encoding.Latin1.GetBytes(rtf)).Document;

    /// <summary>A paragraph of <paramref name="lines"/> lines.</summary>
    private static string Lines(int lines, string control = "") =>
        @"\pard\plain\f0\fs24\sl-280\slmult0" + control + " " + string.Join(@"\line ", Enumerable.Repeat("x", lines));

    private static LayoutPage[] Pages(RichTextDocument document)
    {
        RenderPipeline pipeline = RenderPipeline.Create(CommandLine.Parse(RenderCommand.Create().Spec, []));
        using RenderSession session = pipeline.Open(document);
        return [.. session.Layout.Pages];
    }

    private static int[] LinesPerPage(string rtf) => [.. Pages(Read(rtf)).Select(page => page.Lines.Count)];

    /// <summary>The lines on the left and on the right half of each page.</summary>
    private static int[][] LinesPerColumn(string rtf) =>
        [.. Pages(Read(rtf)).Select(page => page.Lines.GroupBy(line => line.Pieces[0].X > 300).OrderBy(half => half.Key)
            .Select(half => half.Count()).ToArray())];

    [Theory]
    // One line of the paragraph fits below nine others: it goes with the rest.
    [InlineData(9, 6, On, 9)]
    [InlineData(9, 6, Off, 10)]
    [InlineData(9, 6, "", 10)]
    // One line is left over for the next page: it takes another along.
    [InlineData(4, 7, On, 9)]
    [InlineData(4, 7, Off, 10)]
    [InlineData(4, 7, "", 10)]
    public void Text_Breaks_Where_LibreOffice_Breaks_It(int before, int lines, string control, int firstPage)
    {
        // soffice 24.2 breaks these documents like this.
        string fill = string.Concat(Enumerable.Repeat(Lines(1) + @"\par ", before));

        Assert.Equal([firstPage, before + lines - firstPage], LinesPerPage(Head + fill + Lines(lines, control) + @"\par}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(On)]
    [InlineData(Off)]
    public void Columns_With_Text_Below_Them_Stay_Balanced(string control)
    {
        string rtf = Head + @"\sectd\sbknone\cols2\colsx360 " + Lines(4, control) + @"\par " + Lines(4, control) +
            @"\par\sect\sectd\sbknone\cols1 " + Lines(1) + @"\par}";

        // Four lines side by side, and the one below them on the left.
        Assert.Equal([[5, 4]], LinesPerColumn(rtf));
    }

    [Theory]
    [InlineData(On, 9)]
    [InlineData(Off, 10)]
    public void Columns_Nothing_Follows_Keep_The_Control(string control, int left)
    {
        // Nine lines and a paragraph of four, of which one would fit the first column.
        string rtf = Head + @"\sectd\cols2\colsx360 " + Lines(9) + @"\par " + Lines(4, control) + @"\par}";

        Assert.Equal([[left, 13 - left]], LinesPerColumn(rtf));
    }

    [Theory]
    [InlineData("")]
    [InlineData(On)]
    public void A_Row_That_May_Split_Breaks_After_Any_Line(string control)
    {
        string fill = string.Concat(Enumerable.Repeat(Lines(1) + @"\par ", 9));
        string row = @"\trowd\cellx4320 " + Lines(5, @"\intbl" + control) + @"\cell\row ";
        int[] lines = LinesPerPage(Head + fill + row + Lines(1) + @"\par}");

        Assert.Equal([10, 5], lines);
    }

    [Theory]
    // Placed by the page, the picture would be drawn on both pages with the
    // control, so its paragraph breaks where it meets the foot of the first.
    [InlineData("shpbypage", 1440, 10)]
    // Placed by its paragraph, it goes along to the next page.
    [InlineData("shpbypara", 0, 9)]
    public void A_Shape_Is_Drawn_Once(string placedBy, int top, int firstPage)
    {
        string shape = @"{\shp{\*\shpinst\shpleft4000\shptop" + top + @"\shpright5000\shpbottom" + (top + 400) +
            @"\shpbxcolumn\" + placedBy + @"\shpwr3{\sp{\sn shapeType}{\sv 1}}}}";
        string fill = string.Concat(Enumerable.Repeat(Lines(1) + @"\par ", 9));
        LayoutPage[] pages = Pages(Read(Head + fill + Lines(4, On + shape) + @"\par}"));

        Assert.Equal([firstPage, 13 - firstPage], pages.Select(page => page.Lines.Count));
        Assert.Single(pages.SelectMany(page => page.Shapes));
    }

    [Fact]
    public void The_Document_Keeps_What_It_States()
    {
        RichTextDocument document = Read(Head + @"\trowd\cellx4320 " + Lines(3, @"\intbl" + On) + @"\cell\row " + Lines(3, On) + @"\par}");
        RichTextDocument laidOut = WidowControl.ForLayout(document);

        Assert.NotSame(document, laidOut);
        Assert.All(document.Paragraphs, paragraph => Assert.Equal(2, paragraph.Style.OrphanLines));
        Assert.Null(laidOut.Paragraphs[0].Style.OrphanLines);
        Assert.Null(laidOut.Paragraphs[0].Style.WidowLines);
        Assert.Equal(document.Paragraphs[1].Style, laidOut.Paragraphs[1].Style);
        Assert.Equal(document.PlainText, laidOut.PlainText);
        Assert.Single(laidOut.Tables);
    }

    [Fact]
    public void A_Row_That_Moves_Whole_And_A_Floating_Table_Keep_Theirs()
    {
        RichTextParagraph Cell(string text) => RichTextParagraph.Create(text, InlineStyle.Default,
            ParagraphStyle.Default with { OrphanLines = 2, WidowLines = 2 });
        TableRow Row(int paragraph, bool canSplit) => new([new TableCell(paragraph, 1, 0)], canSplit: canSplit);
        RichTextDocument document = RichTextDocument.FromParagraphs([Cell("splits"), Cell("whole"), Cell("floats"), Cell("text")])
            .WithTables(
            [
                new DocumentTable(0, 2, [Row(0, true), Row(1, false)]),
                new DocumentTable(2, 1, [Row(2, true)], position: new TablePosition(TableAnchor.Page, 20, TableAnchor.Page, 50)),
            ]);

        Assert.Equal([null, 2, 2, 2], WidowControl.ForLayout(document).Paragraphs.Select(paragraph => paragraph.Style.OrphanLines));
    }

    [Fact]
    public void A_Document_With_Nothing_To_Change_Is_Laid_Out_Itself()
    {
        RichTextDocument document = Read(Head + Lines(3, On) + @"\par " + Lines(3, Off) + @"\par}");

        Assert.Same(document, WidowControl.ForLayout(document));
    }
}
