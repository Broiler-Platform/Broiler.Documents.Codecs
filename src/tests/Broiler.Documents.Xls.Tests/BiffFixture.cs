using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Documents.LegacyOffice.Tests;

namespace Broiler.Documents.Xls.Tests;

internal static class BiffFixture
{
    internal sealed record Record(int Type, byte[] Payload, int? DeclaredLength = null);
    internal sealed record Sheet(string Name, Record[] Content, byte Visibility = 0, byte Type = 0, bool Dialog = false,
        bool Terminate = true, ushort? WorksheetFlags = null);

    public static byte[] File(Record[] globals, Sheet[] sheets, bool reversePhysicalOrder = false,
        bool overlappingOffset = false, int cfbVersion = 3, CompoundFileFixture.Entry[]? extras = null)
    {
        var parts = new byte[sheets.Length][];
        var bound = new Record[sheets.Length];
        var offsets = new int[sheets.Length];
        for (int i = 0; i < sheets.Length; i++)
        {
            Sheet sheet = sheets[i];
            byte[] flags = Word(sheet.WorksheetFlags ?? (sheet.Dialog ? (ushort)0xD0 : (ushort)0xC0));
            IEnumerable<Record> records = sheet.Type == 0
                ? new[] { Bof(16), new Record(0x0081, flags) }.Concat(sheet.Content)
                : new[] { Bof(sheet.Type == 2 ? 32 : sheet.Type == 1 ? 64 : 6) }.Concat(sheet.Content);
            if (sheet.Terminate)
                records = records.Append(new Record(0x000A, []));
            parts[i] = Serialize(records);
            bound[i] = new Record(0x0085, Join(Dword(0), [sheet.Visibility, sheet.Type, (byte)sheet.Name.Length, 1],
                Encoding.Unicode.GetBytes(sheet.Name)));
        }

        byte[] head = Serialize(new[] { Bof(5) }.Concat(globals).Concat(bound).Append(new Record(0x000A, [])));
        IEnumerable<int> physical = Enumerable.Range(0, sheets.Length);
        if (reversePhysicalOrder)
            physical = physical.Reverse();
        int position = head.Length;
        foreach (int i in physical)
        {
            offsets[i] = position;
            position += parts[i].Length;
        }
        for (int i = 0; i < sheets.Length; i++)
            BinaryPrimitives.WriteInt32LittleEndian(bound[i].Payload, overlappingOffset ? offsets[0] : offsets[i]);

        head = Serialize(new[] { Bof(5) }.Concat(globals).Concat(bound).Append(new Record(0x000A, [])));
        byte[] workbook = Join(new[] { head }.Concat(physical.Select(i => parts[i])).ToArray());
        return CompoundFileFixture.BuildWithLayout(cfbVersion, 0,
            [new CompoundFileFixture.Entry("Workbook", workbook), .. extras ?? []]).Bytes;
    }

    public static Record Bof(int kind) => new(0x0809, Join(Word(0x0600), Word(kind), new byte[12]));
    public static Record Number(int row, int col, double val, int xf = 0) =>
        new(0x0203, Join(Cell(row, col, xf), Double(val)));
    public static Record Rk(int row, int col, int bits, int xf = 0) => new(0x027E, Join(Cell(row, col, xf), Dword(bits)));
    public static Record Blank(int row, int col, int xf = 0) => new(0x0201, Cell(row, col, xf));
    public static Record BoolErr(int row, int col, byte value, bool error = false) =>
        new(0x0205, Join(Cell(row, col), [value, error ? (byte)1 : (byte)0]));
    public static Record Label(int row, int col, string value) => new(0x0204, Join(Cell(row, col), Unicode(value)));
    public static Record SharedLabel(int row, int col, int index) =>
        new(0x00FD, Join(Cell(row, col), Dword(index)));

    public static Record Formula(int row, int col, byte[] cache, byte[] tokens, bool shared = false) =>
        new(0x0006, Join(Cell(row, col), cache, Word(shared ? 8 : 0), new byte[4], Word(tokens.Length), tokens));
    public static byte[] Special(byte kind, byte value = 0) => [kind, 0, value, 0, 0, 0, 0xFF, 0xFF];
    public static byte[] Ref(int row, int colFlags) => Join([0x44], Word(row), Word(colFlags));
    public static byte[] IntToken(int value) => Join([0x1E], Word(value));

    public static Record Xf(int format = 0, int font = 0, int align = 0x20, int borders = 0, int fillAndBorders = 0,
        int foreground = 0)
    {
        return new Record(0x00E0, Join(Word(font), Word(format), Word(0), [(byte)align, 0, 0, 0xFC],
            Dword(borders), Dword(fillAndBorders), Word(foreground)));
    }

    public static Record Row(int row, int height, byte flags) => new(0x0208,
        Join(Word(row), new byte[4], Word(height), new byte[4], [flags, 1], Word(0)));
    public static Record Col(int column, int width, int flags) => new(0x007D,
        Join(Word(column), Word(column), Word(width), Word(0), Word(flags), Word(0)));

    public static Record Merge(params (int FirstRow, int LastRow, int FirstCol, int LastCol)[] ranges) =>
        new(0x00E5, Join([Word(ranges.Length), .. ranges.Select(r => Join(Word(r.FirstRow), Word(r.LastRow), Word(r.FirstCol), Word(r.LastCol)))]));
    public static byte[] Unicode(string value) => Join(Word(value.Length), [1], Encoding.Unicode.GetBytes(value));
    public static byte[] Cell(int row, int col, int xf = 0) => Join(Word(row), Word(col), Word(xf));

    public static byte[] Word(int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        return bytes;
    }

    public static byte[] Dword(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    public static byte[] Double(double value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
        return bytes;
    }

    public static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] Serialize(IEnumerable<Record> records) =>
        Join(records.Select(r => Join(Word(r.Type), Word(r.DeclaredLength ?? r.Payload.Length), r.Payload)).ToArray());
}
