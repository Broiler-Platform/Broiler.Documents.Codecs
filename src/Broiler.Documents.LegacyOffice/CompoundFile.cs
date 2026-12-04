using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Broiler.Documents.LegacyOffice;

// MS-CFB §§2.1–2.6. The sector index is operation-local and never reads the
// contents of streams merely to validate their allocation.
internal sealed class CompoundFile : IDisposable
{
    internal const int SignatureLength = 8;
    internal const int Version3SectorSize = 512;
    internal const int DirectoryEntrySize = 128;
    internal const int MiniSectorSize = 64;
    internal const int MiniStreamCutoff = 4096;
    internal const int HeaderFatSlots = 109;

    internal const int FreeSector = -1;
    internal const int EndOfChain = -2;
    internal const int FatSector = -3;
    internal const int DifatSector = -4;

    internal const byte StorageEntry = 1;
    internal const byte StreamEntry = 2;
    internal const byte RootEntry = 5;
    internal static ReadOnlySpan<byte> SignatureBytes => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private const int HeaderSize = Version3SectorSize;
    private const int MaxDirectoryEntries = 65536;
    private const int MaxAllocationTableBytes = 16 * 1024 * 1024;
    private const int NoEntry = -1;
    private static readonly Encoding DirectoryEncoding = new UnicodeEncoding(false, false, true);

    private readonly CompoundFileSource _source;
    private readonly int _sectorSize;
    private readonly int[] _miniStream;
    private readonly Dictionary<string, CompoundStream> _rootStreams;
    private readonly List<string> _rootStorageNames = [];

    private CompoundFile(CompoundFileSource source, int sectorSize, int[] miniStream)
    {
        _source = source;
        _sectorSize = sectorSize;
        _miniStream = miniStream;
        _rootStreams = new Dictionary<string, CompoundStream>(StringComparer.Ordinal);
    }

    internal static bool HasSignature(ReadOnlySpan<byte> prefix) => prefix.StartsWith(SignatureBytes);

    internal bool HasSummaryPropertySets =>
        FindRootStream("\u0005SummaryInformation") is not null
        || FindRootStream("\u0005DocumentSummaryInformation") is not null;

