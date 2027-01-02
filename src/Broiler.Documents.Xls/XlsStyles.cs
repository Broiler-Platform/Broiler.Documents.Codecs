using System;
using System.Collections.Generic;
using System.Globalization;
using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Xls;

internal sealed class XlsStyles(XlsDiagnostics diagnostics)
{
    private const int MaxStyles = 4096;
    private readonly List<InlineStyle> _fonts = [];
    private readonly List<CellStyle> _styles = [];
    private readonly Dictionary<int, string> _formats = [];
    private BColor[]? _palette;

    // Fonts and colors can appear independently of a referenced XF. Store the
    // indexed foreground separately until the workbook palette is known.
    private readonly List<int> _fontColors = [];

    /// <summary>The widest digit of the workbook's standard font, which is its first. Column widths count in it.</summary>
    public double DigitWidth => _fonts.Count == 0
        ? SpreadsheetColumnWidth.DefaultMaximumDigitWidth
        : SpreadsheetColumnWidth.DigitWidth(_fonts[0].FontFamily, _fonts[0].FontSize);

    public void ReadFont(BiffCursor cursor, XlsBudget budget)
    {
        if (_fonts.Count >= MaxStyles)
            throw XlsBudget.Limit();
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Require(data, 16, cursor.Offset);
        int flags = BiffBytes.U16(data, 2);
        int size = BiffBytes.U16(data, 0);
        int color = BiffBytes.U16(data, 4);
        int weight = BiffBytes.U16(data, 6);
        byte underline = data[10];
        if ((flags & 0x00F0) != 0 || BiffBytes.U16(data, 8) != 0 || underline is not (0 or 1))
            WarnStyle(cursor.Offset);

        var names = new BiffStrings(cursor, budget, data[14..]);
        string name = names.ReadShort();
        names.CheckEnd();
        _fonts.Add(new InlineStyle
        {
            FontFamily = name.Length == 0 ? null : name,
            FontSize = size > 0 ? size / 20f : null,
            Bold = weight >= 700,
            Italic = (flags & 2) != 0,
            Strikethrough = (flags & 8) != 0,
            Underline = underline != 0,
        });
        _fontColors.Add(color);
    }

    public void ReadFormat(BiffCursor cursor, XlsBudget budget)
    {
        if (_formats.Count >= MaxStyles)
            throw XlsBudget.Limit();
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Require(data, 5, cursor.Offset);
        int id = BiffBytes.U16(data, 0);
        if (BiffBytes.U16(data, 2) > 255)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 format string exceeds its character range.");
        var code = new BiffStrings(cursor, budget, data[2..]);
        string format = code.Read();
        code.CheckEnd();
        if (_formats.TryGetValue(id, out string? old) && old != format)
            throw new BiffFormatException(cursor.Offset, "Conflicting BIFF8 number formats share an identifier.");
        _formats[id] = format;
    }

    public void ReadPalette(BiffCursor cursor)
    {
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Require(data, 2, cursor.Offset);
        int count = BiffBytes.U16(data, 0);
        if (_palette is not null || count is < 1 or > 56)
            throw new BiffFormatException(cursor.Offset, "The BIFF8 indexed palette is invalid.");
        BiffBytes.Exact(data, 2 + count * 4, cursor.Offset);

        _palette = new BColor[count];
        for (int i = 0; i < _palette.Length; i++)
        {
            int offset = 2 + i * 4;
            _palette[i] = new BColor(data[offset], data[offset + 1], data[offset + 2]);
        }
    }

    public void ReadXf(BiffCursor cursor)
    {
        if (_styles.Count >= MaxStyles)
            throw XlsBudget.Limit();
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Exact(data, 20, cursor.Offset);
        _styles.Add(new CellStyle(BiffBytes.U16(data, 0), BiffBytes.U16(data, 2), data[6], data[7], data[8],
            BiffBytes.U32(data, 10), BiffBytes.U32(data, 14), BiffBytes.U16(data, 18)));
    }

    public bool IsDefaultXf(int index)
    {
        if (index is 0 or 15)
            return true;
        if ((uint)index >= (uint)_styles.Count)
            return false;

        CellStyle xf = _styles[index];
        if (xf.NumberFormat != 0 || xf.Alignment is not (0 or 0x20) || xf.Rotation != 0 ||
            xf.AlignmentOptions != 0 || xf.BorderLines != 0 || xf.BorderColors != 0)
        {
            return false;
        }

        int fontIndex = xf.Font < 4 ? xf.Font : xf.Font - 1;
        return xf.Font == 0 && (_fonts.Count == 0 || (_fonts[fontIndex] with { FontFamily = null, FontSize = null } == InlineStyle.Default));
    }

