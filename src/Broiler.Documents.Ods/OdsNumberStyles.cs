using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Broiler.Documents.OpenDocument;

namespace Broiler.Documents.Ods;

/// <summary>
/// Turns ODF data styles into the spreadsheet format codes the model holds
/// (<c>#,##0.00 [$€-407];[Red]-#,##0.00 [$€-407]</c>) and back.
/// </summary>
/// <remarks>
/// A code carries no separators of its own: the application shows the value
/// with its workbook's. So a number style's language is not kept, except that
/// of a currency symbol, which names the currency. A date style's language is
/// kept (<c>[$-407]</c>) where it names months or days.
/// </remarks>
internal static partial class OdsNumberStyles
{
    private const int MaxDigits = 30;
    private static readonly XNamespace Number = OdsNamespaces.Number;
    private static readonly XNamespace LibreOffice = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    public static readonly DateTime DefaultDateBase = new(1899, 12, 30);
    public const string IsoDate = "yyyy-mm-dd";
    public const string IsoTime = "hh:mm:ss";
    public const string General = "General";

    /// <summary>The characters a code shows as they are, outside a date and in one.</summary>
    private const string NumberLiterals = " -+()$€£¥";
    private const string DateLiterals = " -./:,";

    private static readonly (string Name, string Color)[] Colors =
    [
        ("Black", "#000000"), ("Blue", "#0000ff"), ("Cyan", "#00ffff"), ("Green", "#00ff00"),
        ("Magenta", "#ff00ff"), ("Red", "#ff0000"), ("White", "#ffffff"), ("Yellow", "#ffff00"),
    ];

    /// <summary>
    /// The format code for a data style, or null for one a code cannot state.
    /// <paramref name="styles"/> holds the styles its <c>style:map</c>s name.
    /// </summary>
    public static string? Read(XElement style, IReadOnlyDictionary<string, XElement> styles)
    {
        var maps = style.Elements(OdsNamespaces.Style + "map").ToList();
        if (maps.Count == 0)
            return ReadSection(style) is { Length: > 0 } code ? code : null;

        var conditions = new List<string>();
        var sections = new List<string>();
        foreach (XElement map in maps)
        {
            if (!OdfDataStyles.TryReadCondition((string?)map.Attribute(OdsNamespaces.Style + "condition"), out string comparison, out double operand) ||
                (string?)map.Attribute(OdsNamespaces.Style + "apply-style-name") is not string name ||
                !styles.TryGetValue(name, out XElement? target) ||
                target.Element(OdsNamespaces.Style + "map") is not null ||
                ReadSection(target) is not string section)
                return null;
            conditions.Add(comparison + operand.ToString("R", CultureInfo.InvariantCulture));
            sections.Add(section);
        }

        if (ReadSection(style) is not string last)
            return null;

        // A code states only the conditions its sections do not have anyway.
        bool isText = style.Name == Number + "text-style";
        bool usual = string.Join(' ', conditions) switch
        {
            ">=0" or ">0 <0" => !isText,
            ">0 <0 =0" => isText,
            _ => false,
        };
        if (!usual && (isText || conditions.Count > 2))
            return null;

        var result = new StringBuilder();
        for (int i = 0; i < sections.Count; i++)
        {
            // A section's color comes before its condition.
            string section = sections[i];
            int start = Colors.Select(color => "[" + color.Name + "]").FirstOrDefault(color => section.StartsWith(color, StringComparison.Ordinal))?.Length ?? 0;
            result.Append(usual ? section : section.Insert(start, "[" + conditions[i] + "]")).Append(';');
        }
        return result.Append(last).ToString();
    }

    /// <summary>Whether a code shows a date, and so a value that counts days: not a time alone.</summary>
    public static bool IsDate(string? code) =>
        code is not null && DatePattern().IsMatch(LiteralPattern().Replace(code, string.Empty));

    /// <summary>Whether a code shows a date or a time of day.</summary>
    public static bool IsDateOrTime(string code) =>
        code.Contains("[h", StringComparison.OrdinalIgnoreCase) || DateOrTimePattern().IsMatch(LiteralPattern().Replace(code, string.Empty));

