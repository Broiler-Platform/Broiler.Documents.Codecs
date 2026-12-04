using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Broiler.Documents.LegacyOffice;

// MS-CFB version 3. Directory and allocation order are fixed by the root stream names.
internal static class CompoundFileWriter
{
    private const int Sector = CompoundFile.Version3SectorSize;
    private const int MiniSector = CompoundFile.MiniSectorSize;
    private const int Free = CompoundFile.FreeSector;
    private const int End = CompoundFile.EndOfChain;
    private const int Fat = CompoundFile.FatSector;
    private const int Difat = CompoundFile.DifatSector;
    internal const int MaxBytes = 64 * 1024 * 1024;

    internal static byte[] Build(CancellationToken token, params (string Name, byte[] Bytes)[] streams)
    {
        var entries = streams.OrderBy(s => s.Name.Length).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => new Entry(s.Name, s.Bytes)).ToArray();

        int sectors = 0;
        int miniCount = 0;
        foreach (Entry entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Name.Length is < 1 or > 31 || entry.Name.IndexOfAny(['\0', '/', '\\', ':', '!']) >= 0)
                throw new ArgumentException("Invalid compound-file stream name.");
            if (entry.IsMini)
                miniCount = checked(miniCount + Divide(entry.Bytes.Length, MiniSector));
            else
                sectors = checked(sectors + Divide(entry.Bytes.Length, Sector));
        }
        if (entries.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
            throw new ArgumentException("Duplicate compound-file stream name.");

        int directoryCount = Divide(entries.Length + 1, 4);
        int miniStreamCount = Divide(checked(miniCount * MiniSector), Sector);
        int miniFatCount = Divide(miniCount, Sector / 4);
        int payload = checked(sectors + directoryCount + miniStreamCount + miniFatCount);
        int fatCount = 0;
        int difatCount = 0;
        while (true)
        {
            int requiredFat = Divide(checked(payload + fatCount + difatCount), Sector / 4);
            int requiredDifat = Divide(Math.Max(0, requiredFat - 109), Sector / 4 - 1);
            if (requiredFat == fatCount && requiredDifat == difatCount)
                break;
            (fatCount, difatCount) = (requiredFat, requiredDifat);
        }
        long length = (1L + payload + fatCount + difatCount) * Sector;
        if (length > MaxBytes)
            throw new LegacyWriteException("legacy-office.write.limit", "The compound output exceeds the preview's byte limit.");

        var file = new byte[(int)length];
        var fat = new int[fatCount * Sector / 4];
        Array.Fill(fat, Free);
        Array.Fill(fat, Fat, 0, fatCount);
        Array.Fill(fat, Difat, fatCount, difatCount);

        int directory = fatCount + difatCount;
        int miniFat = directory + directoryCount;
        int miniStream = miniFat + miniFatCount;
        Chain(fat, directory, directoryCount);
        Chain(fat, miniFat, miniFatCount);
        Chain(fat, miniStream, miniStreamCount);
        int next = miniStream + miniStreamCount;
        int nextMini = 0;
        var mini = new int[miniFatCount * Sector / 4];
        Array.Fill(mini, Free);

        foreach (Entry entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Bytes.Length == 0)
            {
                entry.Start = End;
                continue;
            }
            if (entry.IsMini)
            {
                entry.Start = nextMini;
                entry.Bytes.CopyTo(file.AsSpan(Offset(miniStream) + nextMini * MiniSector));
                int count = Divide(entry.Bytes.Length, MiniSector);
                Chain(mini, nextMini, count);
                nextMini += count;
            }
            else
            {
                entry.Start = next;
                entry.Bytes.CopyTo(file.AsSpan(Offset(next)));
                int count = Divide(entry.Bytes.Length, Sector);
                Chain(fat, next, count);
                next += count;
            }
        }

        int redLevel = 0;
        for (int level = entries.Length - 1; level >= 0; level = level / 2 - 1)
            redLevel++;
        int rootChild = BuildTree(0, entries.Length - 1, 0);
        DirectoryEntry(file.AsSpan(Offset(directory), CompoundFile.DirectoryEntrySize), "Root Entry", CompoundFile.RootEntry, true, Free, Free, rootChild,
            miniStreamCount == 0 ? End : miniStream, miniCount * MiniSector);
        for (int i = 0; i < entries.Length; i++)
        {
            Entry entry = entries[i];
            DirectoryEntry(file.AsSpan(Offset(directory) + CompoundFile.DirectoryEntrySize * (i + 1), CompoundFile.DirectoryEntrySize), entry.Name, CompoundFile.StreamEntry, entry.Black,
                entry.Left, entry.Right, Free, entry.Start, entry.Bytes.Length);
        }

        CompoundFile.SignatureBytes.CopyTo(file);
        Put16(file, 24, 0x3e);
        Put16(file, 26, 3);
        Put16(file, 28, 0xfffe);
        Put16(file, 30, 9);
        Put16(file, 32, 6);
        Put32(file, 44, fatCount);
        Put32(file, 48, directory);
        Put32(file, 56, CompoundFile.MiniStreamCutoff);
        Put32(file, 60, miniFatCount == 0 ? End : miniFat);
        Put32(file, 64, miniFatCount);
        Put32(file, 68, difatCount == 0 ? End : fatCount);
        Put32(file, 72, difatCount);
        for (int i = 0; i < CompoundFile.HeaderFatSlots; i++)
            Put32(file, 76 + 4 * i, i < fatCount ? i : Free);
        int index = CompoundFile.HeaderFatSlots;
        for (int i = 0; i < difatCount; i++)
        {
            int at = Offset(fatCount + i);
            for (int j = 0; j < 127; j++, index++)
                Put32(file, at + j * 4, index < fatCount ? index : Free);
            Put32(file, at + 508, i + 1 == difatCount ? End : fatCount + i + 1);
        }
        for (int i = 0; i < fat.Length; i++)
            Put32(file, Sector + i * 4, fat[i]);
        for (int i = 0; i < mini.Length; i++)
            Put32(file, Offset(miniFat) + i * 4, mini[i]);
        return file;

        int BuildTree(int low, int high, int depth)
        {
            if (low > high)
                return Free;
            int middle = low + (high - low) / 2;
            Entry entry = entries[middle];
            entry.Left = BuildTree(low, middle - 1, depth + 1);
            entry.Right = BuildTree(middle + 1, high, depth + 1);
            entry.Black = depth != redLevel;
            return middle + 1;
        }
    }

    private static void DirectoryEntry(Span<byte> bytes, string name, byte kind, bool black, int left, int right,
        int child, int start, int length)
    {
        int count = Encoding.Unicode.GetBytes(name, bytes);
        Put16(bytes, 64, count + 2);
        bytes[66] = kind;
        bytes[67] = black ? (byte)1 : (byte)0;
        Put32(bytes, 68, left);
        Put32(bytes, 72, right);
        Put32(bytes, 76, child);
        Put32(bytes, 116, start);
        Put32(bytes, 120, length);
    }

    private static void Chain(int[] map, int start, int count)
    {
        for (int i = 0; i < count; i++)
            map[start + i] = i + 1 == count ? End : start + i + 1;
    }

    private static int Divide(int value, int divisor) => value == 0 ? 0 : (value - 1) / divisor + 1;
    private static int Offset(int sector) => (sector + 1) * Sector;

    internal static void Put16(Span<byte> target, int at, int value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(target[at..], (ushort)value);

    internal static void Put32(Span<byte> target, int at, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(target[at..], value);

    private sealed class Entry(string name, byte[] bytes)
    {
        internal string Name { get; } = name;
        internal byte[] Bytes { get; } = bytes;
        internal bool IsMini => Bytes.Length < CompoundFile.MiniStreamCutoff;
        internal bool Black;
        internal int Left;
        internal int Right;
        internal int Start;
    }
}
