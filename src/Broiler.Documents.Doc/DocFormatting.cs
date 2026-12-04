using System;
using System.Collections.Generic;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Doc;

internal sealed partial class DocReader
{
    private FormattingRun[] ReadFormattingPages(int index, bool paragraph)
    {
        byte[] plc = Table(index);
        if (plc.Length == 0)
            return [];
        Require(plc.Length >= 4 && (plc.Length - 4) % 8 == 0, "A DOC formatting page index has an invalid size.");
        int pages = (plc.Length - 4) / 8;
        CheckBudget(pages, 16_384);
        var runs = new List<FormattingRun>();
        var seen = new HashSet<uint>();
        for (int i = 0; i < pages; i++)
        {
            _request.CancellationToken.ThrowIfCancellationRequested();
            uint start = U32(plc, i * 4);
            uint end = U32(plc, (i + 1) * 4);
            uint number = U32(plc, (pages + 1 + i) * 4) & 0x003fffff;
            Require(start < end && end <= _word.Length && seen.Add(number), "A DOC formatting page index contains invalid bounds.");
            byte[] page = ReadRange(_word, number * 512L, 512);
            int count = page[511];
            int itemSize = paragraph ? 13 : 1;
            int descriptors = (count + 1) * 4;
            int data = descriptors + count * itemSize;
            Require(count > 0 && data <= 511, "A DOC formatting page has an invalid run count.");
            for (int j = 0; j < count; j++)
            {
                uint from = U32(page, j * 4);
                uint to = U32(page, (j + 1) * 4);
                Require(from <= to && to <= _word.Length, "A DOC formatting run has invalid bounds.");
                uint clippedFrom = Math.Max(from, start);
                uint clippedTo = Math.Min(to, end);
                if (clippedFrom >= clippedTo)
                    continue;

                int at = page[descriptors + j * itemSize] * 2;
                ushort style = 0;
                byte[] properties = [];
                if (at != 0)
                {
                    Require(at >= data && at < 511, "A DOC formatting run points outside its property area.");
                    int size = page[at++];
                    if (paragraph)
                    {
                        size = size == 0 ? Slice(page.AsSpan(0, 511), at++, 1)[0] * 2 : size * 2 - 1;
                        Require(size >= 2, "A DOC paragraph property group lacks its style index.");
                        style = U16(page, at);
                        at += 2;
                        size -= 2;
                    }
                    properties = Slice(page.AsSpan(0, 511), at, size).ToArray();
                }
                runs.Add(new FormattingRun((int)clippedFrom, (int)clippedTo, style, properties));
                Require(runs.Count < 2 || runs[^2].End <= clippedFrom, "DOC formatting runs overlap or are out of order.");
                CheckBudget(runs.Count, 262_144);
            }
        }
        return [.. runs];
    }

