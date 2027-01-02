using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.SpreadsheetInterop;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Xls;

internal sealed class XlsWriter(DocumentWriteRequest request, List<DocumentDiagnostic> diagnostics)
{
    private const int MaxRecord = 8224;
    private readonly Dictionary<string, int> _strings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _formats = new(StringComparer.Ordinal);
    private readonly Dictionary<InlineStyle, int> _fonts = new() { [default] = 0 };
    private readonly Dictionary<Appearance, int> _appearances = new() { [default] = 16 };
    private readonly LegacyWriteDiagnostics _warnings = new("xls.write.", diagnostics);
    private int _stringCount;
    private long _uniqueStringBytes;

    internal byte[] Build()
    {
        RichTextDocument document = request.Document;
        Check(document.ParagraphCount <= 1_000_000, "limit", "The workbook source exceeds the paragraph budget.");
        Check(document.Shapes.Count == 0 && document.Notes.Count == 0,
            "content", "The workbook export requires ordinary sheet content.");
        if (!document.RunningContent.IsEmpty || document.Sections.Any(section => section.RunningContent?.IsEmpty == false))
            Warn("print-layout", "Worksheet print headers and footers were omitted.");
        if (document.Tables.Count == 0)
        {
            Check(document.ParagraphCount <= 65536, "grid", "A worksheet exceeds the BIFF8 grid.");
        }
        else
        {
            Check(document.Tables.Count <= 255, "limit", "The workbook exceeds the sheet count limit.");
            var covered = new bool[document.ParagraphCount];
            foreach (DocumentTable table in document.Tables)
            {
                Check(table.Rows.Count <= 65536 && table.ColumnWidths.Count <= 256, "grid", "A worksheet exceeds the BIFF8 grid.");
                foreach (TableRow row in table.Rows)
                    foreach (TableCell cell in row.Cells)
                        Check(cell.Tables.Count == 0, "content", "Nested tables have no worksheet cell representation.");
                for (int i = table.ParagraphIndex; i < table.ParagraphIndex + table.ParagraphCount; i++)
                    covered[i] = true;
            }
            for (int i = 0; i < covered.Length; i++)
                if (!covered[i] && !string.IsNullOrEmpty(document.Paragraphs[i].Text)
                    && !document.Tables.Any(table => table.ParagraphIndex == i + 1
                        && string.Equals(table.Name, document.Paragraphs[i].Text, StringComparison.Ordinal)))
                    throw new LegacyWriteException("xls.write.content", "Text outside sheet tables has no workbook cell.");
        }
        foreach (RichTextParagraph paragraph in document.Paragraphs)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            foreach (StyleRun run in paragraph.Runs)
            {
                Check(run.Style.Image is null && run.Style.Note is null && run.Style.Revision is null
                    && run.Style.PageField is null && run.Style.StyleReference is null && !run.Style.IsFormControl,
                    "content", "The workbook export cannot carry inline objects, notes or revision ranges.");
                if (run.Style.LinkHref is not null)
                    Warn("cell-annotations", "Workbook notes or hyperlinks were omitted.");
            }
        }

