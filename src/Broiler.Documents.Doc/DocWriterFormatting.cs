using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Documents.Model;
using static Broiler.Documents.LegacyOffice.CompoundFileWriter;

namespace Broiler.Documents.Doc;

internal sealed partial class DocWriter
{
    private byte[] Character(InlineStyle style)
    {
        Check(style.Image is null && style.Note is null && style.Revision is null && style.PageField is null
            && style.StyleReference is null && !style.IsFormElement && !style.IsFormControl && !style.IsShapeText,
            "content", "The DOC preview cannot export objects, revisions, active fields or form controls.");
        if (!style.Background.IsEmpty || style.Capitalization != default || style.Shift is not null
            || style.Language is not null || style.CharacterStyle is not null || style.IsSymbolCharacter)
            Warn("character-style", "Advanced character formatting was omitted.");
        return Bytes(b =>
        {
            if (style.Bold) Byte(b, 0x0835, 1);
            if (style.Italic) Byte(b, 0x0836, 1);
            if (style.Strikethrough) Byte(b, 0x0837, 1);
            if (style.Hidden) Byte(b, 0x083c, 1);
            if (style.Underline) Byte(b, 0x2a3e, 1);
            if (style.FontFamily is string fontFamily)
            {
                int font = Font(fontFamily);
                Word(b, 0x4a4f, font);
                Word(b, 0x4a50, font);
                Word(b, 0x4a51, font);
            }
            if (style.FontSize.HasValue)
                Word(b, 0x4a43, Units(style.FontSize.Value, 2, 1, 3276));
            if (!style.Foreground.IsEmpty && style.Foreground.A != 0)
            {
                if (style.Foreground.A != 255)
                    Warn("character-style", "Character color opacity was omitted.");
                b.Write((ushort)0x6870);
                b.Write(style.Foreground.R); b.Write(style.Foreground.G); b.Write(style.Foreground.B); b.Write((byte)0);
            }
        });
    }

    private byte[] ParagraphProperties(ParagraphStyle style, bool inTable)
    {
        if (style.StyleName is not null && style.HeadingLevel is null || style.Border is not null
            || style.DropCap is not null || !style.Background.IsEmpty || style.RegisterTrue
            || style.OrphanLines.HasValue || style.WidowLines.HasValue || style.SoftPageBreakBefore != 0
            || !style.SoftPageMarkerOffsets.IsDefaultOrEmpty)
            Warn("paragraph-style", "Advanced paragraph formatting was omitted.");
        Check(!style.ColumnBreakBefore && !style.PageBreakBeforeInDeletion, "paragraph", "A paragraph has an unsupported break.");
        return Bytes(b =>
        {
            int heading = style.HeadingLevel ?? 0;
            Check(heading is >= 0 and <= 9, "heading", "A heading falls outside the DOC outline levels.");
            b.Write((ushort)heading);
            if (heading > 0)
                Byte(b, 0x2640, heading - 1);
            if (style.Alignment != TextAlignment.Left)
                Byte(b, 0x2461, style.Alignment switch { TextAlignment.Center => 1, TextAlignment.Right => 2, _ => 3 });
            if (style.KeepTogether) Byte(b, 0x2405, 1);
            if (style.KeepWithNext) Byte(b, 0x2406, 1);
            if (style.PageBreakBefore) Byte(b, 0x2407, 1);
            if (style.RightToLeft) Byte(b, 0x2441, 1);
            TableDepth(b, inTable);
            if (style.LeftIndent is float left) Word(b, 0x845e, Twips(left, short.MinValue, short.MaxValue));
            if (style.RightIndent is float right) Word(b, 0x845d, Twips(right, short.MinValue, short.MaxValue));
            if (style.FirstLineIndent is float first) Word(b, 0x8460, Twips(first, short.MinValue, short.MaxValue));
            if (style.SpacingBefore != 0) Word(b, 0xa413, Twips(style.SpacingBefore, 0, ushort.MaxValue));
            if (style.SpacingAfter != 0) Word(b, 0xa414, Twips(style.SpacingAfter, 0, ushort.MaxValue));
            if (style.LineHeightRule != LineHeightRule.Proportional || style.LineSpacing > 0 && style.LineSpacing != 1)
            {
                b.Write((ushort)0x6412);
                switch (style.LineHeightRule)
                {
                    case LineHeightRule.Proportional:
                        b.Write((short)Units(style.LineSpacing, 240, 1, short.MaxValue)); b.Write((ushort)1); break;
                    case LineHeightRule.Exact:
                    case LineHeightRule.AtLeast:
                        int height = Twips(style.LineHeight, 1, short.MaxValue);
                        b.Write((short)(style.LineHeightRule == LineHeightRule.Exact ? -height : height));
                        b.Write((ushort)0); break;
                    default:
                        throw new LegacyOffice.LegacyWriteException("doc.write.paragraph", "The DOC preview cannot export additive line height.");
                }
            }
            if (style.TabStops is { Count: > 0 } tabs)
            {
                Check(tabs.Count <= 32, "tabs", "The DOC tab-stop budget was exceeded.");
                b.Write((ushort)0xc60d); b.Write((byte)(2 + 3 * tabs.Count)); b.Write((byte)0); b.Write((byte)tabs.Count);
                foreach (ParagraphTabStop tab in tabs)
                    b.Write((short)Twips(tab.Position, 0, short.MaxValue));
                foreach (ParagraphTabStop tab in tabs)
                    b.Write((byte)tab.Alignment);
            }
            int listIndex = RegisterList(style);
            if (listIndex != 0)
            {
                Byte(b, 0x260a, 0);
                Word(b, 0x460b, listIndex);
            }
        });
    }

