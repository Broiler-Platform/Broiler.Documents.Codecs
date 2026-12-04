using System;
using System.Globalization;
using System.Text;

namespace Broiler.Documents.Pdf.Writing;

/// <summary>
/// Shared low-level PDF scalar and text-string formatting helpers used by
/// <see cref="PdfWriter"/> and <see cref="PdfRasterPageWriter"/>.
/// </summary>
internal static class PdfSyntaxPrimitives
{
    public static string FormatNumber(double value)
    {
        double rounded = Math.Round(value, 4);
        if (rounded == 0)
            return "0";

        string text = rounded.ToString("0.####", CultureInfo.InvariantCulture);
        return text.Length == 0 ? "0" : text;
    }

    /// <summary>
    /// Encodes a PDF metadata text string: pure <see cref="Structure.PdfDocEncoding"/>
    /// as single bytes when every character is representable, otherwise UTF-16BE
    /// with a <c>FE FF</c> byte-order mark (replacing any unpaired surrogates with U+FFFD).
    /// </summary>
    public static byte[] EncodeTextString(string text)
    {
        string clean = SanitizeSurrogates(text);
        var pdfDoc = new byte[clean.Length];
        bool allPdfDoc = true;
        for (int i = 0; i < clean.Length; i++)
        {
            if (!Structure.PdfDocEncoding.TryFromChar(clean[i], out pdfDoc[i]))
            {
                allPdfDoc = false;
                break;
            }
        }

        if (allPdfDoc)
            return pdfDoc;

        var utf16 = new byte[(clean.Length * 2) + 2];
        utf16[0] = 0xFE;
        utf16[1] = 0xFF;
        for (int i = 0; i < clean.Length; i++)
        {
            utf16[2 + (i * 2)] = (byte)(clean[i] >> 8);
            utf16[3 + (i * 2)] = (byte)clean[i];
        }

        return utf16;
    }

    public static string FormatHexUtf16TextString(string? text)
    {
        string clean = SanitizeSurrogates(text ?? string.Empty);
        var hex = new StringBuilder("<FEFF");
        foreach (char c in clean)
            hex.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        return hex.Append('>').ToString();
    }

    private static string SanitizeSurrogates(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }
                return RebuildClean(text);
            }
            if (char.IsLowSurrogate(c))
                return RebuildClean(text);
        }

        return text;

        static string RebuildClean(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsHighSurrogate(c) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1]))
                {
                    sb.Append(c).Append(raw[++i]);
                }
                else if (char.IsSurrogate(c))
                {
                    sb.Append('\uFFFD');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
