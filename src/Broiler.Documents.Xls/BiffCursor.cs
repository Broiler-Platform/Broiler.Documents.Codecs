using System;
using System.Buffers.Binary;
using System.Threading;
using Broiler.Documents.LegacyOffice;

namespace Broiler.Documents.Xls;

// MS-XLS §§2.1.3–2.1.4, 2.4.21 and 2.4.58. Payload spans last until the next read.
internal sealed class BiffCursor(CompoundFile.CompoundStream stream, long start, long end, XlsBudget budget)
{
    private const int MaxPayload = 8224;
    private readonly byte[] _buffer = new byte[MaxPayload];
    private int _length;
    private BiffType? _next;
    public long Position { get; private set; } = start;
    public long Remaining => end - Position;
    public long Offset { get; private set; }
    public ReadOnlySpan<byte> Data => _buffer.AsSpan(0, PayloadLength);

    public BiffType? Peek()
    {
        if (_next.HasValue || Position == end)
            return _next;
        Span<byte> header = stackalloc byte[4];
        if (Remaining < header.Length || stream.Read(Position, header) != header.Length)
            throw new BiffFormatException(Position, "A BIFF8 record header extends past its substream.");

        _length = BiffBytes.U16(header, 2);
        if (_length > MaxPayload || _length > Remaining - header.Length)
            throw new BiffFormatException(Position, "A BIFF8 record length exceeds its substream.");
        _next = (BiffType)BiffBytes.U16(header, 0);
        return _next;
    }

    public BiffType Read()
    {
        BiffType type = Peek() ?? throw new BiffFormatException(Position, "A BIFF8 substream ended without an EOF record.");
        budget.Record();
        Offset = Position;
        if (stream.Read(Position + 4, _buffer.AsSpan(0, _length)) != _length)
            throw new BiffFormatException(Offset, "A BIFF8 record is truncated.");
        PayloadLength = _length;
        Position += 4 + _length;
        _next = null;
        return type;
    }

    private int PayloadLength { get; set; }

    public void ReadBof(int subtype)
    {
        if (Read() != BiffType.Bof || Data.Length != 16 || BiffBytes.U16(Data, 0) != 0x0600
            || BiffBytes.U16(Data, 2) != subtype)
            throw new BiffFormatException(Offset, "A BIFF8 substream has an unexpected beginning record.");
    }

    public void SkipContinuations()
    {
        while (Peek() == BiffType.Continue)
            Read();
    }

    public void CheckPadding()
    {
        while (Remaining > 0)
        {
            int count = (int)Math.Min(_buffer.Length, Remaining);
            Span<byte> bytes = _buffer.AsSpan(0, count);
            if (stream.Read(Position, bytes) != count || bytes.ContainsAnyExcept((byte)0))
                throw new BiffFormatException(Position, "Unexpected data follows a BIFF8 substream.");
            Position += count;
        }
    }
}

internal static class BiffBytes
{
    public static int U16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
    public static int I32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    public static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    public static double Double(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadDoubleLittleEndian(data[offset..]);

    public static void Require(ReadOnlySpan<byte> data, int length, long offset)
    {
        if (data.Length < length)
            throw new BiffFormatException(offset, "A BIFF8 record is shorter than its required fields.");
    }

    public static void Exact(ReadOnlySpan<byte> data, int length, long offset)
    {
        if (data.Length != length)
            throw new BiffFormatException(offset, "A BIFF8 record has an unexpected length.");
    }
}

internal enum BiffType : ushort
{
    Formula = 0x0006, Eof = 0x000A, Header = 0x0014, Footer = 0x0015,
    Name = 0x0018, Note = 0x001C, Date1904 = 0x0022, ExternalName = 0x0023,
    LeftMargin = 0x0026, RightMargin = 0x0027, TopMargin = 0x0028, BottomMargin = 0x0029,
    FilePass = 0x002F, Font = 0x0031, Continue = 0x003C, Pane = 0x0041,
    DataConnectionReference = 0x0051, DefaultColumnWidth = 0x0055, Object = 0x005D, Template = 0x0060,
    ColumnInfo = 0x007D, Guts = 0x0080, WorksheetFlags = 0x0081, HorizontalCenter = 0x0083, VerticalCenter = 0x0084,
    BoundSheet = 0x0085, WriteProtect = 0x0086, Palette = 0x0092, StandardWidth = 0x0099,
    FilterMode = 0x009B, AutoFilterInfo = 0x009D, AutoFilter = 0x009E, PrintSetup = 0x00A1,
    PivotView = 0x00B0, MulRk = 0x00BD, MulBlank = 0x00BE,
    ObProj = 0x00D3, RString = 0x00D6, Xf = 0x00E0, MergeCells = 0x00E5,
    DrawingGroup = 0x00EB, Drawing = 0x00EC, Sst = 0x00FC, LabelSst = 0x00FD,
    SupBook = 0x01AE, ConditionalFormat = 0x01B0, ConditionalRule = 0x01B1,
    ValidationList = 0x01B2, TextObject = 0x01B6, Hyperlink = 0x01B8, Validation = 0x01BE,
    Dimensions = 0x0200, Blank = 0x0201, Number = 0x0203, Label = 0x0204,
    BoolErr = 0x0205, String = 0x0207, Row = 0x0208,
    Array = 0x0221, DefaultRowHeight = 0x0225, Table = 0x0236, Window2 = 0x023E, Rk = 0x027E,
    Format = 0x041E, SharedFormula = 0x04BC, HyperlinkTooltip = 0x0800, Bof = 0x0809,
    XfExtension = 0x087D, ConditionalFormat12 = 0x0879, ConditionalRule12 = 0x087A,
    HeaderFooter = 0x089C, Connection = 0x0876,
}

internal sealed class XlsBudget(DocumentLimits limits, CancellationToken cancellation)
{
    private readonly long _maxText = Math.Min(limits.MaxDocumentBytes, 16 * 1024 * 1024);
    private readonly long _maxRecords = Math.Min(limits.MaxDocumentBytes / 4, 2_000_000);
    private readonly long _maxRows = Math.Min(limits.MaxParagraphCount, 262144);
    private long _text, _projectedText, _records, _paragraphs, _cells, _rows, _mergeSlots;

    public int MaxDepth => limits.MaxGroupDepth;
    public void CheckCancellation() => cancellation.ThrowIfCancellationRequested();

    public void Record()
    {
        CheckCancellation();
        Charge(ref _records, 1, _maxRecords);
    }

    public void Characters(int count)
    {
        if (count > limits.MaxRunLength)
            throw Limit();
        Charge(ref _text, count, _maxText);
    }

    public void Rows(int count) => Charge(ref _rows, count, _maxRows);
    public void CellRecord() => Charge(ref _cells, 1, _maxRows);
    public void MergeSlots(int count) => Charge(ref _mergeSlots, count, Math.Min(1_048_576, limits.MaxParagraphCount));
    public void BlankParagraph() => Charge(ref _paragraphs, 1, limits.MaxParagraphCount);

    public void Cell(string text)
    {
        if (text.Length > limits.MaxRunLength)
            throw Limit();
        Charge(ref _projectedText, text.Length, _maxText);
        Charge(ref _paragraphs, 1L + text.AsSpan().Count('\n'), limits.MaxParagraphCount);
    }

    private static void Charge(ref long used, long count, long maximum)
    {
        if (count > maximum - used)
            throw Limit();
        used += count;
    }

    public static DocumentLimitExceededException Limit() => new("XLS import exceeded a configured record, text or projection limit.");
}
