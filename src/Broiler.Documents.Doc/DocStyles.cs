using System;
using System.Collections.Generic;
using Broiler.Documents.Model;

namespace Broiler.Documents.Doc;

internal sealed partial class DocReader
{
    private Styles ReadStyles()
    {
        byte[] bytes = Table(1);
        string?[] fonts = ReadFonts();
        if (bytes.Length == 0)
            return new Styles([], fonts, default);

        int headerSize = U16(bytes, 0);
        ReadOnlySpan<byte> header = Slice(bytes, 2, headerSize);
        int count = U16(header, 0);
        int baseLength = U16(header, 2);
        Require(baseLength >= 10, "The DOC style header has an invalid size.");
        CheckBudget(count, 4096);
        var records = new StyleRecord?[count];
        int at = 2 + headerSize;
        var defaultInline = new InlineStyle { FontFamily = header.Length >= 14 && U16(header, 12) < fonts.Length
            ? fonts[U16(header, 12)] : null };
        for (int i = 0; i < count; i++)
        {
            int size = U16(bytes, at);
            at += 2;
            ReadOnlySpan<byte> record = Slice(bytes, at, size);
            at += size;
            if (size == 0)
                continue;
            int builtin = U16(record, 0) & 0xfff;
            int type = U16(record, 2) & 0xf;
            int parent = U16(record, 2) >> 4;
            int groups = U16(record, 4) & 0xf;
            int nameLength = U16(record, baseLength);
            int data = baseLength + 2 + nameLength * 2;
            Require(U16(record, data) == 0, "A DOC style name is unterminated.");
            data += 2;
            byte[] paragraph = [];
            byte[] character = [];
            for (int j = 0; j < groups; j++)
            {
                int propertyLength = U16(record, data);
                data += 2;
                ReadOnlySpan<byte> property = Slice(record, data, propertyLength);
                if (type == 1 && j == 0 && propertyLength >= 2)
                    paragraph = property[2..].ToArray();
                if ((type == 1 && j == 1) || (type == 2 && j == 0))
                    character = property.ToArray();
                data += propertyLength + (propertyLength & 1);
            }
            records[i] = new StyleRecord(builtin, type, parent, paragraph, character);
        }
        return new Styles(records, fonts, defaultInline);
    }

    private string?[] ReadFonts()
    {
        byte[] bytes = Table(15);
        if (bytes.Length == 0)
            return [];
        int count = U16(bytes, 0);
        CheckBudget(count, 4096);
        Require(U16(bytes, 2) == 0, "The DOC font table has unexpected record extensions.");
        var fonts = new string?[count];
        int at = 4;
        for (int i = 0; i < count; i++)
        {
            int size = Slice(bytes, at++, 1)[0];
            ReadOnlySpan<byte> entry = Slice(bytes, at, size);
            at += size;
            int start = 39;
            int end = start;
            while (U16(entry, end) != 0)
                end += 2;
            if (end > start)
                fonts[i] = Utf16(entry[start..end]);
        }
        return fonts;
    }

    private InlineStyle ResolveParagraphStyle(Styles styles, int index, ParagraphProperties target)
    {
        InlineStyle inline = styles.Default;
        foreach (StyleRecord record in Inheritance(styles, index, 1))
        {
            if (record.Builtin is >= 1 and <= 9)
                target.Style = target.Style with { HeadingLevel = record.Builtin };
            ApplyParagraph(record.Paragraph, target);
            inline = ApplyCharacter(record.Character, new CharacterProperties(inline), inline, styles, false).Style;
        }
        return inline;
    }

    private InlineStyle ResolveCharacterStyle(Styles styles, int index, InlineStyle inline)
    {
        foreach (StyleRecord record in Inheritance(styles, index, 2))
            inline = ApplyCharacter(record.Character, new CharacterProperties(inline), inline, styles, false).Style;
        return inline;
    }

    private StyleRecord[] Inheritance(Styles styles, int index, int type)
    {
        Dictionary<int, StyleRecord[]> cache = type == 1 ? styles.ParagraphChains : styles.CharacterChains;
        if (cache.TryGetValue(index, out StyleRecord[]? cached))
            return cached;

        var inherited = new List<StyleRecord>();
        var seen = new HashSet<int>();
        int current = index;
        while (current != 0xfff && (uint)current < (uint)styles.Records.Length && styles.Records[current] is StyleRecord record)
        {
            Require(seen.Add(current), "The DOC style hierarchy contains a cycle.");
            CheckBudget(seen.Count, _request.Limits.MaxGroupDepth);
            if (record.Type != type)
                break;
            inherited.Add(record);
            current = record.Parent;
        }
        inherited.Reverse();
        StyleRecord[] chain = [.. inherited];
        cache[index] = chain;
        return chain;
    }

    private sealed record Styles(StyleRecord?[] Records, string?[] Fonts, InlineStyle Default)
    {
        internal Dictionary<int, StyleRecord[]> ParagraphChains { get; } = [];
        internal Dictionary<int, StyleRecord[]> CharacterChains { get; } = [];
        internal string? GetFont(int index) => (uint)index < (uint)Fonts.Length ? Fonts[index] : null;
    }

    private sealed record StyleRecord(int Builtin, int Type, int Parent, byte[] Paragraph, byte[] Character);