    private int RegisterList(ParagraphStyle style)
    {
        ListReference? reference = style.List;
        if (reference is not null || style.ListKind == ListKind.None)
            _implicitList = null;
        else
        {
            Check(style.IndentLevel <= 1, "list", "The DOC preview requires a single-level list.");
            if (_implicitList is null || _implicitKind != style.ListKind)
            {
                _implicitKind = style.ListKind;
                _implicitList = (style.ListKind == ListKind.Bullet ? ListDefinition.PlainBullets : ListDefinition.PlainNumbers).Copy();
            }
            reference = new ListReference(_implicitList, 0);
        }

        if (reference is not ListReference list || list.LevelStyle.Format == ListNumberFormat.None)
            return 0;
        Check(list.Level == 0 && ReferenceEquals(list.Definition, list.Definition.CounterGroup),
            "list", "The DOC preview requires a single-level list.");
        if (list.RestartAt is null && _lists.TryGetValue(list.Definition, out int existing))
            return existing;

        ListLevel level = list.RestartAt is int start ? list.LevelStyle with { Start = start } : list.LevelStyle;
        CheckList(level);
        Check(_numbering.Count < 2047, "list", "The DOC numbering budget was exceeded.");
        _numbering.Add(level);
        _lists[list.Definition] = _numbering.Count;
        return _numbering.Count;
    }

    private static void CheckList(ListLevel level)
    {
        Check(level.Start is >= 0 and <= 32767 && !level.Legal && level.Template.Length is > 0 and <= 128
            && NumberCode(level.Format) >= 0 && (level.Format == ListNumberFormat.Bullet
                ? level.Template.Length == 1 && level.Template[0] >= ' ' && !char.IsSurrogate(level.Template[0])
                    && level.Template[0] is not (>= '\ue000' and <= '\uf8ff')
                : level.Template.IndexOf("%1", StringComparison.Ordinal) >= 0
                    && level.Template.IndexOf("%1", StringComparison.Ordinal) == level.Template.LastIndexOf("%1", StringComparison.Ordinal)
                    && !level.Template.Replace("%1", "", StringComparison.Ordinal).Contains('%')
                    && level.Template.All(c => c >= ' ' && !char.IsSurrogate(c))),
            "list", "A list label is outside the DOC numbering subset.");
    }

