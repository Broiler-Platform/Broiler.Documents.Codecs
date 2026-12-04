using System;
using System.Text;

namespace Broiler.Documents.Pdf.Structure;

/// <summary>
/// Decodes PDF text strings (ISO 32000-1 §7.9.2.2 and PDF 2.0 §7.9.2.2.1):
/// UTF-16BE (<c>FE FF</c>), UTF-16LE (<c>FF FE</c>), UTF-8 (<c>EF BB BF</c>),
/// or <see cref="PdfDocEncoding"/> when no byte-order mark is present.
/// </summary>
internal static class PdfTextString
{
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return string.Empty;

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return DecodeUtf16(bytes[2..], bigEndian: true);

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return DecodeUtf16(bytes[2..], bigEndian: false);

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes[3..]);

        return DecodePdfDoc(bytes);
    }

    public static string DecodePdfDoc(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return string.Empty;

        var builder = new StringBuilder(bytes.Length);
        foreach (byte b in bytes)
            builder.Append(PdfDocEncoding.ToChar(b));
        return builder.ToString();
    }

    public static string DecodeUtf16BigEndian(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return string.Empty;
        if (bytes.Length == 1)
            return ((char)bytes[0]).ToString();

        return DecodeUtf16(bytes, bigEndian: true);
    }

    private static string DecodeUtf16(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        var builder = new StringBuilder((bytes.Length + 1) / 2);
        for (int i = 0; i + 1 < bytes.Length; i += 2)
        {
            char unit = (char)(bigEndian
                ? (bytes[i] << 8) | bytes[i + 1]
                : (bytes[i + 1] << 8) | bytes[i]);

            if (char.IsHighSurrogate(unit))
            {
                if (i + 3 < bytes.Length)
                {
                    char next = (char)(bigEndian
                        ? (bytes[i + 2] << 8) | bytes[i + 3]
                        : (bytes[i + 3] << 8) | bytes[i + 2]);
                    if (char.IsLowSurrogate(next))
                    {
                        builder.Append(unit);
                        builder.Append(next);
                        i += 2;
                        continue;
                    }
                }

                builder.Append('\uFFFD');
                continue;
            }

            if (char.IsLowSurrogate(unit))
            {
                builder.Append('\uFFFD');
                continue;
            }

            builder.Append(unit);
        }

        if ((bytes.Length & 1) != 0)
            builder.Append('\uFFFD');

        return builder.ToString();
    }
}