    private ListProjection?[] ReadLists()
    {
        byte[] headers = Table(73);
        byte[] overrides = Table(74);
        if (headers.Length == 0 || overrides.Length == 0)
            return [];

        int count = U16(headers, 0);
        CheckBudget(count, 4096);
        Require(headers.Length == 2 + count * 28, "The DOC list index has an invalid size.");
        // The FIB length covers the fixed records. The level records immediately follow them.
        var (offset, length) = Pair(73);
        uint end = Pair(74).Offset;
        long start = (long)offset + length;
        long limit = end >= start ? end : _table.Length;
        CheckBudget(limit - start, Math.Min(_request.Limits.MaxBinBytes, 8_000_000));
        ReadOnlySpan<byte> levels = ReadRange(_table, start, limit - start);
        var definitions = new Dictionary<uint, NumberingLevel?[]>();
        for (int i = 0; i < count; i++)
        {
            int at = 2 + i * 28;
            uint id = U32(headers, at);
            int levelCount = (headers[at + 26] & 1) != 0 ? 1 : 9;
            var list = new NumberingLevel?[levelCount];
            for (int j = 0; j < levelCount; j++)
                list[j] = ReadListLevel(ref levels, j);
            Require(definitions.TryAdd(id, list), "The DOC list index repeats an identifier.");
        }

        int overrideCount = I32(overrides, 0);
        Require(overrideCount >= 0, "The DOC list override count is negative.");
        CheckBudget(overrideCount, 4096);
        ReadOnlySpan<byte> records = Slice(overrides, 4, overrideCount * 16);
        ReadOnlySpan<byte> data = overrides.AsSpan(4 + records.Length);
        var result = new ListProjection?[overrideCount];
        for (int i = 0; i < overrideCount; i++)
        {
            int at = i * 16;
            uint id = U32(records, at);
            definitions.TryGetValue(id, out NumberingLevel?[]? original);
            NumberingLevel?[]? list = original is null ? null : (NumberingLevel?[])original.Clone();
            data = Slice(data, 4, Math.Max(0, data.Length - 4));
            int changes = records[at + 12];
            Require(changes <= 9, "A DOC list override has too many levels.");
            for (int j = 0; j < changes; j++)
            {
                int startAt = I32(data, 0);
                byte flags = Slice(data, 4, 1)[0];
                int level = flags & 0xf;
                data = Slice(data, 8, Math.Max(0, data.Length - 8));
                NumberingLevel? replacement = null;
                if ((flags & 0x20) != 0)
                    replacement = ReadListLevel(ref data, level);
                if (list is null || level >= list.Length)
                    continue;
                if ((flags & 0x20) != 0)
                    list[level] = replacement;
                if ((flags & 0x30) == 0x10 && list[level] is NumberingLevel current)
                {
                    if (startAt is >= 0 and <= 32767)
                        list[level] = current with { Definition = current.Definition with { Start = startAt } };
                    else
                        list[level] = null;
                }
            }
            if (list is null)
                continue;
            var usable = new List<ListLevel>();
            var formatting = new List<byte[]>();
            foreach (NumberingLevel? entry in list)
            {
                if (entry is null)
                    break;
                usable.Add(entry.Definition);
                formatting.Add(entry.Paragraph);
            }
            if (usable.Count != 0)
                result[i] = new ListProjection(new ListDefinition(usable), [.. formatting]);
        }
        return result;
    }

    private static NumberingLevel? ReadListLevel(ref ReadOnlySpan<byte> data, int level)
    {
        ReadOnlySpan<byte> fixedPart = Slice(data, 0, 28);
        int at = 28 + fixedPart[24] + fixedPart[25];
        ReadOnlySpan<byte> paragraph = Slice(data, 28, fixedPart[25]);
        int count = U16(data, at);
        string text = Utf16(Slice(data, at + 2, count * 2));
        data = data[(at + 2 + count * 2)..];
        ListNumberFormat? format = fixedPart[4] switch
        {
            0 => ListNumberFormat.Decimal,
            1 => ListNumberFormat.UpperRoman,
            2 => ListNumberFormat.LowerRoman,
            3 => ListNumberFormat.UpperLetter,
            4 => ListNumberFormat.LowerLetter,
            23 => ListNumberFormat.Bullet,
            _ => null,
        };
        int start = I32(fixedPart, 0);
        int? restart = (fixedPart[5] & 8) != 0 ? fixedPart[26] - 1 : null;
        if (format is null || level > 8 || text.Length == 0 || restart >= level
            || (format != ListNumberFormat.Bullet && start is < 0 or > 32767))
            return null;
        if (format == ListNumberFormat.Bullet && text.Length == 1 && text[0] is '\uf0b7' or '\uf0a7')
            text = text[0] == '\uf0b7' ? "•" : "▪";
        if (format == ListNumberFormat.Bullet && text[0] is >= '\ue000' and <= '\uf8ff')
            return null;
        for (int i = 0; i < 9; i++)
            text = text.Replace(((char)i).ToString(), "%" + (i + 1), StringComparison.Ordinal);
        return new NumberingLevel(new ListLevel
        {
            Format = format.Value,
            Start = format == ListNumberFormat.Bullet ? 1 : start,
            Template = text,
            Legal = (fixedPart[5] & 4) != 0,
            RestartAfter = restart,
        }, paragraph.ToArray());
    }

    private sealed record NumberingLevel(ListLevel Definition, byte[] Paragraph);
    private sealed record ListProjection(ListDefinition Definition, byte[][] Paragraphs);
}