    private (byte[] Lists, byte[] Overrides) Numbering()
    {
        byte[] lists = Bytes(b =>
        {
            b.Write((ushort)_numbering.Count);
            for (int id = 1; id <= _numbering.Count; id++)
            {
                b.Write(id + 1000); b.Write(0);
                for (int i = 0; i < 9; i++) b.Write((ushort)0x0fff);
                b.Write((byte)1); b.Write((byte)0);
            }
            foreach (ListLevel level in _numbering)
            {
                string text = level.Template.Replace("%1", "\0", StringComparison.Ordinal);
                b.Write(level.Start); b.Write((byte)NumberCode(level.Format)); b.Write((byte)0);
                b.Write((byte)(text.IndexOf('\0') + 1));
                b.Write(new byte[8]);
                b.Write((byte)0); // tab follows the label
                b.Write(0); b.Write(0);
                b.Write(new byte[4]);
                b.Write((ushort)text.Length); b.Write(Encoding.Unicode.GetBytes(text));
            }
        });
        byte[] overrides = Bytes(b =>
        {
            b.Write(_numbering.Count);
            for (int id = 1; id <= _numbering.Count; id++) { b.Write(id + 1000); b.Write(new byte[12]); }
            for (int i = 0; i < _numbering.Count; i++) b.Write(-1);
        });
        return (lists, overrides);
    }

    private static int NumberCode(ListNumberFormat format) => format switch
    {
        ListNumberFormat.Decimal => 0, ListNumberFormat.UpperRoman => 1, ListNumberFormat.LowerRoman => 2,
        ListNumberFormat.UpperLetter => 3, ListNumberFormat.LowerLetter => 4, ListNumberFormat.Bullet => 23, _ => -1,
    };

    private int Font(string name)
    {
        Check(name.Length is > 0 and <= 63 && !name.Any(c => char.IsControl(c) || char.IsSurrogate(c)),
            "font", "A font family is outside the DOC naming subset.");
        if (!_fonts.TryGetValue(name, out int index))
        {
            index = _fonts.Count;
            Check(index < 4096, "font", "The DOC font budget was exceeded.");
            _fonts.Add(name, index);
        }
        return index;
    }

    private byte[] Fonts() => Bytes(b =>
    {
        b.Write((ushort)_fonts.Count); b.Write((ushort)0);
        foreach (string name in _fonts.Keys)
        {
            b.Write((byte)(39 + (name.Length + 1) * 2));
            b.Write((byte)0x06); b.Write((ushort)400); b.Write((byte)0); b.Write((byte)0);
            b.Write(new byte[34]); b.Write(Encoding.Unicode.GetBytes(name)); b.Write((ushort)0);
        }
    });

