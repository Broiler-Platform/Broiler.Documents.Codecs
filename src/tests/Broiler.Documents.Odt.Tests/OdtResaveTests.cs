namespace Broiler.Documents.Odt.Tests;

/// <summary>
/// ODT read, written and read again comes back as it was read. Each case is a
/// LibreOffice sample from the Office re-save conformance run that used to
/// change on the way through.
/// </summary>
public sealed class OdtResaveTests
{
    private static DocumentReadResult Read(string body, string styles, string automaticStyles)
    {
        using var stream = new MemoryStream(
            OdtTestPackage.FromBody(body, automaticStyles, "<office:styles>" + styles + "</office:styles>"),
            writable: false);
        DocumentReadResult result = new OdtDocumentCodec().Read(
            stream,
            new DocumentReadOptions(resourcePolicy: DocumentResourcePolicy.AllowOwnDocuments));
        Assert.True(result.IsUsable);
        return result;
    }

    private static RichTextDocument ReadStyled(string body, string styles, string automaticStyles = "") =>
        Read(body, styles, automaticStyles).Document;

    private static RichTextDocument ReadBody(string body, string automaticStyles = "") =>
        ReadStyled(body, string.Empty, automaticStyles);

    [Fact]
    public void Single_Spacing_Under_A_Named_Style_With_Wider_Lines_Stays_Single()
    {
        // U-min.fodt: TextNormal sets 150%, and a paragraph over it sets 100%.
        // Single spacing is written as no attribute, so it read back at 150%.
        RichTextDocument document = ReadStyled(
            OdtTestPackage.StyledParagraph("P1", "x"),
            OdtTestPackage.Style("TextNormal", "<style:paragraph-properties fo:line-height=\"150%\"/>"),
            OdtTestPackage.Style("P1", "<style:paragraph-properties fo:line-height=\"100%\" fo:text-align=\"justify\"/>",
                parent: "TextNormal"));
        Assert.Equal(1f, document.Paragraphs[0].Style.LineSpacing, 3);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(1f, resaved.Paragraphs[0].Style.LineSpacing, 3);
    }

    [Fact]
    public void A_Row_Shorter_Than_Its_Table_Gains_No_Cells()
    {
        // tdf112860.fodt: four columns, rows of three cells. Padding each row
        // with an empty cell added a paragraph per row on the way back.
        RichTextDocument document = ReadBody(
            "<table:table table:name=\"T\">" +
            "<table:table-column table:number-columns-repeated=\"3\"/>" +
            "<table:table-row><table:table-cell><text:p>a</text:p></table:table-cell>" +
            "<table:table-cell><text:p>b</text:p></table:table-cell></table:table-row>" +
            "</table:table>");

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(document.ParagraphCount, resaved.ParagraphCount);
        Assert.Equal(2, Assert.Single(Assert.Single(resaved.Tables).Rows).Cells.Count);
    }

    [Fact]
    public void A_Section_Inside_A_Cell_Is_Written_Once()
    {
        // tdf113445.fodt: each cell's paragraph sits in a text:section, and
        // the writer wrote the sections' text again after the table.
        RichTextDocument document = ReadBody(
            "<table:table table:name=\"T\"><table:table-column/>" +
            "<table:table-row><table:table-cell><text:p>first</text:p></table:table-cell></table:table-row>" +
            "<table:table-row><table:table-cell>" +
            "<text:section text:style-name=\"Sect1\" text:name=\"S1\"><text:p>inside</text:p></text:section>" +
            "</table:table-cell></table:table-row></table:table>" +
            "<text:p>after</text:p>",
            OdtTestPackage.Style("Sect1",
                "<style:section-properties fo:background-color=\"#f2f9fb\"/>",
                family: "section"));

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(["first", "inside", "after"], resaved.Paragraphs.Select(paragraph => paragraph.Text));
    }

    [Fact]
    public void A_Cell_Whose_Paragraphs_Are_Hidden_Stays_Without_One()
    {
        // table-0-height-rows.fodt: a field hides every paragraph of a cell,
        // which takes no line box. Written back as an empty paragraph, the
        // cell gained one.
        RichTextDocument document = ReadBody(
            "<table:table table:name=\"T\"><table:table-column table:number-columns-repeated=\"2\"/>" +
            "<table:table-row>" +
            "<table:table-cell><text:p><text:hidden-paragraph text:condition=\"ooow:TRUE\" text:is-hidden=\"true\"/></text:p></table:table-cell>" +
            "<table:table-cell><text:p>shown</text:p></table:table-cell>" +
            "</table:table-row></table:table>");
        Assert.Equal(0, document.Tables[0].Rows[0].Cells[0].ParagraphCount);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(0, resaved.Tables[0].Rows[0].Cells[0].ParagraphCount);
        Assert.Equal(document.ParagraphCount, resaved.ParagraphCount);
    }

