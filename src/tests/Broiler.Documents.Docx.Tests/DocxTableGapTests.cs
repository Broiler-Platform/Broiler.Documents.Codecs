using System.IO.Compression;
using System.Xml.Linq;

namespace Broiler.Documents.Docx.Tests;

/// <summary>
/// Columns a row of the model has no cell in: a sheet's empty cells, and the cells
/// a merge above covers in an ODT. DOCX only sets cells one after another, so what
/// is left out moves the rest of the row.
/// </summary>
public sealed class DocxTableGapTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>A table of one paragraph per cell, from the columns and spans of each row's cells.</summary>
    private static RichTextDocument Table(int widths, params (int Column, int RowSpan)[][] rows)
    {
        var paragraphs = new List<RichTextParagraph>();
        var built = new List<TableRow>();
        foreach ((int Column, int RowSpan)[] row in rows)
        {
            var cells = new List<TableCell>();
            foreach ((int column, int rowSpan) in row)
            {
                cells.Add(new TableCell(paragraphs.Count, 1, column, rowSpan: rowSpan));
                paragraphs.Add(RichTextParagraph.Create("r" + built.Count + "c" + column, InlineStyle.Default, ParagraphStyle.Default));
            }

            built.Add(new TableRow(cells));
        }

        int count = paragraphs.Count;
        paragraphs.Add(RichTextParagraph.Create("after", InlineStyle.Default, ParagraphStyle.Default));
        return RichTextDocument.FromParagraphs(paragraphs)
            .WithTables([new DocumentTable(0, count, built, columnWidths: [.. Enumerable.Repeat(50d, widths)])]);
    }

    private static XElement Written(RichTextDocument document)
    {
        using var archive = new ZipArchive(new MemoryStream(DocxDocumentCodec.WriteToArray(document)));
        using Stream part = archive.GetEntry("word/document.xml")!.Open();
        return XElement.Load(part).Descendants(W + "tbl").Single();
    }

    private static RichTextDocument RoundTrip(RichTextDocument document) =>
        new DocxDocumentCodec().Read(new MemoryStream(DocxDocumentCodec.WriteToArray(document))).Document;

    private static IEnumerable<(int Row, int Column, string Text)> Texts(RichTextDocument document) =>
        document.Tables[0].Rows.SelectMany((row, index) => row.Cells
            .Where(cell => cell.ParagraphCount > 0 && document.Paragraphs[cell.ParagraphIndex].Length > 0)
            .Select(cell => (index, cell.ColumnIndex, document.Paragraphs[cell.ParagraphIndex].Text)));

    [Fact]
    public void Every_Value_Keeps_Its_Column()
    {
        RichTextDocument document = Table(5, [(0, 1), (2, 1), (4, 1)], [(1, 1), (4, 1)], [(3, 1)]);

        Assert.Equal(Texts(document), Texts(RoundTrip(document)));
    }

    [Fact]
    public void A_Gap_Is_Filled_With_A_Cell_For_Each_Column()
    {
        XElement row = Written(Table(5, [(0, 1), (3, 1)])).Element(W + "tr")!;

        Assert.Equal(["r0c0", "", "", "r0c3"], row.Elements(W + "tc").Select(cell => cell.Value));
        Assert.All(row.Elements(W + "tc"), cell => Assert.Single(cell.Elements(W + "p")));
        Assert.Equal("1", (string?)row.Element(W + "trPr")?.Element(W + "gridAfter")?.Attribute(W + "val"));
    }

    [Theory]
    [InlineData(3, "")]
    [InlineData(2, "under")]
    public void A_Covered_Cell_Without_Paragraphs_Is_Written_With_Those_No_Cell_Owns(int start, string expected)
    {
        // An RTF's covered cell leaves its text at its index, in no cell. A merge made
        // in the model gives the covered cell the index of the next one instead.
        var document = RichTextDocument.FromParagraphs(
            [.. new[] { "tall", "b1", "under", "b2", "after" }.Select(RichTextParagraph.Plain)])
            .WithTables([new DocumentTable(0, 4, [
                new TableRow([new TableCell(0, 1, 0, rowSpan: 2), new TableCell(1, 1, 1)]),
                new TableRow([new TableCell(start, 0, 0, isRowSpanContinuation: true), new TableCell(3, 1, 1)]),
            ], [50, 50])]);

        XElement row = Written(document).Elements(W + "tr").Last();

        Assert.Equal([expected, "b2"], row.Elements(W + "tc").Select(cell => cell.Value));
    }

    [Fact]
    public void A_Row_Says_Where_It_Starts_And_Needs_No_Cells_For_That()
    {
        XElement row = Written(Table(5, [(0, 1), (4, 1)], [(3, 1)])).Elements(W + "tr").Last();

        Assert.Single(row.Elements(W + "tc"));
        Assert.Equal("3", (string?)row.Element(W + "trPr")?.Element(W + "gridBefore")?.Attribute(W + "val"));
    }

    [Fact]
    public void A_Row_Without_Cells_Is_Written_With_One()
    {
        // LibreOffice 24.2 takes the whole table apart otherwise.
        RichTextDocument document = Table(3, [(0, 1), (2, 1)], [], [(1, 1)]);

        Assert.All(Written(document).Elements(W + "tr"), row => Assert.NotEmpty(row.Elements(W + "tc")));
        Assert.Equal(Texts(document), Texts(RoundTrip(document)));
    }

    [Fact]
    public void A_Row_That_Reaches_Past_Column_63_Gets_One_Cell_For_Each_Gap()
    {
        RichTextDocument document = Table(0, [(0, 1), (2, 1), (70, 1)], [(0, 1), (4, 1)]);
        XElement[] rows = [.. Written(document).Elements(W + "tr")];

        Assert.Equal(["r0c0", "", "r0c2", "", "r0c70"], rows[0].Elements(W + "tc").Select(cell => cell.Value));
        Assert.Equal(["1", "67"], rows[0].Elements(W + "tc").Where(cell => cell.Value.Length == 0)
            .Select(cell => (string?)cell.Element(W + "tcPr")!.Element(W + "gridSpan")?.Attribute(W + "val") ?? "1"));
        Assert.Equal(5, rows[1].Elements(W + "tc").Count());
        Assert.Equal(Texts(document), Texts(RoundTrip(document)));
    }

    [Fact]
    public void A_Table_With_Very_Many_Gaps_Gets_One_Cell_For_Each()
    {
        // 1,000 rows of 60 empty columns each.
        RichTextDocument document = Table(0, [.. Enumerable.Range(0, 1000).Select(_ => new[] { (0, 1), (61, 1) })]);
        XElement table = Written(document);

        Assert.All(table.Elements(W + "tr"), row => Assert.Equal(3, row.Elements(W + "tc").Count()));
        Assert.Equal(Texts(document), Texts(RoundTrip(document)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void A_Table_With_Wide_Gaps_Gives_Every_Column_A_Width(int widths)
    {
        // LibreOffice cannot tell where a wide cell ends otherwise.
        XElement[] grid = [.. Written(Table(widths, [(0, 1), (70, 1)])).Element(W + "tblGrid")!.Elements(W + "gridCol")];

        Assert.Equal(71, grid.Length);
        Assert.Equal(widths, grid.Count(column => (string?)column.Attribute(W + "w") == "1000"));
        Assert.Equal(71 - widths, grid.Count(column => (string?)column.Attribute(W + "w") == "960"));
    }

    [Theory]
    // A width or two past the last cell is the table's.
    [InlineData(4, 4)]
    [InlineData(63, 63)]
    // A width for every column a sheet has is not.
    [InlineData(64, 2)]
    [InlineData(16384, 2)]
    public void The_Grid_Leaves_Out_A_Sheets_Unused_Columns(int widths, int written)
    {
        XElement table = Written(Table(widths, [(0, 1), (1, 1)]));

        Assert.Equal(written, table.Element(W + "tblGrid")!.Elements(W + "gridCol").Count());
        Assert.Equal(written - 2, (int?)table.Element(W + "tr")!.Element(W + "trPr")?.Element(W + "gridAfter")?.Attribute(W + "val") ?? 0);
    }

    [Fact]
    public void A_Cell_Under_A_Merge_Adds_No_Paragraph()
    {
        RichTextDocument document = Table(3, [(0, 3), (1, 1), (2, 2)], [(1, 1)], [(1, 1), (2, 1)]);
        RichTextDocument read = RoundTrip(document);

        Assert.Equal(document.PlainText, read.PlainText);
        Assert.Equal(Texts(document), Texts(read));
        Assert.Equal([3, 1, 2], read.Tables[0].Rows[0].Cells.Select(cell => cell.RowSpan));
    }

    [Fact]
    public void An_Ordinary_Paragraph_Under_A_Merge_Is_The_Documents()
    {
        const string cell = "<w:tc><w:tcPr><w:tcW w:w=\"1000\" w:type=\"dxa\"/><w:vMerge{0}/></w:tcPr><w:p>{1}</w:p></w:tc>";
        RichTextDocument read = DocxTestPackage.ReadBody("<w:tbl><w:tblGrid><w:gridCol w:w=\"1000\"/></w:tblGrid><w:tr>" +
            string.Format(cell, " w:val=\"restart\"", "<w:r><w:t>top</w:t></w:r>") + "</w:tr><w:tr>" +
            string.Format(cell, "", "") + "</w:tr></w:tbl><w:p><w:r><w:t>after</w:t></w:r></w:p>").Document;

        Assert.Equal("top\n\nafter", read.PlainText);
    }
}
