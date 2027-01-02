using System.Globalization;
using System.IO.Compression;
using System.Text;
using Broiler.Documents.Cli.Documents;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.LegacyOffice.Tests;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Ods;
using Broiler.Documents.Xlsx;
using Broiler.Graphics.Color;
using static Broiler.Documents.Xls.Tests.BiffFixture;

namespace Broiler.Documents.Xls.Tests;

public sealed class XlsCodecTests
{
    private static readonly XlsDocumentCodec Codec = new();

    [Fact]
    public void Imports_Stored_Types_And_Sparse_Coordinates_In_Workbook_Order()
    {
        byte[] bytes = File([], [
            new("Δata", [
                new(0x0200, Join(Dword(0), Dword(65536), Word(0), Word(256), Word(0))),
                Label(0, 0, "=literal"), Blank(0, 2), Label(0, 3, ""),
                Number(6, 1, 42.5), Rk(6, 3, -7 << 2 | 2),
                new(0x00BD, Join(Word(6), Word(4), Word(0), Dword(125 << 2 | 3), Word(0), Dword(0x3FF80000), Word(5))),
                new(0x00BE, Join(Word(6), Word(6), Word(0), Word(0), Word(7))),
                BoolErr(6, 8, 1), BoolErr(6, 9, 7, error: true)]),
            new("Empty", []),
        ], reversePhysicalOrder: true, cfbVersion: 4);

        XlsReadResult result = Read(bytes);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Equal(new[] { "Δata", "Empty" }, result.Workbook!.Sheets.Select(s => s.Name));
        Assert.Equal(new[] { "Δata", "Empty" }, result.Document.Tables.Select(t => t.Name));
        var sheet = result.Workbook.Sheets[0];
        Assert.Equal(7, sheet.Rows.Count);
        Assert.All(sheet.Rows.Skip(1).Take(5), row => Assert.Empty(row.Cells));
        Assert.Empty(result.Workbook.Sheets[1].Rows);
        Assert.Equal(CellValue.FromText("=literal"), sheet["A1"]!.Value);
        Assert.Null(sheet["A1"]!.Formula);
        Assert.Null(sheet["B1"]);
        Assert.Equal(CellValue.Empty, sheet["C1"]!.Value);
        Assert.Equal(CellValue.FromText(""), sheet["D1"]!.Value);
        Assert.Equal(42.5, sheet["B7"]!.Value.Number);
        Assert.Equal(-7, sheet["D7"]!.Value.Number);
        Assert.Equal(1.25, sheet["E7"]!.Value.Number);
        Assert.Equal(1.5, sheet["F7"]!.Value.Number);
        Assert.True(sheet["G7"]!.Value.IsEmpty);
        Assert.True(sheet["H7"]!.Value.IsEmpty);
        Assert.Equal(CellValue.True, sheet["I7"]!.Value);
        Assert.Equal(FormulaError.Div0, sheet["J7"]!.Value.Error);

        var extracted = TableExtractor.Extract(result.Document.Tables[0], 0, result.Document, new TableExtractOptions());
        Assert.Equal(7, extracted.RowCount);
        Assert.Equal("42.5", extracted.Rows[6][1]);
        Assert.Equal("=literal", extracted.Rows[0][0]);
        RichTextDocument selected = DocumentOptions.ExtractSheet(result.Document, 1);
        Assert.Equal("Empty", Assert.Single(selected.Tables).Name);
    }

    [Fact]
    public void Shared_String_Continuations_Can_Change_Width_And_Separate_String_And_Run_Boundaries()
    {
        var first = new BiffFixture.Record(0x00FC, Join(Dword(4), Dword(3), Word(4), [0, (byte)'a', (byte)'b']));
        var second = new BiffFixture.Record(0x003C, Join([1], Encoding.Unicode.GetBytes("Ωδ"),
            Word(2), [0x0C], Word(2), Dword(6), [0xE9, (byte)'x'], new byte[4]));
        var tail = new BiffFixture.Record(0x003C, new byte[10]);
        var empty = new BiffFixture.Record(0x003C, [0, 0, 0]);
        XlsReadResult result = Read(File([first, second, tail, empty],
            [new("Text", [SharedLabel(0, 0, 0), SharedLabel(0, 1, 1), SharedLabel(0, 2, 2), SharedLabel(1, 0, 0)])]));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.string.formatting");
        var sheet = result.Workbook!.Sheets[0];
        Assert.Equal("abΩδ", sheet["A1"]!.Value.Text);
        Assert.Equal("éx", sheet["B1"]!.Value.Text);
        Assert.Equal(CellValue.FromText(""), sheet["C1"]!.Value);
        Assert.Equal("abΩδ", sheet["A2"]!.Value.Text);
    }