    private byte[] Styles(InlineStyle inline, int font) => Bytes(b =>
    {
        b.Write((ushort)18);
        foreach (int word in new[] { 15, 10, 1, 108, 15, 0, font, font, font })
            b.Write((ushort)word);
        for (int i = 0; i < 15; i++)
        {
            if (i > 9)
            {
                b.Write((ushort)0);
                continue;
            }
            string name = i == 0 ? "Normal" : "Heading " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] chpx = i == 0 ? Character(inline) : [];
            byte[] style = Bytes(s =>
            {
                s.Write((ushort)i); s.Write((ushort)(i == 0 ? 0xfff1 : 1)); s.Write((ushort)2);
                s.Write((ushort)0); s.Write((ushort)0);
                s.Write((ushort)name.Length); s.Write(Encoding.Unicode.GetBytes(name)); s.Write((ushort)0);
                s.Write((ushort)2); s.Write((ushort)i);
                s.Write((ushort)chpx.Length); s.Write(chpx);
                if ((chpx.Length & 1) != 0) s.Write((byte)0);
            });
            Put16(style, 6, style.Length); // StdfBase.bchUpe mirrors LPStd.cbStd.
            b.Write((ushort)style.Length); b.Write(style);
        }
    });

    private byte[] Section(PageGeometry? geometry)
    {
        PageGeometry page = geometry ?? new PageGeometry(612, 792, 90, 90, 72, 72, 36, 36);
        Check(page.IsUsable && !page.HasColumns && !page.VerticalWriting, "geometry", "The DOC preview requires one usable horizontal page column.");
        if (page.ColumnSeparator || page.HeaderSpacing != 0 || page.FooterSpacing != 0
            || page.Borders != default || page.TextGrid is not null || page.LineNumbering is not null || page.LineRegister is not null)
            Warn("geometry", "Advanced page geometry was omitted.");
        return Bytes(b =>
        {
            Byte(b, 0x301d, page.IsLandscape ? 2 : 1);
            Word(b, 0xb01f, Twips(page.Width, 144, 31680));
            Word(b, 0xb020, Twips(page.Height, 144, 31680));
            Word(b, 0xb021, Twips(page.MarginLeft, 0, 31680)); Word(b, 0xb022, Twips(page.MarginRight, 0, 31680));
            Word(b, 0x9023, Twips(page.MarginTop, 0, 31680) * (page.FixedHeaderHeight ? -1 : 1));
            Word(b, 0x9024, Twips(page.MarginBottom, 0, 31680) * (page.FixedFooterHeight ? -1 : 1));
            Word(b, 0xb017, Twips(page.HeaderDistance, 0, 31680)); Word(b, 0xb018, Twips(page.FooterDistance, 0, 31680));
        });
    }

    private static byte[] DocumentProperties(int characters, int paragraphs)
    {
        var dop = new byte[500];
        Put16(dop, 10, 720); // default tab in twips
        Put32(dop, 42, characters);
        Put32(dop, 48, paragraphs);
        return dop;
    }

    private byte[] FormattingPages(BinaryWriter word, List<Run> runs, bool paragraph)
    {
        var pages = new List<(int Start, int End, int Page)>();
        int index = 0;
        int descriptorSize = paragraph ? 13 : 1;
        int padding = (int)((512 - word.BaseStream.Position % 512) % 512);
        word.Write(new byte[padding]);
        while (index < runs.Count)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            var page = new byte[512];
            var addresses = new List<byte>();
            int head = index;
            int next = 510;
            int maxRuns = paragraph ? 29 : 101;
            while (index < runs.Count && addresses.Count < maxRuns)
            {
                Run run = runs[index];
                int size = run.Properties.Length;
                int prefix = paragraph && (size & 1) == 0 ? 2 : 1;
                int position = size == 0 ? next : (next - size - prefix) & ~1;
                int count = addresses.Count + 1;
                if (position < (count + 1) * 4 + count * descriptorSize)
                    break;
                if (size != 0)
                {
                    Check(paragraph || size <= 255, "formatting", "A DOC character property run exceeds its byte limit.");
                    next = position;
                    if (prefix == 2)
                        page[position + 1] = (byte)(size / 2);
                    else
                        page[position] = (byte)(paragraph ? (size + 1) / 2 : size);
                    run.Properties.CopyTo(page, position + prefix);
                }
                addresses.Add(size == 0 ? (byte)0 : (byte)(position / 2));
                Put32(page, addresses.Count * 4 - 4, run.StartFc);
                index++;
            }

            Check(index > head, "formatting", "A DOC formatting run exceeds its page size.");
            Check(word.BaseStream.Position + 512 <= MaxBytes && pages.Count < 16_384,
                "limit", "The DOC formatting page budget was exceeded.");
            int end = runs[index - 1].EndFc;
            Put32(page, addresses.Count * 4, end);
            int descriptors = (addresses.Count + 1) * 4;
            for (int i = 0; i < addresses.Count; i++)
                page[descriptors + i * descriptorSize] = addresses[i];
            page[511] = (byte)addresses.Count;
            pages.Add((runs[head].StartFc, end, checked((int)(word.BaseStream.Position / 512))));
            word.Write(page);
        }
        return Bytes(b =>
        {
            foreach (var page in pages) b.Write(page.Start);
            b.Write(pages[^1].End);
            foreach (var page in pages) b.Write(page.Page);
        });
    }

    private static void Byte(BinaryWriter b, ushort op, int operand) { b.Write(op); b.Write((byte)operand); }
    private static void TableDepth(BinaryWriter b, bool inTable)
    {
        Byte(b, 0x2416, inTable ? 1 : 0);
        b.Write((ushort)0x6649);
        b.Write(inTable ? 1 : 0);
    }
    private static void Word(BinaryWriter b, ushort op, int operand) { b.Write(op); b.Write((ushort)operand); }
    private static int Twips(double value, int min, int max) => Units(value, 20, min, max);
    private static int Units(double value, int scale, int min, int max)
    {
        double rounded = Math.Round(value * scale, MidpointRounding.AwayFromZero);
        Check(double.IsFinite(rounded) && rounded >= min && rounded <= max,
            "dimension", "A document dimension lies outside the DOC preview range.");
        return (int)rounded;
    }
}
