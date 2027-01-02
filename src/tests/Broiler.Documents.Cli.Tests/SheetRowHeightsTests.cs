using Broiler.Documents.Cli.Commands;
using Broiler.Documents.Cli.Rendering;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// A spreadsheet program draws a row without text as high as the others. So does a
/// render here (<see cref="SheetRowHeights"/>), while the document says nothing of it.
/// </summary>
public sealed class SheetRowHeightsTests
{
    private static SpreadsheetCell Cell(int row, string text, int column = 0, int rows = 1, float? size = null) =>
        new(new CellAddress(row, column), text.Length == 0 ? CellValue.Empty : CellValue.FromText(text), rowSpan: rows)
        {
            Font = new InlineStyle { FontSize = size },
        };

    private static RichTextDocument Sheet(params SpreadsheetRow[] rows) =>
        new SpreadsheetWorkbook([new SpreadsheetWorksheet("Rows", rows)]).ToRichTextDocument();

    private static LayoutPage[] Pages(RichTextDocument document)
    {
        RenderPipeline pipeline = RenderPipeline.Create(CommandLine.Parse(RenderCommand.Create().Spec, []));
        using RenderSession session = pipeline.Open(document);
        return [.. session.Layout.Pages];
    }

    /// <summary>Where the rows with text start below the first, in rows.</summary>
    private static double[] Places(RichTextDocument document)
    {
        LayoutPage page = Assert.Single(Pages(document));
        double[] tops = [.. page.Cells.Select(cell => cell.Bounds.Top).Distinct().Order()];
        double height = page.Cells[0].Bounds.Height;
        return [.. tops.Select(top => Math.Round((top - tops[0]) / height, 2))];
    }

    [Theory]
    [InlineData(null)]
    [InlineData(8f)] // An XLSX states the font of each cell, and not its document's.
    [InlineData(24f)]
    public void A_Row_Without_Text_Is_Drawn_As_High_As_A_Line(float? size)
    {
        RichTextDocument document = Sheet(
            new SpreadsheetRow(0, [Cell(0, "one", size: size)]),
            new SpreadsheetRow(1, []),
            new SpreadsheetRow(2, [Cell(2, "")]),
            new SpreadsheetRow(3, [Cell(3, "four", size: size)]),
            new SpreadsheetRow(4, [Cell(4, "five", size: size)]));

        Assert.Equal([0, 3, 4], Places(document).Where(place => place is 0 or >= 3));
        Assert.All(document.Tables[0].Rows, row => Assert.Equal(0, row.MinHeight));
    }

    [Fact]
    public void A_Stated_Height_And_A_Hidden_Row_Stay_As_They_Are()
    {
        double line = Pages(Sheet(new SpreadsheetRow(0, [Cell(0, "one")])))[0].Cells[0].Bounds.Height;

        double[] Tops(SpreadsheetRow blank) => [.. Pages(Sheet(new SpreadsheetRow(0, [Cell(0, "one")]), blank, new SpreadsheetRow(2, [Cell(2, "three")])))[0]
            .Cells.Select(cell => cell.Bounds.Top)];
        double[] tall = Tops(new SpreadsheetRow(1, [], height: 40));
        double[] hidden = Tops(new SpreadsheetRow(1, [], hidden: true));

        Assert.Equal(line + 40, tall[^1] - tall[0], 2);
        Assert.Equal(line, hidden[^1] - hidden[0], 2);
    }

    [Fact]
    public void An_Empty_Row_With_Borders_Shows_Them_And_Nothing_Below_The_Last_Takes_Space()
    {
        SpreadsheetCell framed = new(new CellAddress(1, 0), CellValue.Empty) { Borders = CellBorders.All(new TableBorder(BColor.Black, 1)) };
        RichTextDocument document = Sheet(
            [new SpreadsheetRow(0, [Cell(0, "one")]), new SpreadsheetRow(1, [framed]), .. Enumerable.Range(2, 500).Select(row => new SpreadsheetRow(row, [Cell(row, "")]))]);

        LayoutPage page = Assert.Single(Pages(document));
        Assert.Equal(2, page.Cells.Count);
        Assert.Equal(page.Cells[0].Bounds.Height, page.Cells[1].Bounds.Height, 2);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)] // The layout drew the end as soon as one of the rows had no height of its own.
    [InlineData(100)]
    [InlineData(199)]
    public void The_Empty_End_Of_A_Sheet_Is_Not_Drawn_Where_Its_Rows_Have_Heights(int without)
    {
        SpreadsheetRow[] rows = [.. Enumerable.Range(0, 200).Select(row =>
            new SpreadsheetRow(row, [Cell(row, row == 1 ? "text" : "")], height: row == without ? null : 20))];
        RichTextDocument document = new SpreadsheetWorkbook([new SpreadsheetWorksheet("A", rows), new SpreadsheetWorksheet("B", rows)]).ToRichTextDocument();

        Assert.Equal(2, Pages(document).Length);
        Assert.Equal(20, document.Tables[0].Rows[150].MinHeight); // The document itself keeps what it says.
    }

    [Fact]
    public void Text_That_Reaches_Into_The_Empty_End_Keeps_The_Height_Of_Its_Rows()
    {
        RichTextDocument document = Sheet([.. Enumerable.Range(0, 200).Select(row =>
            new SpreadsheetRow(row, row == 0 ? [Cell(0, "title", rows: 3)] : [], height: 30))]);

        Assert.Equal(90, Assert.Single(Assert.Single(Pages(document)).Cells).Bounds.Height, 2);
    }

    [Fact]
    public void Text_That_Reaches_Over_Rows_Leaves_Each_Its_Height()
    {
        RichTextDocument document = Sheet(
            new SpreadsheetRow(0, [Cell(0, "title", rows: 3)]), new SpreadsheetRow(1, []), new SpreadsheetRow(2, []),
            new SpreadsheetRow(3, [Cell(3, "four")]), new SpreadsheetRow(4, [Cell(4, "five")]));

        LayoutPage page = Assert.Single(Pages(document));
        double line = page.Cells[^1].Bounds.Height;
        Assert.Equal(3 * line, page.Cells[0].Bounds.Height, 1);
    }

    [Fact]
    public void A_Document_Without_Such_A_Row_Is_Laid_Out_As_It_Is()
    {
        RichTextDocument sheet = Sheet(new SpreadsheetRow(0, [Cell(0, "one")]), new SpreadsheetRow(1, [Cell(1, "two")]), new SpreadsheetRow(2, []));
        RichTextDocument text = RichTextDocument.FromParagraphs([RichTextParagraph.Empty, RichTextParagraph.Plain("after")])
            .WithTables([new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0)])])]);

        Assert.Same(sheet, SheetRowHeights.ForLayout(sheet, _ => throw new InvalidOperationException("nothing to measure")));
        Assert.Same(text, SheetRowHeights.ForLayout(text, _ => throw new InvalidOperationException("nothing to measure")));
    }
}