    [Fact]
    public void A_Shared_String_Cannot_Split_A_Unicode_Unit_Across_Records()
    {
        var start = new BiffFixture.Record(0x00FC, Join(Dword(1), Dword(1), Word(1), [1, 0xA9]));
        var continued = new BiffFixture.Record(0x003C, [1, 0x03]);
        Reject(File([start, continued], [new("Sheet", [SharedLabel(0, 0, 0)])]), "xls.workbook.malformed");
    }

    [Fact]
    public void Formula_Saved_Values_Retain_Their_Types_And_Unsupported_Expressions_Are_Partial()
    {
        byte[] simple = Join(Ref(0, 0), Ref(1, 0xC000), [0x03]);
        XlsReadResult result = Read(File([], [new("Formulas", [
            Number(0, 0, 3), Number(1, 0, 4), Label(0, 2, "cached"),
            Formula(2, 0, Double(7), simple),
            Formula(2, 1, Special(1, 1), [0x1D, 1]),
            Formula(2, 2, Special(2, 7), Join(IntToken(1), IntToken(0), [0x06])),
            Formula(2, 3, Special(0), Ref(0, 0xC002)),
            new(0x0207, Join(Word(6), [0, (byte)'c', (byte)'a'])),
            new(0x003C, Join([1], Encoding.Unicode.GetBytes("ched"))),
            Formula(2, 4, Special(3), Ref(0, 0xC002)),
            Formula(2, 5, Special(0), Ref(0, 0xC002)),
            Formula(2, 6, Double(9), [0x01, 0, 0, 0, 0], shared: true),
            new(0x04BC, new byte[9]),
            Formula(2, 7, Special(0), [0x3A, 0, 0, 0, 0, 0, 0]),
            new(0x0207, Unicode("external cache")),
            Formula(2, 8, Double(8), [0x01, 0, 0, 0, 0]),
            new(0x0221, new byte[14]),
        ])]));
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        var sheet = result.Workbook!.Sheets[0];
        Assert.Equal("=($A$1+A2)", sheet["A3"]!.Formula);
        Assert.Equal(7, sheet["A3"]!.Value.Number);
        Assert.Equal("=TRUE", sheet["B3"]!.Formula);
        Assert.Equal(CellValue.True, sheet["B3"]!.Value);
        Assert.Equal(FormulaError.Div0, sheet["C3"]!.Value.Error);
        Assert.Equal("=C1", sheet["D3"]!.Formula);
        Assert.Equal("cached", sheet["D3"]!.Value.Text);
        Assert.Equal(CellValue.FromText(""), sheet["E3"]!.Value);
        Assert.True(sheet["F3"]!.Value.IsEmpty);
        Assert.NotNull(sheet["F3"]!.Formula);
        Assert.Null(sheet["G3"]!.Formula);
        Assert.Equal(9, sheet["G3"]!.Value.Number);
        Assert.Null(sheet["H3"]!.Formula);
        Assert.Equal("external cache", sheet["H3"]!.Value.Text);
        Assert.Null(sheet["I3"]!.Formula);
        Assert.Equal(8, sheet["I3"]!.Value.Number);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.formula.unsupported");
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.formula.cache-missing");
    }

