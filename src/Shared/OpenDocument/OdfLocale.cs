using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Broiler.Documents.OpenDocument;

/// <summary>The built-in date formats an automatically ordered date style stands for.</summary>
internal enum OdfDateFormat
{
    SystemShort,
    SystemLong,
    MMYY,
    DDMMM,
    DDMMYY,
    DDMMYYYY,
    DMMMYY,
    DMMMYYYY,
    DMMMMYYYY,
    NNDMMMYY,
    NNDMMMMYYYY,
    NNNNDMMMMYYYY,
}

/// <summary>
/// The parts of LibreOffice 24.2's locale data (i18npool) that data styles
/// format with: separators, month and day names and the built-in date formats.
/// Each entry was read back from soffice, one format at a time.
/// </summary>
internal sealed record OdfLocale(
    string Name,
    string Decimal,
    string Group,
    string[] MonthsShort,
    string[] MonthsLong,
    string[] DaysShort,
    string[] DaysLong,
    IReadOnlyDictionary<OdfDateFormat, string> DateFormats,
    string? Am = null,
    string? Pm = null,
    string? True = null,
    string? False = null)
{
    private static readonly string[] EnglishMonthsShort = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] EnglishMonthsLong = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] EnglishDaysShort = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] EnglishDaysLong = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] GermanMonthsShort = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"];
    private static readonly string[] GermanMonthsLong = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
    private static readonly string[] GermanDaysShort = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"];
    private static readonly string[] GermanDaysLong = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];
    private static readonly string[] FrenchMonthsShort = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];
    private static readonly string[] FrenchMonthsLong = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];
    private static readonly string[] FrenchDaysShort = ["dim.", "lun.", "mar.", "mer.", "jeu.", "ven.", "sam."];
    private static readonly string[] FrenchDaysLong = ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"];

    private static Dictionary<OdfDateFormat, string> Formats(
        string mmyy, string ddmmm, string ddmmyy, string ddmmyyyy, string dmmmyy, string dmmmyyyy, string dmmmmyyyy,
        string nndmmmyy, string nndmmmmyyyy, string nnnndmmmmyyyy, string systemShort, string systemLong) => new()
        {
            [OdfDateFormat.MMYY] = mmyy,
            [OdfDateFormat.DDMMM] = ddmmm,
            [OdfDateFormat.DDMMYY] = ddmmyy,
            [OdfDateFormat.DDMMYYYY] = ddmmyyyy,
            [OdfDateFormat.DMMMYY] = dmmmyy,
            [OdfDateFormat.DMMMYYYY] = dmmmyyyy,
            [OdfDateFormat.DMMMMYYYY] = dmmmmyyyy,
            [OdfDateFormat.NNDMMMYY] = nndmmmyy,
            [OdfDateFormat.NNDMMMMYYYY] = nndmmmmyyyy,
            [OdfDateFormat.NNNNDMMMMYYYY] = nnnndmmmmyyyy,
            [OdfDateFormat.SystemShort] = systemShort,
            [OdfDateFormat.SystemLong] = systemLong,
        };

    private static readonly OdfLocale EnglishUs = new("en-US", ".", ",",
        EnglishMonthsShort, EnglishMonthsLong, EnglishDaysShort, EnglishDaysLong,
        Formats("MM/YY", "MMM DD", "MM/DD/YY", "MM/DD/YYYY", "MMM D, YY", "MMM D, YYYY", "MMMM D, YYYY",
            "NN, MMM D, YY", "NN, MMMM D, YYYY", "NNNN, MMMM D, YYYY", "M/D/YY", "NNNN, MMMM D, YYYY"),
        "AM", "PM", "TRUE", "FALSE");

    private static readonly OdfLocale EnglishGb = new("en-GB", ".", ",",
        EnglishMonthsShort, EnglishMonthsLong, EnglishDaysShort, EnglishDaysLong,
        Formats("MM/YY", "DD/MMM", "DD/MM/YY", "DD/MM/YYYY", "D MMM YY", "D MMM YYYY", "D MMMM YYYY",
            "NN D MMM YY", "NN D MMMM YYYY", "NNNN D MMMM YYYY", "DD/MM/YY", "NNNN D MMMM YYYY"),
        "AM", "PM", "TRUE", "FALSE");

    private static readonly Dictionary<OdfDateFormat, string> GermanFormats =
        Formats("MM.YY", "DD.MMM", "DD.MM.YY", "DD.MM.YYYY", "D. MMM YY", "D. MMM YYYY", "D. MMMM YYYY",
            "NN, D. MMM YY", "NN, D. MMMM YYYY", "NNNN, D. MMMM YYYY", "DD.MM.YY", "NNNN, D. MMMM YYYY");

    private static readonly OdfLocale GermanDe = new("de-DE", ",", ".",
        GermanMonthsShort, GermanMonthsLong, GermanDaysShort, GermanDaysLong, GermanFormats);

    private static readonly OdfLocale GermanAt = new("de-AT", ",", ".",
        ["Jän", .. GermanMonthsShort[1..]], ["Jänner", .. GermanMonthsLong[1..]], GermanDaysShort, GermanDaysLong,
        new Dictionary<OdfDateFormat, string>(GermanFormats)
        {
            [OdfDateFormat.SystemShort] = "DD.MM.YYYY",
            [OdfDateFormat.SystemLong] = "NNNN, DD. MMMM YYYY",
        });

    private static readonly Dictionary<OdfDateFormat, string> FrenchFormats =
        Formats("MM/YY", "DD/MMM", "DD/MM/YY", "DD/MM/YYYY", "D MMM YY", "D MMM YYYY", "D MMMM YYYY",
            "NN D MMM YY", "NN D MMMM YYYY", "NNNN D MMMM YYYY", "DD/MM/YYYY", "NNNN D MMMM YYYY");

    private static readonly OdfLocale FrenchFr = new("fr-FR", ",", " ",
        FrenchMonthsShort, FrenchMonthsLong, FrenchDaysShort, FrenchDaysLong, FrenchFormats);

    private static readonly OdfLocale FrenchLu = FrenchFr with { Name = "fr-LU" };

    /// <summary>
    /// Hungarian numbers. Its names and date formats were not read back, so a
    /// date style in it keeps the text the producer cached.
    /// </summary>
    private static readonly OdfLocale HungarianHu = new("hu-HU", ",", " ", [], [], [], [], new Dictionary<OdfDateFormat, string>());

    private static readonly Dictionary<string, OdfLocale> Locales = new[]
    {
        EnglishUs, EnglishGb, GermanDe, GermanAt, FrenchFr, FrenchLu, HungarianHu,
    }.ToDictionary(locale => locale.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The country a language means when a style states none.</summary>
    private static readonly Dictionary<string, string> DefaultCountry = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "US",
        ["de"] = "DE",
        ["fr"] = "FR",
        ["hu"] = "HU",
    };

    /// <summary>The locale for a language and country, or null when the table does not hold it.</summary>
    public static OdfLocale? Find(string language, string? country)
    {
        if (string.IsNullOrEmpty(country) && !DefaultCountry.TryGetValue(language, out country))
            return null;
        return Locales.GetValueOrDefault(language + "-" + country);
    }

    /// <summary>
    /// The system locale a style without a language formats in: the
    /// application's culture, or en-US where that is the invariant culture.
    /// </summary>
    public static OdfLocale? SystemLocale
    {
        get
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            if (string.IsNullOrEmpty(culture.Name))
                return EnglishUs;
            string[] parts = culture.Name.Split('-');
            return parts.Length >= 2 ? Find(parts[0], parts[^1]) : Find(parts[0], null);
        }
    }
}
