using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Xlsx;

/// <summary>
/// The codes of a header or footer in an XLSX: one string, in which <c>&amp;L</c>, <c>&amp;C</c>
/// and <c>&amp;R</c> start the three areas and others set the font or stand for a field.
/// </summary>
internal static class XlsxHeaderFooter
{
    /// <summary>The most characters Excel takes, codes included.</summary>
    public const int MaxLength = 255;

    // What a bold face is called in the languages of Excel, which writes the word of its own.
    private static readonly string[] BoldWords =
        ["bold", "fett", "gras", "grassetto", "negrit", "vet", "félkövér", "pogrubi", "tučné", "полужирный", "жирный"];

    private static readonly string[] ItalicWords =
        ["italic", "itálic", "kursiv", "italique", "corsivo", "cursiv", "cursief", "dőlt", "kursywa", "kurzíva", "курсив"];

    /// <param name="font">What the workbook is set in, and each area until a code changes it.</param>
    /// <param name="picture">Whether the codes call for a picture, which is left out.</param>
    public static SheetBand Read(string codes, string sheetName, InlineStyle font, XElement? theme, ref bool picture)
    {
        codes = XmlConvert.DecodeName(codes);
        var band = new SheetBand();
        SheetBandArea area = SheetBandArea.Centre;
        InlineStyle style = font;
        var text = new StringBuilder();

        void Flush()
        {
            if (text.Length > 0)
                band.Add(area, text.ToString(), style);
            text.Clear();
        }

        void Field(PageFieldKind kind, int adjust = 0)
        {
            Flush();
            band.Add(area, "1", style with { PageField = new PageField(kind) { Adjust = adjust } });
        }

        void Set(InlineStyle next)
        {
            Flush();
            style = next;
        }

        for (int i = 0; i < codes.Length; i++)
        {
            char character = codes[i];
            if (character is '\r' or '\n')
            {
                Flush();
                band.Break(area, style);
                if (character == '\r' && i + 1 < codes.Length && codes[i + 1] == '\n')
                    i++;
                continue;
            }

            if (character != '&')
            {
                text.Append(character == '\t' ? ' ' : character);
                continue;
            }

            if (++i == codes.Length)
                break;

            switch (char.ToUpperInvariant(codes[i]))
            {
                case '&':
                    text.Append('&');
                    break;
                case 'L' or 'C' or 'R':
                    Set(font);
                    area = char.ToUpperInvariant(codes[i]) switch
                    {
                        'L' => SheetBandArea.Left,
                        'C' => SheetBandArea.Centre,
                        _ => SheetBandArea.Right,
                    };
                    break;
                case 'P':
                    Field(PageFieldKind.PageNumber, Adjustment(codes, ref i));
                    break;
                case 'N':
                    Field(PageFieldKind.PageCount);
                    break;
                case 'A':
                    text.Append(sheetName);
                    break;
                case 'D':
                    text.Append(SheetFields.Date);
                    break;
                case 'T':
                    text.Append(SheetFields.Time);
                    break;
                case 'F':
                    text.Append(SheetFields.File);
                    break;
                case 'Z':
                    text.Append(SheetFields.Path);
                    break;
                case 'G':
                    picture = true;
                    break;
                case 'B':
                    Set(style with { Bold = !style.Bold });
                    break;
                case 'I':
                    Set(style with { Italic = !style.Italic });
                    break;
                case 'U' or 'E':
                    Set(style with { Underline = !style.Underline });
                    break;
                case 'S':
                    Set(style with { Strikethrough = !style.Strikethrough });
                    break;
                case '"':
                    int end = codes.IndexOf('"', i + 1);
                    if (end < 0)
                        break;
                    Set(WithFont(style, codes[(i + 1)..end], font.FontFamily));
                    i = end;
                    break;
                case 'K':
                    if (Color(codes.AsSpan(i + 1), theme, out BColor color) is int used and > 0)
                    {
                        Set(style with { Foreground = color });
                        i += used;
                    }

                    break;
                case >= '0' and <= '9':
                    int digits = 1;
                    while (i + digits < codes.Length && char.IsAsciiDigit(codes[i + digits]))
                        digits++;
                    // A size has two digits. More of them are one of three, or a number that follows.
                    if (digits > 2 && !(digits == 3 && int.Parse(codes.AsSpan(i, 3), CultureInfo.InvariantCulture) <= 409))
                        digits = 2;
                    if (int.Parse(codes.AsSpan(i, digits), CultureInfo.InvariantCulture) is int size and > 0)
                        Set(style with { FontSize = size });
                    i += digits - 1;
                    break;
                // Raised, lowered, outlined and shadowed text (X, Y, O, H) is plain here.
            }
        }

        Flush();
        return band;
    }

