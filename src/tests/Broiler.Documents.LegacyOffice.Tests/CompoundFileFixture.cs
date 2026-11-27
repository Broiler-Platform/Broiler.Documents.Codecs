using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;

namespace Broiler.Documents.LegacyOffice.Tests;

internal sealed class CompoundFileFixture
{
    private const int Free = -1;
    private const int End = -2;

    internal sealed record Entry(string Name, byte[]? Bytes, int Parent = 0);

    private CompoundFileFixture(int version, int firstDirectory, int firstFat, int firstMiniFat, int difat, byte[] bytes)
    {
        SectorSize = version == 3 ? 512 : 4096;
        DirectoryStart = SectorOffset(firstDirectory);
        FatStart = SectorOffset(firstFat);
        MiniFatStart = SectorOffset(firstMiniFat);
        DifatStart = SectorOffset(difat);
        Bytes = bytes;
    }

    public byte[] Bytes { get; }
    public int SectorSize { get; }
    public int DirectoryStart { get; }
    public int FatStart { get; }
    public int MiniFatStart { get; }
    public int DifatStart { get; }

    public int DirectoryEntryOffset(int id) => DirectoryStart + 128 * id;
    public int SectorOffset(int sector) => (sector + 1) * SectorSize;

    public static byte[] Workbook(int version = 0x0600, int length = 20)
    {
        var bytes = new byte[length];
        WriteU16(bytes, 0, 0x0809);
        WriteU16(bytes, 2, version == 0x0500 ? 8 : 16);
        WriteU16(bytes, 4, version);
        WriteU16(bytes, 6, 5);
        return bytes;
    }

    public static byte[] WordDocument(int version = 0x00C1, bool useExtendedVersion = true)
    {
        int pairs = version switch
        {
            0x00C1 => 93,
            0x00D9 => 108,
            0x0101 => 136,
            0x010C => 164,
            0x0112 => 183,
            _ => throw new ArgumentOutOfRangeException(nameof(version)),
        };
        int newValues = !useExtendedVersion || version == 0x00C1 ? 0 : version == 0x0112 ? 5 : 2;
        var bytes = new byte[156 + pairs * 8 + newValues * 2];
        WriteU16(bytes, 0, 0xA5EC);
        WriteU16(bytes, 2, useExtendedVersion ? 0x00C1 : version);
        WriteU16(bytes, 10, 0x1000);
        WriteU16(bytes, 32, 14);
        WriteU16(bytes, 62, 22);
        WriteU16(bytes, 152, pairs);
        WriteU16(bytes, 154 + pairs * 8, newValues);
        if (newValues != 0)
            WriteU16(bytes, 156 + pairs * 8, version);
        return bytes;
    }

    public static CompoundFileFixture Build(params Entry[] entries) => BuildWithLayout(3, 0, entries);

