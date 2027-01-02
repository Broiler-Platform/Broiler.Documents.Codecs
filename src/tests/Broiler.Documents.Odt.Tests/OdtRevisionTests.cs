using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// Tracked changes (ODF 1.3 §5.5): the regions <c>text:tracked-changes</c>
/// lists, and the marks in the body that say where each one is. They used to
/// be skipped with <c>odt.revision.tracked</c>, which lost every deleted word;
/// LibreOffice puts a deletion's text back where its mark is, and about ninety
/// <c>sw/qa/extras</c> ODT files carry changes.
/// </summary>
public sealed class OdtRevisionTests
{
    [Fact]
    public void Deleted_Headings_Participate_In_Outline_Numbering()
    {
        string styles = "<office:styles><text:outline-style style:name=\"Outline\">" +
            "<text:outline-level-style text:level=\"1\" style:num-format=\"1\"/>" +
            "<text:outline-level-style text:level=\"2\" style:num-format=\"1\" text:display-levels=\"2\"/>" +
            "</text:outline-style></office:styles>";
        string body = Regions(Region("c1", "deletion", "Anna",
            "<text:h text:outline-level=\"1\">removed chapter</text:h>" +
            "<text:h text:outline-level=\"2\">removed section</text:h>" +
            "<text:p>removed text</text:p>")) +
            "<text:p><text:change text:change-id=\"c1\"/></text:p>" +
            "<text:h text:outline-level=\"2\">next section</text:h>";

        RichTextDocument document = OdtTestPackage.ReadStyled(body, styles).Document;
        var numberer = new ListNumberer();
        Assert.Equal(["1", "1.1", null, "1.2"],
            document.Paragraphs.Select(paragraph => numberer.Advance(paragraph.Style)));
        Assert.True(document.Paragraphs[0].MarkStyle.IsDeleted);
    }

    private const string Dc = "xmlns:dc=\"http://purl.org/dc/elements/1.1/\"";

    private static string Info(string author, string date = "2024-03-01T10:15:00") =>
        "<office:change-info><dc:creator>" + author + "</dc:creator><dc:date>" + date + "</dc:date></office:change-info>";

    private static string Regions(params string[] regions) =>
        "<text:tracked-changes " + Dc + ">" + string.Concat(regions) + "</text:tracked-changes>";

    private static string Region(string id, string kind, string author, string content = "") =>
        "<text:changed-region text:id=\"" + id + "\"><text:" + kind + ">" + Info(author) + content + "</text:" + kind + "></text:changed-region>";

    private static string Settings(bool show) =>
        "<office:document-settings xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
        "xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\"><office:settings>" +
        "<config:config-item-set config:name=\"ooo:view-settings\">" +
        "<config:config-item config:name=\"ShowRedlineChanges\" config:type=\"boolean\">" + (show ? "true" : "false") +
        "</config:config-item></config:config-item-set></office:settings></office:document-settings>";

    private static RichTextDocument RoundTrip(RichTextDocument document)
    {
        using var stream = new MemoryStream(OdtDocumentCodec.WriteToArray(document), writable: false);
        return new OdtDocumentCodec().Read(stream).Document;
    }

