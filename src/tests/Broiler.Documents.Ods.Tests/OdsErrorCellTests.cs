using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

/// <summary>
/// ODF has no type for the error a formula comes to. Each program states something
/// else there, and which error it is says only the text the cell shows.
/// </summary>
public sealed class OdsErrorCellTests
{
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    /// <summary>How LibreOffice states an error: as an empty text, marked in an attribute of its own.</summary>
    private const string Marked = "office:value-type=\"string\" office:string-value=\"\" calcext:value-type=\"error\"";

    private readonly OdsDocumentCodec _codec = new();

    [Theory]
    [InlineData("#DIV/0!", FormulaError.Div0)]
    [InlineData("#VALUE!", FormulaError.Value)]
    [InlineData("#REF!", FormulaError.Ref)]
    [InlineData("#NAME?", FormulaError.Name)]
    [InlineData("#NUM!", FormulaError.Num)]
    [InlineData("#N/A", FormulaError.NA)]
    [InlineData("#NULL!", FormulaError.None)] // The model has no name for it.
    // What LibreOffice writes into an XLSX for its own codes.
    [InlineData("Err:502", FormulaError.Value)]
    [InlineData("Err:504", FormulaError.Value)]
    [InlineData("Err:508", FormulaError.Value)]
    [InlineData("Err:511", FormulaError.Value)]
    [InlineData("Err:522", FormulaError.Value)]
    [InlineData("Err:503", FormulaError.Num)]
    [InlineData("Err:520", FormulaError.NA)]
    [InlineData("Err:523", FormulaError.NA)]
    // The same in the language the program runs in.
    [InlineData("#NV", FormulaError.NA)]
    [InlineData("#WERT!", FormulaError.Value)]
    [InlineData("#BEZUG!", FormulaError.Ref)]
    [InlineData("#ZAHL!", FormulaError.Num)]
    [InlineData("#REF !", FormulaError.Ref)]
    [InlineData("#NOM\u00A0?", FormulaError.Name)]
    [InlineData("#¿NOMBRE?", FormulaError.Name)]
    [InlineData("#¡VALOR!", FormulaError.Value)]
    [InlineData("#DZIEL/0!", FormulaError.Div0)]
    [InlineData("#ЧИСЛО!", FormulaError.Num)]
    [InlineData("Chyba:502", FormulaError.Value)]
    [InlineData("Err :504", FormulaError.Value)]
    [InlineData("錯誤：523", FormulaError.NA)]
    [InlineData("దోషం502", FormulaError.Value)]
    [InlineData("?", FormulaError.NA)] // An error all the same.
    public void An_Error_Is_The_One_The_Cell_Shows(string shown, FormulaError error)
    {
        SpreadsheetCell cell = ReadCell($"table:formula=\"of:=[.B1]/[.B2]\" {Marked}", shown);

        Assert.Equal(CellValue.FromError(error), cell.Value);
        Assert.Equal(shown, cell.CachedText);
        Assert.Equal("=B1/B2", cell.Formula);
        Assert.Equal(TextAlignment.Right, cell.Alignment); // As LibreOffice draws it.
    }

    [Theory]
    [InlineData("office:value-type=\"float\" office:value=\"0\"", "Err:502", FormulaError.Value)] // OpenOffice, LibreOffice 4.1
    [InlineData("office:value-type=\"float\" office:value=\"0\"", "#VALORE!", FormulaError.Value)]
    [InlineData("office:value-type=\"percentage\" office:value=\"0\"", "#DIV/0!", FormulaError.Div0)]
    [InlineData("office:value-type=\"date\" office:date-value=\"1899-12-30\"", "#N/A", FormulaError.NA)]
    [InlineData("office:value-type=\"boolean\" office:boolean-value=\"false\"", "#NAME?", FormulaError.Name)]
    [InlineData("office:value-type=\"string\" office:string-value=\"\" calcext:value-type=\"string\"", "#N/A", FormulaError.NA)]
    [InlineData("office:value-type=\"string\" office:string-value=\"1\" calcext:value-type=\"string\"", "Err:502", FormulaError.Value)]
    public void An_Error_Comes_Before_The_Value_That_Is_Stated_In_Its_Place(string stated, string shown, FormulaError error)
    {
        SpreadsheetCell cell = ReadCell(stated, shown);

        Assert.Equal(CellValue.FromError(error), cell.Value);
        Assert.Equal(shown, cell.CachedText);
    }