    [Fact]
    public void A_Hairline_Border_Keeps_Its_Exact_Width()
    {
        // 0.002cm is 0.056692913pt, which four decimal places wrote as 0.0567pt.
        RichTextDocument document = ReadBody(
            "<table:table table:name=\"T\"><table:table-column/>" +
            "<table:table-row><table:table-cell table:style-name=\"A1\"><text:p>x</text:p></table:table-cell></table:table-row>" +
            "</table:table>",
            OdtTestPackage.Style("A1",
                "<style:table-cell-properties fo:border-top=\"0.002cm solid #000000\" fo:border-bottom=\"0.002cm solid #000000\"/>",
                family: "table-cell"));
        CellBorders borders = document.Tables[0].Rows[0].Cells[0].Borders;
        Assert.True(borders.Top.IsVisible);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(borders, resaved.Tables[0].Rows[0].Cells[0].Borders);
    }

    [Fact]
    public void A_List_In_A_Note_Stays_A_List()
    {
        // tdf160253_ordinary_numbering.fodt: each note paragraph was written
        // on its own, outside the list it was in.
        RichTextDocument document = ReadBody(
            "<text:p>c<text:note text:id=\"ftn1\" text:note-class=\"footnote\"><text:note-citation>1</text:note-citation>" +
            "<text:note-body><text:list text:style-name=\"L1\"><text:list-item><text:p>xyz</text:p></text:list-item></text:list>" +
            "</text:note-body></text:note></text:p>",
            OdtTestPackage.BulletListStyle("L1"));
        Assert.Equal(ListKind.Bullet, NoteParagraph(document).Style.ListKind);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(ListKind.Bullet, NoteParagraph(resaved).Style.ListKind);
    }

    [Fact]
    public void A_Note_Paragraph_In_A_Plain_Style_Stays_Plain()
    {
        // tdf85610.fodt: a note paragraph that names no style is in Writer's
        // Footnote style, 10pt and hanging. One the source set in a plain style
        // was written naming none, and came back in Footnote's.
        RichTextDocument document = ReadBody(
            "<text:p>c<text:note text:id=\"ftn1\" text:note-class=\"footnote\"><text:note-citation>1</text:note-citation>" +
            "<text:note-body><text:p text:style-name=\"P1\">Ipsum.</text:p></text:note-body></text:note></text:p>",
            OdtTestPackage.Style("P1", "<style:paragraph-properties/>", parent: "Standard"));
        RichTextParagraph original = NoteParagraph(document);

        RichTextParagraph resaved = NoteParagraph(OdtWriterTests.RoundTrip(document));

        Assert.Equal(original.Style.LeftIndentIn(), resaved.Style.LeftIndentIn());
        Assert.Equal(original.Style.FirstLineIndentIn, resaved.Style.FirstLineIndentIn);
        Assert.Equal(original.StyleAt(0).FontSize, resaved.StyleAt(0).FontSize);
    }

    [Fact]
    public void A_Tracked_Change_Keeps_The_Fraction_Of_Its_Second()
    {
        // tdf132160.odt: LibreOffice dates a change to the nanosecond, and the
        // writer cut it to the second.
        RichTextDocument document = ReadBody(
            "<text:tracked-changes><text:changed-region xml:id=\"ct1\" text:id=\"ct1\"><text:insertion><office:change-info>" +
            "<dc:creator>Jean Weber</dc:creator><dc:date>2016-03-04T07:03:18.674457000</dc:date>" +
            "</office:change-info></text:insertion></text:changed-region></text:tracked-changes>" +
            "<text:p><text:change-start text:change-id=\"ct1\"/>new<text:change-end text:change-id=\"ct1\"/></text:p>");
        TextRevision revision = Assert.IsType<TextRevision>(document.Paragraphs[0].StyleAt(0).Revision);
        Assert.Equal(6744570, revision.Date!.Value.Ticks % TimeSpan.TicksPerSecond);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(revision, resaved.Paragraphs[0].StyleAt(0).Revision);
    }

    [Fact]
    public void An_Object_Without_A_Replacement_Keeps_Its_Icon()
    {
        // linked_ole.fodt: the icon drawn for an object with no replacement
        // picture was held as decoded samples, which the writer has no bytes
        // for, so the re-save dropped it and the object's character with it.
        DocumentReadResult read = Read(
            "<text:p><draw:frame draw:name=\"Object1\" svg:width=\"5cm\" svg:height=\"5cm\" text:anchor-type=\"as-char\">" +
            "<draw:object xlink:href=\"linked.odt\" xlink:type=\"simple\" xlink:show=\"embed\" xlink:actuate=\"onLoad\"/>" +
            "</draw:frame></text:p>", string.Empty, string.Empty);
        RichTextDocument document = read.Document;
        Assert.Equal(InlineImage.PlaceholderText, document.Paragraphs[0].Text);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document, new DocumentWriteOptions(resources: read.Resources));

