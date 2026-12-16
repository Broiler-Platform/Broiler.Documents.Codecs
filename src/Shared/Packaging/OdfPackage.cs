using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Packaging;

internal readonly record struct OdfFlatPrefixInfo(bool IsDocumentRoot, string? MediaType, int BytesConsumed)
{
    public static OdfFlatPrefixInfo None => default;
}

/// <summary>
/// Recognizes flat single-file OpenDocument XML documents (<c>.fodt</c>, <c>.fods</c>)
/// under an <c>office:document</c> root without parsing the full XML stream.
/// </summary>
internal static partial class OdfFlatDocument
{
    public const string OfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    public static bool LooksLikeXml(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 2 &&
            ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
        {
            return true;
        }

        int index = bytes.StartsWith(Utf8Bom) ? Utf8Bom.Length : 0;
        while (index < bytes.Length && bytes[index] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            index++;

        return index < bytes.Length && bytes[index] == (byte)'<';
    }

    public static OdfFlatPrefixInfo InspectPrefix(ReadOnlySpan<byte> span)
    {
        if (!LooksLikeXml(span) || (span.Length >= 2 && (span[0] == 0xFF || span[0] == 0xFE)))
            return OdfFlatPrefixInfo.None;

        int start = span.StartsWith(Utf8Bom) ? Utf8Bom.Length : 0;
        string text = Encoding.UTF8.GetString(span[start..]);
        int index = SkipProlog(text);
        if (index < 0)
            return OdfFlatPrefixInfo.None;

        Match root = RootElement().Match(text, index);
        if (!root.Success || root.Index != index || root.Groups["local"].Value != "document")
            return OdfFlatPrefixInfo.None;

        int tagEnd = text.IndexOf('>', index);
        string tag = tagEnd < 0 ? text[index..] : text[index..(tagEnd + 1)];

        string rootPrefix = root.Groups["prefix"].Value;
        string? officePrefix = null;
        bool rootInOffice = false;
        foreach (Match declaration in NamespaceDeclaration().Matches(tag))
        {
            if (declaration.Groups["uri"].Value != OfficeNamespace)
                continue;

            string declared = declaration.Groups["prefix"].Value;
            if (declared == rootPrefix)
                rootInOffice = true;
            if (declared.Length > 0)
                officePrefix ??= declared;
        }

        if (!rootInOffice)
            return OdfFlatPrefixInfo.None;

        string? mediaType = null;
        if (officePrefix is not null)
        {
            foreach (Match attribute in MimeTypeAttribute().Matches(tag))
            {
                if (attribute.Groups["prefix"].Value == officePrefix)
                {
                    mediaType = attribute.Groups["value"].Value.Trim();
                    break;
                }
            }
        }

        int consumed = start + Encoding.UTF8.GetByteCount(text.AsSpan(0, index + tag.Length));
        return new OdfFlatPrefixInfo(IsDocumentRoot: true, mediaType, Math.Min(consumed, span.Length));
    }

    private static int SkipProlog(string text)
    {
        int index = 0;
        while (true)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
                index++;

            if (index >= text.Length || text[index] != '<')
                return -1;

            string? close =
                text.AsSpan(index).StartsWith("<?") ? "?>" :
                text.AsSpan(index).StartsWith("<!--") ? "-->" :
                text.AsSpan(index).StartsWith("<!") ? ">" :
                null;
            if (close is null)
                return index;

            int end = text.IndexOf(close, index, StringComparison.Ordinal);
            if (end < 0)
                return -1;
            index = end + close.Length;
        }
    }

    [GeneratedRegex(@"<(?:(?<prefix>[A-Za-z_][\w.\-]*):)?(?<local>[A-Za-z_][\w.\-]*)", RegexOptions.CultureInvariant)]
    private static partial Regex RootElement();

