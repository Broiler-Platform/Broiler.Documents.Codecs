using System.Text;
using System.Text.RegularExpressions;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>
/// Columns a row of the model has no cell in. An RTF row has nothing but cells, so
/// each of them is written as one, marked as the file's alone with
/// <c>{\*\brnocell}</c>, and left out again on reading.
/// </summary>
public sealed class RtfTableGapTests
{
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

    private static string Write(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        new RtfDocumentCodec().Write(document, stream);
        return Encoding.Latin1.GetString(stream.ToArray());
    }

    private static RichTextDocument Read(string rtf) => RtfReader.Read(Encoding.Latin1.GetBytes(rtf)).Document;

    /// <summary>The right edges of each row's cells, in columns of 50 points.</summary>
    private static int[][] Edges(string rtf) =>
        [.. rtf.Split(@"\trowd")[1..].Select(row => Regex.Matches(row, @"\\cellx(-?\d+)").Select(edge => int.Parse(edge.Groups[1].Value) / 1000).ToArray())];

    private static IEnumerable<string> Cells(RichTextDocument document) =>
        document.Tables[0].Rows.SelectMany((row, index) => row.Cells.Where(cell => !cell.IsRowSpanContinuation).Select(cell =>
            $"{index}/{cell.ColumnIndex}: {document.Paragraphs[cell.ParagraphIndex].Text}, {cell.RowSpan}x{cell.ColumnSpan}"));

    private static void AssertSame(RichTextDocument expected, RichTextDocument actual)
    {
        Assert.Equal(expected.PlainText, actual.PlainText);
        Assert.Equal(expected.Tables[0].Rows.Count, actual.Tables[0].Rows.Count);
        Assert.Equal(Cells(expected), Cells(actual));
    }

    [Fact]
    public void Every_Row_Is_Written_From_The_First_Column_To_The_Last()
    {
        RichTextDocument document = Table(5, [(0, 1), (2, 1)], [(1, 1), (4, 1)], [(3, 1)]);
        string rtf = Write(document);

        // A row that starts or ends elsewhere is moved or stretched by LibreOffice.
        Assert.Equal([[1, 2, 3, 4, 5], [1, 2, 3, 4, 5], [1, 2, 3, 4, 5]], Edges(rtf));
        AssertSame(document, Read(rtf));
    }

    [Fact]
    public void A_Row_Without_Cells_Keeps_Its_Place()
    {
        RichTextDocument document = Table(3, [(0, 1), (2, 1)], [], [(1, 1)]);
        RichTextDocument read = Read(Write(document));

        AssertSame(document, read);
        Assert.Empty(read.Tables[0].Rows[1].Cells);
    }

    [Fact]
    public void A_Cell_Under_A_Merge_Keeps_The_Others_In_Their_Columns()
    {
        RichTextDocument document = Table(3, [(0, 3), (1, 1), (2, 2)], [(1, 1)], [(1, 1), (2, 1)]);
        string rtf = Write(document);

        Assert.All(Edges(rtf), row => Assert.Equal([1, 2, 3], row));
        AssertSame(document, Read(rtf));
    }

    [Fact]
    public void A_Merge_Without_Cells_Under_It_Reads_The_Same_After_A_ReSave()
    {
        // Read back, the table has those cells: without a paragraph, and at the index of the next cell.
        RichTextDocument document = Table(3, [(0, 3), (1, 1), (2, 2)], [(1, 1)], [(1, 1), (2, 1)]);

        AssertSame(document, Read(Write(Read(Write(document)))));
    }

    [Theory]
    [InlineData(0, 0, 2, 1)]
    [InlineData(0, 1, 2, 2)]
    [InlineData(1, 2, 2, 1)]
    [InlineData(0, 0, 3, 3)]
    public void The_Model_Merges_Cells_And_The_File_Has_No_Text_More(int row, int column, int rows, int columns)
    {
        RichTextDocument document = Table(3, [(0, 1), (1, 1), (2, 1)], [(0, 1), (1, 1), (2, 1)], [(0, 1), (1, 1), (2, 1)]);
        document = document.MergeTableCells(document.Tables[0], row, column, rows, columns);
        RichTextDocument read = Read(Write(document));

        AssertSame(document, read);
        AssertSame(document, Read(Write(read)));
    }

    [Fact]
    public void A_Row_That_Reaches_Past_Column_63_Gets_One_Cell_For_Each_Gap()
    {
        RichTextDocument document = Table(71, [(0, 1), (2, 1), (70, 1)], [(4, 1)]);
        string rtf = Write(document);

        Assert.Equal([[1, 2, 3, 70, 71], [4, 5, 71]], Edges(rtf));

        // The grid of an RTF is the edges its rows state, so the columns no row
        // ends a cell at are gone. The value stands as far to the right as before.
        DocumentTable read = Read(rtf).Tables[0];
        Assert.Equal(70 * 50, read.ColumnWidths.Take(read.Rows[0].Cells[^1].ColumnIndex).Sum(), 3);
        Assert.Equal(4 * 50, read.ColumnWidths.Take(read.Rows[1].Cells[0].ColumnIndex).Sum(), 3);
    }

    [Fact]
    public void A_Table_With_Wide_Gaps_Has_Widths_Of_Its_Own()
    {
        string rtf = Write(Table(0, [(0, 1), (70, 1)]));

        // 48 points a column, where the table has none.
        Assert.Contains(@"\cellx960\cellx" + 70 * 960 + @"\", rtf.Replace(@"\clbrdrt\brdrnone\clbrdrb\brdrnone\clbrdrl\brdrnone\clbrdrr\brdrnone", ""));
        Assert.Contains(@"\cellx" + 71 * 960, rtf);
    }

    [Fact]
    public void Columns_Nobody_Uses_Are_Not_Filled() =>
        Assert.Equal([[1, 2]], Edges(Write(Table(16384, [(0, 1), (1, 1)]))));

    [Fact]
    public void An_RTF_Whose_Rows_End_Early_Reads_The_Same_After_A_ReSave()
    {
        RichTextDocument document = Read(@"{\rtf1\trowd\cellx1000\cellx2000 \pard\intbl a\cell\pard\intbl b\cell\row" +
            @"\trowd\cellx1000\cellx2000\cellx3000 \pard\intbl c\cell\pard\intbl\cell\pard\intbl e\cell\row\pard after\par}");

        Assert.Equal(["0/0: a, 1x1", "0/1: b, 1x1", "1/0: c, 1x1", "1/1: , 1x1", "1/2: e, 1x1"], Cells(document));
        AssertSame(document, Read(Write(document)));
    }

    [Fact]
    public void A_Cell_With_Text_Is_The_Documents_Whatever_It_Is_Marked_As()
    {
        const string cell = @"\pard\intbl {\*\brnocell}";
        RichTextDocument read = Read(@"{\rtf1\trowd\cellx1000\cellx2000\cellx3000 " +
            cell + @"text\cell" + cell + @"\cell" + cell + @"one\par two\cell\row\pard after\par}");

        Assert.Equal("text\none\ntwo\nafter", read.PlainText);
        Assert.Equal([0, 2], read.Tables[0].Rows[0].Cells.Select(c => c.ColumnIndex));
    }

    [Fact]
    public void The_Mark_Means_Nothing_Outside_A_Table() =>
        Assert.Equal("one\ntwo", Read(@"{\rtf1\pard {\*\brnocell}one\par two\par}").PlainText);
}
