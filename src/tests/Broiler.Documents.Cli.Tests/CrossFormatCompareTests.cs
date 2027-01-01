using System.Text.Json.Nodes;
using Broiler.Documents.Cli.Comparison;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// The options a comparison across formats needs: what rounding to another
/// format's units explains, and what a spreadsheet can hold of a text document.
/// </summary>
public sealed class CrossFormatCompareTests : IDisposable
{
    private readonly CliHarness _cli = new();

    public void Dispose() => _cli.Dispose();

    private static ComparisonOptions RoundedTo(string format) => new() { Rounding = UnitRounding.For(format) };

    private static readonly ComparisonOptions Content = new() { ContentOnly = true };

    private static RichTextDocument Spaced(float after) => RichTextDocument.FromParagraphs(
        [RichTextParagraph.Create("text", InlineStyle.Default, ParagraphStyle.Default with { SpacingAfter = after })]);

    private static RichTextDocument Sized(float size) => RichTextDocument.FromParagraphs(
        [RichTextParagraph.Create("text", InlineStyle.Default with { FontSize = size })]);

    private static RichTextDocument Table(string text, params int[][] rows)
    {
        int next = 0;
        return RichTextDocument.FromPlainText(text).WithTables([Grid(ref next, rows)]);
    }

    /// <summary>A table of one-paragraph cells; each row lists the columns it fills.</summary>
    private static DocumentTable Grid(ref int next, int[][] rows)
    {
        int start = next, paragraph = next;
        TableRow[] cells = [.. rows.Select(columns =>
            new TableRow([.. columns.Select(column => new TableCell(paragraph++, 1, column))]))];
        next = paragraph;
        return new DocumentTable(start, paragraph - start, cells);
    }

    [Theory]
    [InlineData("DOCX", 10.006f, 10f, true)]
    [InlineData("DOCX", 10.03f, 10f, false)]
    [InlineData("RTF", 10.024f, 10f, true)]
    [InlineData("ODT", 10.006f, 10f, false)]
    public void Rounding_Accepts_Half_A_Step_Of_The_Format_And_No_More(
        string format, float left, float right, bool equal)
    {
        Assert.Equal(equal, DocumentComparison.Compare(Spaced(left), Spaced(right), RoundedTo(format)).Equal);
        Assert.False(DocumentComparison.Compare(Spaced(left), Spaced(right), new ComparisonOptions()).Equal);
    }

    [Theory]
    [InlineData(16.1f, 16f, true)]
    [InlineData(10.5f, 10f, false)] // A half point is a size DOCX can state.
    public void A_Font_Size_Rounds_To_Half_Points(float left, float right, bool equal) =>
        Assert.Equal(equal, DocumentComparison.Compare(Sized(left), Sized(right), RoundedTo("DOCX")).Equal);

    [Theory]
    [InlineData("DOCX", -0.25, -3 / 11.0, true)] // 2.75 points, written as three.
    [InlineData("RTF", -0.25, -3 / 11.0, true)]
    [InlineData("ODT", -0.25, -3 / 11.0, false)]
    [InlineData("DOCX", -0.25, -4 / 11.0, false)]
    [InlineData("ODT", -1 / 22.0, -0.04545, true)] // A percentage of three decimals.
    public void Lowered_Text_Rounds_To_Half_Points(string format, double left, double right, bool equal)
    {
        static RichTextDocument Lowered(double offset, double scale = 1) => RichTextDocument.FromParagraphs(
            [RichTextParagraph.Create("text", InlineStyle.Default with { FontSize = 11, Shift = new BaselineShift(BaselinePosition.Offset, offset, scale) })]);

        Assert.Equal(equal, DocumentComparison.Compare(Lowered(left), Lowered(right), RoundedTo(format)).Equal);
        Assert.False(DocumentComparison.Compare(Lowered(left), Lowered(left, 0.58), RoundedTo(format)).Equal);
        Assert.False(DocumentComparison.Compare(Lowered(left), Lowered(0), RoundedTo(format)).Equal);
    }

