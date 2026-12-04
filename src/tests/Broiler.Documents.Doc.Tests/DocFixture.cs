using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Broiler.Documents.LegacyOffice.Tests;

namespace Broiler.Documents.Doc.Tests;

// Authored MS-DOC records inside the shared independent CFB fixture writer.
internal sealed class DocFixture
{
    private readonly byte[] _word;
    private readonly MemoryStream _table = new();
    private readonly List<(int Count, int Offset, bool Compressed)> _pieces = [];
    private readonly bool _tableOne;
    private int _length;

    internal DocFixture(int version = 0xc1, bool tableOne = false, int flags = 0, int capacity = 8192)
    {
        _word = new byte[capacity];
        _tableOne = tableOne;
        CompoundFileFixture.WordDocument(version).CopyTo(_word, 0);
        W16(_word, 10, 0x1000 | flags | (tableOne ? 0x200 : 0));
    }

    internal void Segment(int offset, string text) => Segment(offset, Encoding.Unicode.GetBytes(text), false);
    internal void Compressed(int offset, params byte[] bytes) => Segment(offset, bytes, true);

    private void Segment(int offset, byte[] bytes, bool compressed)
    {
        bytes.CopyTo(_word, offset);
        int count = compressed ? bytes.Length : bytes.Length / 2;
        _pieces.Add((count, offset, compressed));
        _length += count;
    }

    internal void Table(int index, byte[] value, int? advertised = null)
    {
        W32(_word, 154 + index * 8, (int)_table.Length);
        W32(_word, 158 + index * 8, advertised ?? value.Length);
        _table.Write(value);
    }

    internal void Geometry(int bodyLength)
    {
        byte[] properties = [
            .. Word(0xb01f), .. Word(15840), .. Word(0xb020), .. Word(12240),
            .. Word(0xb021), .. Word(1080), .. Word(0xb022), .. Word(1200),
            .. Word(0x9023), .. Word(1440), .. Word(0x9024), .. Word(1320),
        ];
        W16(_word, 7000, properties.Length);
        properties.CopyTo(_word, 7002);
        Table(6, [.. Dword(0), .. Dword(bodyLength), .. Word(0), .. Dword(7000), .. Word(0), .. Dword(-1)]);
    }

    internal void Fkp(bool paragraph, int end, params (int Start, byte[] Properties)[] records)
    {
        int number = paragraph ? 11 : 10;
        Span<byte> page = _word.AsSpan(number * 512, 512);
        int count = records.Length;
        int descriptors = (count + 1) * 4;
        page[511] = (byte)count;
        for (int i = 0; i < count; i++)
            W32(page, i * 4, records[i].Start);
        W32(page, count * 4, end);
        int at = 510;
        for (int i = 0; i < count; i++)
        {
            byte[] props = records[i].Properties;
            if (props.Length == 0)
                continue;
            int prefix = paragraph && props.Length % 2 == 0 ? 2 : 1;
            at = (at - props.Length - prefix) & ~1;
            page[descriptors + i * (paragraph ? 13 : 1)] = (byte)(at / 2);
            if (prefix == 2)
                page[at + 1] = (byte)(props.Length / 2);
            else
                page[at] = (byte)(paragraph ? (props.Length + 1) / 2 : props.Length);
            props.CopyTo(page[(at + prefix)..]);
        }
        Table(paragraph ? 13 : 12, [.. Dword(records[0].Start), .. Dword(end), .. Dword(number)]);
    }

    internal void Lists()
    {
        var list = new byte[28];
        W32(list, 0, 123);
        list[26] = 1;
        var level = new byte[28];
        W32(level, 0, 1);
        Table(73, [.. Word(1), .. list, .. level, .. Word(2), .. Encoding.Unicode.GetBytes("\0.")], advertised: 30);
        var lfo = new byte[16];
        W32(lfo, 0, 123);
        lfo[12] = 1;
        Table(74, [.. Dword(1), .. lfo, .. Dword(-1), .. Dword(4), 0x10, 0, 0, 0]);
    }

    internal void Styles(params byte[] normalParagraphProperties)
    {
        byte[] normal = Style(0, 1, 0xfff,
            [0, 0, .. Word(0xa413), .. Word(160), .. normalParagraphProperties], [.. Word(0x4a43), .. Word(28)]);
        byte[] heading = Style(2, 1, 0, [1, 0], [.. Word(0x0835), 1]);
        byte[] emphasis = Style(65, 2, 0xfff, [.. Word(0x0836), 1]);
        Table(1, [.. Word(18), .. Word(3), .. Word(10), .. new byte[14], .. normal, .. heading, .. emphasis]);
    }

    private static byte[] Style(int builtin, int type, int parent, params byte[][] groups)
    {
        using var record = new MemoryStream();
        record.Write([.. Word(builtin), .. Word(parent << 4 | type), .. Word(groups.Length), .. new byte[4], 0, 0, 0, 0]);
        foreach (byte[] group in groups)
        {
            record.Write(Word(group.Length));
            record.Write(group);
            if (group.Length % 2 != 0)
                record.WriteByte(0);
        }
        return [.. Word((int)record.Length), .. record.ToArray()];
    }

    internal byte[] Build(int endnoteLength = 0, bool wrongPointer = false, bool omitSelectedTable = false, bool macros = false)
    {
        W32(_word, 76, _length - endnoteLength);
        W32(_word, 96, endnoteLength);
        using var plc = new MemoryStream();
        plc.Write(Dword(0));
        int cp = 0;
        foreach (var piece in _pieces)
            plc.Write(Dword(cp += piece.Count));
        foreach (var piece in _pieces)
        {
            plc.Write(Word(0));
            int offset = wrongPointer ? 1_000_000 : piece.Offset;
            plc.Write(Dword(piece.Compressed ? 0x40000000 | (offset * 2) : offset));
            plc.Write(Word(0));
        }
        Table(33, [2, .. Dword((int)plc.Length), .. plc.ToArray()]);
        var entries = new List<CompoundFileFixture.Entry>
        {
            new("WordDocument", _word),
            new(_tableOne ? "0Table" : "1Table", [0xff]),
        };
        if (!omitSelectedTable)
            entries.Add(new(_tableOne ? "1Table" : "0Table", _table.ToArray()));
        if (macros)
            entries.Add(new("Macros", null));
        return CompoundFileFixture.Build([.. entries]).Bytes;
    }

    internal static byte[] Word(int value) => [(byte)value, (byte)(value >> 8)];
    internal static byte[] Dword(int value) => [.. Word(value), .. Word(value >> 16)];
    private static void W16(Span<byte> bytes, int offset, int value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes[offset..], (ushort)value);
    private static void W32(Span<byte> bytes, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes[offset..], value);
}