    [GeneratedRegex(@"\sxmlns(?::(?<prefix>[A-Za-z_][\w.\-]*))?\s*=\s*(?<q>[""'])(?<uri>.*?)\k<q>", RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceDeclaration();

    [GeneratedRegex(@"\s(?<prefix>[A-Za-z_][\w.\-]*):mimetype\s*=\s*(?<q>[""'])(?<value>.*?)\k<q>", RegexOptions.CultureInvariant)]
    private static partial Regex MimeTypeAttribute();
}

/// <summary>What <c>META-INF/manifest.xml</c> states about an ODF package's parts.</summary>
internal sealed class OdfManifest(Dictionary<string, string> mediaTypes, bool isEncrypted)
{
    private readonly Dictionary<string, string> _mediaTypes = mediaTypes;

    public static OdfManifest Empty { get; } =
        new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), isEncrypted: false);

    public bool IsEncrypted { get; } = isEncrypted;

    public string? MediaTypeFor(string path) =>
        _mediaTypes.TryGetValue(DocumentPackage.NormalizePath(path), out string? mediaType) ? mediaType : null;
}

/// <summary>Shared OpenDocument package manifest and entry helpers.</summary>
internal static class OdfPackage
{
    public const string ManifestPart = "META-INF/manifest.xml";
    public static readonly XNamespace ManifestNamespace =
        "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    public static ZipArchiveEntry? FindEntry(ZipArchive archive, string path) =>
        DocumentPackage.FindEntry(archive, path);

    public static string NormalizePath(string path) =>
        DocumentPackage.NormalizePath(path);

    public static OdfManifest ReadManifest(
        ZipArchive archive,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics,
        string diagnosticCode,
        string partDescription = "Manifest XML",
        XmlImpliedPrefixes? impliedPrefixes = null)
    {
        ZipArchiveEntry? entry = FindEntry(archive, ManifestPart);
        if (entry is null)
            return OdfManifest.Empty;

        XDocument? xml = DocumentPackage.LoadEntryXml(
            entry,
            limits.MaxBinBytes,
            diagnostics,
            diagnosticCode,
            partDescription,
            LoadOptions.None,
            impliedPrefixes);
        if (xml?.Root is null)
            return OdfManifest.Empty;

        var mediaTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool encrypted = false;
        foreach (XElement file in xml.Root.Elements(ManifestNamespace + "file-entry"))
        {
            string? path = (string?)file.Attribute(ManifestNamespace + "full-path");
            if (string.IsNullOrWhiteSpace(path))
                continue;

            string? mediaType = (string?)file.Attribute(ManifestNamespace + "media-type");
            if (!string.IsNullOrWhiteSpace(mediaType))
                mediaTypes[NormalizePath(path)] = mediaType.Trim();

            encrypted |= file.Element(ManifestNamespace + "encryption-data") is not null;
        }

        return new OdfManifest(mediaTypes, encrypted);
    }
}

/// <summary>
/// Shared ODF XSL-FO / CSS length, percentage, color, angle, and border-shorthand parsers.
/// </summary>
internal static class OdfUnits
{
    public const double MaxLengthPoints = 20000.0;

