using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Broiler.Documents.OpenDocument;

/// <summary>
/// What an ODF data style (<c>number:number-style</c>, <c>number:date-style</c>
/// and the others) states: its locale, the built-in date format it stands for,
/// and the conditions of its sections. The text codec shows values through it
/// and the spreadsheet codec turns it into a format code.
/// </summary>
internal static class OdfDataStyles
{
    private static readonly XNamespace Number = "urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0";

    /// <summary>
    /// A <c>style:condition</c> of the form LibreOffice writes for a section of a
    /// number format: <c>value()</c>, a comparison and a number.
    /// </summary>
    public static bool TryReadCondition(string? condition, out string comparison, out double operand)
    {
        comparison = string.Empty;
        operand = 0;
        if (condition is null)
            return false;
        string text = condition.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (!text.StartsWith("value()", StringComparison.Ordinal))
            return false;
        text = text["value()".Length..];
        string[] operators = ["<=", ">=", "!=", "<>", "=", "<", ">"];
        string? op = operators.FirstOrDefault(candidate => text.StartsWith(candidate, StringComparison.Ordinal));
        if (op is null || !double.TryParse(text[op.Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out operand))
            return false;
        comparison = op == "!=" ? "<>" : op;
        return true;
    }

    /// <summary>
    /// Whether white space alone in an element is text a value shows: the space
    /// between "100,00" and "€" is a <c>number:text</c> of its own.
    /// </summary>
    public static bool IsLiteral(XElement element) =>
        element.Name == Number + "text" || element.Name == Number + "currency-symbol";

    public static bool IsDatePart(string name) =>
        name is "text" or "day" or "month" or "year" or "day-of-week" or "hours" or "minutes" or "seconds" or "am-pm";

    /// <summary>
    /// The built-in date format whose elements are the style's, as LibreOffice
    /// matches them (<c>aDefaultDateFormats</c>): the day of the week, day,
    /// month and year each absent, short or long, and the month numeric or
    /// textual. The system rows are tried only for
    /// <c>number:format-source="language"</c>, the others only without it.
    /// </summary>
    public static OdfDateFormat? BuiltInDateFormat(XElement style, IReadOnlyList<XElement> parts)
    {
        bool system = Attribute(style, "format-source") == "language";
        Element dow = Element.None, day = Element.None, month = Element.None, year = Element.None;
        foreach (XElement part in parts)
        {
            bool isLong = Attribute(part, "style") == "long";
            switch (part.Name.LocalName)
            {
                case "day-of-week": dow = isLong ? Element.Long : Element.Short; break;
                case "day": day = isLong ? Element.Long : Element.Short; break;
                case "year": year = isLong ? Element.Long : Element.Short; break;
                case "month":
                    month = Attribute(part, "textual") == "true"
                        ? isLong ? Element.TextLong : Element.TextShort
                        : isLong ? Element.Long : Element.Short;
                    break;
            }
        }

        foreach ((OdfDateFormat format, Element d, Element dd, Element m, Element y, bool fromSystem) in DefaultDateRows)
        {
            if (fromSystem == system && Matches(dow, d) && Matches(day, dd) && Matches(month, m) && Matches(year, y))
                return format;
        }

        return null;

        static bool Matches(Element stated, Element required) =>
            stated == required || (required == Element.Any && stated != Element.None);
    }

    private enum Element { None, Any, Short, Long, TextShort, TextLong }

    private static readonly (OdfDateFormat Format, Element DayOfWeek, Element Day, Element Month, Element Year, bool System)[] DefaultDateRows =
    [
        (OdfDateFormat.SystemShort, Element.None, Element.Any, Element.Any, Element.Any, true),
        (OdfDateFormat.SystemLong, Element.Any, Element.Any, Element.Any, Element.Any, true),
        (OdfDateFormat.MMYY, Element.None, Element.None, Element.Long, Element.Short, false),
        (OdfDateFormat.DDMMM, Element.None, Element.Long, Element.TextShort, Element.None, false),
        (OdfDateFormat.DDMMYY, Element.None, Element.Long, Element.Long, Element.Short, false),
        (OdfDateFormat.DDMMYYYY, Element.None, Element.Long, Element.Long, Element.Long, false),
        (OdfDateFormat.DMMMYY, Element.None, Element.Short, Element.TextShort, Element.Short, false),
        (OdfDateFormat.DMMMYYYY, Element.None, Element.Short, Element.TextShort, Element.Long, false),
        (OdfDateFormat.DMMMMYYYY, Element.None, Element.Short, Element.TextLong, Element.Long, false),
        (OdfDateFormat.NNDMMMYY, Element.Short, Element.Short, Element.TextShort, Element.Short, false),
        (OdfDateFormat.NNDMMMMYYYY, Element.Short, Element.Short, Element.TextLong, Element.Long, false),
        (OdfDateFormat.NNNNDMMMMYYYY, Element.Long, Element.Short, Element.TextLong, Element.Long, false),
    ];

    public static string? Attribute(XElement element, string name) =>
        (string?)element.Attribute(Number + name);

    /// <summary>
    /// The locale a style formats in: its own <c>number:language</c> and
    /// <c>number:country</c>, or the system's when it states no language. Null
    /// when this table does not hold it.
    /// </summary>
    public static OdfLocale? LocaleOf(XElement style)
    {
        string? language = Attribute(style, "language");
        string? country = Attribute(style, "country");
        if (string.IsNullOrEmpty(language) || language == "none")
            return OdfLocale.SystemLocale;
        return OdfLocale.Find(language, country);
    }
}
