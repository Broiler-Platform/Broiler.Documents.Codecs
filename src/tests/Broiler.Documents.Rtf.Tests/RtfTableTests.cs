using System.Text;
using Broiler.Documents.Docx;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Rtf.Tests;

/// <summary>
/// Tables: <c>\trowd</c> and <c>\cellx</c> define a row, <c>\intbl</c> puts
/// paragraphs in it, <c>\cell</c> and <c>\row</c> close them. The reader knew
/// none of it - <c>\cell</c> was a tab and <c>\row</c> a paragraph - so a table
/// arrived as lines of tab-separated text with no grid and no borders.
/// </summary>
public sealed class RtfTableTests
{
    [Theory]
    [InlineData(-400, true)]
    [InlineData(400, false)]
    public void The_Sign_Of_The_Row_Height_Distinguishes_Fixed_And_Minimum(int value, bool exact)
    {
        var document = Read("{\\rtf1\\trowd\\trrh" + value + "\\cellx1000\\intbl text\\cell\\row\\pard\\par}");
        var row = Assert.Single(Assert.Single(document.Tables).Rows);
        Assert.Equal(20, row.MinHeight);
        Assert.Equal(exact, row.ExactHeight);
    }

    private static RichTextDocument Read(string rtf) => RtfReader.Read(Encoding.ASCII.GetBytes(rtf)).Document;

    private static IEnumerable<string> Texts(RichTextDocument document) =>
        document.Paragraphs.Select(paragraph => paragraph.Text);

    [Fact]
    public void Writing_Nested_Tables_Reports_One_Warning_And_Preserves_All_Cell_Text()
    {
        string[] text = ["Outer before", "Inner left", "Inner right café", "Outer after", "Second inner 表"];
        var firstNested = new DocumentTable(1, 2,
            [new TableRow([new TableCell(1, 1, 0), new TableCell(2, 1, 1)])]);
        var secondNested = new DocumentTable(4, 1, [new TableRow([new TableCell(4, 1, 0)])]);
        var outer = new DocumentTable(0, text.Length, [new TableRow([
            new TableCell(0, 4, 0, tables: [firstNested]),
            new TableCell(4, 1, 1, tables: [secondNested]),
        ])]);
        var document = RichTextDocument.FromParagraphs(text.Select(RichTextParagraph.Plain).ToArray()).WithTables([outer]);
        var codec = new RtfDocumentCodec();
        using var output = new MemoryStream();

        DocumentWriteResult write = codec.Write(document, output);

        Assert.Equal(DocumentResultStatus.Partial, write.Status);
        DocumentDiagnostic warning = Assert.Single(write.Diagnostics);
        Assert.Equal("rtf.table.nested", warning.Code);
        Assert.Equal(DocumentDiagnosticSeverity.Warning, warning.Severity);
        output.Position = 0;
        var roundTrip = codec.Read(output).Document;
        Assert.Equal(text, Texts(roundTrip));
        TableRow row = Assert.Single(Assert.Single(roundTrip.Tables).Rows);
        Assert.Equal(2, row.Cells.Count);
        Assert.All(row.Cells, cell => Assert.Empty(cell.Tables));

        using var flattened = new MemoryStream();
        DocumentWriteResult flatWrite = codec.Write(roundTrip, flattened);
        Assert.Equal(DocumentResultStatus.Success, flatWrite.Status);
        Assert.DoesNotContain(flatWrite.Diagnostics, diagnostic => diagnostic.Code == warning.Code);
    }

    [Theory]
    [InlineData(int.MaxValue - 1, (long)int.MaxValue)]
    [InlineData(int.MaxValue, (long)int.MaxValue + 1)]
    public void A_Column_Keeps_The_Distance_Between_Its_Signed_Edges(int right, long widthTwips)
    {
        var builder = new RtfTableBuilder(new RtfColorTable());
        builder.HandleDefinitionWord("trowd", 0, hasParameter: false);
        builder.HandleDefinitionWord("trleft", -1, hasParameter: true);
        builder.HandleDefinitionWord("cellx", right, hasParameter: true);
        builder.NoteParagraph(0);
        builder.EndCell(1);
        builder.EndRow();

        DocumentTable table = Assert.IsType<DocumentTable>(builder.Finish());
        Assert.Equal(widthTwips / 20d, Assert.Single(table.ColumnWidths));
        TableCell cell = Assert.Single(Assert.Single(table.Rows).Cells);
        Assert.Equal((0, 1), (cell.ColumnIndex, cell.ColumnSpan));
    }

