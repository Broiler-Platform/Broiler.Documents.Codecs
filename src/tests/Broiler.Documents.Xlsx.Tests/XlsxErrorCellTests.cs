using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>XLSX has a fixed set of names for errors, which an ODS and the model go beyond.</summary>
public sealed class XlsxErrorCellTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private readonly XlsxDocumentCodec _codec = new();

    [Theory]
    [InlineData("#DIV/0!", "#DIV/0!")]
    [InlineData("#N/A", "#N/A")]
    [InlineData("#NULL!", "#NULL!")] // The model has no name for it.
    [InlineData("#GETTING_DATA", "#N/A")]
    [InlineData("#ERROR!", "#N/A")] // As Google Sheets writes it, and LibreOffice reads it.
    public void An_Error_Is_Saved_Under_A_Name_Of_The_Format(string name, string saved)
    {
        foreach (string formula in new[] { "", "<f>1/0</f>" })
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach ((string part, string xml) in new[]
                {
                    ("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"),
                    ("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>"),
                    ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"e\">{formula}<v>{name}</v></c></row></sheetData></worksheet>"),
                })
                {
                    using var writer = new StreamWriter(zip.CreateEntry(part).Open());
                    writer.Write(xml);
                }
            }

            stream.Position = 0;
            XlsxReadResult result = Assert.IsType<XlsxReadResult>(_codec.Read(stream));
            SpreadsheetCell cell = result.Workbook.Sheets[0][0, 0]!;
            Assert.True(cell.Value.IsError);
            Assert.Equal(name, cell.CachedText);
            Assert.Equal(("e", saved), Save(result.Document));
        }
    }

    [Theory]
    [InlineData(FormulaError.Value, "Err:502", "#VALUE!")]
    [InlineData(FormulaError.NA, "#NV", "#N/A")]
    [InlineData(FormulaError.Cycle, "#CYCLE!", "#VALUE!")]
    [InlineData(FormulaError.Syntax, "#SYNTAX!", "#VALUE!")]
    public void An_Error_Without_A_Name_In_The_Format_Gets_The_Nearest(FormulaError error, string shown, string saved)
    {
        foreach (string? formula in new[] { null, "=A2" })
        {
            var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromError(error), formula, cachedText: shown);
            var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("S", [new SpreadsheetRow(0, [cell])])]);
            Assert.Equal(("e", saved), Save(workbook.ToRichTextDocument()));
        }
    }

    private (string? Type, string? Value) Save(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        XElement cell = XDocument.Load(sheet).Descendants(Main + "c").Single();
        return ((string?)cell.Attribute("t"), (string?)cell.Element(Main + "v"));
    }
}