    internal static CompoundFile Read(CompoundFileSource source, bool isPrefix = false)
    {
        try
        {
            return ReadIndex(source, isPrefix);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    internal CompoundStream? FindRootStream(string name) =>
        _rootStreams.GetValueOrDefault(NormalizeName(name));

    internal IReadOnlyList<string> RootStorageNames => _rootStorageNames;

    public void Dispose() => _source.Dispose();

    private static CompoundFile ReadIndex(CompoundFileSource source, bool isPrefix)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        if (source.Length < SignatureLength)
            throw new CompoundFileException(new(LegacyOfficeStatus.NotCompoundFile));
        source.Read(0, header[..SignatureLength]);
        if (!HasSignature(header[..SignatureLength]))
            throw new CompoundFileException(new(LegacyOfficeStatus.NotCompoundFile));
        source.Read(SignatureLength, header[SignatureLength..]);

        int version = UInt16(header, 26);
        int sectorSize = version switch
        {
            3 => 512,
            4 => 4096,
            _ => throw new CompoundFileException(new(LegacyOfficeStatus.UnsupportedContainer)),
        };
        if (UInt16(header, 28) != 0xFFFE || UInt16(header, 30) != (version == 3 ? 9 : 12)
            || UInt16(header, 32) != 6 || Int32(header, 56) != MiniStreamCutoff
            || (!isPrefix && source.Length % sectorSize != 0))
        {
            throw CompoundFileException.Malformed();
        }

        long physicalSectors = source.Length / sectorSize - 1;
        int entriesPerSector = sectorSize / sizeof(int);
        int fatCount = Int32(header, 44);
        int difatCount = Int32(header, 72);
        int miniFatCount = Int32(header, 64);
        int directoryCount = Int32(header, 40);
        if (physicalSectors < 2 || fatCount <= 0 || fatCount > physicalSectors
            || difatCount < 0 || difatCount > physicalSectors || miniFatCount < 0 || miniFatCount > physicalSectors
            || (long)fatCount * entriesPerSector < physicalSectors
            || (version == 3 ? directoryCount != 0 : directoryCount <= 0 || directoryCount > physicalSectors))
        {
            throw CompoundFileException.Malformed();
        }

        if ((long)fatCount * sectorSize > MaxAllocationTableBytes
            || (long)difatCount * sectorSize > MaxAllocationTableBytes
            || (long)miniFatCount * sectorSize > MaxAllocationTableBytes)
        {
            throw new DocumentLimitExceededException("Compound-file allocation tables exceed their configured limits.");
        }

        int sectorCount = (int)physicalSectors;
        var used = new bool[sectorCount];
        byte[] sector = new byte[sectorSize];
        int[] fat = ReadFat(source, header, sector, used, fatCount, difatCount);

        int maxDirectorySectors = MaxDirectoryEntries / (sectorSize / DirectoryEntrySize);
        int[] directoryChain = FollowChain(source, Int32(header, 48), fat, used,
            version == 4 ? directoryCount : null, maxDirectorySectors);
        if (directoryChain.Length == 0)
            throw CompoundFileException.Malformed();

        var directory = new DirectoryEntry[directoryChain.Length * (sectorSize / DirectoryEntrySize)];
        int index = 0;
        foreach (int id in directoryChain)
        {
            source.Read(SectorOffset(id, sectorSize), sector);
            for (int offset = 0; offset < sectorSize; offset += DirectoryEntrySize)
                directory[index++] = ReadDirectoryEntry(sector.AsSpan(offset, DirectoryEntrySize), version);
        }

        DirectoryEntry root = directory[0];
        if (root.Type != RootEntry || root.Name != "Root Entry" || root.Left != NoEntry || root.Right != NoEntry)
            throw CompoundFileException.Malformed();

        int[] miniFatChain = FollowChain(source, Int32(header, 60), fat, used, miniFatCount, sectorCount);
        int[] miniStream = FollowChain(source, root.Start, fat, used,
            SectorsFor(root.Length, sectorSize, sectorCount), sectorCount);
        int miniSectorCount = SectorsFor(root.Length, MiniSectorSize, miniFatChain.Length * entriesPerSector);
        int[] miniFat = ReadAllocationTable(source, sector, miniFatChain, miniSectorCount);

        var file = new CompoundFile(source, sectorSize, miniStream);
        file.IndexDirectory(directory, fat, used, miniFat, root.Length);
        return file;
    }

    private static int[] ReadFat(
        CompoundFileSource source, ReadOnlySpan<byte> header, byte[] sector, bool[] used, int fatCount, int difatCount)
    {
        int[] fatSectors = new int[fatCount];
        int[] difatSectors = new int[difatCount];
        int written = 0;
        for (int i = 0; i < HeaderFatSlots; i++)
            AddFatSector(Int32(header, 76 + i * sizeof(int)));

        int difatId = Int32(header, 68);
        for (int i = 0; i < difatSectors.Length; i++)
        {
            Claim(used, difatId);
            difatSectors[i] = difatId;
            source.Read(SectorOffset(difatId, sector.Length), sector);
            for (int offset = 0; offset < sector.Length - sizeof(int); offset += sizeof(int))
                AddFatSector(Int32(sector, offset));

            difatId = Int32(sector, sector.Length - sizeof(int));
        }

        if (written != fatCount || difatId != EndOfChain)
            throw CompoundFileException.Malformed();

        int[] fat = ReadAllocationTable(source, sector, fatSectors, used.Length);
        foreach (int id in fatSectors)
        {
            if (fat[id] != FatSector)
                throw CompoundFileException.Malformed();
        }

        foreach (int id in difatSectors)
        {
            if (fat[id] != DifatSector)
                throw CompoundFileException.Malformed();
        }

        return fat;

        void AddFatSector(int id)
        {
            if (id == FreeSector && written == fatSectors.Length)
                return;
            if (written == fatSectors.Length)
                throw CompoundFileException.Malformed();

            Claim(used, id);
            fatSectors[written++] = id;
        }
    }

    private static int[] ReadAllocationTable(CompoundFileSource source, byte[] sector, int[] ids, int size)
    {
        var table = new int[size];
        int index = 0;
        foreach (int id in ids)
        {
            source.Read(SectorOffset(id, sector.Length), sector);
            int count = Math.Min(sector.Length / sizeof(int), size - index);
            for (int i = 0; i < count; i++)
                table[index++] = Int32(sector, i * sizeof(int));
        }

        return table;
    }

    private static int[] FollowChain(
        CompoundFileSource source, int id, int[] table, bool[] used, int? expectedCount, int maxCount)
    {
        if (expectedCount > maxCount)
            throw new DocumentLimitExceededException("A compound-file chain exceeds its configured limit.");

        var ids = new List<int>();
        while (id != EndOfChain)
        {
            source.CheckCancellation();
            if (ids.Count == expectedCount)
                throw CompoundFileException.Malformed();
            if (ids.Count == maxCount)
                throw new DocumentLimitExceededException("A compound-file chain exceeds its configured limit.");

            Claim(used, id);
            ids.Add(id);
            id = table[id];
        }

        if (expectedCount.HasValue && ids.Count != expectedCount)
            throw CompoundFileException.Malformed();
        return ids.ToArray();
    }

    private static void Claim(bool[] used, int id)
    {
        if ((uint)id >= (uint)used.Length || used[id])
            throw CompoundFileException.Malformed();
        used[id] = true;
    }

    private static int SectorsFor(long length, int unit, int available)
    {
        if (length < 0 || length > (long)unit * available)
            throw CompoundFileException.Malformed();
        return (int)((length + unit - 1) / unit);
    }

    private static DirectoryEntry ReadDirectoryEntry(ReadOnlySpan<byte> bytes, int version)
    {
        byte type = bytes[66];
        if (type == 0)
            return default;
        if (type is not (StorageEntry or StreamEntry or RootEntry) || bytes[67] > 1)
            throw CompoundFileException.Malformed();

        int nameLength = UInt16(bytes, 64);
        if (nameLength is < 4 or > 64 || nameLength % 2 != 0 || UInt16(bytes, nameLength - 2) != 0)
            throw CompoundFileException.Malformed();

        string name;
        try
        {
            name = DirectoryEncoding.GetString(bytes[..(nameLength - 2)]);
        }
        catch (DecoderFallbackException)
        {
            throw CompoundFileException.Malformed();
        }

        if (name.AsSpan().IndexOfAny("\0/\\:!") >= 0)
            throw CompoundFileException.Malformed();

        // Old v3 writers could leave the upper half of the length uninitialized.
        long length = version == 3
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[120..])
            : BinaryPrimitives.ReadInt64LittleEndian(bytes[120..]);
        return new DirectoryEntry(name, type, Int32(bytes, 68), Int32(bytes, 72), Int32(bytes, 76), Int32(bytes, 116), length);
    }

