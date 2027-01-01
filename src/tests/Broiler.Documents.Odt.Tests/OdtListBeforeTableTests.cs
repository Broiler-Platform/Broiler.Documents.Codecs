using System.Xml.Linq;

namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// Lists around a table. A list item straight before a table whose first
/// paragraph is a list item too used to take the table into its list: the
/// table was not written and its text came back as items.
/// </summary>
public sealed class OdtListBeforeTableTests
{
    private static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    [Theory]
    [InlineData(ListKind.Bullet)]
    [InlineData(ListKind.Numbered)]
    public void A_List_Ends_Where_A_Table_Starting_With_An_Item_Does(ListKind kind)
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("item", kind), Item("cell", kind), RichTextParagraph.Plain("After")])
            .WithTables([Grid(1)]);

        Assert.Equal(["list(item)", "table(list(cell))", "p(After)"], Body(document));
        AssertRoundTrips(document);
    }

    [Theory]
    [InlineData(ListKind.Bullet)]
    [InlineData(ListKind.Numbered)]
    public void A_List_In_A_Cell_Ends_Where_A_Nested_Table_Does(ListKind kind)
    {
        // The outer cell holds an item, a table of one item, and an item.
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("body", kind), Item("outer", kind), Item("inner", kind), Item("outer on", kind), Item("body on", kind)])
            .WithTables([new DocumentTable(1, 3, [new TableRow([new TableCell(1, 3, 0, tables: [Grid(2)])])], [60])]);

        Assert.Equal(
            ["list(body)", "table(list(outer) table(list(inner)) list(outer on))", "list(body on)"],
            Body(document));
        RichTextDocument read = AssertRoundTrips(document);
        Assert.Single(Assert.Single(Assert.Single(read.Tables).Rows).Cells[0].Tables);
        if (kind == ListKind.Numbered)
            Assert.Equal(["1.", "1.", "1.", "2.", "2."], Labels(read));
    }

    [Theory]
    [InlineData(ListKind.Numbered, "1.")]
    [InlineData(ListKind.Bullet, "•")]
    [InlineData(ListKind.None, null)]
    public void A_Numbered_List_Counts_On_After_A_Table_And_The_Cell_Counts_From_One(ListKind cell, string? label)
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("one", ListKind.Numbered), Item("two", ListKind.Numbered), Item("cell", cell),
             Item("three", ListKind.Numbered), Item("four", ListKind.Numbered)])
            .WithTables([Grid(2)]);

        RichTextDocument read = AssertRoundTrips(document);

        Assert.Equal(["1.", "2.", label, "3.", "4."], Labels(read));
    }

    [Fact]
    public void A_Numbered_List_Counts_On_Past_Several_Tables()
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("one", ListKind.Numbered), Item("a", ListKind.Numbered), Item("b", ListKind.Numbered),
             Item("two", ListKind.Numbered), Item("c", ListKind.Numbered), Item("three", ListKind.Numbered)])
            .WithTables([Grid(1), Grid(2), Grid(4)]);

        RichTextDocument read = AssertRoundTrips(document);

        Assert.Equal(["1.", "1.", "1.", "2.", "1.", "3."], Labels(read));
    }

    [Fact]
    public void A_Nested_Level_Counts_On_After_A_Table()
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("one", ListKind.Numbered), Item("one a", ListKind.Numbered, 2), Item("cell", ListKind.Numbered),
             Item("one b", ListKind.Numbered, 2), Item("two", ListKind.Numbered)])
            .WithTables([Grid(2)]);

        RichTextDocument read = AssertRoundTrips(document);

        Assert.Equal(["1.", "a.", "1.", "b.", "2."], Labels(read));
    }

    [Fact]
    public void A_Level_Above_All_Those_Before_The_Table_Counts_From_One()
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("a", ListKind.Numbered, 2), Item("cell", ListKind.Numbered), Item("one", ListKind.Numbered)])
            .WithTables([Grid(1)]);

        RichTextDocument read = AssertRoundTrips(document);

        Assert.Equal(["a.", "1.", "1."], Labels(read));
    }

    [Fact]
    public void Body_Text_After_The_Table_Starts_A_Numbered_List_Again()
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("one", ListKind.Numbered), Item("cell", ListKind.Numbered), RichTextParagraph.Plain("between"),
             Item("again", ListKind.Numbered)])
            .WithTables([Grid(1)]);

        RichTextDocument read = AssertRoundTrips(document);

        Assert.Equal(["1.", "1.", null, "1."], Labels(read));
    }

    [Fact]
    public void A_Numbered_List_Counts_On_After_A_Table_In_A_Section_Of_Its_Own()
    {
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [Item("one", ListKind.Numbered), Item("cell", ListKind.Numbered), Item("two", ListKind.Numbered)])
            .WithTables([Grid(1)])
            .WithSections([new DocumentSection(1, 1, 2, 12)]);

        Assert.Equal(["list(one)", "section(table(list(cell)))", "list(two)"], Body(document));
        Assert.Equal(["1.", "1.", "2."], Labels(AssertRoundTrips(document)));
    }

    [Fact]
    public void A_Defined_List_Counts_On_Through_And_After_A_Table()
    {
        var definition = new ListDefinition([new ListLevel { Template = "(%1)", Start = 4 }]);
        var style = ParagraphStyle.Default with
        {
            List = new ListReference(definition, 0), ListKind = ListKind.Numbered, IndentLevel = 1,
        };
        RichTextDocument document = RichTextDocument.FromParagraphs(
            [RichTextParagraph.Plain("four").WithParagraphStyle(style), RichTextParagraph.Plain("five").WithParagraphStyle(style),
             RichTextParagraph.Plain("six").WithParagraphStyle(style)])
            .WithTables([Grid(1)]);

        Assert.Equal(["list(four)", "table(list(five))", "list(six)"], Body(document));
        Assert.Equal(["(4)", "(5)", "(6)"], Labels(AssertRoundTrips(document)));
    }

    /// <summary>A table of one cell holding one paragraph.</summary>
    private static DocumentTable Grid(int paragraph) =>
        new(paragraph, 1, [new TableRow([new TableCell(paragraph, 1, 0)])], [60]);

    private static RichTextParagraph Item(string text, ListKind kind, int level = 1) =>
        RichTextParagraph.Plain(text).WithParagraphStyle(
            ParagraphStyle.Default with { ListKind = kind, IndentLevel = kind == ListKind.None ? 0 : level });

    /// <summary>Writes and reads the document, and expects its text, tables and labels back.</summary>
    private static RichTextDocument AssertRoundTrips(RichTextDocument document)
    {
        RichTextDocument read = OdtWriterTests.RoundTrip(document);

        Assert.Equal(document.Paragraphs.Select(p => p.Text), read.Paragraphs.Select(p => p.Text));
        Assert.Equal(document.Paragraphs.Select(p => p.Style.ListKind), read.Paragraphs.Select(p => p.Style.ListKind));
        Assert.Equal(
            document.Tables.Select(t => (t.ParagraphIndex, t.ParagraphCount)),
            read.Tables.Select(t => (t.ParagraphIndex, t.ParagraphCount)));
        Assert.Equal(Labels(document), Labels(read));
        return read;
    }

    /// <summary>Each paragraph's label, a cell's counted as a flow inside the one around its table.</summary>
    private static string?[] Labels(RichTextDocument document)
    {
        var labels = new string?[document.ParagraphCount];
        Walk(0, document.ParagraphCount, document.Tables, new ListNumberer());
        return labels;

        void Walk(int from, int to, IReadOnlyList<DocumentTable> tables, ListNumberer numberer)
        {
            for (int index = from; index < to;)
            {
                if (DocumentTable.StartingAt(tables, index) is not DocumentTable table)
                {
                    labels[index] = numberer.Advance(document.Paragraphs[index].Style);
                    index++;
                    continue;
                }

                foreach (TableCell cell in table.Rows.SelectMany(row => row.Cells))
                    Walk(cell.ParagraphIndex, cell.ParagraphEnd, cell.Tables, numberer.ForNestedFlow());
                index = table.ParagraphEnd;
            }
        }
    }

    /// <summary>The body's blocks as written: what each list, table and section holds.</summary>
    private static IEnumerable<string> Body(RichTextDocument document) =>
        Blocks(OdtWriterTests.ReadBodyElement(OdtDocumentCodec.WriteToArray(document)));

    private static IEnumerable<string> Blocks(XElement parent) =>
        from block in parent.Elements()
        where block.Name == Text + "p" || block.Name == Text + "list" || block.Name == Text + "section" || block.Name == Table + "table"
        select block.Name.LocalName + "(" + (
            block.Name == Text + "section" ? string.Join(" ", Blocks(block))
            : block.Name == Table + "table" ? string.Join(" ", block.Descendants(Table + "table-cell")
                .Where(cell => cell.Ancestors(Table + "table").First() == block).SelectMany(Blocks))
            : string.Join(", ", block.Descendants(Text + "p").DefaultIfEmpty(block).Select(p => p.Value))) + ")";
}