    /// <param name="font">What text that states no font is set in.</param>
    /// <param name="written">What the workbook is written in, and a header without a code.</param>
    /// <param name="shortened">Whether the format had no room for all of it.</param>
    public static string Write(SheetBand band, string sheetName, InlineStyle font, InlineStyle written, out bool shortened)
    {
        string codes = Write(band, sheetName, font, written, formatted: true, int.MaxValue);
        shortened = codes.Length > MaxLength;
        return shortened ? Write(band, sheetName, font, written, formatted: false, MaxLength) : codes;
    }

    private static string Write(SheetBand band, string sheetName, InlineStyle font, InlineStyle written, bool formatted, int room)
    {
        var codes = new StringBuilder();
        bool Put(string piece)
        {
            if (codes.Length + piece.Length > room)
            {
                room = 0;
                return false;
            }

            codes.Append(piece);
            return true;
        }

        foreach ((SheetBandArea area, string start) in new[] { (SheetBandArea.Left, "&L"), (SheetBandArea.Centre, "&C"), (SheetBandArea.Right, "&R") })
        {
            if (!band.Has(area) || !Put(start))
                continue;

            InlineStyle current = written;
            bool numbered = false;
            IReadOnlyList<IReadOnlyList<(string Text, InlineStyle Style)>> lines = band.Lines(area);
            for (int line = 0; line < lines.Count; line++)
            {
                if (line > 0)
                    Put("\n");
                // A line that is the name of the sheet is its field: nobody writes the name out.
                bool isName = lines[line].All(run => run.Style.PageField is null) && string.Concat(lines[line].Select(run => run.Text)) == sheetName;
                foreach ((string text, InlineStyle style) in lines[line].Where(run => run.Text.Length > 0))
                {
                    // "&P" followed by "+1" would count on.
                    bool apart = numbered && style.PageField is null && text[0] is '+' or '-';
                    if (formatted)
                    {
                        codes.Append(Change(ref current, style with
                        {
                            FontFamily = style.FontFamily ?? font.FontFamily ?? written.FontFamily,
                            FontSize = style.FontSize ?? font.FontSize ?? written.FontSize,
                        }, text[0], apart));
                    }
                    else if (apart)
                    {
                        Put("&\"-,Regular\"");
                    }

                    foreach (string piece in isName ? ["&A"] : Pieces(text, style.PageField))
                        Put(piece);
                    if (isName)
                        break;
                    numbered = style.PageField is { Kind: PageFieldKind.PageNumber };
                }
            }
        }

        return codes.ToString();
    }