        Assert.Equal(InlineImage.PlaceholderText, resaved.Paragraphs[0].Text);
        InlineImage icon = Assert.IsType<InlineImage>(resaved.Paragraphs[0].StyleAt(0).Image);
        Assert.Equal(document.Paragraphs[0].StyleAt(0).Image!.Width!.Value, icon.Width!.Value, 3);
    }

    private static string Deletion(string content) =>
        "<text:tracked-changes xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><text:changed-region text:id=\"c1\"><text:deletion>" +
        "<office:change-info><dc:creator>A</dc:creator><dc:date>2024-03-01T10:15:00</dc:date></office:change-info>" +
        content + "</text:deletion></text:changed-region></text:tracked-changes>";

    [Fact]
    public void A_Deleted_Heading_Stays_In_The_Outline()
    {
        // fdo66304-1.odt: every numbered heading is in a deletion. The outline
        // style was chosen from the text left after them, so none was written
        // and they came back unnumbered.
        RichTextDocument document = ReadStyled(
            Deletion("<text:h text:outline-level=\"1\">Intro</text:h><text:p>text</text:p>") +
            "<text:p><text:change text:change-id=\"c1\"/>after</text:p>",
            "<text:outline-style style:name=\"Outline\"><text:outline-level-style text:level=\"1\" style:num-format=\"1\"/></text:outline-style>");
        Assert.Equal(ListKind.Numbered, document.Paragraphs[0].Style.ListKind);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(
            document.Paragraphs.Select(paragraph => paragraph.Style.ListKind),
            resaved.Paragraphs.Select(paragraph => paragraph.Style.ListKind));
    }

    [Fact]
    public void A_Deleted_List_Item_Is_Placed_By_Its_Level()
    {
        // tdf157663_redlineMove.odt: a deleted item came back at the level's
        // default place, not where its list style puts it.
        RichTextDocument document = ReadBody(
            Deletion("<text:list text:style-name=\"L1\"><text:list-item><text:p>gone</text:p></text:list-item>" +
                "<text:list-item><text:p/></text:list-item></text:list>") +
            "<text:list text:style-name=\"L1\"><text:list-item><text:p><text:change text:change-id=\"c1\"/>kept</text:p></text:list-item></text:list>",
            "<text:list-style style:name=\"L1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\">" +
            "<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">" +
            "<style:list-level-label-alignment fo:margin-left=\"36pt\" fo:text-indent=\"-18pt\"/>" +
            "</style:list-level-properties></text:list-level-style-number></text:list-style>");
        Assert.Equal(36f, document.Paragraphs[0].Style.LeftIndent);
        Assert.Equal(-18f, document.Paragraphs[0].Style.FirstLineIndent);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(
            document.Paragraphs.Select(paragraph => (paragraph.Style.LeftIndent, paragraph.Style.FirstLineIndent)),
            resaved.Paragraphs.Select(paragraph => (paragraph.Style.LeftIndent, paragraph.Style.FirstLineIndent)));
    }

    [Fact]
    public void A_Deleted_List_Header_Keeps_Its_Level()
    {
        // tdf130680.odt: an unlabelled paragraph of a list, deleted, was
        // written as a plain paragraph, whose margin read back as another level.
        RichTextDocument document = ReadBody(
            Deletion("<text:list text:style-name=\"L1\"><text:list-header><text:p>header</text:p></text:list-header></text:list><text:p>more</text:p>") +
            "<text:p><text:change text:change-id=\"c1\"/>after</text:p>",
            "<text:list-style style:name=\"L1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\">" +
            "<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">" +
            "<style:list-level-label-alignment fo:margin-left=\"36pt\" fo:text-indent=\"0pt\"/>" +
            "</style:list-level-properties></text:list-level-style-number></text:list-style>");
        Assert.Equal(1, document.Paragraphs[0].Style.IndentLevel);

        RichTextDocument resaved = OdtWriterTests.RoundTrip(document);

        Assert.Equal(
            document.Paragraphs.Select(paragraph => (paragraph.Style.IndentLevel, paragraph.Style.LeftIndent)),
            resaved.Paragraphs.Select(paragraph => (paragraph.Style.IndentLevel, paragraph.Style.LeftIndent)));
    }

    private static RichTextParagraph NoteParagraph(RichTextDocument document) =>
        Assert.Single(Assert.IsType<DocumentNote>(document.Paragraphs[0].StyleAt(1).Note).Paragraphs);
}
