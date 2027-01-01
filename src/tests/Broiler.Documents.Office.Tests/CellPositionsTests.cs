using System.IO.Compression;
using System.Text.Json;
using Broiler.Documents.Corpus;
using Broiler.Documents.Office;

namespace Broiler.Documents.Office.Tests;

/// <summary>
/// Where the cells of a re-saved workbook stand, held against the original file's own
/// XML: what a reader moves, it moves in both files it reads.
/// </summary>
public sealed class CellPositionsTests : IDisposable
{
    private const string Transitional = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Strict = "http://purl.oclc.org/ooxml/spreadsheetml/main";

    private readonly string _directory = Directory.CreateTempSubdirectory("cell-positions").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_Value_Where_The_Original_Has_None_Is_Found()
    {
        string original = Xlsx("original.xlsx", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row><row r=\"5\"><c r=\"AB5\"><v>5</v></c></row>");

        Assert.Equal("AB3 of \"Data\"", CellPositions.FirstMoved(original,
            Xlsx("closed.xlsx", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row><row r=\"3\"><c r=\"AB3\"><v>5</v></c></row>")));
        Assert.Equal("A2 of \"Data\"", CellPositions.FirstMoved(original, Ods("closed.ods", Row(Cell("1")) + Row(Cell("5")))));
    }

    [Fact]
    public void What_Stands_In_Its_Place_Or_Is_Missing_Is_Left_To_The_Other_Comparisons()
    {
        string original = Xlsx("original.xlsx", "<row r=\"2\"><c r=\"B2\"><v>1</v></c></row><row r=\"4\"><c r=\"A4\"><f>B2</f></c></row>");

        Assert.Null(CellPositions.FirstMoved(original, original));
        Assert.Null(CellPositions.FirstMoved(original, Ods("whole.ods", Row("") + Row("<table:table-cell/>" + Cell("1")) + Row("") + Row(Cell("1")))));
        Assert.Null(CellPositions.FirstMoved(original, Ods("less.ods", Row("") + Row("<table:table-cell/>" + Cell("1")))));
    }

    [Fact]
    public void A_Repeat_Stands_For_All_Its_Cells()
    {
        string original = Ods("original.ods",
            "<table:table-header-rows>" + Row(Cell("title")) + "</table:table-header-rows>" +
            "<table:table-row-group>" + Row("<table:table-cell/>", " table:number-rows-repeated=\"1000\"") + "</table:table-row-group>" +
            Row("<table:covered-table-cell/>" + Cell("x", " table:number-columns-repeated=\"3\""), " table:number-rows-repeated=\"2\""));

        string Saved(string cell) => Xlsx("saved.xlsx", $"<row><c r=\"{cell}\"><v>1</v></c></row>".Replace("<row>", "<row r=\"" + cell[1..] + "\">"));
        Assert.All(["A1", "B1002", "D1002", "D1003"], cell => Assert.Null(CellPositions.FirstMoved(original, Saved(cell))));
        Assert.All(["A2", "A1002", "E1002", "B1001", "B1004"], cell => Assert.Equal(cell + " of \"Data\"", CellPositions.FirstMoved(original, Saved(cell))));
    }