    [Fact]
    public void Reads_A_Table_Whose_Cells_And_Row_Close_Inside_Groups()
    {
        // The shape of fdo66565.rtf: the whole table in a group, each cell's
        // text and its \cell in a group of their own, and \row in another.
        RichTextDocument document = Read(
            "{\\rtf1{\\trowd\\cellx1000\\cellx3000\n\\intbl\n{\\b A1 \\cell}\n{\\b B1 \\cell}\n{\\row}\n\\pard}\n\\par After\\par}");

        DocumentTable table = Assert.Single(document.Tables);
        TableRow row = Assert.Single(table.Rows);
        Assert.Equal(2, row.Cells.Count);
        Assert.Equal(["A1 ", "B1 ", "", "After"], Texts(document));
        Assert.Equal(0, table.ParagraphIndex);
        Assert.Equal(2, table.ParagraphCount);
        Assert.Equal((0, 1), (row.Cells[0].ParagraphIndex, row.Cells[0].ParagraphCount));
        Assert.Equal((1, 1), (row.Cells[1].ParagraphIndex, row.Cells[1].ParagraphCount));
        Assert.Equal([50, 100], table.ColumnWidths);
        Assert.True(document.Paragraphs[0].StyleAt(0).Bold);
    }

    [Fact]
    public void Rows_That_Disagree_Share_One_Grid()
    {
        // fdo66565.rtf has seven cells over eighteen, and LibreOffice's own test
        // of it asks that the second row's first cell is 453 twips wide: each
        // cell keeps the width its own row gives it.
        RichTextDocument document = Read(
            "{\\rtf1\\trowd\\cellx453\\cellx5039\\intbl A1\\cell B1\\cell\\row" +
            "\\trowd\\cellx453\\cellx2000\\cellx5039\\intbl A2\\cell B2\\cell C2\\cell\\row\\pard\\par}");

        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal([22.65, 77.35, 151.95], table.ColumnWidths.Select(width => Math.Round(width, 2)));

        TableCell b1 = table.Rows[0].Cells[1];
        Assert.Equal((1, 2), (b1.ColumnIndex, b1.ColumnSpan));

        TableCell a2 = table.Rows[1].Cells[0];
        Assert.Equal((0, 1), (a2.ColumnIndex, a2.ColumnSpan));
        Assert.Equal(453 / 20d, table.ColumnWidths[a2.ColumnIndex], 3);
        Assert.Equal((2, 1), (table.Rows[1].Cells[2].ColumnIndex, table.Rows[1].Cells[2].ColumnSpan));
    }

    [Fact]
    public void Reads_The_Borders_Each_Cell_States()
    {
        RichTextDocument document = Read(
            "{\\rtf1{\\colortbl;\\red255\\green0\\blue0;}" +
            "\\trowd\\clbrdrt\\brdrs\\brdrw10\\clbrdrb\\brdrdb\\brdrw20\\brdrcf1\\cellx1000" +
            "\\brdrt\\brdrs\\brdrw30\\clbrdrl\\brdrnone\\cellx2000" +
            "\\intbl A\\cell B\\cell\\row\\pard\\par}");

        TableRow row = Assert.Single(Assert.Single(document.Tables).Rows);
        CellBorders first = row.Cells[0].Borders;
        Assert.Equal(new TableBorder(BColor.Black, 0.5), first.Top);
        Assert.Equal(new TableBorder(new BColor(255, 0, 0), 1), first.Bottom);
        Assert.False(first.Left.IsVisible);

        // A paragraph border before the second cell's definition is not the
        // cell's: \brdrt points the border words away from the cell.
        Assert.False(row.Cells[1].Borders.IsVisible);
    }

