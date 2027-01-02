using Broiler.Documents.Cli.Commands;
using Broiler.Documents.Cli.Rendering;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// A spreadsheet program leaves the hidden columns and rows of a sheet out when it prints. So does
/// a render here (<see cref="SheetHiddenCells"/>), while the document keeps them.
/// </summary>
public sealed class SheetHiddenCellsTests
{
    private const double Width = 60;

    private static SpreadsheetCell Cell(string address, string text, int columns = 1, int rows = 1, float? size = null, bool wrap = false,
        BColor fill = default, TextAlignment alignment = TextAlignment.Left)
    {
        Assert.True(CellAddress.TryParse(address, out CellAddress at));
        return new(at, text.Length == 0 ? CellValue.Empty : CellValue.FromText(text), columnSpan: columns, rowSpan: rows, shading: fill)
        {
            Font = new InlineStyle { FontSize = size },
            WrapText = wrap,
            Alignment = alignment,
        };
    }

    private static SpreadsheetRow[] Rows(params SpreadsheetCell[] cells) =>
        [.. Enumerable.Range(0, cells.Max(cell => cell.Address.Row) + 1)
            .Select(row => new SpreadsheetRow(row, [.. cells.Where(cell => cell.Address.Row == row)]))];

    /// <summary>Columns A to E with their addresses as text in row 1.</summary>
    private static SpreadsheetCell[] Five => [.. "ABCDE".Select(column => Cell(column + "1", column + "1"))];

    private static SpreadsheetWorksheet Worksheet(SpreadsheetRow[] rows, int[] hidden, int columns = 5, string name = "Sheet") =>
        new(name, rows, [.. Enumerable.Repeat(Width, columns)])
        {
            Columns = [.. Enumerable.Range(0, columns).Select(column => new SpreadsheetColumn(column, Width, hidden: hidden.Contains(column)))],
        };

    private static RichTextDocument Sheet(SpreadsheetRow[] rows, params int[] hidden) =>
        new SpreadsheetWorkbook([Worksheet(rows, hidden)]).ToRichTextDocument();

    /// <summary>The same sheet with rows hidden, by their numbers.</summary>
    private static SpreadsheetRow[] Hide(SpreadsheetRow[] rows, params int[] numbers) =>
        [.. rows.Select(row => new SpreadsheetRow(row.RowIndex, row.Cells, row.Height, numbers.Contains(row.RowIndex + 1)))];

    private static LayoutPage[] Pages(RichTextDocument document)
    {
        RenderPipeline pipeline = RenderPipeline.Create(CommandLine.Parse(RenderCommand.Create().Spec, []));
        using RenderSession session = pipeline.Open(document);
        return [.. session.Layout.Pages];
    }

    private static string Text(LayoutLine line) => string.Concat(line.Pieces.Select(piece => piece.Text));

    private static string[] Texts(LayoutPage page) => [.. page.Lines.Select(Text).Where(text => text.Length > 0)];

    /// <summary>The cells of a page as columns of <see cref="Width"/>: where each starts and ends.</summary>
    private static (double Start, double End)[] Boxes(LayoutPage page, double left) =>
        [.. page.Cells.Select(cell => (Math.Round((cell.Bounds.Left - left) / Width, 2), Math.Round((cell.Bounds.Right - left) / Width, 2)))];

    private static double Left => Pages(Sheet(Rows(Cell("A1", "A1"))))[0].Cells[0].Bounds.Left;

    [Fact]
    public void A_Hidden_Column_Is_Not_Drawn_And_The_Next_Moves_Up()
    {
        RichTextDocument document = Sheet(Rows(Five), 1);

        LayoutPage page = Assert.Single(Pages(document));
        Assert.Equal(["A1", "C1", "D1", "E1"], Texts(page));
        Assert.Equal([0, 1, 2, 3], Boxes(page, Left).Select(box => box.Start));

        // The document itself keeps the column and its text.
        Assert.Contains(document.Paragraphs, paragraph => paragraph.Text == "B1");
        Assert.Equal(5, document.Tables[0].ColumnWidths.Count);
        Assert.Equal(5, document.Tables[0].Rows[0].Cells.Count);
    }

