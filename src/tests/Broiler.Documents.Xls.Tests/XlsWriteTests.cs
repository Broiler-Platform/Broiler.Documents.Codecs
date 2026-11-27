using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Xls.Tests;

public sealed class XlsWriteTests
{
    [Fact]
    public void Writes_Conditional_Value_Caches_And_Continued_Strings_With_Typed_Cells()
    {
        string longText = string.Concat(Enumerable.Repeat("abΩ😀", 4500));
        var workbook = new SpreadsheetWorkbook([
            new SpreadsheetWorksheet("Numbers", [
                new SpreadsheetRow(0, [
                    StyledCell(),
                    Cell(0, 1, CellValue.FromNumber(44), "=$A1+2"),
                    Cell(0, 2, CellValue.True),
                    Cell(0, 3, CellValue.FromError(FormulaError.Div0)),
                    Cell(0, 4, CellValue.FromNumber(45300), format: "yyyy-mm-dd"),
                    Cell(0, 5, CellValue.FromText("=literal")),
                ], 21),
                new SpreadsheetRow(1, [
                    new SpreadsheetCell(new CellAddress(1, 0), CellValue.FromText(longText), columnSpan: 2),
                    Cell(1, 3, CellValue.FromText(longText), "=A1"),
                ]),
            ], [63, 72, 63, 96]),
            new SpreadsheetWorksheet("Data", [new SpreadsheetRow(0, [Cell(0, 0, CellValue.FromText(longText))])])
            { SummaryColumnsRight = false, SummaryRowsBelow = false },
        ]);

        using var output = new MemoryStream();
        var codec = new XlsDocumentCodec();
        var write = codec.Write(workbook.ToRichTextDocument(), output);
        Assert.True(write.Status == DocumentResultStatus.Success, string.Join(", ", write.Diagnostics.Select(d => d.Code)));
        output.Position = 0;
        var read = codec.Read(output);
        Assert.True(read.IsUsable);
        SpreadsheetWorksheet sheet = read.Workbook!["Numbers"]!;
        Assert.Equal(new[] { "Numbers", "Data" }, read.Workbook.Sheets.Select(s => s.Name));
        Assert.Equal(CellValue.FromNumber(44), sheet["B1"]!.Value);
        Assert.True(sheet["A1"]!.Font.Bold);
        Assert.True(sheet["A1"]!.WrapText);
        Assert.Equal(new BColor(255, 255, 0), sheet["A1"]!.Shading);
        Assert.Equal("=($A1+2)", sheet["B1"]!.Formula);
        Assert.Equal(CellValue.True, sheet["C1"]!.Value);
        Assert.Equal(CellValue.FromError(FormulaError.Div0), sheet["D1"]!.Value);
        Assert.Equal("yyyy-mm-dd", sheet["E1"]!.NumberFormat);
        Assert.Equal(CellValue.FromText("=literal"), sheet["F1"]!.Value);
        Assert.Equal(longText, sheet["A2"]!.Value.Text);
        Assert.Equal(2, sheet["A2"]!.ColumnSpan);
        Assert.Equal(longText, sheet["D2"]!.Value.Text);
        Assert.True(sheet.SummaryColumnsRight);
        Assert.True(sheet.SummaryRowsBelow);
        var data = read.Workbook["Data"]!;
        Assert.Equal(longText, data["A1"]!.Value.Text);
        Assert.False(data.SummaryColumnsRight);
        Assert.False(data.SummaryRowsBelow);

        static SpreadsheetCell StyledCell() => new(new CellAddress(0, 0), CellValue.FromNumber(42),
            shading: new BColor(255, 255, 0)) { Font = new InlineStyle { Bold = true, FontSize = 14 }, WrapText = true };
    }

    [Fact]
    public void Formula_With_A_Saved_Value_Becomes_A_Partial_Export()
    {
        var sheet = new SpreadsheetWorksheet("Numbers", [new SpreadsheetRow(0, [Cell(0, 0, CellValue.False, "=SUM(B1:B2)")])]);
        using var output = new MemoryStream();
        var codec = new XlsDocumentCodec();
        var result = codec.Write(new SpreadsheetWorkbook([sheet]).ToRichTextDocument(), output);
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.write.formula");
        output.Position = 0;
        var read = codec.Read(output);
        Assert.Equal(CellValue.False, read.Workbook!["Numbers"]!["A1"]!.Value);
        Assert.Null(read.Workbook["Numbers"]!["A1"]!.Formula);
    }

    [Fact]
    public void Rejects_Uncached_Formulas_Out_Of_Grid_Cells_And_Duplicate_Names_Before_Output()
    {
        Check("xls.write.formula-cache", new SpreadsheetWorksheet("NoCache",
            [new SpreadsheetRow(0, [Cell(0, 0, CellValue.Empty, "=SUM(A1:A3)")])]));
        Check("xls.write.grid", new SpreadsheetWorksheet("TooWide",
            [new SpreadsheetRow(0, [Cell(0, 256, CellValue.FromNumber(1))])]));
        Check("xls.write.sheet-name", new SpreadsheetWorksheet("One", []), new SpreadsheetWorksheet("ONE", []));

        static void Check(string code, params SpreadsheetWorksheet[] sheets)
        {
            using var target = new MemoryStream([42]);
            var result = new XlsDocumentCodec().Write(new SpreadsheetWorkbook(sheets).ToRichTextDocument(), target);
            Assert.Equal(DocumentResultStatus.Rejected, result.Status);
            Assert.Equal(DocumentDestinationState.NotStarted, result.DestinationState);
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code);
            Assert.Equal(new byte[] { 42 }, target.ToArray());
        }
    }

    private static SpreadsheetCell Cell(int row, int col, CellValue value, string? formula = null, string? format = null) =>
        new(new CellAddress(row, col), value, formula: formula, numberFormat: format);
}
