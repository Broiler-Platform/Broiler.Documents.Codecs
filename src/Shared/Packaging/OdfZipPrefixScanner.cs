using System;
using System.Text;

namespace Broiler.Documents.Packaging;

internal readonly record struct OdfZipPrefixInfo(
    string? MediaType,
    bool HasContentPart,
    bool HasManifest,
    int BytesConsumed);

/// <summary>Recognizes OpenDocument package markers within a ZIP probe prefix.</summary>
internal static class OdfZipPrefixScanner
{
    public static OdfZipPrefixInfo Inspect(ReadOnlySpan<byte> span)
    {
        string? mediaType = null;
        bool hasContentPart = false;
        bool hasManifest = false;
        int offset = 0;
        int consumed = 0;
        while (ZipPrefixScanner.TryReadLocalEntry(span, offset, out ZipLocalEntry entry))
        {
            ReadOnlySpan<byte> nameBytes = span[entry.NameStart..entry.NameEnd];
            consumed = entry.NameEnd;

            if (ZipPrefixScanner.AsciiPathEqualsIgnoreCase(nameBytes, "content.xml"))
                hasContentPart = true;
            else if (ZipPrefixScanner.AsciiPathEqualsIgnoreCase(nameBytes, "META-INF/manifest.xml"))
                hasManifest = true;

            long compressedSize = entry.DataEnd - entry.DataStart;
            if (offset == 0 &&
                nameBytes.SequenceEqual("mimetype"u8) &&
                entry.CompressionMethod == 0 &&
                compressedSize is > 0 and <= 128 &&
                entry.DataEnd <= span.Length)
            {
                mediaType = Encoding.ASCII.GetString(span.Slice((int)entry.DataStart, (int)compressedSize)).Trim();
                consumed = (int)entry.DataEnd;
            }

            if (entry.HasDataDescriptor || entry.DataEnd > span.Length)
                break;
            offset = (int)entry.DataEnd;
        }

        return new OdfZipPrefixInfo(mediaType, hasContentPart, hasManifest, consumed);
    }
}