    [Fact]
    public void A_Cell_Holds_Every_Paragraph_Before_Its_Cell_Mark()
    {
        RichTextDocument document = Read(
            "{\\rtf1\\trowd\\cellx1000\\cellx2000\\intbl one\\par two\\cell three\\cell\\row\\pard\\par}");

        TableRow row = Assert.Single(Assert.Single(document.Tables).Rows);
        Assert.Equal((0, 2), (row.Cells[0].ParagraphIndex, row.Cells[0].ParagraphCount));
        Assert.Equal((2, 1), (row.Cells[1].ParagraphIndex, row.Cells[1].ParagraphCount));
        Assert.Equal(["one", "two", "three", ""], Texts(document));
    }

    [Fact]
    public void A_Row_Without_A_Definition_Takes_The_One_Before()
    {
        RichTextDocument document = Read(
            "{\\rtf1\\trowd\\trgaph108\\trrh-400\\trhdr\\trkeep\\cellx1000\\cellx2000" +
            "\\intbl A\\cell B\\cell\\row\\intbl C\\cell D\\cell\\row\\pard\\par}");

        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(2, table.Rows[1].Cells.Count);
        Assert.Equal([50, 50], table.ColumnWidths);
        Assert.Equal(5.4, table.CellPadding, 3);

        // The magnitude is stored independently of the fixed-height flag.
        Assert.Equal(20, table.Rows[0].MinHeight, 3);
        Assert.True(table.Rows[0].IsHeader);
        Assert.False(table.Rows[0].CanSplit);
    }

    [Fact]
    public void A_Table_That_States_No_Gap_Has_No_Padding()
    {
        // LibreOffice sets the text of such a table against the cell's edge.
        DocumentTable table = Assert.Single(
            Read("{\\rtf1\\trowd\\cellx1000\\intbl A\\cell\\row\\pard\\par}").Tables);

        Assert.Equal(0, table.CellPadding);
    }

    [Fact]
    public void The_First_Paragraph_Out_Of_The_Table_Ends_It()
    {
        RichTextDocument document = Read(
            "{\\rtf1 Before\\par\\trowd\\cellx1000\\intbl A\\cell\\row\\pard After\\par" +
            "\\trowd\\cellx1000\\intbl B\\cell\\row\\pard\\par}");

        Assert.Equal(["Before", "A", "After", "B", ""], Texts(document));
        Assert.Equal(2, document.Tables.Count);
        Assert.Equal((1, 1), (document.Tables[0].ParagraphIndex, document.Tables[0].ParagraphCount));
        Assert.Equal((3, 1), (document.Tables[1].ParagraphIndex, document.Tables[1].ParagraphCount));
    }

    [Fact]
    public void A_Table_At_The_End_Of_The_Document_Is_Kept()
    {
        RichTextDocument document = Read("{\\rtf1\\trowd\\cellx1000\\cellx2000\\intbl A\\cell B\\cell\\row}");

        TableRow row = Assert.Single(Assert.Single(document.Tables).Rows);
        Assert.Equal(2, row.Cells.Count);
    }

    [Fact]
    public void Cells_No_Row_Closed_Are_Kept_As_A_Row()
    {
        RichTextDocument document = Read("{\\rtf1\\trowd\\cellx1000\\cellx2000\\intbl A\\cell B\\cell\\pard After\\par}");

        TableRow row = Assert.Single(Assert.Single(document.Tables).Rows);
        Assert.Equal(2, row.Cells.Count);
        Assert.Equal(["A", "B", "After"], Texts(document));
    }

    [Fact]
    public void Cells_Without_A_Boundary_Each_Are_Divided_Evenly()
    {
        DocumentTable table = Assert.Single(
            Read("{\\rtf1\\intbl A\\cell B\\cell\\row\\pard\\par}").Tables);

        Assert.Empty(table.ColumnWidths);
        Assert.Equal([0, 1], table.Rows[0].Cells.Select(cell => cell.ColumnIndex));
    }