    // Writes a generated CFB independently of the reader. Sectors for each
    // regular data stream go backwards, so reading adjacent sectors must
    // honor FAT links rather than relying on the file's physical ordering.
    public static CompoundFileFixture BuildWithLayout(int version, int leadingFreeSectors, params Entry[] entries)
    {
        int size = version == 3 ? 512 : 4096;
        int slots = size / sizeof(int);
        int directorySectors = DivideRoundUp(entries.Length + 1, size / 128);
        int miniSectorCount = entries.Sum(e => e.Bytes is { Length: < 4096 } value ? DivideRoundUp(value.Length, 64) : 0);
        int miniFatSectors = DivideRoundUp(miniSectorCount, slots);
        int miniStreamSectors = DivideRoundUp(miniSectorCount * 64, size);
        int largeStreamSectors = entries.Sum(e => e.Bytes is { Length: >= 4096 } value ? DivideRoundUp(value.Length, size) : 0);
        int payloadSectors = leadingFreeSectors + directorySectors + miniFatSectors + miniStreamSectors + largeStreamSectors;

        int fatCount = 0;
        int difatCount = 0;
        while (true)
        {
            int nextFat = DivideRoundUp(payloadSectors + fatCount + difatCount, slots);
            int nextDifat = DivideRoundUp(Math.Max(0, nextFat - 109), slots - 1);
            if (nextFat == fatCount && nextDifat == difatCount)
                break;
            (fatCount, difatCount) = (nextFat, nextDifat);
        }

        int firstFat = 0;
        int firstDifat = difatCount == 0 ? End : fatCount;
        int firstDirectory = fatCount + difatCount + leadingFreeSectors;
        int firstMiniFat = miniFatSectors == 0 ? End : firstDirectory + directorySectors;
        int firstMini = miniStreamSectors == 0 ? End : firstMiniFat + miniFatSectors;
        int largeCursor = firstDirectory + directorySectors + miniFatSectors + miniStreamSectors;

        var bytes = new byte[(fatCount + difatCount + payloadSectors + 1) * size];
        var fixture = new CompoundFileFixture(version, firstDirectory, firstFat, firstMiniFat, firstDifat, bytes);
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(bytes, 0);
        WriteU16(bytes, 24, 0x003E);
        WriteU16(bytes, 26, version);
        WriteU16(bytes, 28, 0xFFFE);
        WriteU16(bytes, 30, version == 3 ? 9 : 12);
        WriteU16(bytes, 32, 6);
        WriteInt(bytes, 40, version == 3 ? 0 : directorySectors);
        WriteInt(bytes, 44, fatCount);
        WriteInt(bytes, 48, firstDirectory);
        WriteInt(bytes, 56, 4096);
        WriteInt(bytes, 60, firstMiniFat);
        WriteInt(bytes, 64, miniFatSectors);
        WriteInt(bytes, 68, firstDifat);
        WriteInt(bytes, 72, difatCount);

        for (int i = 0; i < 109; i++)
            WriteInt(bytes, 76 + i * 4, i < fatCount ? i : Free);
        for (int i = 0; i < difatCount; i++)
        {
            int id = firstDifat + i;
            int offset = fixture.SectorOffset(id);
            for (int j = 0; j < slots - 1; j++)
            {
                int fatId = 109 + i * (slots - 1) + j;
                WriteInt(bytes, offset + j * 4, fatId < fatCount ? fatId : Free);
            }
            WriteInt(bytes, offset + size - 4, i + 1 == difatCount ? End : id + 1);
        }

        for (int i = 0; i < fatCount * slots; i++)
            WriteInt(bytes, fixture.FatStart + i * 4, i < fatCount ? -3 : i < fatCount + difatCount ? -4 : Free);
        Chain(fixture.FatStart, firstDirectory, directorySectors);
        Chain(fixture.FatStart, firstMiniFat, miniFatSectors);
        Chain(fixture.FatStart, firstMini, miniStreamSectors);
        for (int i = 0; i < miniFatSectors * slots; i++)
            WriteInt(bytes, fixture.MiniFatStart + i * 4, Free);

        int miniCursor = 0;
        int[] children = Enumerable.Repeat(Free, entries.Length + 1).ToArray();
        int[] right = Enumerable.Repeat(Free, entries.Length + 1).ToArray();
        foreach (var siblings in Enumerable.Range(1, entries.Length).GroupBy(id => entries[id - 1].Parent))
        {
            int[] sorted = siblings.OrderBy(id => entries[id - 1].Name.Length)
                .ThenBy(id => entries[id - 1].Name, StringComparer.OrdinalIgnoreCase).ToArray();
            children[siblings.Key] = sorted[0];
            for (int i = 0; i + 1 < sorted.Length; i++)
                right[sorted[i]] = sorted[i + 1];
        }
        WriteEntry(0, "Root Entry", 5, firstMini, miniSectorCount * 64);
        for (int i = 0; i < entries.Length; i++)
        {
            Entry entry = entries[i];
            byte[]? value = entry.Bytes;
            if (value is null || value.Length == 0)
            {
                WriteEntry(i + 1, entry.Name, value is null ? (byte)1 : (byte)2, End, 0);
            }
            else if (value.Length < 4096)
            {
                int count = DivideRoundUp(value.Length, 64);
                WriteEntry(i + 1, entry.Name, 2, miniCursor, value.Length);
                Chain(fixture.MiniFatStart, miniCursor, count);
                value.CopyTo(bytes, fixture.SectorOffset(firstMini) + miniCursor * 64);
                miniCursor += count;
            }
            else
            {
                int count = DivideRoundUp(value.Length, size);
                int first = largeCursor + count - 1;
                WriteEntry(i + 1, entry.Name, 2, first, value.Length);
                for (int n = 0; n < count; n++)
                {
                    int id = first - n;
                    WriteInt(bytes, fixture.FatStart + id * 4, n + 1 == count ? End : id - 1);
                    value.AsSpan(n * size, Math.Min(size, value.Length - n * size))
                        .CopyTo(bytes.AsSpan(fixture.SectorOffset(id)));
                }
                largeCursor += count;
            }
        }
        return fixture;

        void Chain(int table, int first, int count)
        {
            for (int i = 0; i < count; i++)
                WriteInt(bytes, table + (first + i) * 4, i + 1 == count ? End : first + i + 1);
        }

        void WriteEntry(int id, string name, byte type, int first, int length)
        {
            int offset = fixture.DirectoryEntryOffset(id);
            byte[] encoded = Encoding.Unicode.GetBytes(name + "\0");
            encoded.CopyTo(bytes, offset);
            WriteU16(bytes, offset + 64, encoded.Length);
            bytes[offset + 66] = type;
            bytes[offset + 67] = 1;
            WriteInt(bytes, offset + 68, Free);
            WriteInt(bytes, offset + 72, right[id]);
            WriteInt(bytes, offset + 76, children[id]);
            WriteInt(bytes, offset + 116, first);
            WriteInt(bytes, offset + 120, length);
        }
    }

    public static void WriteInt(byte[] bytes, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);

    public static void WriteU16(byte[] bytes, int offset, int value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), (ushort)value);

    private static int DivideRoundUp(int count, int divisor) => (count + divisor - 1) / divisor;
}