    private static FormattingRun Lookup(FormattingRun[] runs, int fc)
    {
        int low = 0;
        int high = runs.Length - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            FormattingRun run = runs[middle];
            if (fc < run.Start)
                high = middle - 1;
            else if (fc >= run.End)
                low = middle + 1;
            else
                return run;
        }
        return new FormattingRun(fc, low < runs.Length ? runs[low].Start : int.MaxValue, 0, []);
    }

    private void ApplyParagraph(ReadOnlySpan<byte> properties, ParagraphProperties target, int depth = 0)
    {
        CheckBudget(depth, _request.Limits.MaxGroupDepth);
        while (NextProperty(ref properties, out ushort op, out ReadOnlySpan<byte> value))
        {
            switch (op)
            {
                case 0x2403:
                case 0x2461:
                    target.Style = target.Style with { Alignment = value[0] switch
                    {
                        1 => TextAlignment.Center, 2 => TextAlignment.Right, 3 or 4 => TextAlignment.Justify, _ => TextAlignment.Left,
                    } };
                    break;
                case 0x2405: target.Style = target.Style with { KeepTogether = value[0] != 0 }; break;
                case 0x2406: target.Style = target.Style with { KeepWithNext = value[0] != 0 }; break;
                case 0x2407: target.Style = target.Style with { PageBreakBefore = value[0] != 0 }; break;
                case 0x2416: target.InTable = value[0] != 0; break;
                case 0x2417: target.RowEnd = value[0] != 0; break;
                case 0x2640:
                case 0x244b: target.Style = target.Style with { HeadingLevel = value[0] < 9 ? value[0] + 1 : null }; break;
                case 0x2441: target.Style = target.Style with { RightToLeft = value[0] != 0 }; break;
                case 0x260a: target.ListLevel = value[0]; break;
                case 0x460b: target.ListIndex = I16(value, 0); break;
                case 0x6649: target.TableDepth = I32(value, 0); break;
                case 0x840e:
                case 0x845e: target.Style = target.Style with { LeftIndent = I16(value, 0) / 20f }; break;
                case 0x840f:
                case 0x845d: target.Style = target.Style with { RightIndent = I16(value, 0) / 20f }; break;
                case 0x8411:
                case 0x8460: target.Style = target.Style with { FirstLineIndent = I16(value, 0) / 20f }; break;
                case 0xa413: target.Style = target.Style with { SpacingBefore = U16(value, 0) / 20f }; break;
                case 0xa414: target.Style = target.Style with { SpacingAfter = U16(value, 0) / 20f }; break;
                case 0x6412: target.Style = ApplyLineSpacing(target.Style, value); break;
                case 0xc60d:
                case 0xc615: target.Style = target.Style with { TabStops = ApplyTabs(target.Style.TabStops, value, op == 0xc615) }; break;
                case 0xd608: target.Grid = ReadRowGrid(value); break;
                case 0x9602:
                    target.Padding = target.Padding with { Left = U16(value, 0) / 20d, Right = U16(value, 0) / 20d };
                    break;
                case 0xd632:
                case 0xd634:
                    var padding = ReadCellPadding(value);
                    if (op == 0xd634)
                        target.Padding = padding.Apply(target.Padding);
                    else
                        (target.CellPadding ??= []).Add(padding);
                    break;
                case 0x6646:
                    Require(depth == 0 && _data is not null, "A DOC external paragraph property group is unavailable.");
                    uint offset = U32(value, 0);
                    int size = U16(ReadRange(_data!, offset, 2), 0);
                    ApplyParagraph(ReadRange(_data!, offset + 2L, size), target, depth + 1);
                    break;
                default:
                    if ((op >> 10 & 7) is 1 or 5 && op is not (0x4600 or 0x2431 or 0x240c or 0x560b or 0x563a))
                        Warn("doc.formatting.paragraph", "Some paragraph or table formatting was omitted.");
                    break;
            }
        }
    }

    private CharacterProperties ApplyCharacter(ReadOnlySpan<byte> properties, CharacterProperties target, InlineStyle basis,
        Styles styles, bool identifyStyle = true)
    {
        while (NextProperty(ref properties, out ushort op, out ReadOnlySpan<byte> value))
        {
            InlineStyle style = target.Style;
            switch (op)
            {
                case 0x0800: target = target with { Deleted = value[0] != 0 }; break;
                case 0x0801: target = target with { Inserted = value[0] != 0 }; break;
                case 0x080a:
                case 0x0856: target = target with { Object = target.Object || value[0] != 0 }; break;
                case 0x0835: style = style with { Bold = Toggle(value[0], basis.Bold, style.Bold) }; break;
                case 0x0836: style = style with { Italic = Toggle(value[0], basis.Italic, style.Italic) }; break;
                case 0x0837: style = style with { Strikethrough = Toggle(value[0], basis.Strikethrough, style.Strikethrough) }; break;
                case 0x083c: style = style with { Hidden = Toggle(value[0], basis.Hidden, style.Hidden) }; break;
                case 0x2a3e:
                    style = style with { Underline = value[0] != 0 };
                    if (value[0] > 1)
                        Warn("doc.formatting.underline", "An underline variant was projected as single underline.");
                    break;
                case 0x2a42: style = style with { Foreground = IndexedColor(value[0]) }; break;
                case 0x4a43:
                    if (U16(value, 0) is > 0 and <= 3276)
                        style = style with { FontSize = U16(value, 0) / 2f };
                    break;
                case 0x4a4f:
                    if (styles.GetFont(U16(value, 0)) is string font)
                        style = style with { FontFamily = font };
                    break;
                case 0x6870:
                    style = style with { Foreground = value[3] == 0 ? BColor.FromArgb(value[0], value[1], value[2]) : default };
                    break;
                case 0x4a30 when identifyStyle:
                    style = ResolveCharacterStyle(styles, U16(value, 0), style);
                    basis = style;
                    break;
                case 0x2a33:
                    style = basis;
                    break;
                default:
                    if ((op >> 10 & 7) == 2 && op is not (0x0806 or 0x4a50 or 0x4a51 or 0x486d or 0x486e or 0x485f or 0x486b or 0x0855
                        or 0x4804 or 0x6805 or 0x6a03 or 0x6a09 or 0x2a34 or 0x2a62))
                        Warn("doc.formatting.character", "Some character formatting was omitted.");
                    break;
            }
            target = target with { Style = style };
        }
        return target;
    }

    private static bool Toggle(byte value, bool basis, bool current) => value switch
    {
        0 => false, 1 => true, 128 => basis, 129 => !basis, _ => current,
    };

    private BColor IndexedColor(byte index)
    {
        int rgb = index switch
        {
            1 => 0x000000, 2 => 0x0000ff, 3 => 0x00ffff, 4 => 0x00ff00,
            5 => 0xff00ff, 6 => 0xff0000, 7 => 0xffff00, 8 => 0xffffff,
            9 => 0x000080, 10 => 0x008080, 11 => 0x008000, 12 => 0x800080,
            13 => 0x800000, 14 => 0x808000, 15 => 0x808080, 16 => 0xc0c0c0, _ => -1,
        };
        if (index > 16)
            Warn("doc.formatting.color", "An unknown foreground color was omitted.");
        return rgb == -1 ? default : BColor.FromArgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static ParagraphStyle ApplyLineSpacing(ParagraphStyle style, ReadOnlySpan<byte> operand)
    {
        short height = I16(operand, 0);
        if (height == 0)
            return style;
        if (I16(operand, 2) != 0)
            return height > 0
                ? style with { LineHeightRule = LineHeightRule.Proportional, LineHeight = 0, LineSpacing = height / 240f }
                : style;
        return style with
        {
            LineHeightRule = height < 0 ? LineHeightRule.Exact : LineHeightRule.AtLeast,
            LineHeight = Math.Abs((int)height) / 20f,
        };
    }

    private ParagraphTabStops ApplyTabs(ParagraphTabStops? previous, ReadOnlySpan<byte> operand, bool withTolerance)
    {
        var tabs = new SortedDictionary<int, ParagraphTabStop>();
        if (previous is not null)
            foreach (ParagraphTabStop tab in previous)
                tabs[(int)Math.Round(tab.Position * 20)] = tab;
        int removed = Slice(operand, 0, 1)[0];
        int at = 1 + removed * (withTolerance ? 4 : 2);
        for (int i = 0; i < removed; i++)
        {
            int position = I16(operand, 1 + 2 * i);
            int tolerance = withTolerance ? U16(operand, 1 + 2 * (i + removed)) : 0;
            if (tolerance == 0)
                tabs.Remove(position);
            else
                foreach (int existing in new List<int>(tabs.Keys))
                    if (Math.Abs(existing - position) <= tolerance)
                        tabs.Remove(existing);
        }
        int added = Slice(operand, at++, 1)[0];
        for (int i = 0; i < added; i++)
        {
            int position = I16(operand, at + i * 2);
            byte descriptor = Slice(operand, at + added * 2 + i, 1)[0];
            int alignment = descriptor & 7;
            if (position < 0 || alignment > 3 || (descriptor >> 3 & 7) != 0)
                Warn("doc.formatting.tabs", "A tab stop or tab leader used unsupported formatting.");
            if (position >= 0 && alignment <= 3)
                tabs[position] = new ParagraphTabStop(position / 20d, (TabAlignment)alignment);
        }
        return new ParagraphTabStops(tabs.Values);
    }

    private bool NextProperty(ref ReadOnlySpan<byte> properties, out ushort op, out ReadOnlySpan<byte> operand)
    {
        op = 0;
        operand = default;
        if (properties.IsEmpty)
            return false;
        CheckBudget(++_propertiesRead, Math.Min(_request.Limits.MaxDocumentBytes, 8_000_000));
        if ((_propertiesRead & 8191) == 0)
            _request.CancellationToken.ThrowIfCancellationRequested();

        op = U16(properties, 0);
        int at = 2;
        int size = (op >> 13) switch { 0 or 1 => 1, 2 or 4 or 5 => 2, 3 => 4, 7 => 3, _ => -1 };
        if (size == -1)
        {
            if (op == 0xd608)
            {
                size = U16(properties, at) - 1;
                at += 2;
            }
            else
            {
                size = Slice(properties, at++, 1)[0];
                if (op == 0xc615 && size == 255)
                {
                    int addedAt = at + 1 + Slice(properties, at, 1)[0] * 4;
                    size = addedAt - at + 1 + Slice(properties, addedAt, 1)[0] * 3;
                }
            }
        }
        operand = Slice(properties, at, size);
        properties = properties[(at + size)..];
        return true;
    }

    private (PageGeometry Geometry, Dictionary<int, byte> Breaks) ReadSections()
    {
        var breaks = new Dictionary<int, byte>();
        byte[] plc = Table(6);
        if (plc.Length == 0)
            return (DefaultPage, breaks);
        Require(plc.Length >= 20 && (plc.Length - 4) % 16 == 0, "The DOC section index has an invalid size.");
        int count = (plc.Length - 4) / 16;
        Require(I32(plc, 0) == 0 && I32(plc, count * 4) == _bodyLength, "The DOC section positions disagree with the main story.");
        CheckBudget(count, _request.Limits.MaxParagraphCount);
        if (count > 1)
            Warn("doc.sections.geometry", "Page geometry after the first section was omitted.");

        PageGeometry page = DefaultPage;
        for (int i = 0; i < count; i++)
        {
            int end = I32(plc, (i + 1) * 4);
            Require(I32(plc, i * 4) < end, "The DOC section positions are not increasing.");
            uint offset = U32(plc, (count + 1) * 4 + i * 12 + 2);
            ReadOnlySpan<byte> properties = offset == uint.MaxValue ? [] :
                ReadRange(_word, offset + 2L, U16(ReadRange(_word, offset, 2), 0));
            byte kind = 2; // The default section break starts the next page.
            while (NextProperty(ref properties, out ushort op, out ReadOnlySpan<byte> value))
            {
                if (op == 0x3009)
                    kind = value[0];
                if (i == 0)
                    page = ApplyGeometry(page, op, value);
                if (op == 0x500b && U16(value, 0) != 0)
                    Loss("doc.sections.columns", "Section columns were omitted.");
            }
            if (i < count - 1)
                breaks.Add(end - 1, kind);
        }
        if (page.IsUsable)
            return (page, breaks);
        Warn("doc.sections.geometry", "Invalid page dimensions were replaced by the Word binary defaults.");
        return (DefaultPage, breaks);
    }

    private static PageGeometry ApplyGeometry(PageGeometry page, ushort op, ReadOnlySpan<byte> value) =>
        op switch
        {
            0xb01f => page with { Width = U16(value, 0) / 20d },
            0xb020 => page with { Height = U16(value, 0) / 20d },
            0xb021 => page with { MarginLeft = U16(value, 0) / 20d },
            0xb022 => page with { MarginRight = U16(value, 0) / 20d },
            0x9023 => page with { MarginTop = Math.Abs((int)I16(value, 0)) / 20d, FixedHeaderHeight = I16(value, 0) < 0 },
            0x9024 => page with { MarginBottom = Math.Abs((int)I16(value, 0)) / 20d, FixedFooterHeight = I16(value, 0) < 0 },
            0xb017 => page with { HeaderDistance = U16(value, 0) / 20d },
            0xb018 => page with { FooterDistance = U16(value, 0) / 20d },
            _ => page,
        };

    internal static PageGeometry DefaultPage { get; } = new(612, 792, 90, 90, 72, 72, 36, 36);

    private readonly record struct FormattingRun(int Start, int End, ushort Style, byte[] Properties);
    private readonly record struct CharacterProperties(InlineStyle Style, bool Deleted = false, bool Inserted = false, bool Object = false);

    private sealed class ParagraphProperties
    {
        internal ParagraphStyle Style = ParagraphStyle.Default;
        internal int ListIndex;
        internal int ListLevel;
        internal bool InTable;
        internal bool RowEnd;
        internal int TableDepth;
        internal RowGrid? Grid;
        internal TableCellPadding Padding = new(DocumentTable.DefaultCellPadding, 0, DocumentTable.DefaultCellPadding, 0);
        internal List<CellPaddingChange>? CellPadding;
    }
}
