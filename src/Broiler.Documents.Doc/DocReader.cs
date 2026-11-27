using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;
using Broiler.Documents.Text;
using CompoundStream = Broiler.Documents.LegacyOffice.CompoundFile.CompoundStream;

namespace Broiler.Documents.Doc;

internal sealed partial class DocReader
{
    private readonly CompoundFile _file;
    private readonly DocumentReadRequest _request;
    private readonly CompoundStream _word;
    private readonly CompoundStream _table;
    private readonly CompoundStream? _data;
    private readonly byte[] _fib;
    private readonly int _bodyLength;
    private readonly long _storyLength;
    private readonly List<DocumentDiagnostic> _diagnostics = [];
    private readonly HashSet<string> _diagnosticCodes = new(StringComparer.Ordinal);
    private bool _partial;
    private int _propertiesRead;

    internal DocReader(CompoundFile file, DocumentReadRequest request)
    {
        _file = file;
        _request = request;
        // The shared classifier validates the effective version and FIB dimensions.
        _word = file.FindRootStream("WordDocument")!;
        ushort flags = U16(ReadRange(_word, 0, 32), 10);
        if ((flags & 0x8100) != 0)
            throw new DocFormatException("Encrypted or obfuscated Word documents are unsupported.", "doc.protection.unsupported");
        if ((flags & 3) != 0)
            throw new DocFormatException("Word templates and glossaries are unsupported.", "doc.kind.unsupported");
        _table = file.FindRootStream((flags & 0x200) == 0 ? "0Table" : "1Table")
            ?? throw new DocFormatException("The DOC table stream selected by the FIB is missing.");
        _fib = ReadRange(_word, 0, 154 + 93 * 8);
        _data = file.FindRootStream("Data");
        _bodyLength = I32(_fib, 76);
        Require(_bodyLength >= 0, "The DOC main-story length is negative.");
        CheckBudget(_bodyLength, Math.Min(_request.Limits.MaxDocumentBytes / 2, 16_000_000));
        _storyLength = _bodyLength;
        foreach (int offset in new[] { 80, 84, 92, 96, 100, 104 })
        {
            int count = I32(_fib, offset);
            Require(count >= 0, "A DOC story length is negative.");
            if (count > 0)
                Loss("doc.stories.omitted", "Footnotes, running content, comments, endnotes or text boxes were omitted.");
            _storyLength += count;
        }

        if ((flags & 0xC00) != 0)
            Warn("doc.edit-restriction", "The source recommends read-only access or reserves write access.");
    }

    internal DocumentReadResult Read()
    {
        foreach (string storage in _file.RootStorageNames)
        {
            if (storage.Equals("Macros", StringComparison.OrdinalIgnoreCase)
                || storage.Equals("_VBA_PROJECT_CUR", StringComparison.OrdinalIgnoreCase))
                Warn("doc.macros.omitted", "Macro storage was ignored.");
            if (storage.Equals("ObjectPool", StringComparison.OrdinalIgnoreCase))
                Loss("doc.objects.omitted", "Embedded objects were omitted.");
        }

        if (_file.FindRootStream("\u0005SummaryInformation") is not null
            || _file.FindRootStream("\u0005DocumentSummaryInformation") is not null)
            Warn("doc.metadata.omitted", "Compound-file property sets were omitted.");
        if (Pair(40).Length > 4 || Pair(41).Length > 4)
            Loss("doc.objects.omitted", "Drawing content was omitted.");

        Body body = ReadBody();
        var (geometry, breaks) = ReadSections();
        RichTextDocument document = Project(body, ReadFormattingPages(12, paragraph: false),
            ReadFormattingPages(13, paragraph: true), breaks).WithPageGeometry(geometry);
        return new DocumentReadResult(document, _diagnostics,
            _partial ? DocumentResultStatus.Partial : DocumentResultStatus.Success);
    }