    [Theory]
    [InlineData(0, 0, 48)]
    [InlineData(0x0055, 8, 48)] // DEFCOLWIDTH counts digits and leaves out the margin: 8 are 64 pixels.
    [InlineData(0x0055, 10, 60)]
    [InlineData(0x0099, 2925, 60)] // STANDARDWIDTH is the whole width, here 80 pixels.
    public void A_Column_Without_A_Width_Has_The_One_Excel_Works_Out(int record, int value, double points)
    {
        BiffFixture.Record[] stated = record == 0 ? [] : [new((ushort)record, Word(value))];
        XlsReadResult result = Read(File([], [new("Grid", [.. stated, Col(1, 2560, 0), Number(0, 2, 1)])]));

        Assert.Equal([points, 52.5, points], Assert.Single(result.Workbook!.Sheets).ColumnWidths);
    }

    [Fact]
    public void Preserves_Static_Appearance_And_Stable_Merged_Roots()
    {
        var font = new BiffFixture.Record(0x0031, Join(Word(260), Word(2), Word(8), Word(700), Word(0),
            [1, 0, 0, 0, 4, 0, (byte)'T', (byte)'e', (byte)'s', (byte)'t']));
        var color = new BiffFixture.Record(0x0092, Join(Word(1), [23, 45, 67, 0]));
        byte[] bytes = File([font, color, Xf(align: 0x19, borders: 1 | 8 << 16, fillAndBorders: 1 << 26, foreground: 8)], [
            new("Grid", [Row(2, 420, 0x62), Col(1, 2560, 0x201), Number(2, 1, 31), Blank(2, 2), Merge((2, 3, 1, 2))]),
        ]);

        XlsReadResult result = Read(bytes);
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var sheet = Assert.Single(result.Workbook!.Sheets);
        var cell = sheet["B3"]!;
        Assert.Equal((2, 2), (cell.RowSpan, cell.ColumnSpan));
        Assert.Null(sheet["C3"]);
        Assert.Equal("Test", cell.Font.FontFamily);
        Assert.Equal(13, cell.Font.FontSize);
        Assert.True(cell.Font.Bold);
        Assert.True(cell.Font.Italic);
        Assert.True(cell.Font.Underline);
        Assert.Equal(new BColor(23, 45, 67), cell.Font.Foreground);
        Assert.Equal(cell.Font.Foreground, cell.Shading);
        Assert.Equal(CellVerticalAlignment.Center, cell.VerticalAlignment);
        Assert.Equal(TextAlignment.Left, cell.Alignment);
        Assert.True(cell.WrapText);
        Assert.Equal(cell.Shading, cell.Borders.Left.Color);
        Assert.Equal(21, sheet.Rows[2].Height);
        Assert.True(sheet.Rows[2].Hidden);
        Assert.Equal(2, sheet.Rows[2].OutlineLevel);
        Assert.Equal(67.5, sheet.ColumnWidths[1]); // Ten digits of the standard font, which has 13 points: 90 pixels.
        Assert.True(Assert.Single(sheet.Columns!).Hidden);
        Assert.Equal(2, result.Document.Tables[0].Rows[2].Cells[0].RowSpan);
    }

    [Fact]
    public void A_Column_Without_A_Width_Is_Hidden()
    {
        XlsReadResult result = Read(File([], [new("Grid", [Col(0, 2560, 0), Col(1, 0, 0), Number(0, 1, 31)])]));

        Assert.Equal([false, true], Assert.Single(result.Workbook!.Sheets).Columns!.Select(column => column.Hidden));
        Assert.Equal(48, result.Workbook.Sheets[0].ColumnWidths[1]);
    }