    /// <summary>The codes that lead from one style to another.</summary>
    /// <param name="first">The character that follows them.</param>
    /// <param name="apart">Whether a code has to stand before it in any case.</param>
    private static string Change(ref InlineStyle current, InlineStyle next, char first, bool apart)
    {
        var codes = new StringBuilder();
        int size = (int)Math.Clamp(Math.Round(next.FontSize ?? 11), 1, 409);
        bool sized = size != (int)Math.Round(current.FontSize ?? 11);
        if (sized)
            codes.Append('&').Append(size.ToString(CultureInfo.InvariantCulture));
        // The font comes after the size, and keeps it apart from a digit that follows.
        if (next.FontFamily != current.FontFamily || next.Bold != current.Bold || next.Italic != current.Italic || (sized && char.IsAsciiDigit(first)) || apart)
        {
            codes.Append("&\"").Append(next.FontFamily is { Length: > 0 } family ? family.Replace("\"", "", StringComparison.Ordinal) : "-").Append(',')
                .Append((next.Bold, next.Italic) switch { (true, true) => "Bold Italic", (true, false) => "Bold", (false, true) => "Italic", _ => "Regular" }).Append('"');
        }

        if (next.Underline != current.Underline)
            codes.Append("&U");
        if (next.Strikethrough != current.Strikethrough)
            codes.Append("&S");
        if (next.Foreground != current.Foreground)
            codes.Append(CultureInfo.InvariantCulture, $"&K{next.Foreground.R:X2}{next.Foreground.G:X2}{next.Foreground.B:X2}");
        current = next;
        return codes.ToString();
    }

    /// <summary>A run's codes, each of which is written whole or not at all.</summary>
    private static IEnumerable<string> Pieces(string text, PageField? field)
    {
        if (field is not null)
        {
            yield return field.Kind != PageFieldKind.PageNumber ? "&N"
                : field.Adjust == 0 ? "&P"
                : string.Create(CultureInfo.InvariantCulture, $"&P{field.Adjust:+0;-0}");
            yield break;
        }

        for (int i = 0; i < text.Length; i++)
        {
            (string shown, string code) = Fields.FirstOrDefault(known => string.CompareOrdinal(text, i, known.Shown, 0, known.Shown.Length) == 0);
            if (code is not null)
            {
                yield return code;
                i += shown.Length - 1;
            }
            else
            {
                yield return text[i] == '&' ? "&&" : char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? text.Substring(i++, 2) : text[i].ToString();
            }
        }
    }

    private static readonly (string Shown, string Code)[] Fields =
        [(SheetFields.Date, "&D"), (SheetFields.Time, "&T"), (SheetFields.File, "&F"), (SheetFields.Path, "&Z")];

    /// <summary>What <c>&amp;P+1</c> or <c>&amp;P-1</c> adds to the page number.</summary>
    private static int Adjustment(string codes, ref int at)
    {
        int end = at + 2;
        while (end < codes.Length && char.IsAsciiDigit(codes[end]))
            end++;
        if (end <= at + 2 || codes[at + 1] is not ('+' or '-') ||
            !int.TryParse(codes.AsSpan(at + 1, end - at - 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int adjustment))
            return 0;

        at = end - 1;
        return adjustment;
    }

    /// <summary>The style after <c>&amp;"Arial,Bold"</c>. Excel names the style in the language it runs in.</summary>
    private static InlineStyle WithFont(InlineStyle style, string font, string? defaultFamily)
    {
        int comma = font.LastIndexOf(',');
        string family = (comma < 0 ? font : font[..comma]).Trim();
        string face = comma < 0 ? string.Empty : font[(comma + 1)..];
        return style with
        {
            FontFamily = family is "" or "-" ? defaultFamily : family,
            Bold = BoldWords.Any(word => face.Contains(word, StringComparison.OrdinalIgnoreCase)),
            Italic = ItalicWords.Any(word => face.Contains(word, StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>Reads <c>FF0000</c> or, for a colour of the theme, <c>04-025</c>. Returns how many characters that took.</summary>
    private static int Color(ReadOnlySpan<char> codes, XElement? theme, out BColor color)
    {
        color = default;
        if (codes.Length < 6)
            return 0;

        if (codes[2] is '+' or '-' && int.TryParse(codes[..2], NumberStyles.None, CultureInfo.InvariantCulture, out int slot) &&
            int.TryParse(codes[2..6], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int tint))
        {
            color = XlsxCellAppearance.ReadColor(new XElement("color", new XAttribute("theme", slot),
                new XAttribute("tint", (tint / 100d).ToString(CultureInfo.InvariantCulture))), theme);
            return 6;
        }

        if (!int.TryParse(codes[..6], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            return 0;
        color = BColor.FromArgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return 6;
    }
}