    private Body ReadBody()
    {
        byte[] clx = Table(33);
        int at = 0;
        var groups = new List<byte[]>();
        while (at < clx.Length && clx[at] == 1)
        {
            int size = U16(clx, at + 1);
            groups.Add(Slice(clx, at + 3, size).ToArray());
            CheckBudget(groups.Count, 131_072);
            at += size + 3;
        }

        Require(at < clx.Length && clx[at] == 2, "The DOC CLX has no piece table.");
        int length = I32(clx, at + 1);
        at += 5;
        Require(length == clx.Length - at && length >= 4 && (length - 4) % 12 == 0,
            "The DOC piece table has an invalid length.");
        ReadOnlySpan<byte> plc = Slice(clx, at, length);
        int count = (length - 4) / 12;
        CheckBudget(count, 262_144);
        Require(I32(plc, 0) == 0, "The DOC piece table does not start at character zero.");
        int last = I32(plc, count * 4);
        Require(last == _storyLength || (_storyLength > _bodyLength && last == _storyLength + 1),
            "The DOC piece table disagrees with the story lengths.");
        var pieces = new List<Piece>();
        var text = new char[_bodyLength];
        for (int i = 0; i < count; i++)
        {
            _request.CancellationToken.ThrowIfCancellationRequested();
            int cp = I32(plc, i * 4);
            int end = I32(plc, (i + 1) * 4);
            Require(cp >= 0 && end > cp && end <= last, "The DOC piece positions are not increasing.");
            int descriptor = 4 * (count + 1) + i * 8;
            uint fc = U32(plc, descriptor + 2);
            bool compressed = (fc & 0x40000000) != 0;
            int stride = compressed ? 1 : 2;
            int offset = (int)(fc & 0x3fffffff);
            Require((fc & 0x80000000) == 0 && (!compressed || offset % 2 == 0), "A DOC piece has an invalid file position.");
            if (compressed)
                offset /= 2;
            Require(offset <= _word.Length && (long)(end - cp) * stride <= _word.Length - offset,
                "A DOC piece points outside WordDocument.");
            int bodyEnd = Math.Min(end, _bodyLength);
            if (bodyEnd <= cp)
                continue;

            ushort prm = U16(plc, descriptor + 6);
            byte[] properties = [];
            if ((prm & 1) != 0)
            {
                int group = prm >> 1;
                Require(group < groups.Count, "A DOC piece refers to a missing property group.");
                properties = groups[group];
            }
            else if (prm != 0)
            {
                properties = SimplePieceProperty(prm);
            }

            pieces.Add(new Piece(cp, bodyEnd, offset, stride, properties));
            const int chunk = 8192;
            byte[] buffer = new byte[Math.Min(bodyEnd - cp, chunk) * stride];
            for (int start = cp; start < bodyEnd;)
            {
                int take = Math.Min(chunk, bodyEnd - start);
                ReadInto(_word, offset + (long)(start - cp) * stride, buffer.AsSpan(0, take * stride));
                for (int j = 0; j < take; j++)
                {
                    text[start + j] = compressed ? DecodeCompressed(buffer[j]) : (char)U16(buffer, j * 2);
                }
                start += take;
            }
        }
        return new Body(text, [.. pieces]);
    }

    // MS-DOC FcCompressed applies only this subset of the Windows-1252 substitutions.
    private static char DecodeCompressed(byte value) =>
        value is >= 0x82 and <= 0x8c or >= 0x91 and <= 0x9c or 0x9f ? Windows1252.Decode(value) : (char)value;

    private byte[] SimplePieceProperty(ushort prm)
    {
        ushort opcode = ((prm >> 1) & 0x7f) switch
        {
            0x05 => 0x2461,
            0x07 => 0x2405,
            0x08 => 0x2406,
            0x09 => 0x2407,
            0x0c => 0x260a,
            0x18 => 0x2416,
            0x19 => 0x2417,
            0x41 => 0x0800,
            0x42 => 0x0801,
            0x47 => 0x0806,
            0x4b => 0x080a,
            0x53 => 0x2a33,
            0x55 => 0x0835,
            0x56 => 0x0836,
            0x57 => 0x0837,
            0x5c => 0x083c,
            0x5e => 0x2a3e,
            0x62 => 0x2a42,
            0x76 => 0x0856,
            0x78 => 0x244b,
            _ => 0,
        };
        if (opcode != 0)
            return [(byte)opcode, (byte)(opcode >> 8), (byte)(prm >> 8)];

        Warn("doc.formatting.piece", "A simple piece formatting property was omitted.");
        return [];
    }

    private (uint Offset, uint Length) Pair(int index) => (U32(_fib, 154 + index * 8), U32(_fib, 158 + index * 8));

    private byte[] Table(int index)
    {
        var (offset, length) = Pair(index);
        return length == 0 ? [] : ReadRange(_table, offset, length);
    }

    private byte[] ReadRange(CompoundStream stream, long offset, long count)
    {
        Require(offset >= 0 && offset <= stream.Length && count >= 0 && count <= stream.Length - offset,
            "A required DOC range points outside its stream.");
        CheckBudget(count, Math.Min(_request.Limits.MaxBinBytes, 32_000_000));
        var bytes = new byte[(int)count];
        ReadInto(stream, offset, bytes);
        return bytes;
    }

    private static void ReadInto(CompoundStream stream, long offset, Span<byte> bytes) =>
        Require(stream.Read(offset, bytes) == bytes.Length, "A required DOC range is truncated.");

    private static void CheckBudget(long count, long maximum)
    {
        if (count > maximum)
            throw new DocFormatException("A DOC structure exceeded the import budget.", DocumentDiagnosticCodes.InputTooLarge);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new DocFormatException(message);
    }

    private void Warn(string code, string message)
    {
        if (_diagnosticCodes.Add(code))
            _diagnostics.Add(new DocumentDiagnostic(DocumentDiagnosticSeverity.Warning, code, message));
    }

    private void Loss(string code, string message)
    {
        _partial = true;
        Warn(code, message);
    }

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> bytes, int at, int count)
    {
        Require(at >= 0 && at <= bytes.Length && count >= 0 && count <= bytes.Length - at,
            "A DOC structure is truncated.");
        return bytes.Slice(at, count);
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(bytes, at, 2));
    private static short I16(ReadOnlySpan<byte> bytes, int at) => (short)U16(bytes, at);
    private static uint U32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, at, 4));
    private static int I32(ReadOnlySpan<byte> bytes, int at) => (int)U32(bytes, at);
    private static string Utf16(ReadOnlySpan<byte> bytes) => Encoding.Unicode.GetString(bytes);

    private readonly record struct Piece(int Start, int End, int Offset, int Stride, byte[] Properties)
    {
        internal int FilePosition(int cp) => Offset + (cp - Start) * Stride;
    }

    private sealed record Body(char[] Text, Piece[] Pieces);
}