    [Theory]
    [InlineData(false, 59, 60, 61)]
    [InlineData(true, 1462, 1462.5, 1463)]
    public void Date_System_Conversion_Leaves_Time_And_Elapsed_Values_In_Their_Original_Scale(
        bool date1904, double first, double second, double third)
    {
        var globals = new BiffFixture.Record(0x0022, Word(date1904 ? 1 : 0));
        XlsReadResult result = Read(File([globals, Xf(14), Xf(20), Xf(46), Xf(10)], [new("Dates", [
            Number(0, 0, date1904 ? 0 : 59, 0), Number(0, 1, date1904 ? 0.5 : 60, 0),
            Number(0, 2, date1904 ? 1 : 61, 0), Number(0, 3, 0.75, 1),
            Number(0, 4, 1.25, 2), Number(0, 5, 0.125, 3),
        ])]));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var sheet = result.Workbook!.Sheets[0];
        Assert.Equal((first, second, third), (sheet["A1"]!.Value.Number, sheet["B1"]!.Value.Number, sheet["C1"]!.Value.Number));
        Assert.Equal(date1904 ? "1904-01-01" : "1900-02-28", sheet["A1"]!.CachedText);
        Assert.Equal(date1904 ? "1904-01-01" : "60", sheet["B1"]!.CachedText);
        Assert.Equal(date1904 ? "1904-01-02" : "1900-03-01", sheet["C1"]!.CachedText);
        Assert.Equal(0.75, sheet["D1"]!.Value.Number);
        Assert.Equal("h:mm", sheet["D1"]!.NumberFormat);
        Assert.Equal(1.25, sheet["E1"]!.Value.Number);
        Assert.Equal("30:00:00", sheet["E1"]!.CachedText);
        Assert.Equal("12.50%", sheet["F1"]!.CachedText);
        Assert.Equal(!date1904, result.Diagnostics.Any(d => d.Code == "xls.date.serial-60"));
    }