    [GeneratedRegex("[ymdhs]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateOrTimePattern();

    [GeneratedRegex(@"""[^""]*""|\\.|\[[^\]]*\]", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralPattern();

    [GeneratedRegex("[yd]|mmm", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    private static string? ReadSection(XElement style)
    {
        if (style.Name.Namespace != Number)
            return null;

        string kind = style.Name.LocalName;
        var parts = style.Elements().Where(element =>
            element.Name != OdsNamespaces.Style + "text-properties" && element.Name != OdsNamespaces.Style + "map").ToList();
        if (parts.Any(part => part.Name.Namespace != Number))
            return null;

        string? code = kind switch
        {
            "date-style" or "time-style" => ReadDate(style, parts),
            "number-style" or "currency-style" or "percentage-style" => ReadNumber(kind, parts),
            "text-style" => ReadText(parts),
            // A true or false shows as one without a code.
            "boolean-style" => parts.All(part => part.Name == Number + "boolean") ? General : null,
            _ => null,
        };

        string? color = (string?)style.Element(OdsNamespaces.Style + "text-properties")?.Attribute(OdsNamespaces.Fo + "color");
        string? name = Colors.FirstOrDefault(entry => entry.Color.Equals(color, StringComparison.OrdinalIgnoreCase)).Name;
        return code is null || name is null ? code : "[" + name + "]" + code;
    }

    private static string? ReadText(List<XElement> parts)
    {
        if (parts.Count == 0)
            return "@";
        var code = new StringBuilder();
        foreach (XElement part in parts)
        {
            if (part.Name == Number + "text-content")
                code.Append('@');
            else if (part.Name == Number + "text")
                AppendLiteral(code, part.Value, NumberLiterals);
            else
                return null;
        }
        return code.ToString();
    }

    private static string? ReadNumber(string kind, List<XElement> parts)
    {
        var code = new StringBuilder();
        bool hasNumber = false;
        int percents = 0;
        foreach (XElement part in parts)
        {
            string? digits = null;
            switch (part.Name.LocalName)
            {
                case "text" when kind == "percentage-style":
                    string[] pieces = part.Value.Split('%');
                    percents += pieces.Length - 1;
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        if (i > 0)
                            code.Append('%');
                        AppendLiteral(code, pieces[i], NumberLiterals);
                    }
                    continue;
                case "text":
                    AppendLiteral(code, part.Value, NumberLiterals);
                    continue;
                case "currency-symbol" when kind == "currency-style":
                    if (ReadSymbol(part) is not string symbol)
                        return null;
                    code.Append(symbol);
                    continue;
                case "number": digits = ReadDigits(part); break;
                case "scientific-number": digits = ReadScientific(part); break;
                case "fraction": digits = ReadFraction(part); break;
            }

            if (digits is null || hasNumber)
                return null;
            hasNumber = true;
            code.Append(digits);
        }

        // The percent sign is what makes a code show hundredths.
        return kind == "percentage-style" && percents != 1 ? null : code.ToString();
    }

    private static string? ReadSymbol(XElement part)
    {
        string symbol = part.Value;
        if (symbol.Length == 0 || symbol.IndexOfAny([']', '[', ';', '-']) >= 0)
            return null;
        string locale = LocaleTag(part);
        return locale.Length == 0 && symbol.Length == 1 && "$€£¥".Contains(symbol, StringComparison.Ordinal)
            ? symbol : "[$" + symbol + locale + "]";
    }

    /// <summary>
    /// A <c>number:number</c>. One without <c>number:decimal-places</c> is
    /// General (<c>OdtDataStyles</c>), as every sheet's standard style is.
    /// </summary>
    private static string? ReadDigits(XElement number)
    {
        // An empty replacement leaves zero decimals out, as optional places do;
        // any other ("--") stands in for them, which a code cannot state.
        string? replacement = Attribute(number, "decimal-replacement");
        if (number.HasElements || replacement is { Length: > 0 })
            return null;
        bool grouping = Attribute(number, "grouping") == "true";
        if (!TryCount(number, "min-integer-digits", 1, out int integer) || !TryCount(number, "decimal-places", 0, out int places) ||
            !TryCount(number, "min-decimal-places", replacement is null ? places : 0, out int minPlaces))
            return null;

        int thousands = 0;
        if (Attribute(number, "display-factor") is string factor)
        {
            if (!double.TryParse(factor, NumberStyles.Float, CultureInfo.InvariantCulture, out double divisor) || !double.IsFinite(divisor))
                return null;
            for (; divisor >= 1000; divisor /= 1000)
                thousands++;
            if (divisor != 1)
                return null;
        }

        if (Attribute(number, "decimal-places") is null)
            return integer <= 1 && !grouping && thousands == 0 ? General : null;
        return Integer(integer, grouping ? Math.Max(4, integer) : integer, grouping) + Decimals(places, minPlaces) + new string(',', thousands);
    }

    private static string? ReadScientific(XElement number)
    {
        if (number.HasElements || !TryCount(number, "min-integer-digits", 1, out int integer) ||
            !TryCount(number, "decimal-places", 0, out int places) || !TryCount(number, "min-decimal-places", places, out int minPlaces) ||
            !TryCount(number, "min-exponent-digits", 2, out int exponent) || !TryCount(number, "exponent-interval", 1, out int interval))
            return null;
        return Integer(integer, Math.Max(integer, interval), grouping: false) + Decimals(places, minPlaces) +
            (Attribute(number, "forced-exponent-sign") == "false" ? "E-" : "E+") + new string('0', Math.Max(1, exponent));
    }

    private static string? ReadFraction(XElement number)
    {
        if (number.HasElements || !TryCount(number, "min-integer-digits", 0, out int integer) ||
            !TryCount(number, "min-numerator-digits", 1, out int numerator) || !TryCount(number, "min-denominator-digits", 1, out int denominator))
            return null;
        string whole = Attribute(number, "min-integer-digits") is null ? string.Empty : Integer(integer, integer, grouping: false) + " ";
        string below = new('?', Math.Max(1, denominator));
        if (Attribute(number, "denominator-value") is string stated)
        {
            if (!int.TryParse(stated, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value <= 0)
                return null;
            below = value.ToString(CultureInfo.InvariantCulture);
        }
        return whole + new string('?', Math.Max(1, numerator)) + "/" + below;
    }

    /// <summary>
    /// Digit placeholders: <paramref name="zeros"/> digits always shown, padded
    /// with optional ones to <paramref name="width"/>.
    /// </summary>
    private static string Integer(int zeros, int width, bool grouping)
    {
        string digits = new string('#', Math.Max(width, 1) - zeros) + new string('0', zeros);
        if (!grouping)
            return digits;
        var grouped = new StringBuilder(digits);
        for (int i = digits.Length - 3; i > 0; i -= 3)
            grouped.Insert(i, ',');
        return grouped.ToString();
    }

    private static string Decimals(int places, int minPlaces) =>
        places == 0 ? string.Empty : "." + new string('0', Math.Min(minPlaces, places)) + new string('#', places - Math.Min(minPlaces, places));

    private static bool TryCount(XElement element, string name, int absent, out int count)
    {
        count = absent;
        return Attribute(element, name) is not string text ||
            (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count <= MaxDigits);
    }

    private static string? ReadDate(XElement style, List<XElement> parts)
    {
        if (parts.Count == 0 || parts.Any(part => !OdfDataStyles.IsDatePart(part.Name.LocalName) ||
            (string?)part.Attribute(Number + "calendar") is not (null or "gregorian")))
            return null;

        // LibreOffice shows an automatically ordered date as its locale's
        // built-in format. One that names no locale follows the reader's
        // system, which a file must not: it keeps the order it states.
        if (style.Name == Number + "date-style" && Attribute(style, "automatic-order") == "true" &&
            Attribute(style, "language") is { Length: > 0 } language && language != "none" &&
            !parts.Any(part => part.Name.LocalName is "hours" or "minutes" or "seconds" or "am-pm") &&
            OdfDataStyles.BuiltInDateFormat(style, parts) is OdfDateFormat format &&
            OdfDataStyles.LocaleOf(style)?.DateFormats.TryGetValue(format, out string? builtIn) == true)
        {
            string code = builtIn.Replace("NNNN", "dddd", StringComparison.Ordinal).Replace("NN", "ddd", StringComparison.Ordinal).ToLowerInvariant();
            return (NamesPattern().IsMatch(code) ? LocalePrefix(style) : string.Empty) + code;
        }

        bool elapsed = Attribute(style, "truncate-on-overflow") == "false";
        var units = parts.Where(part => part.Name.LocalName is not "text").ToList();
        var result = new StringBuilder();
        bool names = false;
        foreach (XElement part in parts)
        {
            string name = part.Name.LocalName;
            if (name == "text")
            {
                AppendLiteral(result, part.Value, DateLiterals);
                continue;
            }

            bool isLong = Attribute(part, "style") == "long";
            bool textual = name == "month" && Attribute(part, "textual") == "true";
            names |= textual || name == "day-of-week";
            string? unit = name switch
            {
                "day" => isLong ? "dd" : "d",
                "day-of-week" => isLong ? "dddd" : "ddd",
                "month" => (isLong ? "mm" : "m") + (textual ? "mm" : string.Empty),
                "year" => isLong ? "yyyy" : "yy",
                "hours" => isLong ? "hh" : "h",
                "minutes" => isLong ? "mm" : "m",
                "seconds" => isLong ? "ss" : "s",
                "am-pm" => "AM/PM",
                _ => null,
            };
            if (textual)
                unit = isLong ? "mmmm" : "mmm";
            if (unit is null)
                return null;

            bool counts = elapsed && name is "hours" or "minutes" or "seconds";
            // A code tells minutes from months by the hours before or the seconds after.
            if (unit is "m" or "mm" && !(elapsed && name == "minutes"))
            {
                int index = units.IndexOf(part);
                bool inTime = (index > 0 && units[index - 1].Name.LocalName == "hours") ||
                    (index + 1 < units.Count && units[index + 1].Name.LocalName == "seconds");
                if (inTime != (name == "minutes"))
                    return null;
            }
            if (elapsed && counts)
            {
                unit = "[" + unit + "]"; // Only the first unit runs past its clock.
                elapsed = false;
            }
            result.Append(unit);
            if (name == "seconds")
            {
                if (!TryCount(part, "decimal-places", 0, out int places))
                    return null;
                result.Append(Decimals(places, places));
            }
        }
        return (names ? LocalePrefix(style) : string.Empty) + result;
    }

    [GeneratedRegex("ddd|mmm", RegexOptions.CultureInvariant)]
    private static partial Regex NamesPattern();

    private static string LocalePrefix(XElement style) => LocaleTag(style) is { Length: > 0 } tag ? "[$" + tag + "]" : string.Empty;

    /// <summary>The Windows identifier (<c>-407</c>) of the language an element states, or nothing.</summary>
    private static string LocaleTag(XElement element)
    {
        string? language = Attribute(element, "language");
        string? country = Attribute(element, "country");
        if (string.IsNullOrEmpty(language) || language == "none")
            return string.Empty;
        try
        {
            int id = CultureInfo.GetCultureInfo(country is null or "" or "none" ? language : language + "-" + country).LCID;
            // 0x1000 stands for every culture Windows gave no identifier.
            return id is > 0 and < 0x10000 and not 0x1000 and not 0x7F ? "-" + id.ToString("X", CultureInfo.InvariantCulture) : string.Empty;
        }
        catch (CultureNotFoundException)
        {
            return string.Empty;
        }
    }

    private static void AppendLiteral(StringBuilder code, string text, string plain)
    {
        if (text.All(c => plain.Contains(c, StringComparison.Ordinal)))
            code.Append(text);
        else
            code.Append('"').Append(text.Replace("\"", "\"\\\"\"", StringComparison.Ordinal)).Append('"');
    }

    private static string? Attribute(XElement element, string name) =>
        OdfDataStyles.Attribute(element, name) ?? (string?)element.Attribute(LibreOffice + name);
}