    [Fact]
    public void A_Table_Without_Widths_Is_Written_Without_Widths()
    {
        DocumentTable read = Assert.Single(
            Read("{\\rtf1\\intbl A\\cell B\\cell\\row\\pard\\par}").Tables);
        Assert.Empty(read.ColumnWidths);

        using var stream = new MemoryStream();
        RtfWriter.Write(Read("{\\rtf1\\intbl A\\cell B\\cell\\row\\pard\\par}"), stream);
        string rtf = Encoding.ASCII.GetString(stream.ToArray());
        DocumentTable table = Assert.Single(RtfReader.Read(stream.ToArray()).Document.Tables);

        Assert.Contains("\\cellx0\\", rtf);
        Assert.Empty(table.ColumnWidths);
        Assert.Equal(2, Assert.Single(table.Rows).Cells.Count);
    }

    [Fact]
    public void A_Cell_Mark_In_A_Header_Is_Still_A_Tab()
    {
        // Running content is a list of paragraphs with no tables beside it.
        RichTextDocument document = Read("{\\rtf1{\\header A\\cell B\\row}body\\par}");

        RichTextParagraph header = Assert.Single(document.RunningContent.Header(PageSelection.Default));
        Assert.Equal("A\tB", header.Text);
        Assert.Empty(document.Tables);
    }

    [Fact]
    public void A_Document_Without_A_Table_Has_None()
    {
        Assert.Empty(Read("{\\rtf1 one\\par two\\par}").Tables);
    }

    [Fact]
    public void Reads_Positioned_Floating_Table()
    {
        string rtf = "{\\rtf1\\trowd\\tpvpg\\tphmrg\\tposx200\\tposy400\\tdfrmtxtl100\\tdfrmtxtr120\\tdfrmtxtt80\\tdfrmtxtb90\\tbloverlap1\\cellx1000\\intbl Hello\\cell\\row\\pard\\par}";
        RichTextDocument document = Read(rtf);
        DocumentTable table = Assert.Single(document.Tables);

        Assert.NotNull(table.Position);
        TablePosition pos = table.Position!;
        Assert.Equal(TableAnchor.Margin, pos.HorizontalAnchor);
        Assert.Equal(TableAnchor.Page, pos.VerticalAnchor);
        Assert.Equal(10.0, pos.X);
        Assert.Equal(20.0, pos.Y);
        Assert.Equal(5.0, pos.LeftFromText);
        Assert.Equal(6.0, pos.RightFromText);
        Assert.Equal(4.0, pos.TopFromText);
        Assert.Equal(4.5, pos.BottomFromText);
        Assert.True(pos.AllowOverlap);
    }

    [Fact]
    public void Reads_Horizontally_Merged_Cells()
    {
        string rtf = "{\\rtf1\\trowd\\clmgf\\cellx1000\\clmrg\\cellx2000\\cellx3000\\intbl Merged\\cell\\cell Last\\cell\\row\\pard\\par}";
        RichTextDocument document = Read(rtf);
        DocumentTable table = Assert.Single(document.Tables);
        TableRow row = Assert.Single(table.Rows);

        Assert.Equal(2, row.Cells.Count);
        TableCell merged = row.Cells[0];
        Assert.Equal(0, merged.ColumnIndex);
        Assert.Equal(2, merged.ColumnSpan);

        TableCell last = row.Cells[1];
        Assert.Equal(2, last.ColumnIndex);
        Assert.Equal(1, last.ColumnSpan);
    }

    [Fact]
    public void Reads_Vertically_Merged_Cells()
    {
        string rtf = "{\\rtf1\\trowd\\clvmgf\\cellx1000\\cellx2000\\intbl Top1\\cell Top2\\cell\\row\\trowd\\clvmrg\\cellx1000\\cellx2000\\intbl\\cell Bot2\\cell\\row\\pard\\par}";
        RichTextDocument document = Read(rtf);
        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal(2, table.Rows.Count);

        TableCell top1 = table.Rows[0].Cells[0];
        Assert.Equal(2, top1.RowSpan);
        Assert.False(top1.IsRowSpanContinuation);

        TableCell bot1 = table.Rows[1].Cells[0];
        Assert.True(bot1.IsRowSpanContinuation);
    }