    [Fact]
    public void The_Level_Of_An_Indent_Is_Compared_As_What_It_Is_Derived_From()
    {
        var numbers = new ListDefinition([new ListLevel { Template = "%1." }, new ListLevel { Template = "%2)" }]);
        static RichTextDocument Document(ParagraphStyle style) =>
            RichTextDocument.FromParagraphs([RichTextParagraph.Create("text", InlineStyle.Default, style)]);
        RichTextDocument Item(int level, int indentLevel, float left = 36) => Document(ParagraphStyle.Default with
        {
            List = new ListReference(numbers, level), ListKind = ListKind.Numbered, IndentLevel = indentLevel, LeftIndent = left,
        });
        static RichTextDocument Unnamed(int indentLevel) => Document(ParagraphStyle.Default with
        {
            ListKind = ListKind.Bullet, IndentLevel = indentLevel, LeftIndent = 36,
        });
        static string[] Differences(RichTextDocument left, RichTextDocument right, ComparisonOptions options) =>
            [.. DocumentComparison.Compare(left, right, options).Differences.Select(difference => difference.Detail)];

        // ODT counts the lists an item is in, DOCX the steps to its label.
        foreach (string format in (string[])["DOCX", "RTF", "ODT"])
        {
            Assert.Empty(Differences(Item(0, 1), Item(0, 2), RoundedTo(format)));
            Assert.Equal(["list level 1 vs 2"], Differences(Item(0, 1), Item(1, 1), RoundedTo(format)));
            Assert.Equal(["left indent 36 vs 18"], Differences(Item(0, 1), Item(0, 1, left: 18), RoundedTo(format)));

            // A source that names no list leaves only the indent to go by.
            Assert.Equal(["list level 1 vs 2"], Differences(Unnamed(1), Unnamed(2), RoundedTo(format)));
        }

        Assert.Equal(["indent level 1 vs 2"], Differences(Item(0, 1), Item(0, 2), new ComparisonOptions()));
    }

    [Fact]
    public void Text_That_States_No_Font_Or_Size_Has_Its_Documents()
    {
        static RichTextDocument Document(string? family, float? size, string? defaultFamily, float defaultSize, bool inNote = false)
        {
            var text = RichTextParagraph.Create("text", InlineStyle.Default with { FontFamily = family, FontSize = size });
            RichTextParagraph line = inNote
                ? RichTextParagraph.Create("\uFFFC", InlineStyle.Default with { FontFamily = "Arial", FontSize = 9, Note = new DocumentNote(NoteKind.Footnote, [text]) })
                : text;
            return RichTextDocument.FromParagraphs([line, line])
                .WithStyleDefaults(DocumentStyleDefaults.Default with { FontFamily = defaultFamily, FontSizePoints = defaultSize });
        }

        static string? Difference(RichTextDocument left, RichTextDocument right, ComparisonOptions options) =>
            DocumentComparison.Compare(left, right, options).Differences.SingleOrDefault()?.Detail;

        foreach (bool inNote in (bool[])[false, true])
        {
            RichTextDocument unstated = Document(null, null, "Arial", 11, inNote);

            // An RTF falls back to 12 points, so its writer states any other size.
            RichTextDocument stated = Document("Arial", 11, null, 12, inNote);
            Assert.Null(Difference(unstated, stated, RoundedTo("RTF")));
            Assert.False(DocumentComparison.Compare(unstated, stated, new ComparisonOptions()).Equal);

            // Nothing is stated on either side, and the text looks different. That is
            // one difference of the document, however much text there is.
            Assert.Equal("default font size 11 vs 10", Difference(unstated, Document(null, null, "Arial", 10, inNote), RoundedTo("DOCX")));
            Assert.Equal("default font \"Arial\" vs \"Calibri\"", Difference(unstated, Document(null, null, "Calibri", 11, inNote), RoundedTo("DOCX")));
            Assert.Null(Difference(unstated, Document(null, null, "Calibri", 10, inNote), new ComparisonOptions()));

            Assert.Null(Difference(Document("Arial", 9, null, 12, inNote), Document(null, null, "Arial", 9, inNote), RoundedTo("DOCX")));

            // tdf104035.rtf names fonts but no valid default. It still has RTF's 12 points.
            Assert.Equal("default font size 12 vs 11", Difference(Document("Arial", null, null, 12, inNote), Document("Arial", null, "Calibri", 11, inNote), RoundedTo("DOCX")));

            // A default no text relies on is nobody's.
            Assert.Null(Difference(Document("Arial", 11, "Arial", 11, inNote), Document("Arial", 11, "Calibri", 10, inNote), RoundedTo("DOCX")));
        }

        // A CSV says nothing about fonts, so the target may choose.
        RichTextDocument unnamed = Document(null, null, null, 12);
        Assert.Null(Difference(unnamed, Document(null, null, "Calibri", 11), RoundedTo("DOCX")));
        Assert.Null(Difference(unnamed, Document("Calibri", 11, "Calibri", 11), RoundedTo("XLSX")));

        // A picture is a character of the line without being text.
        static RichTextDocument Picture(float size) => RichTextDocument.FromParagraphs([RichTextParagraph.Create("\uFFFC",
                InlineStyle.Default with { Image = new InlineImage(new byte[] { 1, 2, 3 }, "image/png", 12, 12) })])
            .WithStyleDefaults(DocumentStyleDefaults.Default with { FontSizePoints = size });
        Assert.Null(Difference(Picture(11), Picture(10), RoundedTo("DOCX")));
    }