    [Fact]
    public void A_Time_Is_Shown_As_It_Is_And_Not_A_Minute_Early()
    {
        // A third of these are stored a hair too low: 01:00 was shown as 0:59.
        int[] minutes = [.. Enumerable.Range(0, 288).Select(step => step * 5)];
        XlsReadResult result = Read(File([Xf(22), Xf(20), Xf(10)], [new("Times", [
            .. minutes.SelectMany((minute, row) => new[] { Number(row, 0, 40969 + minute / 1440d, 0), Number(row, 1, minute / 1440d, 1) }),
            Number(288, 0, 0.125, 2),
        ])]));

        SpreadsheetWorksheet sheet = result.Workbook!.Sheets[0];
        var day = new DateTime(2012, 3, 1);
        Assert.Equal(minutes.Select(minute => day.AddMinutes(minute).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            minutes.Select((_, row) => sheet[row, 0]!.CachedText));
        Assert.Equal(minutes.Select(minute => day.AddMinutes(minute).ToString("H:mm", CultureInfo.InvariantCulture)),
            minutes.Select((_, row) => sheet[row, 1]!.CachedText));
        Assert.Equal("12.50%", sheet[288, 0]!.CachedText);
    }

    [Fact]
    public void A_Custom_Format_Carries_Its_Code_And_An_Unknown_Format_Keeps_The_Value()
    {
        var format = new BiffFixture.Record(0x041E, Join(Word(164), Unicode("0.000")));
        XlsReadResult result = Read(File([format, Xf(164), Xf(555)], [new("Numbers", [
            Number(0, 0, 1.25), Number(0, 1, 1.25, 1),
        ])]));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var sheet = Assert.Single(result.Workbook!.Sheets);
        Assert.Equal("0.000", sheet["A1"]!.NumberFormat);
        Assert.Equal("1.250", sheet["A1"]!.CachedText);
        Assert.Equal(1.25, sheet["B1"]!.Value.Number);
        Assert.Null(sheet["B1"]!.NumberFormat);
        Assert.Contains(result.Diagnostics, item => item.Code == "xls.number-format.omitted");
    }

    [Fact]
    public void Explicit_Omissions_Keep_The_Cells_And_Report_Material_Loss()
    {
        XlsReadResult result = Read(File([new(0x01AE, Join(Word(1), Unicode("outside.xls"))), new(0x00D3, [])],
            [new("Visible", [Label(0, 0, "keep"), new(0x01B8, []), new(0x0014, Unicode("&CConfidential"))]),
             new("Hidden", [Label(0, 0, "hidden")], Visibility: 1),
             new("Very hidden", [Label(0, 0, "hidden")], Visibility: 2),
             new("Chart", [], Type: 2),
             new("Macros", [], Type: 1),
             new("Dialog", [Label(0, 0, "hidden")], Dialog: true)],
             extras: [new("MBD10101010", null), new("_VBA_PROJECT_CUR", null), new("\u0005SummaryInformation", [1])]));
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        var sheet = Assert.Single(result.Workbook!.Sheets);
        Assert.Equal("Visible", sheet.Name);
        Assert.Equal("keep", sheet["A1"]!.Value.Text);
        Assert.Null(sheet["A1"]!.Hyperlink);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.sheet.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.macro.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.content.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.print.running-content");
        Assert.Contains(result.Diagnostics, d => d.Code == DocumentDiagnosticCodes.MetadataDropped);
    }

    [Fact]
    public void Workbook_Drawing_Metadata_And_Stock_Print_Controls_Do_Not_Conceal_Cell_Loss()
    {
        byte[] emptyDrawing = Join(Art(0xF002, 72), Art(0xF008, 8), Dword(1), Dword(1024),
            Art(0xF003, 48), Art(0xF004, 40), Art(0xF009, 16), new byte[16],
            Art(0xF00A, 8), Dword(1024), Dword(5));
        XlsReadResult result = Read(File([new(0x00EB, [1]), new(0x01AE, Join(Word(1), Word(0x0401)))],
            [new("Visible", [Number(0, 0, 1), new(0x00EC, emptyDrawing),
                new(0x0014, Unicode("&C&\"Font,Regular\"&12&A")), new(0x0015, Unicode("&P"))])]));
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Contains(result.Diagnostics, item => item.Code == "xls.print.omitted");

        Assert.Equal(DocumentResultStatus.Partial,
            Read(File([], [new("Visible", [Number(0, 0, 1), new(0x00EC, Join(emptyDrawing, [1]))])])).Status);

        static byte[] Art(int type, int length) => Join(Word(0), Word(type), Dword(length));
    }

    [Theory]
    [InlineData("record-size")]
    [InlineData("no-eof")]
    [InlineData("duplicate-cell")]
    [InlineData("overlapping-merge")]
    [InlineData("merge-covers-value")]
    public void A_Bad_Worksheet_With_Independent_Bounds_Can_Be_Omitted(string damage)
    {
        BiffFixture.Record[] records = damage switch
        {
            "record-size" => [new(0x0203, [], 8225)],
            "duplicate-cell" => [Number(0, 0, 1), Number(0, 0, 2)],
            "overlapping-merge" => [Merge((0, 1, 0, 1), (1, 2, 1, 2))],
            "merge-covers-value" => [Number(0, 1, 3), Merge((0, 0, 0, 1))],
            _ => [],
        };
        XlsReadResult result = Read(File([], [new("Broken", records, Terminate: damage != "no-eof"),
            new("Valid", [Number(0, 0, 42)])]));
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal("Valid", Assert.Single(result.Workbook!.Sheets).Name);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.sheet.corrupt");

        var alone = Read(File([], [new("Broken", records, Terminate: damage != "no-eof")]));
        Assert.Equal(DocumentResultStatus.Rejected, alone.Status);
        Assert.Null(alone.Workbook);
    }

    [Fact]
    public void Untrusted_Bounds_Missing_Shared_Data_And_No_Visible_Sheets_Are_Rejected()
    {
        Reject(File([], [new("A", []), new("B", [])], overlappingOffset: true), "xls.workbook.malformed");
        Reject(File([], [new("Lost string", [SharedLabel(0, 0, 3)]), new("Valid", [])]), "xls.sst.missing");
        Reject(File([new(0x00FC, Join(Dword(1), Dword(1), Word(2), [0, (byte)'x']))],
            [new("Valid", [])]), "xls.workbook.malformed");
        Reject(File([], [new("Hidden", [], Visibility: 1)]), "xls.sheet.none");
        Reject(File([], [new("Same", []), new("same", [])]), "xls.workbook.malformed");
    }

    [Fact]
    public void Protection_Type_And_Prefix_Use_The_Read_Contract()
    {
        Reject(File([new(0x0086, []), new(0x002F, [1]), new(0x00FC, [], 8225)], [new("Sheet", [])]), "xls.protected");
        Reject(File([new(0x0060, [])], [new("Sheet", [])]), "xls.template");
        byte[] old = CompoundFileFixture.Build(new CompoundFileFixture.Entry("Book", CompoundFileFixture.Workbook(0x0500, 12))).Bytes;
        Reject(old, "legacy-office.version.unsupported");
        Reject("not a workbook"u8.ToArray(), "legacy-office.format.mismatch");

        byte[] bytes = File([], [new("Sheet", [])]);
        using var input = DocumentInput.FromBytes(bytes);
        var classification = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        var catalog = new DocumentCodecCatalog([Codec]);
        Assert.Same(Codec, classification.SelectCodec(catalog, out _)?.Codec);
        Assert.True(Codec.Probe(new(bytes, new DocumentSourceHints("misleading.doc"), DocumentLimits.Default)).IsMatch);
        Assert.False(Codec.Probe(new(bytes, new DocumentSourceHints("sheet.xls"), new DocumentLimits(maxProbeBytes: 8))).IsMatch);
        Assert.True(Codec.CanRead);
    }

    [Fact]
    public async Task Limits_And_Cancellation_Produce_Rejections_Through_The_Request_API()
    {
        byte[] bytes = File([], [new("Sparse", [Number(65535, 0, 1)])]);
        using var sparse = DocumentInput.FromBytes(bytes);
        var options = new DocumentReadOptions(limits: new DocumentLimits(maxParagraphCount: 4));
        var limited = Codec.Read(new DocumentReadRequest(sparse, options, TestContext.Current.CancellationToken));
        Assert.Equal(DocumentResultStatus.Rejected, limited.Status);
        Assert.Contains(limited.Diagnostics, d => d.Code == DocumentDiagnosticCodes.InputTooLarge);

        bytes = File([], [new("Small", [Label(0, 0, "first\nsecond\nthird")])]);
        using var text = DocumentInput.FromBytes(bytes);
        limited = Codec.Read(new DocumentReadRequest(text,
            new DocumentReadOptions(limits: new DocumentLimits(maxParagraphCount: 2)), TestContext.Current.CancellationToken));
        Assert.Equal(DocumentResultStatus.Rejected, limited.Status);
        Assert.Contains(limited.Diagnostics, d => d.Code == DocumentDiagnosticCodes.InputTooLarge);

        var cancelled = Assert.IsType<XlsReadResult>(await Codec.ReadAsync(new DocumentReadRequest(text, cancellationToken: new CancellationToken(true))));
        Assert.Equal(DocumentResultStatus.Rejected, cancelled.Status);
        Assert.Contains(cancelled.Diagnostics, d => d.Code == DocumentDiagnosticCodes.Cancelled);

        var success = Assert.IsType<XlsReadResult>(await Codec.ReadAsync(new DocumentReadRequest(text, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.Equal(DocumentResultStatus.Success, success.Status);
    }

    [Theory]
    [InlineData(0xc0, true, true)]
    [InlineData(0x40, true, false)]
    [InlineData(0x80, false, true)]
    [InlineData(0, false, false)]
    public void Reads_Outline_Directions_From_Worksheet_Flags(ushort flags, bool rowsBelow, bool columnsRight)
    {
        var result = Read(File([], [new("Outline", [Number(0, 0, 1)], WorksheetFlags: flags)]));
        var sheet = Assert.Single(result.Workbook!.Sheets);
        Assert.Equal(rowsBelow, sheet.SummaryRowsBelow);
        Assert.Equal(columnsRight, sheet.SummaryColumnsRight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Modern_Conversion_Preserves_Typed_Caches_And_Literal_Strings(bool ods)
    {
        XlsReadResult input = Read(File([Xf(14), Xf()], [
            new("Summary", [
                Number(0, 0, 59, 0), Number(0, 1, 60, 0), Number(0, 2, 61, 0),
                Label(1, 0, "=A1"), Label(1, 1, ""),
                Formula(2, 0, Double(61), Join(Ref(0, 0), IntToken(2), [0x03])),
                Formula(2, 1, Special(1, 1), [0x1D, 1]),
                Formula(2, 2, Special(2, 7), Join(IntToken(1), IntToken(0), [6])),
                Formula(2, 3, Special(0), Ref(1, 0xC000)), new(0x0207, Unicode("=A1")),
                Formula(2, 4, Special(3), Ref(1, 0xC001)),
                Formula(2, 5, Special(0), Ref(1, 0xC001)),
                Number(5, 1, 42, 1), Merge((5, 6, 1, 2)),
            ]),
            new("Empty", []),
        ]));
        Assert.Equal(DocumentResultStatus.Partial, input.Status);

        DocumentCodec target = ods ? new OdsDocumentCodec() : new XlsxDocumentCodec();
        using var output = new MemoryStream();
        DocumentWriteResult write = target.Write(input.Document, output);
        Assert.Equal(DocumentDestinationState.Committed, write.DestinationState);
        Assert.Equal(ods, write.Diagnostics.Any(item => item.Code == "ods.number-format"));
        output.Position = 0;
        if (ods)
        {
            using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
            using var content = new StreamReader(archive.GetEntry("content.xml")!.Open());
            Assert.Contains("of:=([.$A$1]+2)", content.ReadToEnd(), StringComparison.Ordinal);
        }
        output.Position = 0;
        SpreadsheetWorkbook workbook = target.Read(output) switch
        {
            XlsxReadResult x => x.Workbook,
            OdsReadResult o => o.Workbook,
            _ => throw new InvalidOperationException("The destination reader did not return a workbook."),
        };
        Assert.Equal(new[] { "Summary", "Empty" }, workbook.Sheets.Select(s => s.Name));
        var sheet = workbook["Summary"]!;
        Assert.Equal(59, sheet["A1"]!.Value.Number);
        Assert.Equal(60, sheet["B1"]!.Value.Number);
        Assert.Equal(61, sheet["C1"]!.Value.Number);
        Assert.Equal(CellValue.FromText("=A1"), sheet["A2"]!.Value);
        Assert.Null(sheet["A2"]!.Formula);
        Assert.Equal(CellValue.FromText(""), sheet["B2"]!.Value);
        Assert.Equal("=($A$1+2)", sheet["A3"]!.Formula);
        Assert.Equal(61, sheet["A3"]!.Value.Number);
        Assert.Equal(CellValue.True, sheet["B3"]!.Value);
        Assert.Equal(FormulaError.Div0, sheet["C3"]!.Value.Error);
        Assert.Equal(CellValue.FromText("=A1"), sheet["D3"]!.Value);
        Assert.Equal(CellValue.FromText(""), sheet["E3"]!.Value);
        Assert.True(sheet["F3"]!.Value.IsEmpty);
        Assert.Equal(42, sheet["B6"]!.Value.Number);
        Assert.Equal((2, 2), (sheet["B6"]!.ColumnSpan, sheet["B6"]!.RowSpan));
    }

    [Fact]
    public void Date1904_Calendar_Formula_Keeps_Affine_Date_Reference_And_Omits_Epoch_Literal()
    {
        var globals = new BiffFixture.Record(0x0022, Word(1));
        XlsReadResult result = Read(File([globals, Xf(14)], [new("Dates", [
            Number(0, 0, 0, 0),
            Formula(0, 1, Double(7), Join(Ref(0, 0), IntToken(7), [3])),
            Formula(0, 2, Double(0), IntToken(0)),
        ])]));

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == "xls.formula.unsupported");
        SpreadsheetWorksheet sheet = Assert.Single(result.Workbook!.Sheets);
        Assert.Equal(1462d, sheet["A1"]!.Value.Number);
        Assert.Equal("=($A$1+7)", sheet["B1"]!.Formula);
        Assert.Equal(1469d, sheet["B1"]!.Value.Number);
        Assert.Null(sheet["C1"]!.Formula);
        Assert.Equal(1462d, sheet["C1"]!.Value.Number);
    }

    private static XlsReadResult Read(byte[] bytes)
    {
        using var input = DocumentInput.FromBytes(bytes);
        return Codec.Read(new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken));
    }

    private static void Reject(byte[] bytes, string code)
    {
        XlsReadResult result = Read(bytes);
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Null(result.Workbook);
        Assert.Contains(result.Diagnostics, item => item.Code == code);
    }
}