    [Theory]
    [InlineData("office:value-type=\"string\"", "#N/A")]
    [InlineData("office:value-type=\"string\" office:string-value=\"Err:502\" calcext:value-type=\"string\"", "Err:502")]
    [InlineData("office:value-type=\"string\" office:string-value=\"NEW\"", "#NEW!")] // By the format "#"@"!".
    public void A_Text_That_Looks_Like_An_Error_Stays_One(string stated, string shown)
    {
        SpreadsheetCell cell = ReadCell(stated, shown);

        Assert.True(cell.Value.IsText);
        Assert.Equal(shown, cell.CachedText);
    }

    [Theory]
    [InlineData("0", "0.000")]
    [InlineData("0", "#0!")]
    [InlineData("0", "No. 502")]
    [InlineData("0", "Err:000")]
    [InlineData("150", "#HIGH!")] // By the number format [>100]"#HIGH!".
    public void A_Number_Stays_One_However_It_Is_Shown(string number, string shown) =>
        Assert.True(ReadCell($"office:value-type=\"float\" office:value=\"{number}\"", shown).Value.IsNumber);

    [Fact]
    public void An_Error_That_Is_Not_Shown_Is_Not_Made_Up() =>
        Assert.Equal(CellValue.FromText(string.Empty), ReadCell("table:formula=\"of:=[.B1]\" " + Marked, string.Empty).Value);

    [Theory]
    [InlineData("Chyba:502", FormulaError.Value, "#VALUE!")]
    [InlineData("17976931348623200000", FormulaError.Num, "#NUM!")] // What an ODT shows beside an error.
    public void An_Error_Is_Written_As_It_Was_Shown_And_By_Its_Name(string shown, FormulaError error, string name)
    {
        (SpreadsheetCell after, XElement written) = Save(
            new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromError(error), "=SQRT(B1)", cachedText: shown) { Alignment = TextAlignment.Right });

        Assert.Equal((shown, "=SQRT(B1)", TextAlignment.Right), (after.CachedText, after.Formula, after.Alignment));
        Assert.Equal(CellValue.FromError(error), after.Value);
        Assert.Equal(name, (string?)written.Attributes().Single(attribute => attribute.Name.LocalName == "string-value"));
    }

    [Theory]
    [InlineData(FormulaError.NA, "#N/A", "of:=#N/A")]
    [InlineData(FormulaError.Ref, "#REF!", "of:=#REF!")]
    [InlineData(FormulaError.None, "#NULL!", "of:=#NULL!")]
    [InlineData(FormulaError.Cycle, "#CYCLE!", "of:=#VALUE!")] // No error of ODF's.
    public void An_Error_That_Was_Entered_Is_A_Formula_In_The_File_Only(FormulaError error, string shown, string formula)
    {
        // Without one, LibreOffice takes it for a text, which no formula calls an error.
        (SpreadsheetCell after, XElement written) = Save(
            new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromError(error), cachedText: shown) { Alignment = TextAlignment.Left });

        Assert.Equal(formula, (string?)written.Attribute(Table + "formula"));
        Assert.Equal(shown, (string?)written.Element(Text + "p"));
        Assert.Null(after.Formula);
        Assert.Equal(CellValue.FromError(error), after.Value);
        Assert.Equal(TextAlignment.Left, after.Alignment);
    }

    private SpreadsheetCell ReadCell(string attributes, string shown)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
        {
            writer.Write("""
                <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                    xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                    xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                    xmlns:calcext="urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0">
                  <office:body><office:spreadsheet><table:table table:name="Errors"><table:table-row>
                """ + $"<table:table-cell {attributes}>" + new XElement(Text + "p", shown).ToString(SaveOptions.DisableFormatting) +
                "</table:table-cell></table:table-row></table:table></office:spreadsheet></office:body></office:document-content>");
        }

        return ReadCell(stream);
    }

    private SpreadsheetCell ReadCell(Stream stream)
    {
        stream.Position = 0;
        OdsReadResult result = Assert.IsType<OdsReadResult>(_codec.Read(stream));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        return result.Workbook.Sheets[0].Rows[0].Cells[0];
    }

    private (SpreadsheetCell Cell, XElement Written) Save(SpreadsheetCell cell)
    {
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("Errors", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(workbook.ToRichTextDocument(), stream).Status);

        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        using Stream content = zip.GetEntry("content.xml")!.Open();
        return (ReadCell(stream), XDocument.Load(content).Descendants(Table + "table-cell").First());
    }
}