    public static bool TryParseLength(string? value, out double points)
    {
        points = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string text = value.Trim();
        int end = 0;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] is '.' or '-' or '+' or 'e' or 'E'))
        {
            if (text[end] is '+' or '-' && end > 0 && text[end - 1] is not ('e' or 'E'))
                break;
            end++;
        }

        if (end == 0 ||
            !double.TryParse(text[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
            !double.IsFinite(number))
        {
            return false;
        }

        double scale = text[end..].Trim().ToLowerInvariant() switch
        {
            "pt" => 1.0,
            "in" => 72.0,
            "cm" => 72.0 / 2.54,
            "mm" => 72.0 / 25.4,
            "pc" => 12.0,
            "px" => 72.0 / 96.0,
            _ => 0.0,
        };

        if (scale == 0.0)
            return false;

        // Snap away the last bits of the unit conversion: 215.9mm is exactly
        // 612pt, but multiplies out to 612.0000000000001, and a page that much
        // wider rasterizes a pixel wider than the same page written in points.
        points = Math.Clamp(Math.Round(number * scale, 9), -MaxLengthPoints, MaxLengthPoints);
        return true;
    }

    public static bool TryParsePercentage(string? value, out double multiplier)
    {
        multiplier = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string text = value.Trim();
        if (!text.EndsWith('%'))
            return false;

        if (!double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double percent) ||
            !double.IsFinite(percent))
        {
            return false;
        }

        multiplier = percent / 100.0;
        return true;
    }

    public static bool TryParseColor(string? value, out BColor color)
    {
        color = BColor.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string text = value.Trim();
        if (text.Length != 7 || text[0] != '#')
            return false;

        if (!int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return false;

        color = BColor.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return true;
    }

    public static bool TryParseColorWithAlpha(string? value, out BColor color)
    {
        if (TryParseColor(value, out color))
            return true;

        color = BColor.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string text = value.Trim();
        if (text.Length == 9 && text[0] == '#' &&
            uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb))
        {
            color = BColor.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
            return true;
        }

        return false;
    }

    public static string FormatColor(BColor color, bool uppercase = false) =>
        uppercase
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}");

    public static TableBorder ReadBorderShorthand(string? value, BColor defaultColor)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
            return TableBorder.None;

        double width = 0;
        BColor color = defaultColor;
        bool hasColor = defaultColor.A > 0;
        TableBorderStyle style = TableBorderStyle.Solid;
        bool hasStyle = false;

        foreach (string part in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryParseLength(part, out double points))
            {
                width = points;
            }
            else if (TryParseColor(part, out BColor parsed))
            {
                color = parsed;
                hasColor = parsed.A > 0;
            }
            else if (TryParseBorderStyle(part, out TableBorderStyle parsedStyle))
            {
                style = parsedStyle;
                hasStyle = true;
            }
        }

        if (!(width > 0) || style == TableBorderStyle.None || !hasColor || (!hasStyle && defaultColor.A == 0))
            return TableBorder.None;

        return new TableBorder(color, width, style);
    }

    public static bool TryParseBorderStyle(string text, out TableBorderStyle style)
    {
        switch (text.ToLowerInvariant())
        {
            case "solid": style = TableBorderStyle.Solid; return true;
            case "dashed": style = TableBorderStyle.Dashed; return true;
            case "dotted": style = TableBorderStyle.Dotted; return true;
            case "double": style = TableBorderStyle.Double; return true;
            case "groove": style = TableBorderStyle.Groove; return true;
            case "ridge": style = TableBorderStyle.Ridge; return true;
            case "inset": style = TableBorderStyle.Inset; return true;
            case "outset": style = TableBorderStyle.Outset; return true;
            case "none": style = TableBorderStyle.None; return true;
            default: style = TableBorderStyle.Solid; return false;
        }
    }
}

/// <summary>
/// Parses ODF cell and range address tokens including optional sheet-name prefixes
/// (<c>Sheet1.A1:Sheet1.B2</c>, <c>Sheet1.A1:B2</c>, <c>'My.Sheet'.A1:'My.Sheet'.B2</c>, or <c>A1:B2</c>).
/// </summary>
internal static class OdfAddress
{
    public static string FormatSheetName(string sheetName)
    {
        if (string.IsNullOrEmpty(sheetName))
            return string.Empty;

        foreach (char c in sheetName)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
                return "'" + sheetName.Replace("'", "''", StringComparison.Ordinal) + "'";
        }

