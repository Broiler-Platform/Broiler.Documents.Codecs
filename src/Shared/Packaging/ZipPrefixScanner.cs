using System;
using System.Buffers.Binary;
using System.Text;

namespace Broiler.Documents.Packaging;

internal readonly record struct ZipPartPrefixInfo(bool HasTargetPart, int BytesConsumed);

internal readonly record struct OdfZipPrefixInfo(
    string? MediaType,
    bool HasContentPart,
    bool HasManifest,
    int BytesConsumed);

/// <summary>
/// Allocation-bounded scanner over ZIP local file headers in a probe prefix.
/// </summary>
internal static class ZipPrefixScanner
{
    private const int LocalHeaderSize = 30;
    private static ReadOnlySpan<byte> LocalHeaderSignature => [0x50, 0x4B, 0x03, 0x04];

    public static bool HasLocalHeader(ReadOnlySpan<byte> span) =>
        span.Length >= LocalHeaderSignature.Length &&
        span[..LocalHeaderSignature.Length].SequenceEqual(LocalHeaderSignature);

    public static ZipPartPrefixInfo InspectForPart(ReadOnlySpan<byte> span, string targetPartPath)
    {
        bool hasPart = false;
        int offset = 0;
        int consumed = 0;

        while (offset <= span.Length - LocalHeaderSize && HasLocalHeader(span[offset..]))
        {
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 6)..]);
            uint compressedSize = BinaryPrimitives.ReadUInt32LittleEndian(span[(offset + 18)..]);
            ushort fileNameLength = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 26)..]);
            ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 28)..]);

            int nameOffset = offset + LocalHeaderSize;
            if (fileNameLength > span.Length - nameOffset)
                break;

            int nameEnd = nameOffset + fileNameLength;
            if (AsciiPathEqualsIgnoreCase(span[nameOffset..nameEnd], targetPartPath))
                hasPart = true;

            consumed = nameEnd;
            if ((flags & 0x0008) != 0)
                break;

            long next = (long)nameEnd + extraLength + compressedSize;
            if (next > span.Length)
                break;
            offset = (int)next;
        }

        return new ZipPartPrefixInfo(hasPart, consumed);
    }

    public static OdfZipPrefixInfo InspectOdf(ReadOnlySpan<byte> span)
    {
        string? mediaType = null;
        bool hasContentPart = false;
        bool hasManifest = false;
        int offset = 0;
        int consumed = 0;
        bool first = true;

        while (offset <= span.Length - LocalHeaderSize && HasLocalHeader(span[offset..]))
        {
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 6)..]);
            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 8)..]);
            uint compressedSize = BinaryPrimitives.ReadUInt32LittleEndian(span[(offset + 18)..]);
            ushort fileNameLength = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 26)..]);
            ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 28)..]);

            int nameOffset = offset + LocalHeaderSize;
            if (fileNameLength > span.Length - nameOffset)
                break;

            int nameEnd = nameOffset + fileNameLength;
            ReadOnlySpan<byte> nameBytes = span[nameOffset..nameEnd];
            consumed = nameEnd;

            if (AsciiPathEqualsIgnoreCase(nameBytes, "content.xml"))
                hasContentPart = true;
            else if (AsciiPathEqualsIgnoreCase(nameBytes, "META-INF/manifest.xml"))
                hasManifest = true;

            long dataOffset = (long)nameEnd + extraLength;
            long next = dataOffset + compressedSize;
            if (first &&
                nameBytes.SequenceEqual("mimetype"u8) &&
                method == 0 &&
                compressedSize is > 0 and <= 128 &&
                next <= span.Length)
            {
                mediaType = Encoding.ASCII.GetString(span.Slice((int)dataOffset, (int)compressedSize)).Trim();
                consumed = (int)next;
            }

            first = false;

            if ((flags & 0x0008) != 0)
                break;

            if (next > span.Length)
                break;
            offset = (int)next;
        }

        return new OdfZipPrefixInfo(mediaType, hasContentPart, hasManifest, consumed);
    }

    private static bool AsciiPathEqualsIgnoreCase(ReadOnlySpan<byte> rawPath, string expectedSlashPath)
    {
        if (rawPath.Length != expectedSlashPath.Length)
            return false;

        for (int i = 0; i < rawPath.Length; i++)
        {
            byte b = rawPath[i];
            if (b > 0x7F)
                return false;

            char c = b == (byte)'\\' ? '/' : (char)b;
            char e = expectedSlashPath[i];
            if (c == e)
                continue;

            if (char.ToUpperInvariant(c) != char.ToUpperInvariant(e))
                return false;
        }

        return true;
    }
}