        SpreadsheetWorkbook workbook = document.Tables.Count == 0
            ? new SpreadsheetWorkbook([new SpreadsheetWorksheet("Sheet1", document.Paragraphs.Select(PlainRow).ToArray())])
            : SpreadsheetWorkbook.FromRichTextDocument(document);
        Check(workbook.Sheets.Count is > 0 and <= 255, "limit", "The workbook exceeds the sheet count limit.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<byte[]> sheets = [];
        long sheetBytes = 0;
        foreach (SpreadsheetWorksheet sheet in workbook.Sheets)
        {
            Check(sheet.Name.Length is > 0 and <= 31 && sheet.Name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) < 0
                && sheet.Name[0] != '\'' && sheet.Name[^1] != '\'' && !sheet.Name.Any(char.IsControl) && names.Add(sheet.Name),
                "sheet-name", "A sheet name is invalid in BIFF8 or collides with another sheet name.");
            ValidateText(sheet.Name, 31);
            byte[] data = Worksheet(sheet);
            sheetBytes += data.Length;
            Check(sheetBytes <= CompoundFileWriter.MaxBytes, "limit", "The workbook exceeds the output byte budget.");
            sheets.Add(data);
        }

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        Bof(writer, 5);
        Record(writer, 0x0042, b => b.Write((ushort)1200)); // Unicode code page
        Record(writer, 0x0022, b => b.Write((ushort)0));    // 1900 date system
        Record(writer, 0x003d, b =>
        {
            foreach (int value in new[] { 0, 0, 0x3fcf, 0x2a4e, 0x38, 0, 0, 1, 600 })
                b.Write((ushort)value);
        });
        foreach (InlineStyle font in _fonts.Keys)
            WriteFont(writer, font);
        foreach (var (format, index) in _formats)
            Record(writer, 0x041e, b => { b.Write((ushort)index); Unicode(b, format); });
        for (int i = 0; i < 16; i++)
            WriteXf(writer, default, style: true);
        foreach (Appearance appearance in _appearances.Keys)
            WriteXf(writer, appearance, style: false);
        Record(writer, 0x0293, b => { b.Write((ushort)0x8000); b.Write((byte)0); b.Write((byte)255); });
        var positions = new List<long>();
        foreach (SpreadsheetWorksheet sheet in workbook.Sheets)
        {
            positions.Add(output.Position + 4);
            Record(writer, 0x0085, b => { b.Write(0); b.Write((ushort)0); Unicode(b, sheet.Name, shortLength: true); });
        }
        WriteSst(writer);
        Record(writer, 0x000a);
        for (int i = 0; i < sheets.Count; i++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            int offset = checked((int)output.Position);
            output.Position = positions[i];
            writer.Write(offset);
            output.Position = offset;
            writer.Write(sheets[i]);
        }
        Check(output.Length <= CompoundFileWriter.MaxBytes, "limit", "The workbook exceeds the output byte budget.");
        return CompoundFileWriter.Build(request.CancellationToken, ("Workbook", output.ToArray()));
    }

    private SpreadsheetRow PlainRow(RichTextParagraph paragraph, int row)
    {
        request.CancellationToken.ThrowIfCancellationRequested();
        InlineStyle style = paragraph.Runs.Count == 0 ? paragraph.MarkStyle : paragraph.Runs[0].Style;
        if (paragraph.Runs.Any(run => run.Style != style) || paragraph.Style.ListKind != ListKind.None
            || paragraph.Style.List is not null || paragraph.Style.HeadingLevel is not null)
            Warn("paragraph-style", "Mixed text formatting or paragraph structure was omitted when creating worksheet cells.");
        return new SpreadsheetRow(row, [new SpreadsheetCell(new CellAddress(row, 0), CellValue.FromText(paragraph.Text))
        {
            Font = style,
            Alignment = paragraph.Style.Alignment,
        }]);
    }

    private byte[] Worksheet(SpreadsheetWorksheet sheet)
    {
        if (sheet.FrozenRows != 0 || sheet.FrozenColumns != 0
            || sheet.HasSplit || sheet.ConditionalFormats?.Count > 0 || sheet.DataValidations?.Count > 0 || sheet.AutoFilter is not null)
            Warn("sheet-view", "Advanced worksheet settings were omitted.");
        Check(sheet.Rows.Count <= 65536 && sheet.ColumnWidths.Count <= 256, "grid", "A worksheet exceeds the BIFF8 grid.");
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        Bof(writer, 16);
        Record(writer, 0x0081, b => b.Write((ushort)((sheet.SummaryRowsBelow ? 0x40 : 0)
            | (sheet.SummaryColumnsRight ? 0x80 : 0))));
        int height = sheet.RowCount;
        int width = Math.Max(sheet.ColumnWidths.Count, sheet.Rows.SelectMany(r => r.Cells)
            .Select(c => checked(c.Address.Column + c.ColumnSpan)).DefaultIfEmpty(0).Max());
        foreach (SpreadsheetRow row in sheet.Rows)
            foreach (SpreadsheetCell cell in row.Cells)
                height = Math.Max(height, checked(row.RowIndex + cell.RowSpan));
        Check(height <= 65536 && width <= 256, "grid", "A worksheet exceeds the BIFF8 grid.");
        Record(writer, 0x0200, b => { b.Write(0); b.Write(height); b.Write((ushort)0); b.Write((ushort)width); b.Write((ushort)0); });

        // A column without properties of its own has its width all the same.
        var columns = new SortedDictionary<int, SpreadsheetColumn>();
        for (int i = 0; i < sheet.ColumnWidths.Count; i++)
            columns[i] = new SpreadsheetColumn(i, sheet.ColumnWidths[i]);
        foreach (SpreadsheetColumn column in sheet.Columns ?? [])
            columns[column.ColumnIndex] = column.Width.HasValue || !columns.TryGetValue(column.ColumnIndex, out SpreadsheetColumn? plain)
                ? column
                : new SpreadsheetColumn(column.ColumnIndex, plain.Width, column.Hidden, column.OutlineLevel, column.Collapsed);

        foreach (SpreadsheetColumn column in columns.Values)
        {
            Check(column.ColumnIndex is >= 0 and < 256, "grid", "A column is outside the BIFF8 grid.");
            if (!column.Width.HasValue && !column.Hidden && column.OutlineLevel == 0 && !column.Collapsed)
                continue;
            double units = SpreadsheetColumnWidth.ToBiffUnits(column.Width ?? SpreadsheetColumnWidth.Default());
            Check(double.IsFinite(units) && units is >= 0 and <= 65280, "dimension", "A column width is outside the BIFF8 range.");
            Record(writer, 0x007d, b =>
            {
                b.Write((ushort)column.ColumnIndex); b.Write((ushort)column.ColumnIndex);
                b.Write((ushort)units); b.Write((ushort)16);
                b.Write((ushort)((column.Hidden ? 1 : 0) | column.OutlineLevel << 8 | (column.Collapsed ? 0x1000 : 0)));
                b.Write((ushort)0);
            });
        }
        var merges = new List<SpreadsheetCell>();
        var occupied = new HashSet<int>();
        var mergeSlots = new HashSet<int>();
        foreach (SpreadsheetRow row in sheet.Rows)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            Check(row.RowIndex is >= 0 and < 65536, "grid", "A row is outside the BIFF8 grid.");
            if (row.Height.HasValue || row.Hidden || row.OutlineLevel != 0 || row.Collapsed)
            {
                double units = Math.Round((row.Height ?? 12.75) * 20);
                Check(double.IsFinite(units) && units is >= 0 and <= 8192, "dimension", "A row height is outside the BIFF8 range.");
                Record(writer, 0x0208, b =>
                {
                    b.Write((ushort)row.RowIndex); b.Write((ushort)0); b.Write((ushort)width); b.Write((ushort)units);
                    b.Write(0); b.Write((uint)(row.OutlineLevel | (row.Collapsed ? 0x10 : 0) | (row.Hidden ? 0x20 : 0)
                        | (row.Height.HasValue ? 0x40 : 0) | 0x100));
                });
            }
            foreach (SpreadsheetCell cell in row.Cells)
            {
                Check(cell.Address.Row == row.RowIndex && cell.Address.Column is >= 0 and < 256,
                    "grid", "A cell is outside the BIFF8 grid.");
                int key = row.RowIndex * 256 + cell.Address.Column;
                Check(occupied.Add(key) && !mergeSlots.Contains(key), "grid", "Cells or merged ranges overlap.");
                Check(occupied.Count <= 500_000, "limit", "The worksheet exceeds the cell budget.");
                if (cell.RowSpan > 1 || cell.ColumnSpan > 1)
                {
                    merges.Add(cell);
                    for (int r = row.RowIndex; r < row.RowIndex + cell.RowSpan; r++)
                        for (int c = cell.Address.Column; c < cell.Address.Column + cell.ColumnSpan; c++)
                        {
                            int slot = r * 256 + c;
                            Check(mergeSlots.Add(slot) && (slot == key || !occupied.Contains(slot)), "grid", "Cells or merged ranges overlap.");
                            Check(mergeSlots.Count <= 500_000, "limit", "The worksheet exceeds the merged-cell budget.");
                        }
                }
                WriteCell(writer, cell);
                Check(output.Length <= CompoundFileWriter.MaxBytes, "limit", "The workbook exceeds the output byte budget.");
            }
        }
        for (int start = 0; start < merges.Count; start += 1027)
        {
            int count = Math.Min(1027, merges.Count - start);
            Record(writer, 0x00e5, b =>
            {
                b.Write((ushort)count);
                for (int i = start; i < start + count; i++)
                {
                    SpreadsheetCell cell = merges[i];
                    b.Write((ushort)cell.Address.Row); b.Write((ushort)(cell.Address.Row + cell.RowSpan - 1));
                    b.Write((ushort)cell.Address.Column); b.Write((ushort)(cell.Address.Column + cell.ColumnSpan - 1));
                }
            });
        }
        Record(writer, 0x023e, b =>
        {
            b.Write((ushort)(0x06b4 | (sheet.ShowGridlines ? 2 : 0)));
            b.Write(new byte[16]);
        });
        Record(writer, 0x000a);
        return output.ToArray();
    }

    private void WriteCell(BinaryWriter writer, SpreadsheetCell cell)
    {
        if (cell.Note is not null || cell.Hyperlink is not null)
            Warn("cell-annotations", "Workbook notes or hyperlinks were omitted.");
        int style = ResolveAppearance(cell);
        CellValue value = cell.Value;
        if (value.IsNumber)
        {
            Check(double.IsFinite(value.Number), "number", "A numeric cell contains an invalid value.");
            if (cell.NumberFormat is string pattern && XlsStyles.AnalyzeFormat(pattern).Calendar)
                Check(value.Number is >= 1 and < 2_958_466, "date", "A calendar serial is outside the BIFF8 1900 date range.");
        }
        if (value.IsText)
            ValidateText(value.Text!, 32767);

        if (!string.IsNullOrEmpty(cell.Formula))
        {
            byte[]? tokens = BiffFormulaWriter.Encode(cell.Formula);
            if (tokens is not null && !value.IsEmpty)
            {
                Record(writer, 0x0006, b =>
                {
                    Address(b, cell, style);
                    if (value.IsNumber) b.Write(value.Number);
                    else
                    {
                        b.Write((byte)(value.IsBoolean ? 1 : value.IsError ? 2 : value.Text!.Length == 0 ? 3 : 0));
                        b.Write((byte)0);
                        b.Write(value.IsBoolean ? (byte)(value.Boolean ? 1 : 0) : value.IsError ? Error(value.Error) : (byte)0);
                        b.Write(new byte[3]); b.Write((ushort)0xffff);
                    }
                    b.Write((ushort)0); b.Write(0); b.Write((ushort)tokens.Length); b.Write(tokens);
                });
                if (value.IsText && value.Text!.Length != 0)
                    WriteContinuedUnicode(writer, 0x0207, value.Text);
                return;
            }
            Check(!value.IsEmpty, "formula-cache", "A formula has no saved value and cannot be exported.");
            Warn("formula", "An unsupported formula was omitted and its saved value was retained.");
        }
        if (value.IsText)
        {
            string text = value.Text!;
            if (!_strings.TryGetValue(text, out int index))
            {
                index = _strings.Count;
                _strings.Add(text, index);
                _uniqueStringBytes += 3 + 2L * text.Length;
                Check(_uniqueStringBytes <= CompoundFileWriter.MaxBytes, "limit", "The shared strings exceed the workbook byte budget.");
            }
            _stringCount++;
            Record(writer, 0x00fd, b => { Address(b, cell, style); b.Write(index); });
        }
        else if (value.IsNumber)
            Record(writer, 0x0203, b => { Address(b, cell, style); b.Write(value.Number); });
        else if (value.IsBoolean || value.IsError)
            Record(writer, 0x0205, b =>
            {
                Address(b, cell, style);
                b.Write(value.IsBoolean ? (byte)(value.Boolean ? 1 : 0) : Error(value.Error));
                b.Write((byte)(value.IsError ? 1 : 0));
            });
        else
            Record(writer, 0x0201, b => Address(b, cell, style));
    }

    private static byte Error(FormulaError error) => error switch
    {
        FormulaError.Div0 => 7, FormulaError.Value => 15, FormulaError.Ref => 23, FormulaError.Name => 29,
        FormulaError.Num => 36, FormulaError.NA => 42,
        // #NULL!, for which the model has no name.
        FormulaError.None => 0,
        _ => throw new LegacyWriteException("xls.write.error", "A cell error is outside the BIFF8 error subset."),
    };

    private int ResolveAppearance(SpreadsheetCell cell)
    {
        InlineStyle font = cell.Font;
        if (font != new InlineStyle { FontFamily = font.FontFamily, FontSize = font.FontSize, Bold = font.Bold,
            Italic = font.Italic, Underline = font.Underline, Strikethrough = font.Strikethrough, Foreground = font.Foreground })
        {
            Warn("cell-style", "Advanced cell styling was omitted.");
            font = new InlineStyle { FontFamily = font.FontFamily, FontSize = font.FontSize, Bold = font.Bold,
                Italic = font.Italic, Underline = font.Underline, Strikethrough = font.Strikethrough, Foreground = font.Foreground };
        }
        Register(_fonts, font, _fonts.Count >= 4 ? _fonts.Count + 1 : _fonts.Count);
        int format = 0;
        if (!string.IsNullOrEmpty(cell.NumberFormat) && !cell.NumberFormat.Equals("General", StringComparison.OrdinalIgnoreCase))
        {
            ValidateText(cell.NumberFormat, 255);
            format = Register(_formats, cell.NumberFormat, _formats.Count + 164);
        }
        int alignment = cell.Alignment switch
        {
            TextAlignment.Center => 2, TextAlignment.Right => 3, TextAlignment.Justify => 5, _ => 1,
        };
        int vertical = cell.VerticalAlignment switch
        {
            CellVerticalAlignment.Center => 1, CellVerticalAlignment.Bottom => 2, _ => 0,
        };
        int horizontalAndVertical = alignment | (cell.WrapText ? 8 : 0) | vertical << 4;
        uint borders = Line(cell.Borders.Left) | Line(cell.Borders.Right) << 4
            | Line(cell.Borders.Top) << 8 | Line(cell.Borders.Bottom) << 12
            | (uint)Color(cell.Borders.Left.Color, 64) << 16 | (uint)Color(cell.Borders.Right.Color, 64) << 23;
        uint borderColors = (uint)Color(cell.Borders.Top.Color, 64) | (uint)Color(cell.Borders.Bottom.Color, 64) << 7;
        if (cell.Borders.DiagonalDown.IsVisible || cell.Borders.DiagonalUp.IsVisible)
            Warn("cell-style", "Diagonal borders were omitted.");
        int fill = Color(cell.Shading, 64);
        if (fill != 64)
            borderColors |= 1u << 26;
        return Register(_appearances, new Appearance(_fonts[font], format, horizontalAndVertical, borders, borderColors, fill),
            16 + _appearances.Count);
    }

    private int Register<T>(Dictionary<T, int> map, T key, int next) where T : notnull
    {
        if (map.TryGetValue(key, out int value))
            return value;
        Check(next < 4096, "style-limit", "The workbook exceeds its BIFF8 style budget.");
        map.Add(key, next);
        return next;
    }

    private uint Line(TableBorder border)
    {
        if (!border.IsVisible)
            return 0;
        if (border.Style is not (TableBorderStyle.Solid or TableBorderStyle.Dashed or TableBorderStyle.Dotted or TableBorderStyle.Double))
            Warn("cell-style", "A border style was simplified.");
        return border.Style switch
        {
            TableBorderStyle.Dashed => 3, TableBorderStyle.Dotted => 4, TableBorderStyle.Double => 6,
            _ => border.Width >= 2 ? 5u : border.Width >= 1 ? 2u : 1u,
        };
    }

    private int Color(BColor color, int fallback)
    {
        if (color.IsEmpty || color.A == 0)
            return fallback;
        for (int i = 8; i < 64; i++)
            if (color == SpreadsheetIndexedPalette.Get(i))
                return i;
        Warn("palette", "Colors outside the BIFF8 preview palette were omitted.");
        return fallback;
    }

    private void WriteFont(BinaryWriter writer, InlineStyle font)
    {
        string name = font.FontFamily ?? "Arial";
        ValidateText(name, 31);
        double size = Math.Round((font.FontSize ?? 10) * 20);
        Check(double.IsFinite(size) && size is >= 20 and <= 8191, "font", "A font size is outside the BIFF8 range.");
        Record(writer, 0x0031, b =>
        {
            b.Write((ushort)size); b.Write((ushort)((font.Italic ? 2 : 0) | (font.Strikethrough ? 8 : 0)));
            b.Write((ushort)Color(font.Foreground, 0x7fff)); b.Write((ushort)(font.Bold ? 700 : 400)); b.Write((ushort)0);
            b.Write((byte)(font.Underline ? 1 : 0)); b.Write(new byte[3]); Unicode(b, name, shortLength: true);
        });
    }

    private static void WriteXf(BinaryWriter writer, Appearance appearance, bool style) => Record(writer, 0x00e0, b =>
    {
        b.Write((ushort)appearance.Font); b.Write((ushort)appearance.Format);
        b.Write((ushort)(style ? 0xfff5 : 0x0001)); b.Write((byte)(appearance == default ? 0x20 : appearance.Alignment));
        b.Write((byte)0); b.Write((byte)0); b.Write((byte)(style ? 0 : 0xfc));
        b.Write(appearance.Borders); b.Write(appearance.BorderColors);
        b.Write((ushort)(0x2080 | (appearance == default ? 64 : appearance.Fill)));
    });

    private void WriteSst(BinaryWriter writer)
    {
        using var pending = new MemoryStream();
        using var data = new BinaryWriter(pending);
        data.Write(_stringCount);
        data.Write(_strings.Count);
        int record = 0x00fc;
        foreach (string text in _strings.Keys)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            if (MaxRecord - pending.Length < 5)
                Flush();
            data.Write((ushort)text.Length);
            data.Write((byte)1);
            AddCharacters(pending, text, Flush);
        }
        Flush();

        void Flush()
        {
            Record(writer, record, pending.ToArray());
            record = 0x003c;
            pending.SetLength(0);
        }
    }

    private static void WriteContinuedUnicode(BinaryWriter writer, int record, string text)
    {
        using var pending = new MemoryStream();
        using var data = new BinaryWriter(pending);
        data.Write((ushort)text.Length);
        data.Write((byte)1);
        AddCharacters(pending, text, Flush);
        Flush();

        void Flush()
        {
            Record(writer, record, pending.ToArray());
            record = 0x003c;
            pending.SetLength(0);
        }
    }

    private static void AddCharacters(MemoryStream pending, string text, Action flush)
    {
        for (int start = 0; start < text.Length;)
        {
            int count = Math.Min(text.Length - start, (int)(MaxRecord - pending.Length) / 2);
            if (count > 0 && start + count < text.Length && char.IsHighSurrogate(text[start + count - 1]))
                count--;
            if (count > 0)
            {
                pending.Write(Encoding.Unicode.GetBytes(text.Substring(start, count)));
                start += count;
            }
            if (start < text.Length)
            {
                flush();
                pending.WriteByte(1);
            }
        }
    }

    private static void ValidateText(string text, int limit)
    {
        Check(text.Length <= limit && !text.Contains('\0'), "string", "A workbook string exceeds its length or character limits.");
        for (int i = 0; i < text.Length; i++)
            if (char.IsSurrogate(text[i]))
                Check(char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[++i]),
                    "string", "A workbook string contains incomplete Unicode.");
    }

    private static void Bof(BinaryWriter writer, int type) => Record(writer, 0x0809, b =>
    {
        b.Write((ushort)0x0600); b.Write((ushort)type); b.Write((ushort)0x0dbb); b.Write((ushort)0x07cc);
        b.Write(0x41); b.Write(6);
    });
    private static void Address(BinaryWriter b, SpreadsheetCell cell, int style)
    {
        b.Write((ushort)cell.Address.Row); b.Write((ushort)cell.Address.Column); b.Write((ushort)style);
    }
    private static void Unicode(BinaryWriter b, string text, bool shortLength = false)
    {
        if (shortLength) b.Write((byte)text.Length);
        else b.Write((ushort)text.Length);
        b.Write((byte)1);
        b.Write(Encoding.Unicode.GetBytes(text));
    }
    private static void Record(BinaryWriter writer, int type, Action<BinaryWriter>? content = null)
    {
        using var data = new MemoryStream();
        using var binary = new BinaryWriter(data);
        content?.Invoke(binary);
        Record(writer, type, data.ToArray());
    }
    private static void Record(BinaryWriter writer, int type, byte[] bytes)
    {
        Check(bytes.Length <= MaxRecord, "limit", "A BIFF8 record exceeds its byte limit.");
        writer.Write((ushort)type); writer.Write((ushort)bytes.Length); writer.Write(bytes);
    }
    private void Warn(string code, string message) => _warnings.Warn(code, message);

    private static void Check(bool condition, string code, string message) =>
        LegacyWriteDiagnostics.Check("xls.write.", condition, code, message);
    private readonly record struct Appearance(int Font, int Format, int Alignment, uint Borders, uint BorderColors, int Fill);
}
