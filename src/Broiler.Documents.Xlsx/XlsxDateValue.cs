using System;
using System.Globalization;
using System.Xml;
using Broiler.Documents.Model;

namespace Broiler.Documents.Xlsx;

/// <summary>
/// The value of a date cell (<c>t="d"</c>), which is a date in ISO 8601 where other
/// cells have a serial number.
/// </summary>
/// <remarks>
/// Excel writes them into a "Strict Open XML Spreadsheet", and other programs into
/// ordinary workbooks. The standard has dates, times and both together (ISO/IEC
/// 29500-1, 18.17.4). Excel writes durations as well.
/// </remarks>
internal static class XlsxDateValue
{
    private static readonly string[] Moments = ["yyyy-MM-dd", "yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    private static readonly string[] Times = ["HH:mm", "HH:mm:ss.FFFFFFF"];

    /// <summary>The day a Strict workbook counts from. It stands for none where a cell holds only a time.</summary>
    private static readonly DateTime NoDate = new(1899, 12, 30);

    /// <summary>
    /// Reads a value as the serial number it stands for in the 1900 system, whichever
    /// the workbook uses. A time or a duration is its part of a day.
    /// </summary>
    public static bool TryRead(string? value, out double serial)
    {
        serial = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        value = value.Trim();
        if (DateTimeOffset.TryParseExact(value, Moments, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset moment))
        {
            DateTime time = moment.UtcDateTime;
            serial = time.Date == NoDate ? time.TimeOfDay.TotalDays : CellDateSerial.ToSerial(time);
            return true;
        }

        if (DateTime.TryParseExact(value.StartsWith('T') ? value[1..] : value, Times, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime clock))
        {
            serial = clock.TimeOfDay.TotalDays;
            return true;
        }

        if (!value.StartsWith('P') && !value.StartsWith("-P", StringComparison.Ordinal))
            return false;

        try
        {
            serial = XmlConvert.ToTimeSpan(value).TotalDays;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return false;
        }
    }
}
