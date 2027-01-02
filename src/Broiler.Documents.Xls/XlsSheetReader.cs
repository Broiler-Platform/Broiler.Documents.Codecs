using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Xls;

internal sealed class XlsSheetReader(
    BiffCursor cursor, IReadOnlyList<string>? strings, XlsStyles styles, bool date1904, XlsBudget budget, XlsDiagnostics diagnostics)
{
    private const int Columns = 256;
    private readonly Dictionary<int, InputCell> _cells = [];
    private readonly Dictionary<int, RowInfo> _rows = [];
    private readonly Dictionary<int, Merge> _merges = [];
    private readonly HashSet<int> _mergeSlots = [];
    private readonly SpreadsheetColumn?[] _columns = new SpreadsheetColumn?[Columns];
    private int _height;
    private int _width;
    private double? _defaultRowHeight;
    private double? _defaultWidth;
    private double? _standardWidth;
    private bool _defaultHidden;
    private bool _summaryRowsBelow = true;
    private bool _summaryColumnsRight = true;
    private bool _gridlines = true;

    public static SpreadsheetWorksheet? Read(string name, BiffCursor cursor, IReadOnlyList<string>? strings,
        XlsStyles styles, bool date1904, XlsBudget budget, XlsDiagnostics diagnostics) =>
        new XlsSheetReader(cursor, strings, styles, date1904, budget, diagnostics).Read(name);

    private SpreadsheetWorksheet? Read(string name)
    {
        cursor.ReadBof(0x0010);
        bool hasFlags = false;
        while (true)
        {
            BiffType type = cursor.Read();
            ReadOnlySpan<byte> data = cursor.Data;
            long offset = cursor.Offset;
            switch (type)
            {
                case BiffType.Eof:
                    BiffBytes.Exact(data, 0, offset);
                    if (!hasFlags)
                        throw new BiffFormatException(offset, "The BIFF8 worksheet is missing its sheet flags.");
                    cursor.CheckPadding();
                    return Project(name);
                case BiffType.WorksheetFlags:
                    BiffBytes.Exact(data, 2, offset);
                    if (hasFlags)
                        throw new BiffFormatException(offset, "The BIFF8 worksheet repeats its sheet flags.");
                    int flags = BiffBytes.U16(data, 0);
                    if ((flags & 0x10) != 0)
                        return null;
                    hasFlags = true;
                    _summaryRowsBelow = (flags & 0x40) != 0;
                    // Excel and Calc set the bit for a right-side summary.
                    _summaryColumnsRight = (flags & 0x80) != 0;
                    if ((flags & 0x100) != 0)
                        XlsWorkbookReader.WarnPrint(diagnostics, offset);
                    break;
                case BiffType.LabelSst or BiffType.Label or BiffType.RString or BiffType.Number or BiffType.Rk
                    or BiffType.BoolErr or BiffType.Formula or BiffType.Blank:
                    if (!hasFlags)
                        throw new BiffFormatException(offset, "BIFF8 cell records precede the sheet flags.");
                    ReadCell(type, data, offset);
                    break;
                case BiffType.MulRk or BiffType.MulBlank:
                    if (!hasFlags)
                        throw new BiffFormatException(offset, "BIFF8 cell records precede the sheet flags.");
                    ReadPackedCells(type == BiffType.MulRk, data, offset);
                    break;
                case BiffType.Row:
                    ReadRow(data, offset);
                    break;
                case BiffType.ColumnInfo:
                    ReadColumns(data, offset);
                    break;
                case BiffType.DefaultRowHeight:
                    BiffBytes.Exact(data, 4, offset);
                    int rowFlags = BiffBytes.U16(data, 0);
                    _defaultRowHeight = Height(BiffBytes.U16(data, 2), offset);
                    _defaultHidden = (rowFlags & 2) != 0;
                    break;
                case BiffType.StandardWidth:
                    BiffBytes.Exact(data, 2, offset);
                    _standardWidth = ColumnPoints(BiffBytes.U16(data, 0) / 256d);
                    break;
                case BiffType.DefaultColumnWidth:
                    BiffBytes.Exact(data, 2, offset);
                    int width = BiffBytes.U16(data, 0);
                    if (width > 255)
                        throw new BiffFormatException(offset, "The BIFF8 default column width exceeds its range.");
                    _defaultWidth = SpreadsheetColumnWidth.Default(styles.DigitWidth, width);
                    break;
                case BiffType.Window2:
                    BiffBytes.Require(data, 2, offset);
                    _gridlines = (BiffBytes.U16(data, 0) & 2) != 0;
                    if ((data[0] & 0x40) != 0)
                        styles.WarnStyle(offset);
                    break;
                case BiffType.MergeCells:
                    ReadMerges(data, offset);
                    break;
                case BiffType.Bof:
                    BiffBytes.Exact(data, 16, offset);
                    if (BiffBytes.U16(data, 0) != 0x0600 || BiffBytes.U16(data, 2) != 0x20)
                        throw new BiffFormatException(offset, "Unexpected nested BIFF8 substream in a worksheet.");
                    XlsWorkbookReader.OmitContent(diagnostics, offset);
                    SkipEmbeddedChart();
                    break;
                case BiffType.Dimensions:
                    BiffBytes.Exact(data, 14, offset);
                    break;
                case BiffType.FilePass:
                    throw new BiffFormatException(offset, "The XLS workbook is encrypted or obfuscated.", "xls.protected");
                case BiffType.String or BiffType.Continue:
                    throw new BiffFormatException(offset, "A BIFF8 continuation or formula result has no associated record.");
                case BiffType.ConditionalFormat or BiffType.ConditionalRule or BiffType.ConditionalFormat12
                    or BiffType.ConditionalRule12 or BiffType.Pane:
                    styles.WarnStyle(offset);
                    cursor.SkipContinuations();
                    break;
                case BiffType.Header or BiffType.Footer:
                    if (data.Length > 0)
                    {
                        var text = new BiffStrings(cursor, budget, data);
                        string running = text.Read();
                        if (HasRunningText(running))
                            OmitRunningContent(offset);
                        else if (running.Length > 0)
                            XlsWorkbookReader.WarnPrint(diagnostics, offset);
                        text.CheckEnd();
                    }
                    break;
                case BiffType.HeaderFooter:
                    BiffBytes.Require(data, 38, offset);
                    if (BiffBytes.U16(data, 30) != 0 || BiffBytes.U16(data, 32) != 0
                        || BiffBytes.U16(data, 34) != 0 || BiffBytes.U16(data, 36) != 0)
                        OmitRunningContent(offset);
                    cursor.SkipContinuations();
                    break;
                case BiffType.LeftMargin or BiffType.RightMargin or BiffType.TopMargin or BiffType.BottomMargin
                    or BiffType.HorizontalCenter or BiffType.VerticalCenter or BiffType.PrintSetup:
                    XlsWorkbookReader.WarnPrint(diagnostics, offset);
                    cursor.SkipContinuations();
                    break;
                case BiffType.Drawing:
                    if (!HasOnlyDrawingRoot(data) || cursor.Peek() == BiffType.Continue)
                        XlsWorkbookReader.OmitContent(diagnostics, offset);
                    cursor.SkipContinuations();
                    break;
                case BiffType.Note or BiffType.Object or BiffType.TextObject or BiffType.Hyperlink
                    or BiffType.HyperlinkTooltip or BiffType.Validation or BiffType.ValidationList or BiffType.AutoFilter
                    or BiffType.AutoFilterInfo or BiffType.FilterMode or BiffType.PivotView
                    or BiffType.DataConnectionReference or BiffType.Connection:
                    XlsWorkbookReader.OmitContent(diagnostics, offset);
                    cursor.SkipContinuations();
                    break;
                default:
                    cursor.SkipContinuations();
                    break;
            }
        }
    }

    private void ReadCell(BiffType type, ReadOnlySpan<byte> data, long offset)
    {
        BiffBytes.Require(data, 6, offset);
        int row = BiffBytes.U16(data, 0);
        int column = BiffBytes.U16(data, 2);
        int style = BiffBytes.U16(data, 4);
        string? formula = null;
        CellValue value;
        switch (type)
        {
            case BiffType.Number:
                BiffBytes.Exact(data, 14, offset);
                value = BiffValues.Number(BiffBytes.Double(data, 6), offset);
                break;
            case BiffType.Rk:
                BiffBytes.Exact(data, 10, offset);
                value = BiffValues.Number(BiffValues.Rk(BiffBytes.I32(data, 6)), offset);
                break;
            case BiffType.Blank:
                BiffBytes.Exact(data, 6, offset);
                value = CellValue.Empty;
                break;
            case BiffType.BoolErr:
                BiffBytes.Exact(data, 8, offset);
                value = data[7] switch
                {
                    0 => BiffValues.Boolean(data[6], offset),
                    1 => BiffValues.Error(data[6], offset, diagnostics),
                    _ => throw new BiffFormatException(offset, "A BIFF8 BOOLERR record has an invalid discriminator."),
                };
                break;
            case BiffType.LabelSst:
                BiffBytes.Exact(data, 10, offset);
                if (strings is null)
                    throw new BiffFormatException(offset, "The BIFF8 workbook is missing its required shared string table.", "xls.sst.missing");
                uint index = BiffBytes.U32(data, 6);
                if (index >= strings.Count)
                    throw new BiffFormatException(offset, "A cell's BIFF8 shared string index is outside the table.");
                value = CellValue.FromText(strings[(int)index]);
                break;
            case BiffType.Formula:
                (value, formula) = BiffValues.ReadFormula(cursor, budget, diagnostics);
                break;
            default:
                var text = new BiffStrings(cursor, budget, data[6..]);
                value = CellValue.FromText(type == BiffType.RString ? text.ReadLegacyRichString(diagnostics) : text.Read());
                text.CheckEnd();
                break;
        }

        AddCell(row, column, new InputCell(value, formula, style, offset));
    }

    private void ReadPackedCells(bool numbers, ReadOnlySpan<byte> data, long offset)
    {
        BiffBytes.Require(data, 6, offset);
        int first = BiffBytes.U16(data, 2);
        int last = BiffBytes.U16(data, data.Length - 2);
        int length = numbers ? 6 : 2;
        if (first > last || last >= Columns || data.Length != 6 + (last - first + 1) * length)
            throw new BiffFormatException(offset, "A BIFF8 packed cell range is invalid.");
        int row = BiffBytes.U16(data, 0);
        for (int col = first, pos = 4; col <= last; col++, pos += length)
        {
            int style = BiffBytes.U16(data, pos);
            CellValue value = numbers ? BiffValues.Number(BiffValues.Rk(BiffBytes.I32(data, pos + 2)), offset) : CellValue.Empty;
            AddCell(row, col, new InputCell(value, null, style, offset));
        }
    }

    private void AddCell(int row, int column, InputCell cell)
    {
        if (column >= Columns)
            throw new BiffFormatException(cell.Offset, "A cell exceeds the BIFF8 worksheet column range.");

        int key = Key(row, column);
        if (_cells.TryGetValue(key, out InputCell old))
        {
            if (old with { Offset = cell.Offset } != cell)
                throw new BiffFormatException(cell.Offset, "Conflicting BIFF8 cell records share an address.");
            return;
        }
        budget.CellRecord();
        _cells.Add(key, cell);
        _height = Math.Max(_height, row + 1);
        _width = Math.Max(_width, column + 1);
    }

    private void ReadRow(ReadOnlySpan<byte> data, long offset)
    {
        BiffBytes.Exact(data, 16, offset);
        int row = BiffBytes.U16(data, 0);
        byte flags = data[12];
        var properties = new RowInfo(Height(BiffBytes.U16(data, 6), offset), (flags & 0x20) != 0, flags & 7, (flags & 0x10) != 0);
        if (!_rows.TryAdd(row, properties) && _rows[row] != properties)
            throw new BiffFormatException(offset, "Conflicting BIFF8 row records share an address.");
        if ((flags & 0x80) != 0 && !styles.IsDefaultXf(BiffBytes.U16(data, 14) & 0xFFF))
            styles.WarnStyle(offset);
        _height = Math.Max(_height, row + 1);
    }

    private void ReadColumns(ReadOnlySpan<byte> data, long offset)
    {
        BiffBytes.Exact(data, 12, offset);
        int first = BiffBytes.U16(data, 0);
        int last = BiffBytes.U16(data, 2);
        if (first > last || first > Columns || last > Columns)
            throw new BiffFormatException(offset, "A BIFF8 column range is invalid.");
        int flags = BiffBytes.U16(data, 8);
        double width = ColumnPoints(BiffBytes.U16(data, 4) / 256d);
        if (!styles.IsDefaultXf(BiffBytes.U16(data, 6)) || (flags & 8) != 0)
            styles.WarnStyle(offset);

        // Some exporters include a sentinel column after the BIFF8 grid.
        int end = Math.Min(last + 1, Columns);
        // Excel shows nothing of a column that is 0 wide. It is a hidden one of the usual width here, as from an XLSX.
        for (int col = first; col < end; col++)
            _columns[col] = new SpreadsheetColumn(col, width > 0 ? width : null, (flags & 1) != 0 || width == 0, (flags >> 8) & 7, (flags & 0x1000) != 0);
        if (first < end)
            _width = Math.Max(_width, end);
    }

    private void ReadMerges(ReadOnlySpan<byte> data, long offset)
    {
        BiffBytes.Require(data, 2, offset);
        int count = BiffBytes.U16(data, 0);
        BiffBytes.Exact(data, 2 + count * 8, offset);

        for (int at = 2; at < data.Length; at += 8)
        {
            int firstRow = BiffBytes.U16(data, at);
            int lastRow = BiffBytes.U16(data, at + 2);
            int firstColumn = BiffBytes.U16(data, at + 4);
            int lastColumn = BiffBytes.U16(data, at + 6);
            if (firstRow > lastRow || firstColumn > lastColumn || lastColumn >= Columns)
                throw new BiffFormatException(offset, "A BIFF8 merged range has invalid coordinates.");

            int rows = lastRow - firstRow + 1;
            int cols = lastColumn - firstColumn + 1;
            if (rows * cols == 1)
                continue;
            budget.MergeSlots(rows * cols);
            for (int row = firstRow; row <= lastRow; row++)
            {
                budget.CheckCancellation();
                for (int col = firstColumn; col <= lastColumn; col++)
                    if (!_mergeSlots.Add(Key(row, col)))
                        throw new BiffFormatException(offset, "BIFF8 merged ranges overlap.");
            }
            _merges.Add(Key(firstRow, firstColumn), new Merge(rows, cols, offset));
            _height = Math.Max(_height, lastRow + 1);
            _width = Math.Max(_width, lastColumn + 1);
        }
    }

    private SpreadsheetWorksheet Project(string name)
    {
        foreach (var (key, merge) in _merges)
        {
            if (!_cells.ContainsKey(key))
                AddCell(key / Columns, key % Columns, new InputCell(CellValue.Empty, null, 0, merge.Offset));
        }

        budget.Rows(_height);
        var rows = new SpreadsheetRow[_height];
        var ordered = _cells.OrderBy(pair => pair.Key).ToArray();
        int index = 0;
        bool hasParagraph = false;

        for (int row = 0; row < rows.Length; row++)
        {
            budget.CheckCancellation();
            List<SpreadsheetCell>? cells = null;
            while (index < ordered.Length && ordered[index].Key / Columns == row)
            {
                var (key, input) = ordered[index++];
                if (_mergeSlots.Contains(key) && !_merges.ContainsKey(key))
                {
                    if (!input.Value.IsEmpty || input.Formula is not null)
                        throw new BiffFormatException(input.Offset, "A BIFF8 merged range covers another populated cell.");
                    if (!styles.IsDefaultXf(input.Style))
                        styles.WarnStyle(input.Offset);
                    continue;
                }

                XlsStyles.Appearance style = styles.Resolve(input.Style, input.Offset);
                var (value, text) = styles.Display(input.Value, style.NumberFormat, date1904, input.Offset);
                string? formula = input.Formula;
                if (date1904 && formula is not null && style.NumberFormat is not null &&
                    SpreadsheetNumberFormats.AnalyzeFormat(style.NumberFormat).Calendar &&
                    !IsEpochPreserving1904DateFormula(formula))
                {
                    formula = null;
                    diagnostics.Omit("xls.formula.unsupported",
                        "A 1904 calendar formula could not be translated to the 1900 date system without changing its recalculated result. Its normalized value was retained.",
                        input.Offset);
                }
                budget.Cell(text);
                hasParagraph = true;
                var merge = _merges.GetValueOrDefault(key);
                (cells ??= []).Add(new SpreadsheetCell(new CellAddress(row, key % Columns), value, formula,
                    style.NumberFormat, text, merge.Columns, merge.Rows, style.Shading)
                {
                    Alignment = style.Alignment(value),
                    VerticalAlignment = style.Vertical,
                    Font = style.Font,
                    Borders = style.Borders,
                    WrapText = style.Wrap,
                });
            }

            RowInfo info = _rows.GetValueOrDefault(row, new RowInfo(_defaultRowHeight, _defaultHidden, 0, false));
            rows[row] = new SpreadsheetRow(row, cells ?? [], info.Height, info.Hidden, info.Outline, info.Collapsed);
        }

        if (!hasParagraph)
            budget.BlankParagraph();

        double? defaultWidth = _standardWidth ?? _defaultWidth;
        SpreadsheetColumn[] columns = _columns.OfType<SpreadsheetColumn>().ToArray();
        IReadOnlyList<double>? widths = defaultWidth.HasValue || columns.Length != 0 ? ColumnWidths(defaultWidth) : null;
        return new SpreadsheetWorksheet(name, rows, widths)
        {
            Columns = columns.Length == 0 ? null : columns,
            ShowGridlines = _gridlines,
            SummaryRowsBelow = _summaryRowsBelow,
            SummaryColumnsRight = _summaryColumnsRight,
        };
    }

    private double[] ColumnWidths(double? defaultWidth)
    {
        var result = new double[_width];
        for (int i = 0; i < result.Length; i++)
            result[i] = _columns[i]?.Width ?? defaultWidth ?? SpreadsheetColumnWidth.Default(styles.DigitWidth);
        return result;
    }

    private void SkipEmbeddedChart()
    {
        int depth = 1;
        while (depth > 0)
        {
            switch (cursor.Read())
            {
                case BiffType.Bof:
                    BiffBytes.Exact(cursor.Data, 16, cursor.Offset);
                    if (++depth > budget.MaxDepth)
                        throw XlsBudget.Limit();
                    break;
                case BiffType.Eof:
                    BiffBytes.Exact(cursor.Data, 0, cursor.Offset);
                    depth--;
                    break;
            }
        }
    }

    private void OmitRunningContent(long offset) =>
        diagnostics.Omit("xls.print.running-content", "Worksheet header or footer text was omitted.", offset);

    // MS-ODRAW §§2.2.13–16, 2.2.39–40 and 2.2.49. Some producers write an
    // OfficeArt drawing containing only its topmost group shape.
    private static bool HasOnlyDrawingRoot(ReadOnlySpan<byte> data) => data.Length == 80
        && IsDrawingRecord(data, 0, 0xF002, 72) && IsDrawingRecord(data, 8, 0xF008, 8)
        && BiffBytes.U32(data, 16) == 1
        && IsDrawingRecord(data, 24, 0xF003, 48) && IsDrawingRecord(data, 32, 0xF004, 40)
        && IsDrawingRecord(data, 40, 0xF009, 16) && IsDrawingRecord(data, 64, 0xF00A, 8)
        && BiffBytes.U32(data, 76) == 5;

    private static bool IsDrawingRecord(ReadOnlySpan<byte> data, int start, int type, uint length) =>
        BiffBytes.U16(data, start + 2) == type && BiffBytes.U32(data, start + 4) == length;

    // Locale-independent print controls can encode a default header with
    // only the sheet name or page number. Literal content is a separate loss.
    private static bool HasRunningText(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
                continue;
            if (text[i] != '&' || ++i == text.Length)
                return true;

            char command = char.ToUpperInvariant(text[i]);
            if (command == '"')
            {
                i = text.IndexOf('"', i + 1);
                if (i < 0)
                    return true;
            }
            else if (char.IsAsciiDigit(command))
            {
                while (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
                    i++;
            }
            else if (!"LCRAPNBDTFSUIEXYH".Contains(command))
            {
                return true;
            }
        }
        return false;
    }

    private static double? Height(int twips, long offset)
    {
        int height = twips & 0x7FFF;
        if (height > 8192)
            throw new BiffFormatException(offset, "A BIFF8 row height exceeds its range.");
        return height == 0 ? null : height / 20d;
    }

    // Standard digit-width approximation in the absence of resolved fonts.
    private double ColumnPoints(double width) => SpreadsheetColumnWidth.ToPoints(width, styles.DigitWidth);

    private bool IsEpochPreserving1904DateFormula(string formula)
    {
        ReadOnlySpan<char> span = formula.AsSpan().Trim();
        if (span.IsEmpty || span[0] != '=')
            return false;
        int pos = 1;
        int dim = ParseDateDimExpr(span, ref pos);
        return pos == span.Length && dim == 1;
    }

    private int ParseDateDimExpr(ReadOnlySpan<char> span, ref int pos)
    {
        if (pos >= span.Length)
            return -1;

        if (span[pos] == '(')
        {
            pos++;
            if (pos < span.Length && span[pos] is '+' or '-')
            {
                char unary = span[pos++];
                int inner = ParseDateDimExpr(span, ref pos);
                if (pos >= span.Length || span[pos] != ')')
                    return -1;
                pos++;
                if (inner == 0)
                    return 0;
                return unary == '+' && inner == 1 ? 1 : -1;
            }

            int left = ParseDateDimExpr(span, ref pos);
            if (left < 0 || pos >= span.Length)
                return -1;
            if (span[pos] == ')')
            {
                pos++;
                return left;
            }
            if (span[pos] == '%' && pos + 1 < span.Length && span[pos + 1] == ')')
            {
                pos += 2;
                return left == 0 ? 0 : -1;
            }

            char op = span[pos++];
            int right = ParseDateDimExpr(span, ref pos);
            if (right < 0 || pos >= span.Length || span[pos] != ')')
                return -1;
            pos++;

            return op switch
            {
                '+' => (left == 1 && right == 0) || (left == 0 && right == 1) ? 1 : (left == 0 && right == 0 ? 0 : -1),
                '-' => left == 1 && right == 0 ? 1 : (left == right && (left is 0 or 1) ? 0 : -1),
                '*' or '/' or '^' => left == 0 && right == 0 ? 0 : -1,
                _ => -1,
            };
        }

        int start = pos;
        if (span[pos] == '$' || char.IsAsciiLetter(span[pos]))
        {
            while (pos < span.Length && (char.IsAsciiLetterOrDigit(span[pos]) || span[pos] == '$'))
                pos++;
            string token = span[start..pos].ToString();
            if (token is "TRUE" or "FALSE")
                return -1;
            if (!CellAddress.TryParse(token, out CellAddress addr) || (uint)addr.Column >= Columns)
                return -1;
            if (!_cells.TryGetValue(Key(addr.Row, addr.Column), out InputCell refCell))
                return -1;
            string? refFmt = styles.Resolve(refCell.Style, refCell.Offset).NumberFormat;
            bool isCal = refFmt is not null && SpreadsheetNumberFormats.AnalyzeFormat(refFmt).Calendar;
            if (!isCal)
                return -1;
            if (refCell.Value.IsNumber && refCell.Value.Number + 1462 < 61)
                return -1;
            return 1;
        }

        if (char.IsAsciiDigit(span[pos]) || span[pos] == '.')
        {
            while (pos < span.Length && (char.IsAsciiDigit(span[pos]) || span[pos] is '.' or 'E' or 'e' or '+' or '-'))
            {
                if (span[pos] is '+' or '-' && span[pos - 1] is not ('E' or 'e'))
                    break;
                pos++;
            }
            return double.TryParse(span[start..pos], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? 0 : -1;
        }

        return -1;
    }

    private static int Key(int row, int col) => row * Columns + col;
    private readonly record struct InputCell(CellValue Value, string? Formula, int Style, long Offset);
    private readonly record struct RowInfo(double? Height, bool Hidden, int Outline, bool Collapsed);
    private readonly record struct Merge(int Rows, int Columns, long Offset);
}