    [Fact]
    public void Every_Writer_Keeps_The_Font_Of_Text_That_Names_None()
    {
        string rtf = _cli.Path("plain.rtf");
        File.WriteAllText(rtf, "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Arial;}}\\pard Text\\par}");
        CliHarness.RunExpecting(ExitCode.Ok, "roundtrip", rtf, "--via", "docx", "--via", "odt", "--via", "rtf", "--allow-rounding");

        // The sheet's text is in the cells' default style, as Calc writes it.
        string ods = _cli.Path("sheet.fods");
        File.WriteAllText(ods,
            "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
            "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" " +
            "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" " +
            "office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.spreadsheet\"><office:styles>" +
            "<style:default-style style:family=\"table-cell\"><style:text-properties fo:font-family=\"Arial\" fo:font-size=\"12pt\"/></style:default-style>" +
            "</office:styles><office:body><office:spreadsheet><table:table table:name=\"S\"><table:table-column/><table:table-row>" +
            "<table:table-cell office:value-type=\"string\"><text:p>Text</text:p></table:table-cell></table:table-row></table:table>" +
            "</office:spreadsheet></office:body></office:document>");
        JsonObject report = CliHarness.Run("roundtrip", ods, "--via", "ods", "--via", "xlsx", "--via", "odt", "--via", "docx",
            "--allow-rounding", "--ignore-empty", "--ignore-formulas", "--json").Json();
        Assert.Equal(4, report["results"]!.AsArray().Count);
        foreach (JsonNode? result in report["results"]!.AsArray())
        {
            Assert.DoesNotContain(result!["comparison"]!["differences"]!.AsArray(),
                difference => difference!["detail"]!.GetValue<string>().Contains("font", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_List_Keeps_Its_Place_Through_A_Format_That_Derives_Another_Level()
    {
        string source = _cli.Path("list.fodt");
        File.WriteAllText(source, Fodt(
            Style() + "<text:list-style style:name=\"L\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\">" +
            "<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\"><style:list-level-label-alignment " +
            "text:label-followed-by=\"listtab\" fo:margin-left=\"72pt\" fo:text-indent=\"-18pt\"/></style:list-level-properties>" +
            "</text:list-level-style-number></text:list-style>",
            "<text:list text:style-name=\"L\"><text:list-item><text:p text:style-name=\"P\">item</text:p></text:list-item></text:list>"));

        JsonArray differences = CliHarness.RunExpecting(ExitCode.Different, "roundtrip", source, "--via", "docx", "--json")
            .Json()["results"]![0]!["comparison"]!["differences"]!.AsArray();
        Assert.Equal("indent level 1 vs 3", Assert.Single(differences)!["detail"]!.GetValue<string>());
        CliHarness.RunExpecting(ExitCode.Ok, "roundtrip", source, "--via", "docx", "--allow-rounding");
    }

    [Theory]
    [InlineData("XLSX", 64.006, 63.75, true)]
    [InlineData("XLSX", 64.006, 63, false)]
    [InlineData("RTF", 100.045, 100, true)]
    [InlineData("DOCX", 100.045, 100, false)]
    public void A_Column_Width_Rounds_As_Its_Format_States_It(string format, double left, double right, bool equal)
    {
        static RichTextDocument Column(double width) => RichTextDocument.FromPlainText("A").WithTables(
            [new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0)])], columnWidths: [width])]);