    [Fact]
    public void Only_A_Cell_With_Something_In_It_Counts()
    {
        string original = Xlsx("original.xlsx", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>");

        Assert.Null(CellPositions.FirstMoved(original, Xlsx("blank.xlsx",
            "<row r=\"2\"><c r=\"A2\" s=\"1\"/><c r=\"B2\" t=\"s\"><v>0</v></c><c r=\"C2\" t=\"inlineStr\"><is><t/></is></c></row>", strings: "<si><t/></si><si><t>text</t></si>")));
        Assert.Null(CellPositions.FirstMoved(original, Ods("blank.ods",
            Row("") + Row("<table:table-cell office:value-type=\"string\"><office:annotation><text:p>a note</text:p></office:annotation><text:p/></table:table-cell>"))));
        Assert.Equal("B2 of \"Data\"", CellPositions.FirstMoved(original, Xlsx("text.xlsx",
            "<row r=\"2\"><c r=\"B2\" t=\"s\"><v>1</v></c></row>", strings: "<si><t/></si><si><t>text</t></si>")));
        // A truth value without the value, as the second cell of an array formula has it.
        Assert.Equal("A2 of \"Data\"", CellPositions.FirstMoved(original, Ods("truth.ods", Row("") + Row("<table:table-cell office:value-type=\"boolean\"/>"))));
    }

    [Theory]
    [InlineData(Transitional)]
    [InlineData(Strict)]
    public void An_XLSX_May_Leave_Its_References_Out(string main)
    {
        string original = Xlsx("original.xlsx", "<row><c/><c><v>1</v></c></row><row r=\"4\"><c r=\"C4\"><v>2</v></c><c><v>3</v></c></row><row><c><v>4</v></c></row>", main);

        Assert.Null(CellPositions.FirstMoved(original, Xlsx("same.xlsx",
            "<row r=\"1\"><c r=\"B1\"><v>1</v></c></row><row r=\"4\"><c r=\"C4\"><v>2</v></c><c r=\"D4\"><v>3</v></c></row><row r=\"5\"><c r=\"A5\"><v>4</v></c></row>")));
        Assert.Equal("A4 of \"Data\"", CellPositions.FirstMoved(original, Xlsx("moved.xlsx", "<row r=\"4\"><c r=\"A4\"><v>4</v></c></row>")));
    }

    [Fact]
    public void Sheets_Are_Matched_By_Name_Where_Their_Number_Differs()
    {
        string table = "</table:table><table:table table:name=\"Second\">";
        string original = Ods("original.ods", Row(Cell("1")) + table + Row("") + Row(Cell("2")));

        Assert.Null(CellPositions.FirstMoved(original, Ods("second.ods", Row("") + Row(Cell("2")), "Second")));
        Assert.Equal("A1 of \"Second\"", CellPositions.FirstMoved(original, Ods("moved.ods", Row(Cell("2")), "Second")));
        Assert.Null(CellPositions.FirstMoved(original, Ods("other.ods", Row(Cell("2")), "Another")));
    }

    [Fact]
    public void A_Sheet_Of_Which_Nothing_Is_Left_Is_Found()
    {
        string table = "</table:table><table:table table:name=\"Second\">";
        string original = Ods("original.ods", Row("") + table + Row(Cell("1")) + Row(Cell("2")));

        Assert.Null(CellPositions.FirstEmptied(original, original));
        Assert.Null(CellPositions.FirstEmptied(original, Ods("less.ods", Row("") + table + Row(Cell("1")))));
        Assert.Equal("\"Second\"", CellPositions.FirstEmptied(original, Ods("empty.ods", Row("") + table + Row(""))));
        Assert.Equal("\"Second\"", CellPositions.FirstEmptied(original, Ods("gone.ods", Row(""))));
        // A space is nothing to miss, and something to stand elsewhere.
        string space = Ods("space.ods", Row("<table:table-cell office:value-type=\"string\"><text:p><text:s/></text:p></table:table-cell>"));
        Assert.Null(CellPositions.FirstEmptied(space, Ods("nothing.ods", Row(""))));
        Assert.Null(CellPositions.FirstMoved(space, Ods("same.ods", Row(Cell(" ")))));
        // A reader that knows no Strict names finds no sheet, and its writer makes one.
        Assert.Equal("\"Data\"", CellPositions.FirstEmptied(
            Xlsx("strict.xlsx", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", Strict), Ods("nothing.ods", Row(""), "Sheet1")));
    }

    [Theory]
    [InlineData("not a package")]
    [InlineData("PK damaged")]
    [InlineData("<!DOCTYPE a [<!ENTITY b SYSTEM \"file:///etc/hostname\">]><a>&b;</a>")]
    public void A_File_It_Cannot_Read_Says_Nothing(string content)
    {
        string original = Path.Combine(_directory, "damaged.ods");
        File.WriteAllText(original, content);

        string saved = Xlsx("saved.xlsx", "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>");
        Assert.Null(CellPositions.FirstMoved(original, saved));
        Assert.Null(CellPositions.FirstEmptied(saved, original));
    }

    [Theory]
    [InlineData(3, "[]", "model-equal")]
    [InlineData(2, "[]", "moved-cells")]
    [InlineData(2, "[{\"severity\":\"warning\",\"code\":\"xlsx.limit.blank-rows\",\"message\":\"\"}]", "model-equal")] // The reader said so.
    [InlineData(0, "[]", "lost-cells")]
    [InlineData(0, "[{\"severity\":\"warning\",\"code\":\"xlsx.limit.blank-rows\",\"message\":\"\"}]", "lost-cells")]
    public void A_Re_Save_Fails_For_Cells_Both_Readings_Agree_On(int row, string diagnostics, string category)
    {
        string source = Xlsx("source.xlsx", "<row r=\"3\"><c r=\"A3\"><v>1</v></c></row>");
        string saved = Ods("saved.ods", row == 0 ? Row("") : string.Concat(Enumerable.Repeat(Row(""), row - 1)) + Row(Cell("1")));
        string json = "{\"sourceFormat\":\"XLSX\",\"sourceDiagnostics\":" + diagnostics + ",\"results\":[{\"format\":\"ODS\",\"equal\":true," +
            "\"writeStatus\":\"success\",\"readStatus\":\"success\",\"keptAt\":" + JsonSerializer.Serialize(saved) +
            ",\"comparison\":{\"equal\":true,\"plainTextEqual\":true,\"differenceCount\":0,\"differences\":[]}}]}";

        ReSaveReading reading = ReSaveConformance.EvaluateRoundtrip(new ExtrasSample("source.xlsx", ".xlsx", "xlsx", source, null), "XLSX", null,
            new ToolRun(["roundtrip"], 0, json, "", TimeSpan.Zero), render: false, target: "ODS");

        Assert.Equal(category, reading.Category);
        Assert.Equal(category == "model-equal" ? CheckOutcome.Passed : CheckOutcome.Failed, reading.Check.Outcome);
        Assert.Equal(category switch
        {
            "moved-cells" => ["cells: something stands where the original file has nothing"],
            "lost-cells" => ["cells: nothing is left of a sheet"],
            _ => [],
        }, ReSaveConformance.CommonDifferences([reading]).Select(difference => difference.Text));
    }

    private static string Row(string cells, string attributes = "") => $"<table:table-row{attributes}>{cells}</table:table-row>";

    private static string Cell(string text, string attributes = "") =>
        $"<table:table-cell office:value-type=\"string\"{attributes}><text:p>{text}</text:p></table:table-cell>";

    private string Ods(string name, string rows, string sheet = "Data") => Package(name, ("content.xml",
        "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
        "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">" +
        $"<office:body><office:spreadsheet><table:table table:name=\"{sheet}\">{rows}</table:table></office:spreadsheet></office:body></office:document-content>"));

    private string Xlsx(string name, string rows, string main = Transitional, string strings = "")
    {
        const string packages = "http://schemas.openxmlformats.org/package/2006/relationships";
        string office = main == Strict ? "http://purl.oclc.org/ooxml/officeDocument/relationships" : "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        return Package(name,
            ("_rels/.rels", $"<Relationships xmlns=\"{packages}\"><Relationship Id=\"r1\" Type=\"{office}/officeDocument\" Target=\"/xl/workbook.xml\"/></Relationships>"),
            ("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{office}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{packages}\"><Relationship Id=\"r1\" Type=\"{office}/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                $"<Relationship Id=\"r2\" Type=\"{office}/sharedStrings\" Target=\"../xl/sharedStrings.xml\"/></Relationships>"),
            ("xl/sharedStrings.xml", $"<sst xmlns=\"{main}\">{strings}</sst>"),
            ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{main}\"><sheetData>{rows}</sheetData></worksheet>"));
    }

    private string Package(string name, params (string Name, string Content)[] parts)
    {
        string path = Path.Combine(_directory, name);
        File.Delete(path);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string part, string content) in parts)
        {
            using var writer = new StreamWriter(zip.CreateEntry(part).Open());
            writer.Write(content);
        }

        return path;
    }
}
