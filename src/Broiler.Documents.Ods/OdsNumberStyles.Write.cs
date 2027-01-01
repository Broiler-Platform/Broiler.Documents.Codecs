using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Broiler.Documents.Ods;

internal static partial class OdsNumberStyles
{
    /// <summary>
    /// The data styles for a format code: the one named <paramref name="name"/>
    /// and, before it, those its sections name. Null for a code ODF cannot state.
    /// </summary>
    public static IReadOnlyList<XElement>? Write(string code, string name)
    {
        if (SplitSections(code) is not { Count: >= 1 and <= 4 } sections)
            return null;

        var styles = new List<XElement>();
        var conditions = new List<string?>();
        foreach (string text in sections)
        {
            if (new SectionWriter(text).Write(out string? condition) is not XElement style)
                return null;
            styles.Add(style);
            conditions.Add(condition);
        }

        // Without conditions, sections are for positive, negative and zero numbers, and text.
        bool text4 = styles.Count == 4;
        if (conditions[^1] is not null || (text4 && conditions.Any(condition => condition is not null)))
            return null;
        for (int i = 0; styles.Count > 1 && i < styles.Count; i++)
        {
            if ((styles[i].Name == Number + "text-style") != (text4 && i == 3))
            {
                // A text section of literals alone reads as a number's.
                if (!(text4 && i == 3) || styles[i].Elements().Any(part => part.Name != Number + "text"))
                    return null;
                styles[i].Name = Number + "text-style";
            }
        }
        string[] usual = styles.Count == 2 ? [">=0"] : [">0", "<0", "=0"];

        XElement main = styles[^1];
        main.SetAttributeValue(OdsNamespaces.Style + "name", name);
        for (int i = 0; i < styles.Count - 1; i++)
        {
            string section = name + "P" + i.ToString(CultureInfo.InvariantCulture);
            styles[i].SetAttributeValue(OdsNamespaces.Style + "name", section);
            styles[i].SetAttributeValue(OdsNamespaces.Style + "volatile", "true");
            main.Add(new XElement(OdsNamespaces.Style + "map",
                new XAttribute(OdsNamespaces.Style + "condition", "value()" + (conditions[i] ?? usual[i]).Replace("<>", "!=", StringComparison.Ordinal)),
                new XAttribute(OdsNamespaces.Style + "apply-style-name", section)));
        }
        return styles;
    }