    [Fact]
    public void Reads_Row_Borders_And_Padding()
    {
        string rtf = "{\\rtf1\\trowd\\trpaddl100\\trpaddt200\\trpaddr150\\trpaddb250\\trbrdrt\\brdrs\\brdrw20\\trbrdrb\\brdrs\\brdrw40\\cellx1000\\intbl Text\\cell\\row\\pard\\par}";
        RichTextDocument document = Read(rtf);
        DocumentTable table = Assert.Single(document.Tables);
        TableRow row = Assert.Single(table.Rows);
        TableCell cell = Assert.Single(row.Cells);

        Assert.NotNull(cell.Padding);
        Assert.Equal(new TableCellPadding(5.0, 10.0, 7.5, 12.5), cell.Padding!.Value);
        Assert.Equal(1.0, cell.Borders.Top.Width);
        Assert.Equal(2.0, cell.Borders.Bottom.Width);
    }

    [Fact]
    public void Round_Trips_Native_Table_Through_Writer_And_Reader()
    {
        var cells = new List<TableCell>
        {
            new(0, 1, 0, 1, shading: new BColor(200, 220, 240),
                borders: new CellBorders(TableBorder.Solid(BColor.Black), TableBorder.Solid(BColor.Black), TableBorder.Solid(BColor.Black), TableBorder.Solid(BColor.Black))),
            new(1, 1, 1, 1, shading: new BColor(255, 255, 200))
        };
        var row = new TableRow(cells, minHeight: 30);
        var table = new DocumentTable(0, 2, [row], [150, 200], cellPadding: 8);

        var doc = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("Cell A"),
            RichTextParagraph.Plain("Cell B")
        ]).WithTables([table]);

        var codec = new RtfDocumentCodec();
        using var stream = new MemoryStream();
        codec.Write(doc, stream);
        string rtf = Encoding.ASCII.GetString(stream.ToArray());

        Assert.Contains("\\trowd", rtf);
        Assert.Contains("\\cellx", rtf);
        Assert.Contains("\\intbl", rtf);
        Assert.Contains("\\cell", rtf);
        Assert.Contains("\\row", rtf);

        stream.Position = 0;
        DocumentReadResult read = codec.Read(stream);
        RichTextDocument roundTripped = read.Document;

        DocumentTable readTable = Assert.Single(roundTripped.Tables);
        Assert.Equal(2, readTable.ColumnWidths.Count);
        Assert.Equal(150.0, Math.Round(readTable.ColumnWidths[0]));
        Assert.Equal(200.0, Math.Round(readTable.ColumnWidths[1]));
        Assert.Single(readTable.Rows);
        Assert.Equal(2, readTable.Rows[0].Cells.Count);
    }

    [Fact]
    public void Three_Row_And_Neighboring_Vertical_Merges_Resolve_And_Floating_State_Does_Not_Leak()
    {
        string rtf =
            "{\\rtf1" +
            "\\trowd\\tpvpg\\tphmrg\\tposx200\\tposy400" +
            "\\clvmgf\\cellx1000\\clvmgf\\cellx2000\\intbl Span3\\cell PairA\\cell\\row" +
            "\\trowd\\clvmrg\\cellx1000\\clvmrg\\cellx2000\\intbl\\cell\\cell\\row" +
            "\\trowd\\clvmrg\\cellx1000\\clvmgf\\cellx2000\\intbl\\cell PairB\\cell\\row" +
            "\\trowd\\cellx1000\\clvmrg\\cellx2000\\intbl After3\\cell\\cell\\row" +
            "\\pard Between\\par" +
            "\\trowd\\cellx1500\\intbl PlainTable\\cell\\row\\pard\\par}";

        RichTextDocument doc = Read(rtf);
        Assert.Equal(2, doc.Tables.Count);

        DocumentTable first = doc.Tables[0];
        Assert.NotNull(first.Position);
        Assert.Equal(3, first.Rows[0].Cells[0].RowSpan);
        Assert.True(first.Rows[1].Cells[0].IsRowSpanContinuation);
        Assert.True(first.Rows[2].Cells[0].IsRowSpanContinuation);
        Assert.False(first.Rows[3].Cells[0].IsRowSpanContinuation);
        Assert.Equal(1, first.Rows[3].Cells[0].RowSpan);

        Assert.Equal(2, first.Rows[0].Cells[1].RowSpan);
        Assert.Equal(2, first.Rows[2].Cells[1].RowSpan);
        Assert.True(first.Rows[3].Cells[1].IsRowSpanContinuation);

        DocumentTable second = doc.Tables[1];
        Assert.Null(second.Position);
    }

    [Fact]
    public void Non_Solid_Borders_Report_Approximation_And_Oversized_Border_Width_Clamps_On_Write()
    {
        DocumentReadResult read = RtfReader.Read(
            Encoding.ASCII.GetBytes("{\\rtf1\\trowd\\clbrdrt\\brdrdash\\brdrw20\\cellx1000\\intbl A\\cell\\row\\pard\\par}"));
        Assert.Contains(read.Diagnostics, d => d.Code == "rtf.border.style");

        var wideBorder = new TableBorder(BColor.Black, 6.0, TableBorderStyle.Dashed);
        var table = new DocumentTable(
            0,
            1,
            [new TableRow([new TableCell(0, 1, 0, borders: new CellBorders(wideBorder, wideBorder, wideBorder, wideBorder))])],
            [100]);
        var doc = RichTextDocument.FromParagraphs([RichTextParagraph.Plain("Cell")]).WithTables([table]);

        using var outStream = new MemoryStream();
        DocumentWriteResult write = new RtfDocumentCodec().Write(doc, outStream);
        Assert.Contains(write.Diagnostics, d => d.Code == "rtf.border.width");
        string rtfOut = Encoding.ASCII.GetString(outStream.ToArray());
        Assert.Contains("\\brdrdash\\brdrw75", rtfOut);
    }

    [Fact]
    public void Roundtrip_Horizontally_Merged_Cell_Does_Not_Add_Extra_Empty_Paragraph()
    {
        var table = new DocumentTable(
            0,
            3,
            [
                new TableRow([new TableCell(0, 1, 0, columnSpan: 2)]),
                new TableRow([new TableCell(1, 1, 0), new TableCell(2, 1, 1)]),
            ],
            [100, 100]);
        var doc = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("Merged"),
            RichTextParagraph.Plain("Left"),
            RichTextParagraph.Plain("Right"),
        ]).WithTables([table]);

        var codec = new RtfDocumentCodec();
        using var stream = new MemoryStream();
        codec.Write(doc, stream);
        stream.Position = 0;
        RichTextDocument roundtripped = codec.Read(stream).Document;

        Assert.Equal(3, roundtripped.Paragraphs.Count);
        Assert.Equal("Merged", roundtripped.Paragraphs[0].Text);
        Assert.Equal(1, Assert.Single(roundtripped.Tables).Rows[0].Cells[0].ParagraphCount);
    }

    [Fact]
    public void A_Vertically_Merged_Cells_Paragraph_Keeps_Its_Formatting_Through_A_ReSave()
    {
        // The cell under the merge holds no paragraphs, but the one its \cell
        // closed is in the document; it was written bare and came back
        // unformatted.
        RichTextDocument document = Read(
            @"{\rtf1\trowd\clvmgf\cellx1000\cellx2000\pard\intbl Top1\cell Top2\cell\row" +
            @"\trowd\clvmrg\cellx1000\cellx2000\pard\intbl\qc\sb240\sl276\slmult1\cell\pard\intbl Bot2\cell\row\pard\par}");
        TableCell merged = Assert.Single(document.Tables).Rows[1].Cells[0];
        Assert.True(merged.IsRowSpanContinuation);
        ParagraphStyle source = document.Paragraphs[merged.ParagraphIndex].Style;
        Assert.Equal(TextAlignment.Center, source.Alignment);

        var codec = new RtfDocumentCodec();
        using var stream = new MemoryStream();
        codec.Write(document, stream);
        stream.Position = 0;
        RichTextDocument round = codec.Read(stream).Document;

        Assert.Equal(document.Paragraphs.Count, round.Paragraphs.Count);
        ParagraphStyle written = round.Paragraphs[merged.ParagraphIndex].Style;
        Assert.Equal(source.Alignment, written.Alignment);
        Assert.Equal(source.SpacingBefore, written.SpacingBefore);
        Assert.Equal(source.LineSpacing, written.LineSpacing, 3);
        Assert.Equal(Texts(document), Texts(round));
    }

    /// <summary>A document with a 2 x 2 table of one-paragraph cells between two paragraphs.</summary>
    private static RichTextDocument TwoByTwo() =>
        RichTextDocument.FromParagraphs(
            [.. new[] { "Before", "cell1", "cell2", "cell3", "cell4", "After" }.Select(RichTextParagraph.Plain)])
            .WithTables([new DocumentTable(1, 4, [
                new TableRow([new TableCell(1, 1, 0), new TableCell(2, 1, 1)]),
                new TableRow([new TableCell(3, 1, 0), new TableCell(4, 1, 1)]),
            ], [100, 100])]);

    private static RichTextDocument RoundTrip(DocumentCodec codec, RichTextDocument document)
    {
        using var stream = new MemoryStream();
        codec.Write(document, stream);
        stream.Position = 0;
        return codec.Read(stream).Document;
    }

    /// <summary>Each cell's row, column, whether a merge covers it, and the texts of its own paragraphs.</summary>
    private static IEnumerable<string> Cells(RichTextDocument document) =>
        Assert.Single(document.Tables).Rows.SelectMany((row, index) => row.Cells.Select(cell =>
            $"{index}/{cell.ColumnIndex}{(cell.IsRowSpanContinuation ? " covered" : "")}: " +
            string.Join("+", document.Paragraphs.Skip(cell.ParagraphIndex).Take(cell.ParagraphCount).Select(paragraph => paragraph.Text))));

    [Fact]
    public void A_Cell_Under_A_Merge_Does_Not_Repeat_The_Next_Cells_Text()
    {
        // The model gives the covered cell no paragraphs and the index the next
        // cell starts at, whose text was written into both.
        RichTextDocument document = TwoByTwo();
        document = document.MergeTableCells(document.Tables[0], 0, 0, 2, 1);
        TableRow covered = document.Tables[0].Rows[1];
        Assert.Equal((covered.Cells[1].ParagraphIndex, 0), (covered.Cells[0].ParagraphIndex, covered.Cells[0].ParagraphCount));

        RichTextDocument round = RoundTrip(new RtfDocumentCodec(), document);

        Assert.Equal(["Before", "cell1", "cell3", "cell2", "cell4", "After"], Texts(round));
        Assert.Equal(["0/0: cell1+cell3", "0/1: cell2", "1/0 covered: ", "1/1: cell4"], Cells(round));
    }

    [Fact]
    public void A_Cell_Under_A_Merge_At_The_End_Of_The_Table_Holds_Nothing()
    {
        // No cell follows it, so it names the paragraph after the table.
        RichTextDocument document = TwoByTwo();
        document = document.MergeTableCells(document.Tables[0], 0, 1, 2, 1);
        Assert.Equal(document.Tables[0].ParagraphEnd, document.Tables[0].Rows[1].Cells[1].ParagraphIndex);

        RichTextDocument round = RoundTrip(new RtfDocumentCodec(), document);

        Assert.Equal(["Before", "cell1", "cell2", "cell4", "cell3", "After"], Texts(round));
        Assert.Equal(["0/0: cell1", "0/1: cell2+cell4", "1/0: cell3", "1/1 covered: "], Cells(round));
    }

    [Fact]
    public void A_Merge_Across_Rows_And_Columns_Does_Not_Repeat_Any_Text()
    {
        var document = RichTextDocument.FromParagraphs(
            [.. new[] { "Before", "a1", "b1", "c1", "a2", "b2", "c2", "a3", "b3", "c3", "After" }.Select(RichTextParagraph.Plain)])
            .WithTables([new DocumentTable(1, 9, [.. Enumerable.Range(0, 3).Select(row => new TableRow(
                [.. Enumerable.Range(0, 3).Select(column => new TableCell(1 + row * 3 + column, 1, column))]))], [100, 100, 100])]);
        document = document.MergeTableCells(document.Tables[0], 0, 0, 3, 2);

        RichTextDocument round = RoundTrip(new RtfDocumentCodec(), document);

        Assert.Equal(Texts(document), Texts(round));
        Assert.Equal(Cells(document), Cells(round));
        Assert.Equal((3, 2), (round.Tables[0].Rows[0].Cells[0].RowSpan, round.Tables[0].Rows[0].Cells[0].ColumnSpan));
    }

    [Fact]
    public void A_Merge_Saved_As_DOCX_And_Then_As_RTF_Keeps_Its_Text_Once()
    {
        // ODT and HTML give a merge without the cells it covers. The DOCX has to
        // have them, and its reader returns each without a paragraph, at the index
        // of the next cell.
        var document = RichTextDocument.FromParagraphs(
            [.. new[] { "Before", "tall", "b1", "b2", "After" }.Select(RichTextParagraph.Plain)])
            .WithTables([new DocumentTable(1, 3, [
                new TableRow([new TableCell(1, 1, 0, rowSpan: 2), new TableCell(2, 1, 1)]),
                new TableRow([new TableCell(3, 1, 1)]),
            ], [100, 100])]);

        RichTextDocument docx = RoundTrip(new DocxDocumentCodec(), document);
        TableCell covered = docx.Tables[0].Rows[1].Cells[0];
        Assert.True(covered.IsRowSpanContinuation);
        Assert.Equal((3, 0), (covered.ParagraphIndex, covered.ParagraphCount));
        RichTextDocument round = RoundTrip(new RtfDocumentCodec(), docx);

        Assert.Equal(Texts(document), Texts(round));
        Assert.Equal(["0/0: tall", "0/1: b1", "1/0 covered: ", "1/1: b2"], Cells(round));
    }

    /// <summary>A table with text in a cell under a merge, in the middle of a row and at the end of the table.</summary>
    private const string TextUnderMerges =
        @"{\rtf1 Before\par\trowd\clvmgf\cellx1000\cellx2000\clvmgf\cellx3000\pard\intbl A\cell B1\cell C\cell\row" +
        @"\trowd\clvmrg\cellx1000\cellx2000\clvmrg\cellx3000\pard\intbl\qc one\par two\cell\pard\intbl B2\cell three\par\par four\cell\row\pard After\par}";

    [Fact]
    public void Every_Paragraph_Of_A_Cell_Under_A_Merge_Survives_A_ReSave()
    {
        // The reader leaves them without a cell, and the writer wrote one of them.
        RichTextDocument document = Read(TextUnderMerges);
        Assert.Equal(["Before", "A", "B1", "C", "one", "two", "B2", "three", "", "four", "After"], Texts(document));

        RichTextDocument round = RoundTrip(new RtfDocumentCodec(), document);

        Assert.Equal(Texts(document), Texts(round));
        Assert.Equal(Cells(document), Cells(round));
        Assert.Equal(TextAlignment.Center, round.Paragraphs[5].Style.Alignment);
    }

    [Fact]
    public void Text_Of_A_Cell_Under_A_Merge_Survives_As_DOCX()
    {
        RichTextDocument document = Read(TextUnderMerges);

        RichTextDocument docx = RoundTrip(new DocxDocumentCodec(), document);

        Assert.Equal(Texts(document), Texts(docx));
        Assert.Equal(["0/0: A", "0/1: B1", "0/2: C", "1/0 covered: one+two", "1/1: B2", "1/2 covered: three++four"], Cells(docx));
        Assert.Equal(Texts(document), Texts(RoundTrip(new RtfDocumentCodec(), docx)));
    }

    [Fact]
    public void Neighbouring_Cells_Under_Merges_Keep_Their_Own_Text()
    {
        RichTextDocument document = Read(
            @"{\rtf1\trowd\clvmgf\cellx1000\clvmgf\cellx2000\pard\intbl A\cell B\cell\row" +
            @"\trowd\clvmrg\cellx1000\clvmrg\cellx2000\pard\intbl one\par two\cell three\cell\row\pard After\par}");

        string[] cells = ["0/0: A", "0/1: B", "1/0 covered: one+two", "1/1 covered: three"];
        Assert.Equal(cells, Cells(RoundTrip(new DocxDocumentCodec(), document)));
        Assert.Equal(cells, Cells(RoundTrip(new DocxDocumentCodec(), RoundTrip(new RtfDocumentCodec(), document))));
    }
}