    private void IndexDirectory(DirectoryEntry[] directory, int[] fat, bool[] used, int[] miniFat, long miniLength)
    {
        var seen = new bool[directory.Length];
        var usedMini = new bool[miniFat.Length];
        var storages = new Stack<int>();
        var siblings = new Stack<int>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        seen[0] = true;
        storages.Push(0);

        while (storages.TryPop(out int storage))
        {
            _source.CheckCancellation();
            names.Clear();
            siblings.Push(directory[storage].Child);
            while (siblings.TryPop(out int id))
            {
                _source.CheckCancellation();
                if (id == NoEntry)
                    continue;

                Claim(seen, id);
                DirectoryEntry entry = directory[id];
                if (entry.Type is not (StorageEntry or StreamEntry))
                    throw CompoundFileException.Malformed();

                string name = NormalizeName(entry.Name);
                if (!names.Add(name))
                    throw CompoundFileException.Malformed();

                siblings.Push(entry.Right);
                siblings.Push(entry.Left);
                if (entry.Type == StorageEntry)
                {
                    if (storage == 0)
                        _rootStorageNames.Add(name);
                    storages.Push(id);
                    continue;
                }

                if (entry.Child != NoEntry)
                    throw CompoundFileException.Malformed();

                bool isMini = entry.Length < MiniStreamCutoff;
                int[] table = isMini ? miniFat : fat;
                int unit = isMini ? MiniSectorSize : _sectorSize;
                int[] sectors = FollowChain(_source, entry.Start, table, isMini ? usedMini : used,
                    SectorsFor(entry.Length, unit, table.Length), table.Length);
                if (isMini && sectors.Length > 0)
                {
                    // The last mini sector of the root stream may be short.
                    // The stream can use only the actual bytes at that location.
                    for (int i = 0; i < sectors.Length; i++)
                    {
                        long count = Math.Min(unit, entry.Length - (long)i * unit);
                        if ((long)sectors[i] * unit + count > miniLength)
                            throw CompoundFileException.Malformed();
                    }
                }

                if (storage == 0)
                    _rootStreams.Add(name, new CompoundStream(this, entry.Length, sectors, isMini));
            }
        }
    }

    // CFB compares uppercased UTF-16 units individually, leaving surrogates as-is.
    private static string NormalizeName(string name) =>
        string.Create(name.Length, name, static (units, value) =>
        {
            for (int i = 0; i < units.Length; i++)
                units[i] = char.ToUpperInvariant(value[i]);
        });

    private static long SectorOffset(int id, int sectorSize) => ((long)id + 1) * sectorSize;

    internal static int Int32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);

    internal static int UInt16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);

    private readonly record struct DirectoryEntry(string Name, byte Type, int Left, int Right, int Child, int Start, long Length);

    internal sealed class CompoundStream(CompoundFile file, long length, int[] sectors, bool isMini)
    {
        internal long Length { get; } = length;

        internal int Read(long offset, Span<byte> destination)
        {
            file._source.CheckCancellation();
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            if (offset >= Length)
                return 0;

            int count = (int)Math.Min(destination.Length, Length - offset);
            int unit = isMini ? MiniSectorSize : file._sectorSize;

            for (int written = 0; written < count;)
            {
                int id = sectors[(int)(offset / unit)];
                int withinSector = (int)(offset % unit);
                int take = Math.Min(count - written, unit - withinSector);
                long physicalOffset = SectorOffset(id, unit) + withinSector;
                if (isMini)
                {
                    long logicalOffset = (long)id * unit + withinSector;
                    int regularId = file._miniStream[(int)(logicalOffset / file._sectorSize)];
                    physicalOffset = SectorOffset(regularId, file._sectorSize) + logicalOffset % file._sectorSize;
                }

                file._source.Read(physicalOffset, destination.Slice(written, take));
                offset += take;
                written += take;
            }

            return count;
        }
    }
}
