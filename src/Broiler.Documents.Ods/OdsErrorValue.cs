using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Ods;

/// <summary>
/// The error a cell came to.
/// </summary>
/// <remarks>
/// ODF has no type for one. LibreOffice marks the cell (<c>calcext:value-type="error"</c>) and
/// states an empty text, OpenOffice and old versions of LibreOffice state the number 0. Which
/// error it is says only what the cell shows: a name in the language of the program, such as
/// <c>#DIV/0!</c> or <c>#BEZUG!</c>, or a code that only LibreOffice has, such as <c>Err:502</c>.
/// <see cref="OdsWriter"/> states the name as well, for a cell that shows something else.
/// </remarks>
internal static class OdsErrorValue
{
    // Every name in the 96 languages of LibreOffice 26.2 that does not follow from its form
    // (see Name), without the space French has before the mark.
    private static readonly Dictionary<string, FormulaError> Names = NamesOf(
        (FormulaError.Ref, "#REF! #¡REF! #BEZUG! #RIF! #VERW! #ADR! #HIV! #VIITTAUS! #VÍSUN! #BAŞV! #ERREF! #DAVE! " +
            "#ССЫЛ! #ПОСИЛ! #РЕФ! #СІЛТ! #ИСТИНОД! #BOG'L! #ማመሳከሪያ! #ཨཱར་ཨི་ཨེཕ! #REFERENSI! #REFERENSE! " +
            "#EMAREFARENSI! #INDANGO! #NKOMBEKETO! #LAVHELESANI! #IOKWALATHWAYO!"),
        (FormulaError.Num, "#NUM! #¡NUM! #NÚM! #ZAHL! #GETAL! #LICZBA! #SZÁM! #SAYI! #TAL! #TALA! #ЧИСЛО! #БРОЈ! #BROJ! " +
            "#NOMBRO! #ZBKIA! #NIV! #ቁጥር!"),
        (FormulaError.Div0, "#ZÉRÓOSZTÓ! #DELING.DOOR.0!"),
        // #NULL!, for which the model has no name.
        (FormulaError.None, "#NULL! #¡NULO! #NULO! #NUL! #NULLA! #NULA! #NULUA! #NIL! #НИЛ! #LEEG! #ZERO! #BOŞ! #ባዶ!"),
        (FormulaError.NA, "#N/A #N/D #NV #N/B #N/DISP #I/T #IT #E/E #M/E #Н/Д #НД #НЕП #NEP #Қ/Ж #YOK #SAKNAS #HIÁNYZIK " +
            "#DIHEGERZ #AYIKHO #HAETENG #GAETENG #ASWI/TIRHI #ዝ/አ"));

    /// <summary>The error of a cell that shows <paramref name="shown"/>, or null for one that holds a value.</summary>
    public static FormulaError? Read(XElement cell, string shown)
    {
        string? text = (string?)cell.Attribute(OdsNamespaces.Office + "string-value");
        if ((string?)cell.Attribute(OdsNamespaces.Calcext + "value-type") == "error")
            return shown.Length > 0 ? Name(shown, isError: true) ?? Name(text ?? string.Empty, isError: true) ?? FormulaError.NA : null;

        // A cell that is not marked has to state what can stand in an error's place: 0, or a
        // text that it does not show. A format may add to a text, but shows it.
        bool canBeError = (string?)cell.Attribute(OdsNamespaces.Office + "value-type") switch
        {
            null => false,
            "string" => text is not null && (text.Length == 0 || !shown.Contains(text, StringComparison.Ordinal)),
            "float" or "percentage" or "currency" =>
                double.TryParse((string?)cell.Attribute(OdsNamespaces.Office + "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                value == 0,
            // No date, time or truth value looks like an error.
            _ => true,
        };
        return canBeError ? Name(shown, isError: false) : null;
    }

    /// <summary>The error a text is the name or the code of, or null.</summary>
    private static FormulaError? Name(string shown, bool isError)
    {
        if (shown.Length < 3)
            return null;

        if (shown[0] == '#')
        {
            string name = string.Concat(shown.Split());
            if (Names.TryGetValue(name, out FormulaError known) || FormulaErrorExtensions.TryParse(name, out known))
                return known;
            if (name.Length < 3 || !(char.IsLetter(name[1]) || name[1] is '¡' or '¿'))
                return null;
            return name[^1] switch
            {
                '?' => FormulaError.Name,
                '!' => name.Contains("/0", StringComparison.Ordinal) ? FormulaError.Div0 : FormulaError.Value,
                _ => null,
            };
        }

        // "Err:" has a word in each language, two of them without a colon, and the same codes
        // in all. They become what LibreOffice writes for them in an XLSX.
        if (shown.Length > 4 && (isError ? !char.IsAsciiDigit(shown[^4]) : shown[^4] is ':' or '：' or '։' or '៖' or '\u200F') &&
            int.TryParse(shown.AsSpan(shown.Length - 3), NumberStyles.None, CultureInfo.InvariantCulture, out int code))
        {
            return code switch
            {
                502 or 504 or (>= 508 and <= 511) or 519 or 522 => FormulaError.Value,
                503 => FormulaError.Num,
                521 => FormulaError.None,
                524 => FormulaError.Ref,
                525 => FormulaError.Name,
                532 => FormulaError.Div0,
                > 500 and < 600 => FormulaError.NA,
                _ => null,
            };
        }

        return null;
    }

    private static Dictionary<string, FormulaError> NamesOf(params (FormulaError Error, string Names)[] errors)
    {
        var names = new Dictionary<string, FormulaError>(StringComparer.OrdinalIgnoreCase);
        foreach ((FormulaError error, string list) in errors)
        {
            foreach (string name in list.Split(' '))
                names.Add(name, error);
        }

        return names;
    }
}