        Assert.Equal(equal, DocumentComparison.Compare(Column(left), Column(right), RoundedTo(format)).Equal);
    }

    [Theory]
    // A reader fills its grid with zeros where the file gives no width.
    [InlineData(new[] { 50d }, new[] { 50d, 0, 0 }, true)]
    [InlineData(new double[0], new[] { 0d, 0, 0 }, true)]
    [InlineData(new[] { 50d }, new[] { 50d, 0, 20 }, false)]
    public void A_Width_Of_Zero_At_The_End_Of_A_Sheet_Is_None(double[] left, double[] right, bool equal)
    {
        static RichTextDocument Sheet(double[] widths) => RichTextDocument.FromPlainText("A\nB\nC").WithTables(
            [new DocumentTable(0, 3, [new TableRow([.. Enumerable.Range(0, 3).Select(column => new TableCell(column, 1, column))])], columnWidths: widths)]);

        var sheets = new ComparisonOptions { IgnoreEmpty = true };
        Assert.Equal(equal, DocumentComparison.Compare(Sheet(left), Sheet(right), sheets).Equal);
        Assert.False(DocumentComparison.Compare(Sheet(left), Sheet(right), new ComparisonOptions()).Equal);
    }

    [Fact]
    public void A_Border_May_Change_Width_By_Rounding_But_Not_Colour_Or_Style()
    {
        static RichTextDocument Bordered(TableBorder border) => RichTextDocument.FromPlainText("A").WithTables(
            [new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0, borders: CellBorders.All(border))])])]);

        RichTextDocument hairline = Bordered(new TableBorder(BColor.Black, 0.05, TableBorderStyle.Solid));
        var options = RoundedTo("DOCX");

        // An eighth of a point is the thinnest line a DOCX draws.
        Assert.True(DocumentComparison.Compare(
            hairline, Bordered(new TableBorder(BColor.Black, 0.125, TableBorderStyle.Solid)), options).Equal);
        Assert.False(DocumentComparison.Compare(
            hairline, Bordered(new TableBorder(BColor.White, 0.125, TableBorderStyle.Solid)), options).Equal);
        Assert.False(DocumentComparison.Compare(
            hairline, Bordered(new TableBorder(BColor.Black, 0.125, TableBorderStyle.Dashed)), options).Equal);
        Assert.False(DocumentComparison.Compare(
            hairline, Bordered(new TableBorder(BColor.Black, 0.125, TableBorderStyle.Solid)), new ComparisonOptions()).Equal);
    }

    [Fact]
    public void Roundtrip_Rounds_To_The_Units_Of_Each_Format_It_Goes_Through()
    {
        // 0.353 cm is 10.006 points, which a DOCX states as 10 and an ODT in full.
        string source = _cli.Path("spaced.fodt");
        File.WriteAllText(source, Fodt(
            Style("<style:paragraph-properties fo:margin-bottom=\"0.353cm\"/>"),
            "<text:p text:style-name=\"P\">text</text:p>"));

        JsonObject exact = CliHarness.RunExpecting(
            ExitCode.Different, "roundtrip", source, "--via", "docx", "--via", "odt", "--json").Json();
        Assert.False(exact["results"]![0]!["equal"]!.GetValue<bool>());
        Assert.True(exact["results"]![1]!["equal"]!.GetValue<bool>());

        CliHarness.RunExpecting(ExitCode.Ok, "roundtrip", source, "--via", "docx", "--via", "odt", "--allow-rounding");

        string docx = _cli.Path("spaced.docx");
        CliHarness.RunExpecting(ExitCode.Ok, "convert", source, "--out", docx, "--quiet");
        CliHarness.RunExpecting(ExitCode.Different, "compare", source, docx);
        CliHarness.RunExpecting(ExitCode.Ok, "compare", source, docx, "--allow-rounding");
    }

    [Fact]
    public void A_Page_May_Be_Drawn_One_Pixel_Smaller_Once_Its_Size_Was_Rounded()
    {
        // 20.814 cm is 590.003 points, just over 1180 pixels at 144 dpi, and the
        // DOCX's 11800 twips are exactly that many.
        string source = _cli.Path("page.fodt");
        File.WriteAllText(source, Fodt(
            Style() + "<style:page-layout style:name=\"L\"><style:page-layout-properties fo:page-width=\"20.814cm\" fo:page-height=\"10cm\" " +
            "fo:margin-top=\"2cm\" fo:margin-bottom=\"2cm\" fo:margin-left=\"2cm\" fo:margin-right=\"2cm\"/></style:page-layout>",
            "<text:p text:style-name=\"P\">text</text:p>",
            "<office:master-styles><style:master-page style:name=\"Standard\" style:page-layout-name=\"L\"/></office:master-styles>"));
        string[] roundtrip = ["roundtrip", source, "--via", "docx", "--render", "--dpi", "144", "--max-different-ratio", "0.2", "--json"];

        JsonNode page = CliHarness.RunExpecting(ExitCode.Different, roundtrip)
            .Json()["results"]![0]!["render"]!["pages"]![0]!;
        Assert.Equal(1181, page["left"]!["width"]!.GetValue<int>());
        Assert.Equal(1180, page["right"]!["width"]!.GetValue<int>());
        CliHarness.RunExpecting(ExitCode.Ok, [.. roundtrip, "--allow-rounding"]);
    }

    [Fact]
    public void An_Error_Is_The_Same_Under_The_Name_Each_Format_Has_For_It()
    {
        // ODS shows LibreOffice's own code for SQRT(-1), for which an XLSX has #VALUE!.
        string source = _cli.Path("errors.fods");
        const string error = "office:value-type=\"string\" office:string-value=\"\" calcext:value-type=\"error\"";
        File.WriteAllText(source, Fodt(
            "<style:style style:name=\"w\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"2cm\"/></style:style>",
            "<table:table table:name=\"Errors\"><table:table-column table:style-name=\"w\" table:number-columns-repeated=\"3\"/><table:table-row>" +
            "<table:table-cell office:value-type=\"string\"><text:p>root</text:p></table:table-cell>" +
            "<table:table-cell table:formula=\"of:=SQRT(-1)\" " + error + "><text:p>Err:502</text:p></table:table-cell>" +
            "<table:table-cell table:formula=\"of:=#N/A\" " + error + "><text:p>#NV</text:p></table:table-cell>" +
            "</table:table-row></table:table>")
            .Replace("office:text>", "office:spreadsheet>", StringComparison.Ordinal)
            .Replace("opendocument.text\"", "opendocument.spreadsheet\" " +
                "xmlns:calcext=\"urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0\"", StringComparison.Ordinal));
        string[] roundtrip = ["roundtrip", source, "--via", "xlsx", "--via", "ods", "--json"];

        foreach (string[] options in new string[][] { ["--allow-rounding"], ["--allow-rounding", "--ignore-empty"] })
        {
            JsonObject report = CliHarness.RunExpecting(ExitCode.Ok, [.. roundtrip, .. options]).Json();
            Assert.All(report["results"]!.AsArray(), result => Assert.True(result!["comparison"]!["plainTextEqual"]!.GetValue<bool>()));
        }

        JsonNode exact = CliHarness.RunExpecting(ExitCode.Different, roundtrip).Json()["results"]![0]!["comparison"]!;
        Assert.Equal(["text differs: \"Err:502\" vs \"#VALUE!\"", "text differs: \"#NV\" vs \"#N/A\""],
            exact["differences"]!.AsArray().Select(difference => difference!["detail"]!.GetValue<string>()).Where(detail => detail.StartsWith("text", StringComparison.Ordinal)));
    }

    [Fact]
    public void Another_Error_Or_None_Is_A_Difference()
    {
        static RichTextDocument Cell(CellValue value, string text, string? formula = "=A2") => RichTextDocument.FromPlainText(text).WithTables(
            [new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0, formula: formula, value: value)])])]);
        static bool Equal(RichTextDocument left, RichTextDocument right, ComparisonOptions? options = null)
        {
            DocumentComparison comparison = DocumentComparison.Compare(left, right, options ?? RoundedTo("XLSX"));
            Assert.True(!comparison.Equal || comparison.TextEqual);
            return comparison.Equal;
        }

        RichTextDocument error = Cell(CellValue.FromError(FormulaError.Value), "Err:502");
        Assert.True(Equal(error, Cell(CellValue.FromError(FormulaError.Value), "#VALUE!")));
        Assert.False(Equal(error, Cell(CellValue.FromError(FormulaError.Value), "#VALUE!"), new ComparisonOptions()));
        Assert.False(Equal(error, Cell(CellValue.FromError(FormulaError.NA), "#N/A")));
        Assert.False(Equal(error, Cell(CellValue.FromText("#VALUE!"), "#VALUE!")));
        Assert.False(Equal(error, Cell(CellValue.Empty, "")));

        // An error that was entered is a formula in an ODS, which only names it.
        RichTextDocument entered = Cell(CellValue.FromError(FormulaError.NA), "#N/A", null);
        Assert.True(Equal(entered, Cell(CellValue.FromError(FormulaError.NA), "#N/A", "=#N/A")));
        Assert.True(Equal(Cell(CellValue.FromError(FormulaError.NA), "#N/A", "=#N/A"), entered));
        Assert.False(Equal(entered, Cell(CellValue.FromError(FormulaError.NA), "#N/A", "=NA()")));
        Assert.False(Equal(entered, Cell(CellValue.FromError(FormulaError.NA), "#N/A", "=#N/A"), new ComparisonOptions()));
    }

    [Fact]
    public void Ignoring_Formulas_Still_Compares_Their_Results()
    {
        static RichTextDocument Cell(string text, string? formula) => RichTextDocument.FromPlainText(text).WithTables(
            [new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0, formula: formula)])])]);
        var options = new ComparisonOptions { IgnoreFormulas = true };

        Assert.True(DocumentComparison.Compare(Cell("50", "=SUM(A2:A5)"), Cell("50", null), options).Equal);
        Assert.False(DocumentComparison.Compare(Cell("50", "=SUM(A2:A5)"), Cell("51", null), options).Equal);
        Assert.False(DocumentComparison.Compare(Cell("50", "=SUM(A2:A5)"), Cell("50", null), new ComparisonOptions()).Equal);
    }

    [Fact]
    public void A_Sheet_Is_Compared_Over_The_Cells_That_Hold_Something()
    {
        static RichTextDocument Sheet(string text, double[] widths, params int[][] rows)
        {
            int next = 0;
            DocumentTable grid = Grid(ref next, rows);
            return RichTextDocument.FromPlainText(text).WithTables([new DocumentTable(0, grid.ParagraphCount, grid.Rows, columnWidths: widths)]);
        }

        // One reader fills the row and adds another, the other stops at the last value.
        RichTextDocument filled = Sheet("A\nB\n\n\n\n", [50, 50, 50], [0, 1, 2], [0, 1, 2]);
        RichTextDocument trimmed = Sheet("A\nB", [50, 50], [0, 1]);
        var options = new ComparisonOptions { IgnoreEmpty = true };

        DocumentComparison same = DocumentComparison.Compare(filled, trimmed, options);
        Assert.True(same.Equal, string.Join("\n", same.Differences));
        Assert.True(same.TextEqual);
        Assert.False(DocumentComparison.Compare(filled, trimmed, new ComparisonOptions()).Equal);

        // A text document fills the gaps of a table and ends with a paragraph.
        RichTextDocument text = RichTextDocument.FromParagraphs([.. filled.Paragraphs, RichTextParagraph.Plain("")]).WithTables(filled.Tables);
        Assert.True(DocumentComparison.Compare(trimmed, text, options).Equal);

        // A value is never outside the used part, and a used column keeps its width.
        Assert.Contains(DocumentComparison.Compare(Sheet("A\nB\nC", [50, 50, 50], [0, 1, 2]), trimmed, options).Differences,
            difference => difference.Detail == "grid dimensions differ: 1x3 vs 1x2");
        Assert.Equal("column width count 2 vs 1", Assert.Single(
            DocumentComparison.Compare(trimmed, Sheet("A\nB", [50], [0, 1]), options).Differences).Detail);
    }

    [Fact]
    public void A_Changed_Cell_Is_Reported_Once_And_Where_It_Stands()
    {
        // Two changed neighbours do not pair up as paragraphs, and used to come back
        // as two missing ones, two extra ones and the cells.
        foreach (ComparisonOptions options in new[] { new ComparisonOptions { IgnoreEmpty = true }, Content })
        {
            DocumentComparison changed = DocumentComparison.Compare(
                Table("#DIV/0!\n$1.50\nsame", [0, 1, 2]), Table("zero\n1.5\nsame", [0, 1, 2]), options);
            Assert.Equal(["A1", "B1"], changed.Differences.Select(difference => difference.CellCoordinate));
            Assert.All(changed.Differences, difference => Assert.Equal("table.cell-value", difference.Kind));
            Assert.False(changed.TextEqual);
        }

        // Text beside the tables still speaks for itself.
        RichTextDocument Loose(params string[] after) => RichTextDocument.FromPlainText(string.Join('\n', ["A", .. after]))
            .WithTables([new DocumentTable(0, 1, [new TableRow([new TableCell(0, 1, 0)])])]);
        Assert.Equal("missing", Assert.Single(DocumentComparison.Compare(Loose("note"), Loose(), Content).Differences).Kind);
        Assert.Equal("extra", Assert.Single(DocumentComparison.Compare(Loose(), Loose("note"), Content).Differences).Kind);
    }

    [Fact]
    public void An_Empty_Sheet_Is_Left_Out_And_The_Others_Still_Meet()
    {
        // A workbook's empty second sheet has no place in a text document. The third
        // has to be compared with what is the second table there.
        int next = 0;
        DocumentTable first = Grid(ref next, [[0]]);
        DocumentTable blank = new(next, 0, []);
        RichTextDocument book = RichTextDocument.FromPlainText("A\nB").WithTables([first, blank, Grid(ref next, [[0]])]);
        RichTextDocument Text(string second)
        {
            int at = 0;
            DocumentTable one = Grid(ref at, [[0]]);
            return RichTextDocument.FromPlainText("A\n" + second).WithTables([one, Grid(ref at, [[0]])]);
        }

        var options = new ComparisonOptions { IgnoreEmpty = true };
        DocumentComparison same = DocumentComparison.Compare(book, Text("B"), options);
        Assert.True(same.Equal, string.Join("\n", same.Differences));
        DocumentDifference changed = Assert.Single(DocumentComparison.Compare(book, Text("C"), options).Differences);
        Assert.Equal((2, "A1"), (changed.TableIndex, changed.CellCoordinate));
        Assert.Contains(DocumentComparison.Compare(book, Text("B"), new ComparisonOptions()).Differences,
            difference => difference.Detail == "table count differs: 3 vs 2");
    }

    [Fact]
    public void An_Empty_Cell_With_A_Fill_Holds_Something()
    {
        static RichTextDocument Row(params TableCell[] cells) => RichTextDocument.FromPlainText(
            string.Join('\n', Enumerable.Repeat(string.Empty, cells.Length))).WithTables([new DocumentTable(0, cells.Length, [new TableRow(cells)])]);
        var options = new ComparisonOptions { IgnoreEmpty = true };
        TableCell empty = new(0, 1, 0);

        Assert.True(DocumentComparison.Compare(Row(empty, new TableCell(1, 1, 1)), Row(empty), options).Equal);
        Assert.Contains(DocumentComparison.Compare(Row(empty, new TableCell(1, 1, 1, shading: BColor.Black)), Row(empty), options).Differences,
            difference => difference.Kind == "table.grid-mismatch");
    }

    [Fact]
    public void Compare_Takes_The_Option_For_Sheets()
    {
        string left = _cli.Path("left.csv"), right = _cli.Path("right.csv");
        File.WriteAllText(left, "a,b\r\n");
        File.WriteAllText(right, "a,b,\r\n,,\r\n");

        CliHarness.RunExpecting(ExitCode.Different, "compare", left, right);
        CliHarness.RunExpecting(ExitCode.Ok, "compare", left, right, "--ignore-empty");
    }

    [Fact]
    public void Content_Leaves_Out_The_Sheets_And_Separators_A_Spreadsheet_Adds()
    {
        // "intro", an empty separator and a table, as against the same text with
        // the loose paragraph in a table of its own before it.
        int next = 2;
        RichTextDocument left = RichTextDocument.FromPlainText("intro\n\nA\nB").WithTables([Grid(ref next, [[0, 1]])]);
        next = 0;
        DocumentTable loose = Grid(ref next, [[0]]);
        RichTextDocument right = RichTextDocument.FromPlainText("intro\nA\nB").WithTables([loose, Grid(ref next, [[0, 1]])]);

        DocumentComparison content = DocumentComparison.Compare(left, right, Content);
        Assert.True(content.Equal, string.Join("\n", content.Differences));
        Assert.True(content.TextEqual);
        Assert.False(DocumentComparison.Compare(left, right, new ComparisonOptions()).Equal);
    }

    [Fact]
    public void Content_Names_The_Cell_Whose_Text_Changed()
    {
        // A decimal comma read as a thousands separator, in a table that is not
        // the first of its document any more.
        int next = 0;
        RichTextDocument left = RichTextDocument.FromPlainText("intro\nsize\n2,345").WithTables(
            [new DocumentTable(1, 2, [new TableRow([new TableCell(1, 1, 0), new TableCell(2, 1, 1)])])]);
        DocumentTable loose = Grid(ref next, [[0]]);
        RichTextDocument right = RichTextDocument.FromPlainText("intro\nsize\n2345").WithTables([loose, Grid(ref next, [[0, 1]])]);

        DocumentComparison content = DocumentComparison.Compare(left, right, Content);
        DocumentDifference cell = Assert.Single(content.Differences);
        Assert.Equal("table.cell-value", cell.Kind);
        Assert.Equal(0, cell.TableIndex);
        Assert.Equal("B1", cell.CellCoordinate);
        Assert.Contains("\"2,345\" vs \"2345\"", cell.Detail);
        Assert.False(content.TextEqual);
    }

    [Fact]
    public void Content_Reports_Text_That_Moved_To_Another_Cell()
    {
        DocumentComparison moved = DocumentComparison.Compare(
            Table("A\nB\nC", [0, 1], [0]), Table("A\nB\nC", [0, 1], [1]), Content);

        Assert.Equal(["A2", "B2"], moved.Differences.Select(difference => difference.CellCoordinate));
        Assert.True(moved.TextEqual);
    }

    [Fact]
    public void Content_Reports_A_Table_That_Lost_Its_Grid_Or_Joined_Another()
    {
        RichTextDocument flat = RichTextDocument.FromPlainText("A\nB");
        DocumentDifference lost = Assert.Single(
            DocumentComparison.Compare(Table("A\nB", [0, 1]), flat, Content).Differences);
        Assert.Equal("table.grid-mismatch", lost.Kind);
        Assert.Contains("only in the left document", lost.Detail);

        int next = 0;
        DocumentTable first = Grid(ref next, [[0, 1]]);
        RichTextDocument two = RichTextDocument.FromPlainText("A\nB\nC\nD").WithTables([first, Grid(ref next, [[0, 1]])]);
        DocumentDifference joined = Assert.Single(
            DocumentComparison.Compare(two, Table("A\nB\nC\nD", [0, 1], [0, 1]), Content).Differences);
        Assert.Equal(1, joined.TableIndex);
        Assert.Contains("joined with an earlier one", joined.Detail);
    }

    [Fact]
    public void Content_Reports_A_Merge_That_Was_Lost()
    {
        RichTextDocument Merged(int span) => RichTextDocument.FromPlainText("A\nB").WithTables(
            [new DocumentTable(0, 2, [new TableRow([new TableCell(0, 1, 0, columnSpan: span)]),
                new TableRow([new TableCell(1, 1, 0)])])]);

        DocumentDifference difference = Assert.Single(DocumentComparison.Compare(Merged(2), Merged(1), Content).Differences);
        Assert.Equal("table.cell-span-mismatch", difference.Kind);
        Assert.Equal("column span 2 vs 1", difference.Detail);
    }

    [Fact]
    public void Roundtrip_Of_A_Text_Document_Into_A_Spreadsheet_Compares_Its_Content()
    {
        string source = _cli.Path("report.fodt");
        const string cell = "<table:table-cell><text:p>";
        File.WriteAllText(source, Fodt(string.Empty,
            "<text:p>Before the table</text:p><text:p/>" +
            "<table:table table:name=\"T\"><table:table-column table:number-columns-repeated=\"2\"/>" +
            "<table:table-row>" + cell + "Name</text:p></table:table-cell>" + cell + "Value</text:p></table:table-cell></table:table-row>" +
            "<table:table-row>" + cell + "first</text:p></table:table-cell>" + cell + "one</text:p></table:table-cell></table:table-row>" +
            "</table:table><text:p/><text:p>After the table</text:p>"));

        foreach (string sheet in new[] { "xlsx", "ods" })
        {
            CliHarness.RunExpecting(ExitCode.Different, "roundtrip", source, "--via", sheet);
            CliHarness.RunExpecting(ExitCode.Ok, "roundtrip", source, "--via", sheet, "--content-only");
        }
    }

    [Theory]
    [InlineData("RTF", 9, "A", true)] // RTF states the minute of a tracked change.
    [InlineData("RTF", 60, "A", false)]
    [InlineData("RTF", 9, "?", false)]
    [InlineData("DOCX", 9, "A", false)]
    public void A_Revision_Time_Rounds_To_The_Minute_In_Rtf(string format, int seconds, string author, bool equal)
    {
        var minute = new DateTimeOffset(2026, 3, 1, 10, 15, 0, TimeSpan.Zero);
        static RichTextDocument Document(string author, DateTimeOffset date) => RichTextDocument.FromParagraphs(
            [RichTextParagraph.Create("text", InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Insertion, author, date) })]);

        Assert.Equal(equal, DocumentComparison.Compare(
            Document("A", minute.AddSeconds(seconds)), Document(author, minute), RoundedTo(format)).Equal);
    }

    [Fact]
    public void A_Lost_Move_Or_Date_Is_Named()
    {
        static RichTextDocument Document(TextRevision revision) => RichTextDocument.FromParagraphs(
            [RichTextParagraph.Create("text", InlineStyle.Default with { Revision = revision })]);
        var date = new DateTimeOffset(2026, 3, 1, 10, 15, 0, TimeSpan.Zero);

        // Kind and author alone would read "deletion by "A" vs deletion by "A"".
        Assert.Contains("moved deletion by \"A\" vs deletion by \"A\"", Assert.Single(DocumentComparison.Compare(
            Document(new TextRevision(RevisionKind.Deletion, "A", null, true)),
            Document(new TextRevision(RevisionKind.Deletion, "A", null)), new ComparisonOptions()).Differences).Detail);
        Assert.Contains("insertion by \"A\" on 2026-03-01 10:15:00 +00:00 vs insertion by \"A\"", Assert.Single(DocumentComparison.Compare(
            Document(new TextRevision(RevisionKind.Insertion, "A", date)),
            Document(new TextRevision(RevisionKind.Insertion, "A", null)), new ComparisonOptions()).Differences).Detail);
    }

    [Fact]
    public void Content_Reports_Text_That_Was_Not_Shown_And_Now_Is()
    {
        static RichTextDocument Document(InlineStyle style) =>
            RichTextDocument.FromParagraphs([RichTextParagraph.Create("the secret price", style)]);
        var deletion = new TextRevision(RevisionKind.Deletion, "A", null);

        DocumentDifference deleted = Assert.Single(DocumentComparison.Compare(
            Document(InlineStyle.Default with { Revision = deletion }), Document(InlineStyle.Default), Content).Differences);
        Assert.Contains("text deleted vs shown", deleted.Detail);
        DocumentDifference hidden = Assert.Single(DocumentComparison.Compare(
            Document(InlineStyle.Default with { Hidden = true }), Document(InlineStyle.Default), Content).Differences);
        Assert.Contains("text hidden vs shown", hidden.Detail);

        // An insertion is shown, so losing the mark loses no content.
        Assert.True(DocumentComparison.Compare(
            Document(InlineStyle.Default with { Revision = new TextRevision(RevisionKind.Insertion, "A", null) }),
            Document(InlineStyle.Default), Content).Equal);
        // And ignoring formatting alone still ignores it.
        Assert.True(DocumentComparison.Compare(
            Document(InlineStyle.Default with { Hidden = true }), Document(InlineStyle.Default),
            new ComparisonOptions { IgnoreInlineStyle = true }).Equal);
    }

    [Fact]
    public void Content_Reports_A_Picture_The_Other_Side_Does_Not_Hold()
    {
        string source = _cli.Path("picture.html");
        File.WriteAllText(source, "<p>a<img src=\"data:image/png;base64," +
            "iVBORw0KGgoAAAANSUhEUgAAAAQAAAACCAIAAADwyuo0AAAAEElEQVQI12P8z4AATEhsBgAZNQED0EYliAAAAABJRU5ErkJggg==\"></p>");
        string plain = _cli.Path("plain.html");
        File.WriteAllText(plain, "<p>a&#xFFFC;</p>");

        JsonObject json = CliHarness.RunExpecting(
            ExitCode.Different, "compare", source, plain, "--content-only", "--json").Json();
        JsonNode difference = Assert.Single(json["document"]!["differences"]!.AsArray())!;
        Assert.Contains("image present only on the left", difference["detail"]!.GetValue<string>());
    }

    /// <summary>The paragraph style P. It names a font, so that a comparison of what is stated finds nothing about fonts.</summary>
    private static string Style(string paragraphProperties = "") =>
        "<style:style style:name=\"P\" style:family=\"paragraph\">" + paragraphProperties +
        "<style:text-properties fo:font-family=\"Arial\" fo:font-size=\"12pt\"/></style:style>";

    private static string Fodt(string styles, string body, string masters = "") =>
        "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
        "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" " +
        "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" " +
        "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" " +
        "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" " +
        "office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.text\">" +
        "<office:automatic-styles>" + styles + "</office:automatic-styles>" + masters +
        "<office:body><office:text>" + body + "</office:text></office:body></office:document>";
}