    private static List<string>? SplitSections(string code)
    {
        var sections = new List<string>();
        int start = 0;
        for (int i = 0; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '\\':
                    i++;
                    break;
                case '"' or '[':
                    i = code.IndexOf(code[i] == '"' ? '"' : ']', i + 1);
                    if (i < 0)
                        return null;
                    break;
                case ';':
                    sections.Add(code[start..i]);
                    start = i + 1;
                    break;
            }
        }
        sections.Add(code[start..]);
        return sections;
    }

    /// <summary>Reads one section of a format code into the elements of a data style.</summary>
    private sealed partial class SectionWriter(string code)
    {
        private readonly List<XElement> _parts = [];
        private readonly StringBuilder _literal = new();
        private string? _color;
        private string? _condition;
        private CultureInfo? _locale;
        private bool _percent, _currency, _number, _text, _date, _time, _elapsed;

        public XElement? Write(out string? condition)
        {
            condition = null;
            for (int i = 0; i < code.Length;)
            {
                int next = ReadToken(i);
                if (next <= i)
                    return null;
                i = next;
            }
            FlushLiteral();
            condition = _condition;

            bool isDate = _date || _time;
            if ((isDate ? 1 : 0) + (_text ? 1 : 0) + (_number ? 1 : 0) > 1 ||
                (_percent && (!_number || _currency)) || (_currency && !_number))
                return null;
            ResolveMonths();

            var style = new XElement(Number + (_text ? "text-style" : _parts.Any(IsDateUnit) ? "date-style" : isDate ? "time-style" :
                _percent ? "percentage-style" : _currency ? "currency-style" : "number-style"));
            if (_locale is not null && isDate)
                style.Add(LocaleAttributes(_locale));
            if (_elapsed)
                style.Add(new XAttribute(Number + "truncate-on-overflow", "false"));
            if (_color is not null)
                style.Add(new XElement(OdsNamespaces.Style + "text-properties", new XAttribute(OdsNamespaces.Fo + "color", _color)));
            style.Add(_parts);
            if (_parts.Count == 0)
                style.Add(new XElement(Number + "text"));
            return style;
        }

        private static bool IsDateUnit(XElement part) => part.Name.LocalName is "year" or "month" or "day" or "day-of-week";

        /// <summary>Reads the token at <paramref name="i"/> and answers where the next begins, or -1.</summary>
        private int ReadToken(int i)
        {
            char c = code[i];
            if (c == '\\')
                return i + 1 < code.Length ? Literal(code[i + 1].ToString(), i + 2) : -1;
            if (c == '"')
                return code.IndexOf('"', i + 1) is int end && end > i ? Literal(code[(i + 1)..end], end + 1) : -1;
            if (c == '[')
                return code.IndexOf(']', i) is int close && close > i && ReadBracket(code[(i + 1)..close]) ? close + 1 : -1;
            if (c == '@')
            {
                _text = true;
                return Part(new XElement(Number + "text-content"), i + 1);
            }
            if (c == '%')
            {
                if (_percent)
                    return -1;
                _percent = true;
                return Literal("%", i + 1);
            }
            if (string.Compare(code, i, General, 0, General.Length, StringComparison.OrdinalIgnoreCase) == 0)
                return NumberPart(new XElement(Number + "number", new XAttribute(Number + "min-integer-digits", 1)), i + General.Length);
            if (string.Compare(code, i, "AM/PM", 0, 5, StringComparison.OrdinalIgnoreCase) == 0)
            {
                _time = true;
                return Part(new XElement(Number + "am-pm"), i + 5);
            }
            if ("ymdhs".Contains(char.ToLowerInvariant(c), StringComparison.Ordinal))
            {
                int end = i + 1;
                while (end < code.Length && char.ToLowerInvariant(code[end]) == char.ToLowerInvariant(c))
                    end++;
                return ReadDateUnit(char.ToLowerInvariant(c), end - i, end);
            }
            if (!_date && !_time && (c is '0' or '#' or '?' || (c == '.' && i + 1 < code.Length && code[i + 1] is '0' or '#')))
                return ReadNumber(i);
            // Letters and padding ("_", "*") mean something this does not know.
            return char.IsAsciiLetterOrDigit(c) || c is '_' or '*' or '#' or '?' ? -1
                : "$€£¥".Contains(c, StringComparison.Ordinal) && !_currency ? Symbol(c.ToString(), null, i + 1)
                : Literal(c.ToString(), i + 1);
        }

        private int Literal(string text, int next)
        {
            _literal.Append(text);
            return next;
        }

        private void FlushLiteral()
        {
            if (_literal.Length > 0)
                _parts.Add(new XElement(Number + "text", _literal.ToString()));
            _literal.Clear();
        }

        private int Part(XElement part, int next)
        {
            FlushLiteral();
            _parts.Add(part);
            return next;
        }

        private int NumberPart(XElement part, int next)
        {
            if (_number)
                return -1;
            _number = true;
            return Part(part, next);
        }

        private int Symbol(string symbol, CultureInfo? locale, int next)
        {
            _currency = true;
            return Part(new XElement(Number + "currency-symbol", locale is null ? null : LocaleAttributes(locale), symbol), next);
        }

        private bool ReadBracket(string text)
        {
            if (Colors.FirstOrDefault(entry => entry.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).Color is string color)
            {
                _color = color;
                return true;
            }
            if (text.StartsWith('$'))
            {
                int dash = text.LastIndexOf('-');
                string symbol = dash < 0 ? text[1..] : text[1..dash];
                CultureInfo? locale = null;
                if (dash >= 0 && !TryReadLocale(text[(dash + 1)..], out locale))
                    return false;
                if (symbol.Length == 0)
                {
                    _locale = locale;
                    return locale is not null;
                }
                return !_currency && Symbol(symbol, locale, 0) == 0;
            }
            if (ConditionPattern().IsMatch(text))
            {
                if (_condition is not null)
                    return false;
                _condition = text;
                return true;
            }
            if (ElapsedPattern().IsMatch(text) && !_date && !_time)
            {
                _elapsed = true;
                return char.ToLowerInvariant(text[0]) == 'm'
                    ? Part(Unit("minutes", text.Length == 2), 0) == 0 && (_time = true)
                    : ReadDateUnit(char.ToLowerInvariant(text[0]), text.Length, 0) == 0;
            }
            return false;
        }

        private static bool TryReadLocale(string text, out CultureInfo? locale)
        {
            locale = null;
            if (!int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int id) || id is <= 0 or >= 0x10000)
                return false;
            try
            {
                locale = CultureInfo.GetCultureInfo(id);
                return true;
            }
            catch (CultureNotFoundException)
            {
                return false;
            }
        }

        private static IEnumerable<XAttribute> LocaleAttributes(CultureInfo locale)
        {
            string[] parts = locale.Name.Split('-');
            yield return new XAttribute(Number + "language", parts[0]);
            if (parts.Length > 1)
                yield return new XAttribute(Number + "country", parts[^1]);
        }

        private int ReadDateUnit(char unit, int length, int next)
        {
            if (unit is 'h' or 's')
                _time = true;
            else
                _date = true;
            XElement? part = (unit, length) switch
            {
                ('y', 1 or 2) => Unit("year", false),
                ('y', 3 or 4) => Unit("year", true),
                ('m', 1 or 2) => Unit("month", length == 2),
                ('m', 3 or 4) => Unit("month", length == 4, new XAttribute(Number + "textual", "true")),
                ('d', 1 or 2) => Unit("day", length == 2),
                ('d', 3 or 4) => Unit("day-of-week", length == 4),
                ('h', 1 or 2) => Unit("hours", length == 2),
                ('s', 1 or 2) => Unit("seconds", length == 2),
                _ => null,
            };
            if (part is null)
                return -1;
            if (unit == 's' && SecondsPattern().Match(code, next) is { Success: true } decimals && next > 0)
            {
                part.SetAttributeValue(Number + "decimal-places", decimals.Length - 1);
                next += decimals.Length;
            }
            return Part(part, next);
        }

        private static XElement Unit(string name, bool isLong, XAttribute? more = null) =>
            new(Number + name, isLong ? new XAttribute(Number + "style", "long") : null, more);

        /// <summary>A numeric month beside hours or seconds is minutes.</summary>
        private void ResolveMonths()
        {
            var units = _parts.Where(part => part.Name != Number + "text").ToList();
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Name == Number + "month" && units[i].Attribute(Number + "textual") is null &&
                    ((i > 0 && units[i - 1].Name == Number + "hours") || (i + 1 < units.Count && units[i + 1].Name == Number + "seconds")))
                    units[i].Name = Number + "minutes";
            }
        }

        private int ReadNumber(int i)
        {
            if (FractionPattern().Match(code, i) is { Success: true } fraction)
            {
                string below = fraction.Groups["below"].Value;
                return NumberPart(new XElement(Number + "fraction",
                    fraction.Groups["whole"].Success ? new XAttribute(Number + "min-integer-digits", fraction.Groups["whole"].Value.Count(c => c == '0')) : null,
                    new XAttribute(Number + "min-numerator-digits", fraction.Groups["above"].Length),
                    char.IsAsciiDigit(below[0]) && below[0] != '0'
                        ? new XAttribute(Number + "denominator-value", below)
                        : new XAttribute(Number + "min-denominator-digits", below.Length)), i + fraction.Length);
            }

            Match match = NumberPattern().Match(code, i);
            if (!match.Success)
                return -1;
            string whole = match.Groups["whole"].Value.Replace(",", string.Empty, StringComparison.Ordinal);
            string places = match.Groups["places"].Value;
            int zeros = whole.Count(c => c == '0');
            int minPlaces = places.Count(c => c == '0');
            if (!whole.EndsWith(new string('0', zeros), StringComparison.Ordinal) || !places.StartsWith(new string('0', minPlaces), StringComparison.Ordinal) ||
                whole.Length > MaxDigits || places.Length > MaxDigits)
                return -1;

            bool scientific = match.Groups["exponent"].Success;
            bool grouping = match.Groups["whole"].Value.Contains(',', StringComparison.Ordinal);
            int thousands = match.Groups["scale"].Length;
            if (scientific && (grouping || thousands > 0))
                return -1;
            var number = new XElement(Number + (scientific ? "scientific-number" : "number"),
                new XAttribute(Number + "min-integer-digits", zeros),
                new XAttribute(Number + "decimal-places", places.Length),
                minPlaces == places.Length ? null : new XAttribute(Number + "min-decimal-places", minPlaces));
            if (scientific)
            {
                number.Add(new XAttribute(Number + "min-exponent-digits", match.Groups["exponent"].Length));
                if (whole.Length > Math.Max(1, zeros))
                    number.Add(new XAttribute(Number + "exponent-interval", whole.Length));
                if (match.Groups["sign"].Value == "-")
                    number.Add(new XAttribute(Number + "forced-exponent-sign", "false"));
            }
            else
            {
                if (grouping)
                    number.Add(new XAttribute(Number + "grouping", "true"));
                if (thousands > 0)
                    number.Add(new XAttribute(Number + "display-factor", "1" + new string('0', thousands * 3)));
            }
            return NumberPart(number, i + match.Length);
        }

        [GeneratedRegex(@"^(?:<=|>=|<>|=|<|>)-?[0-9]+(?:\.[0-9]+)?\z", RegexOptions.CultureInvariant)]
        private static partial Regex ConditionPattern();

        [GeneratedRegex(@"^(?:h{1,2}|m{1,2}|s{1,2})\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
        private static partial Regex ElapsedPattern();

        [GeneratedRegex(@"\G\.0+", RegexOptions.CultureInvariant)]
        private static partial Regex SecondsPattern();

        [GeneratedRegex(@"\G(?:(?<whole>[0#]+) )?(?<above>[0#?]+)/(?<below>[1-9][0-9]*|[0#?]+)", RegexOptions.CultureInvariant)]
        private static partial Regex FractionPattern();

        [GeneratedRegex(@"\G(?<whole>[0#]*(?:,[0#]+)*)(?:\.(?<places>[0#]*))?(?<scale>,*)(?:E(?<sign>[+-])(?<exponent>0+))?(?![0#?])", RegexOptions.CultureInvariant)]
        private static partial Regex NumberPattern();
    }
}