    [Fact]
    public void An_Insertion_Is_The_Text_Between_Its_Marks()
    {
        DocumentReadResult result = OdtTestPackage.ReadBody(
            Regions(Region("c1", "insertion", "Anna")) +
            "<text:p>kept <text:change-start text:change-id=\"c1\"/>added<text:change-end text:change-id=\"c1\"/> kept</text:p>");

        RichTextParagraph paragraph = Assert.Single(result.Document.Paragraphs);
        Assert.Equal("kept added kept", paragraph.Text);
        Assert.Null(paragraph.StyleAt(0).Revision);
        Assert.Equal(
            new TextRevision(RevisionKind.Insertion, "Anna", new DateTimeOffset(2024, 3, 1, 10, 15, 0, TimeSpan.Zero)),
            paragraph.StyleAt(5).Revision);
        Assert.Null(paragraph.StyleAt(11).Revision);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == "odt.revision.tracked");
    }

    [Fact]
    public void A_Deletion_Inside_A_Paragraph_Is_Put_Back_At_Its_Mark()
    {
        RichTextParagraph paragraph = Assert.Single(OdtTestPackage.ReadBody(
            Regions(Region("c1", "deletion", "Ben", "<text:p>removed </text:p>")) +
            "<text:p>Before <text:change text:change-id=\"c1\"/>after</text:p>").Document.Paragraphs);

        Assert.Equal("Before removed after", paragraph.Text);
        Assert.Equal(RevisionKind.Deletion, paragraph.StyleAt(7).Revision?.Kind);
        Assert.Equal("Ben", paragraph.StyleAt(7).Revision?.Author);
        Assert.Null(paragraph.StyleAt(15).Revision);
        Assert.Null(paragraph.MarkStyle.Revision);
    }

    [Fact]
    public void A_Deleted_Whole_Paragraph_Comes_Back_As_A_Paragraph_With_Its_Break_Deleted()
    {
        // LibreOffice writes a deleted paragraph as the paragraph and an empty
        // one, which joins the text after the mark.
        RichTextDocument document = OdtTestPackage.ReadBody(
            Regions(Region("c1", "deletion", "Ben", "<text:p>gone</text:p><text:p/>")) +
            "<text:p><text:change text:change-id=\"c1\"/>stays</text:p>").Document;

        Assert.Equal(["gone", "stays"], document.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.True(document.Paragraphs[0].StyleAt(0).IsDeleted);
        Assert.True(document.Paragraphs[0].MarkStyle.IsDeleted);
        Assert.Null(document.Paragraphs[1].StyleAt(0).Revision);
        Assert.Null(document.Paragraphs[1].MarkStyle.Revision);
    }

    [Fact]
    public void A_Table_In_A_Deletion_Is_Read_As_A_Deleted_Table()
    {
        RichTextDocument document = OdtTestPackage.ReadBody(
            Regions(Region("c1", "deletion", "Ben", OdtTestPackage.Table([OdtTestPackage.Paragraph("a"), OdtTestPackage.Paragraph("b")]) + "<text:p/>")) +
            "<text:p>first</text:p><text:p><text:change text:change-id=\"c1\"/>last</text:p>").Document;

        Assert.Equal(["first", "a", "b", "last"], document.Paragraphs.Select(paragraph => paragraph.Text));
        DocumentTable table = Assert.Single(document.Tables);
        Assert.Equal(1, table.ParagraphIndex);
        Assert.True(document.Paragraphs[1].StyleAt(0).IsDeleted);
        Assert.True(RevisionDisplay.WithoutDeletions(document).Tables.Count == 0);
    }

    [Fact]
    public void Settings_That_Turn_Changes_Off_Hide_Them()
    {
        var parts = new Dictionary<string, string>(StringComparer.Ordinal) { ["settings.xml"] = Settings(show: false) };
        using var stream = new MemoryStream(
            OdtTestPackage.FromBody(OdtTestPackage.Paragraph("x"), extraParts: parts),
            writable: false);

        Assert.False(new OdtDocumentCodec().Read(stream).Document.ShowsRevisions);
        Assert.True(OdtTestPackage.ReadBody(OdtTestPackage.Paragraph("x")).Document.ShowsRevisions);
    }

    [Fact]
    public void Changes_Are_Written_Back_And_Read_Again()
    {
        var anna = new TextRevision(RevisionKind.Insertion, "Anna", new DateTimeOffset(2024, 3, 1, 10, 15, 0, TimeSpan.Zero));
        var ben = new TextRevision(RevisionKind.Deletion, "Ben");
        RichTextParagraph first = RichTextParagraph.Plain("Head ")
            .InsertText(5, "added", InlineStyle.Default with { Revision = anna })
            .InsertText(10, " tail", InlineStyle.Default with { Revision = ben });
        first = first.WithMarkStyle(first.MarkStyle with { Revision = ben });
        RichTextParagraph second = RichTextParagraph.Plain(" rest").InsertText(0, "lead", InlineStyle.Default with { Revision = ben });
        RichTextDocument document = RichTextDocument.FromParagraphs([first, second, RichTextParagraph.Plain("next")])
            .WithShowsRevisions(false);

        byte[] package = OdtDocumentCodec.WriteToArray(document);
        RichTextDocument read = RoundTrip(document);

        using (var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            using var reader = new StreamReader(archive.GetEntry("content.xml")!.Open(), Encoding.UTF8);
            string content = reader.ReadToEnd();
            Assert.Contains("<text:tracked-changes>", content, StringComparison.Ordinal);
            Assert.NotNull(archive.GetEntry("settings.xml"));
        }

        Assert.Equal(["Head added tail", "lead rest", "next"], read.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(anna, read.Paragraphs[0].StyleAt(5).Revision);
        Assert.Equal(ben, read.Paragraphs[0].StyleAt(11).Revision);
        Assert.Equal(ben, read.Paragraphs[0].MarkStyle.Revision);
        Assert.Equal(ben, read.Paragraphs[1].StyleAt(0).Revision);
        Assert.Null(read.Paragraphs[1].StyleAt(5).Revision);
        Assert.False(read.ShowsRevisions);
    }

    [Fact]
    public void Deleted_List_Items_Keep_Their_List_And_The_Paragraph_After_Them_Its_Own()
    {
        // tdf126340.odt: two list items deleted in front of an item that stays.
        // The writer joins paragraphs across a deleted break, and the joined
        // one kept only the first's properties: the deleted items came back out
        // of their list, and the item after them in the first one's style.
        string styles = "<office:styles>" +
            "<text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"•\"/></text:list-style>" +
            "<style:style style:name=\"Body\" style:family=\"paragraph\"><style:paragraph-properties fo:text-align=\"end\"/></style:style>" +
            "</office:styles>";
        string body = Regions(Region("c1", "deletion", "Ben",
            "<text:list text:style-name=\"L1\">" +
            "<text:list-item><text:p>one</text:p></text:list-item>" +
            "<text:list-item><text:p>two</text:p></text:list-item>" +
            "</text:list>")) +
            "<text:p>before</text:p>" +
            "<text:p text:style-name=\"Body\"><text:change text:change-id=\"c1\"/>after</text:p>";

        RichTextDocument document = OdtTestPackage.ReadStyled(body, styles).Document;
        RichTextDocument read = RoundTrip(document);

        Assert.Equal(["before", "one", "twoafter"], document.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(document.Paragraphs.Select(paragraph => paragraph.Text), read.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Equal(ListKind.Bullet, read.Paragraphs[1].Style.ListKind);
        for (int i = 0; i < document.ParagraphCount; i++)
        {
            Assert.Equal(document.Paragraphs[i].Style.ListKind, read.Paragraphs[i].Style.ListKind);
            Assert.Equal(document.Paragraphs[i].Style.Alignment, read.Paragraphs[i].Style.Alignment);
            Assert.Equal(document.Paragraphs[i].MarkStyle.IsDeleted, read.Paragraphs[i].MarkStyle.IsDeleted);
        }
    }

    [Theory]
    [InlineData(ListKind.Bullet, false)]
    [InlineData(ListKind.Numbered, false)]
    [InlineData(ListKind.Numbered, true)]
    public void A_Deleted_Item_And_Table_After_A_Kept_Item_Stay_Deleted(ListKind kind, bool defined)
    {
        // The kept item's list ran on over the deleted item the deletion starts
        // at, so the table was written in the body, as kept.
        var deletion = new TextRevision(RevisionKind.Deletion, "Ben");
        ParagraphStyle item = ParagraphStyle.Default with { ListKind = kind, IndentLevel = 1 };
        if (defined)
            item = item with { List = new ListReference(ListDefinition.PlainNumbers.Copy(), 0) };
        RichTextParagraph Deleted(string text, ParagraphStyle style) => RichTextParagraph
            .Create(text, InlineStyle.Default with { Revision = deletion }, style)
            .WithMarkStyle(InlineStyle.Default with { Revision = deletion });
        RichTextDocument document = RichTextDocument.FromParagraphs(
        [
            RichTextParagraph.Plain("kept").WithParagraphStyle(item), Deleted("gone", item), Deleted("cell", ParagraphStyle.Default),
            RichTextParagraph.Plain("next").WithParagraphStyle(item), RichTextParagraph.Plain("last").WithParagraphStyle(item),
        ]).WithTables([new DocumentTable(2, 1, [new TableRow([new TableCell(2, 1, 0)])], [60])]);

        RichTextDocument read = RoundTrip(document);

        Assert.Equal(document.Paragraphs.Select(p => p.Text), read.Paragraphs.Select(p => p.Text));
        Assert.Equal(document.Paragraphs.Select(p => p.Style.ListKind), read.Paragraphs.Select(p => p.Style.ListKind));
        Assert.Equal(document.Paragraphs.Select(p => p.MarkStyle.Revision), read.Paragraphs.Select(p => p.MarkStyle.Revision));
        Assert.Equal(document.Paragraphs.Select(p => p.StyleAt(0).Revision), read.Paragraphs.Select(p => p.StyleAt(0).Revision));
        Assert.Equal(2, Assert.Single(read.Tables).ParagraphIndex);
        Assert.Equal(Labels(document), Labels(read));

        static string?[] Labels(RichTextDocument document)
        {
            var body = new ListNumberer();
            return [.. document.Paragraphs.Select((p, i) => i == 2 ? null : body.Advance(p.Style))];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Kept_Paragraph_After_A_Deleted_Item_Table_And_Item_Stays_Out_Of_The_List(bool afterItem)
    {
        var deletion = new TextRevision(RevisionKind.Deletion, "Ben");
        ParagraphStyle item = ParagraphStyle.Default with { ListKind = ListKind.Numbered, IndentLevel = 1 };
        RichTextParagraph Deleted(string text) => RichTextParagraph
            .Create(text, InlineStyle.Default with { Revision = deletion }, item)
            .WithMarkStyle(InlineStyle.Default with { Revision = deletion });
        RichTextDocument document = RichTextDocument.FromParagraphs(
        [
            RichTextParagraph.Plain("before").WithParagraphStyle(afterItem ? item : ParagraphStyle.Default),
            Deleted("gone"), Deleted("cell"), Deleted("gone too"), RichTextParagraph.Plain("kept"),
        ]).WithTables([new DocumentTable(2, 1, [new TableRow([new TableCell(2, 1, 0)])], [60])]);

        RichTextDocument read = RoundTrip(document);

        Assert.Equal(document.Paragraphs.Select(p => p.Text), read.Paragraphs.Select(p => p.Text));
        Assert.Equal(document.Paragraphs.Select(p => p.Style.ListKind), read.Paragraphs.Select(p => p.Style.ListKind));
        Assert.Equal(document.Paragraphs.Select(p => p.MarkStyle.Revision), read.Paragraphs.Select(p => p.MarkStyle.Revision));
        Assert.Single(read.Tables);
    }

    [Theory]
    // A paragraph as its kind and level: n numbered and b bulleted without a
    // definition, d in a list that starts at four, e in another list, p in none.
    // An x after it deletes its text and mark, a y does so as another author's
    // change, m deletes the mark only and t the text only.
    [InlineData("n1 n1x n1 n1", "1. 2. 3. 4.", "1. 2. 3.")]
    [InlineData("d1 d1x d1 d1", "(4) (5) (6) (7)", "(4) (5) (6)")]
    [InlineData("b1 b1x b1 b1", "• • • •", "• • •")]
    [InlineData("n1x n1 n1", "1. 2. 3.", "1. 2.")]
    [InlineData("d1 d1x d1x d1x d1", "(4) (5) (6) (7) (8)", "(4) (5)")]
    // What is deleted before an item and is in no list, or in another.
    [InlineData("p1x d1 d1", "- (4) (5)", "(4) (5)")]
    [InlineData("d1 p1x d1 d1", "(4) - (5) (6)", "(4) (5) (6)")]
    [InlineData("d1 b1x d1", "(4) • (5)", "(4) (5)")]
    [InlineData("d1 e1 e1x d1 e1", "(4) 1. 2. (5) 3.", "(4) 1. (5) 2.")]
    [InlineData("p1x n1 n1", "- 1. 2.", "1. 2.")]
    [InlineData("n1 b1x n1", "1. • 2.", "1. 2.")]
    [InlineData("n1 d1x n1 d1", "1. (4) 2. (5)", "1. 2. (4)")]
    [InlineData("b1 n1x b1 n1", "• 1. • 2.", "• • 1.")]
    // Several paragraphs of several lists in one deletion.
    [InlineData("d1 p1x e1x d1x n1x d1 n1", "(4) - 1. (5) 1. (6) 2.", "(4) (5) 1.")]
    // A list that starts in the deletion, before text in no list and after it.
    [InlineData("n1x p1 n1", "1. - 1.", "- 1.")]
    [InlineData("d1x p1 d1", "(4) - (5)", "- (4)")]
    // Levels: the deleted item begins one, ends one, or is the first at it.
    [InlineData("d1 d2x d2 d1", "(4) a) b) (5)", "(4) a) (5)")]
    [InlineData("d1 d2 d1x d2 d1", "(4) a) (5) a) (6)", "(4) a) b) (5)")]
    [InlineData("d2x d2 d1", "a) b) (5)", "a) (5)")]
    [InlineData("n1 n2x n1 n2", "1. a. 2. a.", "1. 2. a.")]
    // Changes one after another, and of a mark or a text alone.
    [InlineData("d1 d1x d1y d1", "(4) (5) (6) (7)", "(4) (5)")]
    [InlineData("n1 p1x n1y b1y n1", "1. - 1. • 2.", null)]
    [InlineData("d1 d1m d1 d1", "(4) (5) (6) (7)", "(4) (5) (6)")]
    [InlineData("d1m p1 d1", "(4) - (5)", "(4) (5)")]
    [InlineData("d1 d1t d1", "(4) (5) (6)", "(4) (5) (6)")]
    [InlineData("n1 n1t n1", "1. 2. 3.", "1. 2. 3.")]
    public void Items_Around_A_Deletion_Keep_Their_Numbers(string paragraphs, string shown, string? accepted)
    {
        var clauses = new ListDefinition(
        [
            new ListLevel { Template = "(%1)", Start = 4 },
            new ListLevel { Template = "%2)", Format = ListNumberFormat.LowerLetter },
        ]);
        ListDefinition other = ListDefinition.PlainNumbers.Copy();
        RichTextDocument document = RichTextDocument.FromParagraphs(paragraphs.Split(' ').Select(item =>
        {
            int level = item[1] - '0';
            ParagraphStyle style = item[0] switch
            {
                'n' => ParagraphStyle.Default with { ListKind = ListKind.Numbered, IndentLevel = level },
                'b' => ParagraphStyle.Default with { ListKind = ListKind.Bullet, IndentLevel = level },
                'd' or 'e' => ParagraphStyle.Default with
                {
                    List = new ListReference(item[0] == 'd' ? clauses : other, level - 1),
                    ListKind = ListKind.Numbered,
                    IndentLevel = level,
                },
                _ => ParagraphStyle.Default,
            };
            string how = item[2..];
            InlineStyle deleted = InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Deletion, how == "y" ? "Anna" : "Ben") };
            return RichTextParagraph.Create(item, how is "x" or "y" or "t" ? deleted : InlineStyle.Default, style)
                .WithMarkStyle(how is "x" or "y" or "m" ? deleted : InlineStyle.Default);
        }));
        Assert.Equal(shown, Labels(document));

        RichTextDocument read = RoundTrip(document);

        Assert.Equal(shown, Labels(read));
        Assert.Equal(document.Paragraphs.Select(p => p.Text), read.Paragraphs.Select(p => p.Text));
        Assert.Equal(document.Paragraphs.Select(p => p.Style.ListKind), read.Paragraphs.Select(p => p.Style.ListKind));
        Assert.Equal(document.Paragraphs.Select(p => p.Style.IndentLevel), read.Paragraphs.Select(p => p.Style.IndentLevel));
        Assert.Equal(document.Paragraphs.Select(p => p.MarkStyle.Revision), read.Paragraphs.Select(p => p.MarkStyle.Revision));
        Assert.Equal(document.Paragraphs.Select(p => p.StyleAt(0).Revision), read.Paragraphs.Select(p => p.StyleAt(0).Revision));

        // Numbers in no list's definition start again at a deleted paragraph in
        // no list only while that is shown, which a list as read cannot do.
        if (accepted is not null)
        {
            Assert.Equal(accepted, Labels(RevisionDisplay.WithoutDeletions(document)));
            Assert.Equal(accepted, Labels(RevisionDisplay.WithoutDeletions(read)));
        }

        static string Labels(RichTextDocument document)
        {
            var numberer = new ListNumberer();
            return string.Join(" ", document.Paragraphs.Select(p => numberer.Advance(p.Style) ?? "-"));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Kept_Item_That_Starts_A_Page_Keeps_Its_Number_And_Its_Page(bool afterItem)
    {
        // The break read back as deleted, with an empty paragraph after it: the
        // item was counted wrong, and its page went with the deletion.
        var deleted = InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Deletion, "Ben") };
        ListDefinition clauses = ListDefinition.PlainNumbers.Copy();
        ParagraphStyle item = ParagraphStyle.Default with { List = new ListReference(clauses, 0), ListKind = ListKind.Numbered, IndentLevel = 1 };
        RichTextDocument document = RichTextDocument.FromParagraphs(
        [
            RichTextParagraph.Plain("one").WithParagraphStyle(item),
            RichTextParagraph.Create("gone", deleted, afterItem ? item : ParagraphStyle.Default).WithMarkStyle(deleted),
            RichTextParagraph.Plain("next").WithParagraphStyle(item with { PageBreakBefore = true }),
            RichTextParagraph.Plain("last").WithParagraphStyle(item),
        ]);

        RichTextDocument read = RoundTrip(document);
        RichTextDocument accepted = RevisionDisplay.WithoutDeletions(read);

        Assert.Equal(["one", "gone", "next", "last"], read.Paragraphs.Select(p => p.Text));
        Assert.Equal(afterItem ? ["1.", "2.", "3.", "4."] : ["1.", null, "2.", "3."], Labels(read));
        Assert.Equal(["1.", "2.", "3."], Labels(accepted));
        Assert.Equal([false, true, false], accepted.Paragraphs.Select(p => p.Style.PageBreakBefore));

        static IEnumerable<string?> Labels(RichTextDocument document)
        {
            var numberer = new ListNumberer();
            return [.. document.Paragraphs.Select(p => numberer.Advance(p.Style))];
        }
    }

    [Fact]
    public void A_Deleted_Item_Before_One_Of_Its_Own_List_Names_No_List_In_Its_Region()
    {
        // LibreOffice reads the regions ahead of the body, so a list in one is
        // another list to it. A paragraph without formatting of its own leaves
        // the item at the mark in the list it is in.
        var deleted = InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Deletion, "Ben") };
        ParagraphStyle item = ParagraphStyle.Default with { ListKind = ListKind.Numbered, IndentLevel = 1 };
        RichTextDocument document = RichTextDocument.FromParagraphs(
        [
            RichTextParagraph.Plain("one").WithParagraphStyle(item),
            RichTextParagraph.Create("two", deleted, item).WithMarkStyle(deleted),
            RichTextParagraph.Plain("three").WithParagraphStyle(item),
        ]);

        XNamespace text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
        XElement body = OdtWriterTests.ReadBodyElement(OdtDocumentCodec.WriteToArray(document));

        Assert.Equal(["two", ""], body.Descendants(text + "deletion").Single().Elements(text + "p").Select(p => p.Value));
        List<XElement> lists = [.. body.Descendants(text + "list")];
        Assert.Equal(["one", "three"], lists.Select(list => list.Value));
        Assert.Equal((string?)lists[0].Attribute(XNamespace.Xml + "id"), (string?)lists[1].Attribute(text + "continue-list"));
    }

    [Fact]
    public void A_List_In_A_Region_And_The_Body_Name_Each_Other()
    {
        // The region comes first in the file and is read at its mark by others:
        // either way the first list met starts, and the next one carries it on.
        var deleted = InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Deletion, "Ben") };
        ParagraphStyle item = ParagraphStyle.Default with { ListKind = ListKind.Numbered, IndentLevel = 1 };
        RichTextDocument document = RichTextDocument.FromParagraphs(
        [
            RichTextParagraph.Plain("one").WithParagraphStyle(item),
            RichTextParagraph.Create("dot", deleted, item with { ListKind = ListKind.Bullet }).WithMarkStyle(deleted),
            RichTextParagraph.Plain("two").WithParagraphStyle(item),
            RichTextParagraph.Plain("three").WithParagraphStyle(item),
        ]);

        XNamespace text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
        XElement body = OdtWriterTests.ReadBodyElement(OdtDocumentCodec.WriteToArray(document));
        XElement region = body.Descendants(text + "deletion").Single().Elements(text + "list").Last();
        List<XElement> lists = [.. body.Elements(text + "list").Where(list => list.Value != "two")];

        Assert.Equal(["one", "three"], lists.Select(list => list.Value));
        Assert.Equal(Id(lists[0]), (string?)region.Attribute(text + "continue-list"));
        Assert.Equal([Id(region), Id(lists[0])], lists.Select(list => (string?)list.Attribute(text + "continue-list")));

        static string Id(XElement list) => Assert.IsType<string>((string?)list.Attribute(XNamespace.Xml + "id"));
    }

    [Fact]
    public void A_Page_Break_Before_The_Mark_Starts_The_Page_At_The_First_Deleted_Paragraph_Only()
    {
        // soffice puts "x" at the top of page 2 and "ytail" under it: the break
        // the paragraph above hands over is taken once, by the text before the
        // mark that the first deleted paragraph joins (tdf136929_framesOfParagraph.odt).
        string automatic = "<style:style style:name=\"PB\" style:family=\"paragraph\">" +
            "<style:paragraph-properties fo:break-after=\"page\"/></style:style>";
        RichTextDocument document = OdtTestPackage.ReadBody(
            Regions(Region("c1", "deletion", "Ben", "<text:p>x</text:p><text:p>y</text:p>")) +
            "<text:p text:style-name=\"PB\">a</text:p><text:p><text:change text:change-id=\"c1\"/>tail</text:p>",
            automatic).Document;

        Assert.Equal(["a", "x", "ytail"], document.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.True(document.Paragraphs[1].Style.PageBreakBefore);
        Assert.False(document.Paragraphs[2].Style.PageBreakBefore);
    }

    /// <summary>
    /// Which list a paragraph joined across a put-back deletion is in. Writer
    /// moves the deleted paragraphs to the mark, and a deleted paragraph joined
    /// to the paragraph there gives it all its formatting only if it has
    /// formatting of its own - a list item ("L") or an automatic style ("A"),
    /// not a plain paragraph style ("N") - and, for a deletion of one
    /// paragraph, only if the paragraph is still empty. tdf130685.odt stacks
    /// dozens of marks in one list header ("H"). Each expectation is the
    /// labels soffice exports for that markup ("*" for a bullet).
    /// </summary>
    /// <param name="body">The paragraph: its kind, then its text with <c>#id</c> marks between "|".</param>
    /// <param name="changes">Each deletion: its id, then its paragraphs as kind and text between "/".</param>
    /// <param name="expected">The paragraphs read, "*" before each that is a list item, between " | ".</param>
    [Theory]
    // The first deleted paragraph gives its list to an empty paragraph, the
    // last gives it to the text after the mark.
    [InlineData("N:|#a|B", "a=L:x/L:y", "*x | *yB")]
    [InlineData("N:A|#a|B", "a=L:x/L:y", "Ax | *yB")]
    [InlineData("L:A|#a|B", "a=A:x/A:y", "*Ax | yB")]
    [InlineData("L:|#a", "a=A:x/A:y", "x | y")]
    // A deleted paragraph in a plain style leaves the paragraph's list alone.
    [InlineData("L:|#a", "a=N:x/N:y", "*x | *y")]
    [InlineData("L:|#a", "a=N:x", "*x")]
    // With text after the mark a list item keeps its list, and a list header
    // stays unnumbered; a paragraph outside a list takes a deleted item's.
    [InlineData("L:|#a|B", "a=A:x/N:y", "*x | *yB")]
    [InlineData("H:|#a|B", "a=L:x/A:y", "x | yB")]
    [InlineData("N:|#a|B", "a=L:x/N:y", "*x | yB")]
    // One paragraph's text formats the paragraph only while it is empty, and
    // marks put back one after another see each other's text.
    [InlineData("L:|#a|B", "a=A:x", "*xB")]
    [InlineData("L:|#a|#b", "a=A:x, b=N:y", "xy")]
    [InlineData("L:|#a|#b", "a=N:x, b=A:y", "*xy")]
    [InlineData("N:|#a|#b", "a=L:x/L:w, b=A:u", "*x | *wu")]
    [InlineData("H:|#a|#b|#c|#d", "a=L:x/L:, b=A:u, c=A:v, d=L:/L:z", "*x | uv | *z")]
    // A deletion of one empty paragraph is no change at all.
    [InlineData("L:|#a|#b", "a=A:, b=N:y", "*y")]
    public void A_Paragraph_Joined_Across_A_Deletion_Takes_The_List_Writer_Gives_It(string body, string changes, string expected)
    {
        string automatic = "<style:style style:name=\"P1\" style:family=\"paragraph\" style:parent-style-name=\"Standard\">" +
            "<style:paragraph-properties fo:text-align=\"start\"/></style:style>";
        string styles = "<office:styles>" +
            "<style:style style:name=\"Standard\" style:family=\"paragraph\"/>" +
            "<text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"•\"/></text:list-style>" +
            "</office:styles>";

        string[] regions = [.. changes.Split(", ").Select(change =>
        {
            string[] parts = change.Split('=', 2);
            return Region(parts[0], "deletion", "Ben", string.Concat(parts[1].Split('/').Select(item => Mini(item, continued: true))));
        })];
        string paragraph = string.Concat(body[2..].Split('|').Select(part =>
            part.StartsWith('#') ? "<text:change text:change-id=\"" + part[1..] + "\"/>" : part));

        RichTextDocument document = OdtTestPackage.ReadStyled(
            Regions(regions) + Mini(body[..2] + paragraph, continued: false), styles, automatic).Document;

        Assert.Equal(expected, string.Join(" | ", document.Paragraphs.Select(read =>
            (read.Style.ListKind == ListKind.None ? "" : "*") + read.Text)));

        // A paragraph of the kind and content given as "K:content".
        static string Mini(string item, bool continued)
        {
            string content = item[2..];
            string list = "<text:list text:style-name=\"L1\"" + (continued ? " text:continue-numbering=\"true\"" : "") + ">";
            return item[0] switch
            {
                'L' => list + "<text:list-item><text:p>" + content + "</text:p></text:list-item></text:list>",
                'H' => list + "<text:list-header><text:p>" + content + "</text:p></text:list-header></text:list>",
                'A' => "<text:p text:style-name=\"P1\">" + content + "</text:p>",
                _ => "<text:p>" + content + "</text:p>",
            };
        }
    }
}