    [Fact]
    public void Hidden_Text_Does_Not_Reach_The_Layout()
    {
        RichTextDocument laidOut = SheetHiddenCells.ForLayout(Sheet(Rows(Five), 1, 3), Measured);

        Assert.Equal(["A1", "", "C1", "", "E1"], laidOut.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(3, laidOut.Tables[0].ColumnWidths.Count);
    }

    private static LayoutResult Measured(RichTextDocument document) =>
        new DocumentLayout(new LayoutSettings(), new ImageStore()).Layout(document, DocumentPageBox.Default);

    [Theory]
    [InlineData("xlsx")]
    [InlineData("ods")]
    [InlineData("xls")]
    public void Each_Format_Hides_Its_Columns(string format)
    {
        DocumentCodec codec = format switch
        {
            "xlsx" => new Xlsx.XlsxDocumentCodec(),
            "ods" => new Ods.OdsDocumentCodec(),
            _ => new Xls.XlsDocumentCodec(),
        };
        using var stream = new MemoryStream();
        codec.Write(Sheet(Rows(Five), 1, 2), stream);
        stream.Position = 0;

        LayoutPage page = Assert.Single(Pages(codec.Read(stream).Document));
        Assert.Equal(["A1", "D1", "E1"], Texts(page));
        Assert.Equal([0, 1, 2], Boxes(page, page.Cells[0].Bounds.Left).Select(box => Math.Round(box.Start, 1)));
    }

    [Fact]
    public void A_Column_Without_A_Width_Is_Hidden_And_A_Folded_Group_Only_Where_It_Says_So()
    {
        SpreadsheetWorksheet sheet = new("Sheet", Rows(Five), [Width, 0, Width, Width, Width])
        {
            Columns =
            [
                new SpreadsheetColumn(1, 0),
                new SpreadsheetColumn(2, Width, hidden: true, outlineLevel: 1),
                new SpreadsheetColumn(3, Width, collapsed: true), // The column beside the group, which Excel marks.
                new SpreadsheetColumn(4, Width, outlineLevel: 1),
            ],
        };

        LayoutPage page = Assert.Single(Pages(new SpreadsheetWorkbook([sheet]).ToRichTextDocument()));
        Assert.Equal(["A1", "D1", "E1"], Texts(page));
        Assert.Equal([0, 1, 2], Boxes(page, Left).Select(box => box.Start));
    }

    [Theory]
    [InlineData("A1", 3, new[] { 1 }, 0, 2)] // over it
    [InlineData("B1", 3, new[] { 1 }, 1, 3)] // out of it
    [InlineData("B1", 3, new[] { 1, 2 }, 1, 2)]
    [InlineData("A1", 3, new[] { 2 }, 0, 2)] // into it
    [InlineData("B1", 3, new[] { 0, 4 }, 0, 3)] // beside it
    public void A_Merged_Cell_Covers_What_Is_Visible_Of_It(string address, int columns, int[] hidden, double start, double end)
    {
        BColor fill = new(255, 204, 0);

        LayoutPage page = Assert.Single(Pages(Sheet(Rows(Cell(address, "merged", columns, fill: fill)), hidden)));

        Assert.Equal(["merged"], Texts(page));
        Assert.Equal([(start, end)], Boxes(page, Left));
        Assert.Equal(fill, page.Cells[0].Shading);
    }

    [Fact]
    public void A_Merged_Cell_In_Hidden_Columns_Only_Is_Not_Drawn()
    {
        LayoutPage page = Assert.Single(Pages(Sheet(Rows(Cell("A1", "A1"), Cell("B1", "gone", 2, rows: 2), Cell("D1", "D1"), Cell("A2", "A2"), Cell("D2", "D2")), 1, 2)));

        Assert.Equal(["A1", "D1", "A2", "D2"], Texts(page));
        Assert.Equal([0, 1, 0, 1], Boxes(page, Left).Select(box => box.Start));
    }

    [Fact]
    public void Pages_Are_Cut_After_The_Columns_That_Are_Drawn()
    {
        // An A4 page has room for seven of these columns between its margins.
        SpreadsheetRow[] rows = Rows([.. Enumerable.Range(0, 16).Select(column => Cell((char)('A' + column) + "1", ((char)('A' + column)).ToString()))]);
        string[] Drawn(params int[] hidden) =>
            [.. Pages(new SpreadsheetWorkbook([Worksheet(rows, hidden, columns: 16)]).ToRichTextDocument()).Select(page => string.Concat(Texts(page)))];

        Assert.Equal(["ABCDEFG", "HIJKLMN", "OP"], Drawn());
        Assert.Equal(["ABEFGHI", "JKLMNOP"], Drawn(2, 3));
        Assert.Equal(["ABCDEFG", "OP"], Drawn(7, 8, 9, 10, 11, 12, 13));
    }

    [Fact]
    public void A_Repeated_Header_Row_Leaves_The_Column_Out_On_Every_Page()
    {
        RichTextDocument document = Sheet(Rows([.. Enumerable.Range(1, 120).SelectMany(row => new[] { Cell("A" + row, "A" + row), Cell("B" + row, "B" + row), Cell("C" + row, "C" + row) })]), 1);
        DocumentTable table = document.Tables[0];
        TableRow[] rows = [new TableRow(table.Rows[0].Cells, isHeader: true), .. table.Rows.Skip(1)];
        document = document.WithTables([new DocumentTable(table.ParagraphIndex, table.ParagraphCount, rows, table.ColumnWidths) { Columns = table.Columns }]);

        LayoutPage[] pages = Pages(document);
        Assert.True(pages.Length > 1);
        Assert.All(pages, page => Assert.Equal(["A1", "C1"], Texts(page)[..2]));
        Assert.DoesNotContain(pages.SelectMany(Texts), text => text.StartsWith('B'));
    }

    [Fact]
    public void A_Sheet_With_Every_Column_Hidden_Leaves_No_Page()
    {
        int[] all = [0, 1, 2, 3, 4];
        Assert.Empty(Assert.Single(Pages(Sheet(Rows(Five), all))).Cells); // A document has one page at least.

        RichTextDocument document = new SpreadsheetWorkbook(
        [
            Worksheet(Rows(Five), all, name: "One"),
            Worksheet(Rows(Cell("A1", "second")), [], name: "Two"),
            Worksheet(Rows(Five), all, name: "Three"),
            Worksheet(Rows(Cell("A1", "fourth")), [], name: "Four"),
        ]).ToRichTextDocument();

        Assert.Equal(["second", "fourth"], Pages(document).Select(page => Assert.Single(Texts(page))));
    }

    [Fact]
    public void A_Row_Stays_As_High_As_Its_Hidden_Cells_Need_It()
    {
        const string Long = "text that takes several lines in a narrow column";
        double[] Tops(params int[] hidden) => [.. Pages(Sheet(Rows(
                Cell("A1", "A1"), Cell("B1", "tall", size: 30), Cell("A2", "A2"), Cell("B2", Long, wrap: true),
                Cell("A3", "A3"), Cell("B3", "three\nlines\nhere"), Cell("A4", "A4"), Cell("B4", "reaches down", rows: 2, size: 30), Cell("A5", "A5"), Cell("A6", "A6")), hidden))[0]
            .Cells.Where(cell => cell.Bounds.Left < Left + 1).Select(cell => Math.Round(cell.Bounds.Top, 2))];

        double[] shown = Tops();
        double[] drawn = Tops(1);

        Assert.Equal(shown[..4], drawn[..4]);
        Assert.Equal(6, drawn.Length);
    }

    [Fact]
    public void Rows_With_Text_In_Hidden_Columns_Only_Print_Nothing_After_The_Last_That_Shows()
    {
        RichTextDocument document = Sheet(Rows([Cell("A1", "A1"), Cell("A3", "A3"), .. Enumerable.Range(1, 200).Select(row => Cell("B" + row, "B" + row))]), 1);

        LayoutPage page = Assert.Single(Pages(document));
        Assert.Equal(["A1", "A3"], Texts(page));
        Assert.Equal(2 * page.Cells[0].Bounds.Height, page.Cells[1].Bounds.Top - page.Cells[0].Bounds.Top, 1);
    }

    [Fact]
    public void Text_Runs_On_Over_A_Hidden_Column_To_The_Next()
    {
        LayoutPage page = Assert.Single(Pages(Sheet(Rows(Cell("A1", "text wider than A"), Cell("E2", "right as well", alignment: TextAlignment.Right)), 1, 3)));

        Assert.Equal(["text wider than A", "right as well"], Texts(page));
    }

    [Fact]
    public void A_Hidden_Row_Is_Not_Drawn_And_The_Next_Moves_Up()
    {
        RichTextDocument document = Sheet(Hide(Rows(Cell("A1", "A1"), Cell("A2", "gone"), Cell("B2", "B2", size: 30), Cell("A3", "A3"), Cell("A5", "A5")), 2, 4));

        LayoutPage page = Assert.Single(Pages(document));
        Assert.Equal(["A1", "A3", "A5"], Texts(page));
        double line = page.Cells[0].Bounds.Height;
        Assert.Equal([0, 1, 2], page.Cells.Select(cell => Math.Round((cell.Bounds.Top - page.Cells[0].Bounds.Top) / line, 2)));

        Assert.Equal(5, document.Tables[0].Rows.Count); // The document itself keeps the row and its text.
        Assert.Contains(document.Paragraphs, paragraph => paragraph.Text == "gone");
        Assert.DoesNotContain(SheetHiddenCells.ForLayout(document, Measured).Paragraphs, paragraph => paragraph.Text is "gone" or "B2");
    }

    [Theory]
    [InlineData("xlsx")]
    [InlineData("ods")]
    [InlineData("xls")]
    public void Each_Format_Hides_Its_Rows(string format)
    {
        DocumentCodec codec = format switch
        {
            "xlsx" => new Xlsx.XlsxDocumentCodec(),
            "ods" => new Ods.OdsDocumentCodec(),
            _ => new Xls.XlsDocumentCodec(),
        };
        using var stream = new MemoryStream();
        codec.Write(Sheet(Hide(Rows(Cell("A1", "A1"), Cell("A2", "gone"), Cell("A3", "A3")), 2)), stream);
        stream.Position = 0;

        Assert.Equal(["A1", "A3"], Texts(Assert.Single(Pages(codec.Read(stream).Document))));
    }

    [Theory]
    [InlineData(new[] { 3 }, 1, 3)] // over it
    [InlineData(new[] { 2 }, 1, 3)] // out of it
    [InlineData(new[] { 2, 3 }, 1, 2)]
    [InlineData(new[] { 4 }, 1, 3)] // into it
    [InlineData(new[] { 1, 5 }, 0, 3)] // beside it
    public void A_Merged_Cell_Covers_The_Visible_Rows_Of_It(int[] hidden, double start, double end)
    {
        SpreadsheetCell[] others = [.. Enumerable.Range(1, 5).Select(row => Cell("A" + row, "A" + row)), .. Enumerable.Range(1, 5).Select(row => Cell("C" + row, "C" + row))];
        LayoutPage page = Assert.Single(Pages(Sheet(Hide(Rows([Cell("B2", "merged", rows: 3), .. others]), hidden))));

        double line = page.Cells[0].Bounds.Height;
        LayoutCell merged = Assert.Single(page.Cells, cell => Math.Abs(cell.Bounds.Left - Left - Width) < 1);
        Assert.Equal((start, end), (Math.Round((merged.Bounds.Top - page.Cells[0].Bounds.Top) / line, 1), Math.Round((merged.Bounds.Bottom - page.Cells[0].Bounds.Top) / line, 1)));
        Assert.Single(Texts(page), "merged");
        Assert.Equal(2 * (5 - hidden.Length) + 1, Texts(page).Length);
    }

    [Fact]
    public void A_Merged_Cell_Is_Drawn_Only_Where_A_Row_And_A_Column_Of_It_Are_Visible()
    {
        string[] Drawn(int[] columns, params int[] rows) =>
            Texts(Pages(Sheet(Hide(Rows(Cell("A1", "A1"), Cell("B2", "merged", 2, rows: 2), Cell("D4", "D4")), rows), columns))[0]);

        Assert.Equal(["A1", "merged", "D4"], Drawn([1], 2));
        Assert.Equal(["A1", "D4"], Drawn([1], 2, 3));
        Assert.Equal(["A1", "D4"], Drawn([1, 2], 2));
    }

    [Fact]
    public void A_Merged_Cell_That_Starts_In_The_Last_Row_Is_Drawn_Below_It()
    {
        Assert.Equal(["A1", "tail"], Texts(Assert.Single(Pages(Sheet(Hide(Rows(Cell("A1", "A1"), Cell("A2", "tail", rows: 3)), 2))))));
    }

    [Fact]
    public void Hidden_Rows_Take_No_Room_On_A_Page_And_Do_Not_Repeat()
    {
        RichTextDocument document = Sheet(Hide(Rows([.. Enumerable.Range(1, 200).Select(row => Cell("A" + row, "A" + row))]), [1, .. Enumerable.Range(10, 90)]));
        DocumentTable table = document.Tables[0];
        TableRow[] rows = [.. table.Rows.Select((row, index) => new TableRow(row.Cells, isHeader: index < 2, isHidden: row.IsHidden))];
        LayoutPage[] pages = Pages(document.WithTables([new DocumentTable(table.ParagraphIndex, table.ParagraphCount, rows, table.ColumnWidths)]));

        Assert.Equal(3, pages.Length);
        Assert.All(pages, page => Assert.Equal("A2", Texts(page)[0]));
        Assert.Equal(["A9", "A100"], Texts(pages[0])[7..9]);
    }

    [Fact]
    public void A_Sheet_With_Every_Row_Hidden_Leaves_No_Page()
    {
        RichTextDocument document = new SpreadsheetWorkbook(
        [
            Worksheet(Hide(Rows(Five), 1), [], name: "One"),
            Worksheet(Rows(Cell("A1", "second")), [], name: "Two"),
            Worksheet(Hide(Rows(Five), 1), [], name: "Three"),
        ]).ToRichTextDocument();

        Assert.Equal(["second"], Texts(Assert.Single(Pages(document))));
    }

    [Fact]
    public void A_Document_Where_Nothing_Is_Hidden_Is_Laid_Out_As_It_Is()
    {
        RichTextDocument sheet = Sheet(Rows(Five));
        RichTextDocument text = Sheet(Rows(Five), 1).WithStyleDefaults(new DocumentStyleDefaults());

        Assert.Same(sheet, SheetHiddenCells.ForLayout(sheet, _ => throw new InvalidOperationException("nothing to measure")));
        Assert.Same(text, SheetHiddenCells.ForLayout(text, _ => throw new InvalidOperationException("nothing to measure")));
    }
}