        return sheetName;
    }

    public static string FormatCell(string sheetName, CellAddress cell) =>
        $"{FormatSheetName(sheetName)}.{cell.Format()}";

    public static string FormatRange(string sheetName, CellRangeAddress range)
    {
        string prefix = FormatSheetName(sheetName);
        return $"{prefix}.{range.Start.Format()}:{prefix}.{range.End.Format()}";
    }

    public static List<CellRangeAddress> ParseRangeList(string? rawList)
    {
        var ranges = new List<CellRangeAddress>();
        if (string.IsNullOrWhiteSpace(rawList))
            return ranges;

        int i = 0;
        while (i < rawList.Length)
        {
            while (i < rawList.Length && (char.IsWhiteSpace(rawList[i]) || rawList[i] == ','))
                i++;
            if (i >= rawList.Length)
                break;

            int start = i;
            bool inQuotes = false;
            while (i < rawList.Length)
            {
                char c = rawList[i];
                if (c == '\'')
                {
                    if (inQuotes && i + 1 < rawList.Length && rawList[i + 1] == '\'')
                    {
                        i += 2;
                        continue;
                    }

                    inQuotes = !inQuotes;
                    i++;
                    continue;
                }

                if (!inQuotes && (char.IsWhiteSpace(c) || c == ','))
                    break;

                i++;
            }

            if (TryParseSheetRange(rawList.AsSpan(start, i - start), out _, out CellRangeAddress range))
                ranges.Add(range);
        }

        return ranges;
    }

    public static bool TryParseSheetRange(ReadOnlySpan<char> token, out string? sheetName, out CellRangeAddress range)
    {
        sheetName = null;
        range = default;
        ReadOnlySpan<char> trimmed = token.Trim();
        if (trimmed.IsEmpty)
            return false;

        int colonIndex = IndexOfUnquoted(trimmed, ':');
        if (colonIndex < 0)
        {
            StripEndpointSheetPrefix(trimmed, out sheetName, out ReadOnlySpan<char> singleCell);
            return CellRangeAddress.TryParse(singleCell, out range);
        }

        StripEndpointSheetPrefix(trimmed[..colonIndex], out sheetName, out ReadOnlySpan<char> startPart);
        StripEndpointSheetPrefix(trimmed[(colonIndex + 1)..], out string? endSheet, out ReadOnlySpan<char> endPart);
        sheetName ??= endSheet;

        if (CellAddress.TryParse(startPart, out CellAddress startAddr) &&
            CellAddress.TryParse(endPart, out CellAddress endAddr))
        {
            range = new CellRangeAddress(startAddr, endAddr);
            return true;
        }

        return CellRangeAddress.TryParse($"{startPart}:{endPart}", out range);
    }

    private static void StripEndpointSheetPrefix(ReadOnlySpan<char> endpoint, out string? sheetName, out ReadOnlySpan<char> a1Part)
    {
        sheetName = null;
        ReadOnlySpan<char> s = endpoint.Trim();
        if (s.IsEmpty)
        {
            a1Part = s;
            return;
        }

        int pos = 0;
        if (s[0] == '$')
            pos++;

        if (pos < s.Length && s[pos] == '\'')
        {
            pos++;
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                if (s[pos] == '\'')
                {
                    if (pos + 1 < s.Length && s[pos + 1] == '\'')
                    {
                        sb.Append('\'');
                        pos += 2;
                        continue;
                    }

                    pos++;
                    break;
                }

                sb.Append(s[pos++]);
            }

            if (pos < s.Length && s[pos] == '.')
            {
                sheetName = sb.ToString();
                a1Part = s[(pos + 1)..];
                return;
            }
        }

        int dot = s.LastIndexOf('.');
        if (dot >= 0)
        {
            ReadOnlySpan<char> prefix = s[..dot].Trim();
            if (!prefix.IsEmpty && prefix[0] == '$')
                prefix = prefix[1..];
            if (!prefix.IsEmpty)
                sheetName = prefix.ToString();
            a1Part = s[(dot + 1)..];
            return;
        }

        a1Part = s;
    }

    private static int IndexOfUnquoted(ReadOnlySpan<char> span, char target)
    {
        bool inQuotes = false;
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (c == '\'')
            {
                if (inQuotes && i + 1 < span.Length && span[i + 1] == '\'')
                {
                    i++;
                    continue;
                }

                inQuotes = !inQuotes;
            }
            else if (!inQuotes && c == target)
            {
                return i;
            }
        }

        return -1;
    }
}
