using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Broiler.Documents.Packaging;

/// <param name="MediaType">The content of the <c>mimetype</c> entry, or null when the prefix does not hold it.</param>
/// <param name="ManifestMediaType">The type the manifest states for the whole package, or null. Only meaningful without a <paramref name="MediaType"/>.</param>
/// <param name="HasContentPart">Whether a <c>content.xml</c> entry was seen.</param>
/// <param name="HasManifest">Whether a <c>META-INF/manifest.xml</c> entry was seen.</param>
/// <param name="BytesConsumed">How much of the prefix the answer rests on.</param>
internal readonly record struct OdfZipPrefixInfo(
    string? MediaType,
    string? ManifestMediaType,
    bool HasContentPart,
    bool HasManifest,
    int BytesConsumed);

/// <summary>
/// Recognizes OpenDocument package markers within a ZIP probe prefix. ODF asks
/// for the <c>mimetype</c> entry to be first and stored, but tools that repack a
/// package deflate it, move it, or write its size in a data descriptor only, and
/// office suites open the result; so all of that is read here too.
/// </summary>
internal static class OdfZipPrefixScanner
{
    private const ushort Stored = 0;
    private const ushort Deflated = 8;

    /// <summary>The longest media type believed; the OpenDocument ones have at most about 60 bytes.</summary>
    private const int MaxMediaTypeBytes = 128;

    /// <summary>How much of a manifest is inflated. Its entry for the package itself comes first.</summary>
    private const int MaxManifestBytes = 16 * 1024;

    private static ReadOnlySpan<byte> DataDescriptorSignature => "PK\x07\x08"u8;

    public static OdfZipPrefixInfo Inspect(ReadOnlySpan<byte> span)
    {
        string? manifestMediaType = null;
        bool hasContentPart = false;
        bool hasManifest = false;
        int offset = 0;
        int consumed = 0;
        while (ZipPrefixScanner.TryReadLocalEntry(span, offset, out ZipLocalEntry entry))
        {
            ReadOnlySpan<byte> nameBytes = span[entry.NameStart..entry.NameEnd];
            consumed = entry.NameEnd;
            bool isFirstManifest = !hasManifest && ZipPrefixScanner.AsciiPathEqualsIgnoreCase(nameBytes, OdfPackage.ManifestPart);

            if (ZipPrefixScanner.AsciiPathEqualsIgnoreCase(nameBytes, "content.xml"))
                hasContentPart = true;
            else if (isFirstManifest)
                hasManifest = true;

            if (!TryFindData(span, entry, out ReadOnlySpan<byte> data, out int next))
                break;

            if (nameBytes.SequenceEqual("mimetype"u8))
            {
                string? mediaType = ReadMediaType(data, entry.CompressionMethod);
                if (mediaType is not null)
                {
                    return new OdfZipPrefixInfo(
                        mediaType, manifestMediaType, hasContentPart, hasManifest, (int)entry.DataStart + data.Length);
                }
            }
            else if (isFirstManifest)
            {
                manifestMediaType = ReadManifestMediaType(data, entry.CompressionMethod);
                consumed = (int)entry.DataStart + data.Length;
            }

            offset = next;
        }

        return new OdfZipPrefixInfo(null, manifestMediaType, hasContentPart, hasManifest, consumed);
    }

    /// <summary>
    /// Finds an entry's data and where the next entry starts, if the prefix holds
    /// all of it. An entry written to a stream may state its size only in a
    /// descriptor after the data; that is found by its signature and believed
    /// only where the size in it is the distance to it.
    /// </summary>
    private static bool TryFindData(
        ReadOnlySpan<byte> span, ZipLocalEntry entry, out ReadOnlySpan<byte> data, out int next)
    {
        data = default;
        next = 0;
        if (entry.DataEnd > span.Length)
            return false;

        int start = (int)entry.DataStart;
        int length = (int)(entry.DataEnd - entry.DataStart);
        if (!entry.HasDataDescriptor)
        {
            data = span.Slice(start, length);
            next = (int)entry.DataEnd;
            return true;
        }

        ReadOnlySpan<byte> rest = span[start..];
        if (length > 0)
        {
            // The header states the size as well, so the signature, which a
            // writer may leave out, is not needed to find the end.
            data = rest[..length];
            next = start + length + (rest[length..].StartsWith(DataDescriptorSignature) ? 16 : 12);
            return true;
        }

        for (int from = 0; ;)
        {
            int found = rest[from..].IndexOf(DataDescriptorSignature);
            if (found < 0 || from + found > rest.Length - 16)
                return false;

            length = from + found;
            if (BinaryPrimitives.ReadUInt32LittleEndian(rest[(length + 8)..]) == (uint)length)
            {
                data = rest[..length];
                next = start + length + 16;
                return true;
            }

            from = length + DataDescriptorSignature.Length;
        }
    }

    private static string? ReadMediaType(ReadOnlySpan<byte> data, ushort method)
    {
        // Deflate never needs to make so short a text much longer.
        if (data.Length > MaxMediaTypeBytes * 2)
            return null;

        // One byte more than is believed tells a text that is too long from one that just fits.
        byte[]? content = ReadContent(data, method, MaxMediaTypeBytes + 1);
        if (content is null || content.Length > MaxMediaTypeBytes)
            return null;

        string mediaType = Encoding.ASCII.GetString(content).Trim();
        return mediaType.Length > 0 ? mediaType : null;
    }

    /// <summary>Reads the media type of the manifest's entry for <c>/</c>, the package itself.</summary>
    private static string? ReadManifestMediaType(ReadOnlySpan<byte> data, ushort method)
    {
        byte[]? content = ReadContent(data, method, MaxManifestBytes);
        if (content is null)
            return null;

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content, writable: false), settings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element &&
                    reader.LocalName == "file-entry" &&
                    reader.NamespaceURI == OdfPackage.ManifestNamespace.NamespaceName &&
                    reader.GetAttribute("full-path", reader.NamespaceURI) == "/")
                {
                    string? mediaType = reader.GetAttribute("media-type", reader.NamespaceURI)?.Trim();
                    return string.IsNullOrEmpty(mediaType) ? null : mediaType;
                }
            }
        }
        catch (XmlException)
        {
            // Damaged, or cut off at the limit before the entry: it states no type.
        }

        return null;
    }

    /// <summary>Reads at most <paramref name="limit"/> bytes of an entry's content, or null if it cannot be read.</summary>
    private static byte[]? ReadContent(ReadOnlySpan<byte> data, ushort method, int limit)
    {
        if (method == Stored)
            return data[..Math.Min(data.Length, limit)].ToArray();

        if (method != Deflated)
            return null;

        try
        {
            using var inflater = new DeflateStream(new MemoryStream(data.ToArray(), writable: false), CompressionMode.Decompress);
            byte[] content = new byte[limit];
            int read = inflater.ReadAtLeast(content, limit, throwOnEndOfStream: false);
            return content[..read];
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return null;
        }
    }
}