    public Appearance Resolve(int index, long offset)
    {
        if (index >= _styles.Count)
        {
            if (index != 0 || _styles.Count != 0)
                WarnStyle(offset);
            return Appearance.Default;
        }

        CellStyle xf = _styles[index];
        int horizontal = xf.Alignment & 7;
        int vertical = (xf.Alignment >> 4) & 7;
        int pattern = (int)(xf.BorderColors >> 26);
        if (horizontal is 4 or 6 or 7 || vertical >= 3 || xf.Rotation != 0
            || xf.AlignmentOptions != 0 || (xf.Alignment & 0x80) != 0 || pattern > 1
            || (xf.BorderLines >> 30) != 0 || (xf.BorderColors & 0x03FFE000) >> 14 != 0)
            WarnStyle(offset);

        InlineStyle font = InlineStyle.Default;
        int fontIndex = xf.Font < 4 ? xf.Font : xf.Font - 1;
        if (xf.Font != 4 && fontIndex < _fonts.Count)
            font = _fonts[fontIndex] with { Foreground = Color(_fontColors[fontIndex], offset) };
        else if (xf.Font != 0 || _fonts.Count != 0)
            WarnStyle(offset);

        string? format = _formats.GetValueOrDefault(xf.NumberFormat) ?? SpreadsheetNumberFormats.ResolveBuiltIn(xf.NumberFormat, includeGeneral: false);
        if (format is null && xf.NumberFormat != 0)
            WarnNumber(offset);

        return new Appearance(
            font, horizontal, vertical switch { 0 => CellVerticalAlignment.Top, 1 => CellVerticalAlignment.Center, _ => CellVerticalAlignment.Bottom },
            (xf.Alignment & 8) != 0, format, pattern == 1 ? Color(xf.Fill & 0x7F, offset) : default,
            new CellBorders(
                Left: Border((int)xf.BorderLines & 15, (int)(xf.BorderLines >> 16) & 127, offset),
                Right: Border((int)(xf.BorderLines >> 4) & 15, (int)(xf.BorderLines >> 23) & 127, offset),
                Top: Border((int)(xf.BorderLines >> 8) & 15, (int)xf.BorderColors & 127, offset),
                Bottom: Border((int)(xf.BorderLines >> 12) & 15, (int)(xf.BorderColors >> 7) & 127, offset)));
    }

    public (CellValue Value, string Text) Display(CellValue value, string? format, bool use1904, long offset)
    {
        if (value.IsText)
            return (value, value.Text!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        if (!value.IsNumber || string.IsNullOrEmpty(format))
            return (value, value.Format());

        (bool calendar, bool clock, bool elapsed, bool recognized) = SpreadsheetNumberFormats.AnalyzeFormat(format);
        double serial = value.Number;
        if (calendar && use1904)
        {
            serial = SpreadsheetNumberFormats.Normalize1904Serial(serial);
            value = CellValue.FromNumber(serial);
        }

        if (calendar)
        {
            if (serial is >= 60 and < 61)
            {
                diagnostics.Warn("xls.date.serial-60", "The fictitious 1900 leap day was retained as a numeric serial.", offset);
                return (value, value.Format());
            }

            var date = CellDateSerial.FromSerial(SpreadsheetNumberFormats.ToShow(serial));
            if (date == DateTime.MinValue || date == DateTime.MaxValue)
            {
                WarnNumber(offset);
                return (value, value.Format());
            }
            return (value, date.ToString(clock ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (elapsed)
        {
            if (!string.Equals(format, "[h]:mm:ss", StringComparison.OrdinalIgnoreCase) || Math.Abs(serial) > 1e8)
            {
                WarnNumber(offset);
                return (value, value.Format());
            }

            long seconds = (long)Math.Round(Math.Abs(serial) * 86400);
            return (value, string.Create(CultureInfo.InvariantCulture,
                $"{(serial < 0 ? "-" : "")}{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"));
        }

        if (recognized)
        {
            try { return (value, CellNumberFormatter.Format(clock ? CellValue.FromNumber(SpreadsheetNumberFormats.ToShow(serial)) : value, format).Text); }
            catch (FormatException) { /* Keep the underlying typed value. */ }
            catch (ArgumentException) { /* Keep the underlying typed value. */ }
        }
        WarnNumber(offset);
        return (value, value.Format());
    }

    internal static (bool Calendar, bool Clock, bool Elapsed, bool Recognized) AnalyzeFormat(string format) =>
        SpreadsheetNumberFormats.AnalyzeFormat(format);

    private BColor Color(int index, long offset)
    {
        if (index is 0x40 or 0x7FFF)
            return default;
        if (index == 0x41)
            return new BColor(255, 255, 255);
        if (index is >= 8 && _palette is { } palette && index - 8 < palette.Length)
            return palette[index - 8];
        if (index < 64)
            return SpreadsheetIndexedPalette.Get(index);

        WarnStyle(offset);
        return default;
    }

    private TableBorder Border(int style, int colorIndex, long offset)
    {
        if (style == 0)
            return TableBorder.None;
        BColor color = Color(colorIndex, offset);
        if (color.IsEmpty)
            color = new BColor(0, 0, 0);
        if (style > 7)
            WarnStyle(offset);
        return style switch
        {
            2 => new TableBorder(color, 1.5),
            3 or 9 or 11 or 13 => TableBorder.Dashed(color),
            4 or 7 => TableBorder.Dotted(color),
            5 => new TableBorder(color, 2.25),
            6 => TableBorder.Double(color),
            8 or 10 or 12 => TableBorder.Dashed(color, 1.5),
            _ => TableBorder.Solid(color),
        };
    }

    public void WarnStyle(long offset) =>
        diagnostics.Warn("xls.style.omitted", "A BIFF8 formatting property was flattened or omitted.", offset);

    private void WarnNumber(long offset) =>
        diagnostics.Warn("xls.number-format.omitted", "A number format could not be represented or displayed. Stored cell values were retained.", offset);

    private readonly record struct CellStyle(int Font, int NumberFormat, byte Alignment, byte Rotation, byte AlignmentOptions,
        uint BorderLines, uint BorderColors, int Fill);

    internal readonly record struct Appearance(InlineStyle Font, int Horizontal, CellVerticalAlignment Vertical,
        bool Wrap, string? NumberFormat, BColor Shading, CellBorders Borders)
    {
        public static Appearance Default => new(InlineStyle.Default, 0, CellVerticalAlignment.Bottom, false, null, default, default);
        public TextAlignment Alignment(CellValue value) => Horizontal switch
        {
            2 => TextAlignment.Center, 3 => TextAlignment.Right, 5 => TextAlignment.Justify,
            0 when value.IsNumber => TextAlignment.Right,
            0 when value.IsBoolean || value.IsError => TextAlignment.Center,
            _ => TextAlignment.Left,
        };
    }
}
