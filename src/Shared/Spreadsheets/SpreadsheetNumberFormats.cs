using System;
using System.Collections.Generic;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// Built-in ECMA-376 / BIFF8 number format table (IDs 0–49), single-pass format-token
/// analyzer, and 1904-to-1900 date serial normalization shared across XLSX and XLS.
/// </summary>
internal static class SpreadsheetNumberFormats
{
    private static readonly Dictionary<int, string> BuiltInWithoutGeneral = new()
    {
        [1] = "0",
        [2] = "0.00",
        [3] = "#,##0",
        [4] = "#,##0.00",
        [9] = "0%",
        [10] = "0.00%",
        [11] = "0.00E+00",
        [12] = "# ?/?",
        [13] = "# ??/??",
        [14] = "yyyy-mm-dd",
        [15] = "d-mmm-yy",
        [16] = "d-mmm",
        [17] = "mmm-yy",
        [18] = "h:mm AM/PM",
        [19] = "h:mm:ss AM/PM",
        [20] = "h:mm",
        [21] = "h:mm:ss",
        [22] = "yyyy-mm-dd hh:mm",
        [37] = "#,##0;(#,##0)",
        [38] = "#,##0;[Red](#,##0)",
        [39] = "#,##0.00;(#,##0.00)",
        [40] = "#,##0.00;[Red](#,##0.00)",
        [44] = "_($* #,##0.00_)",
        [45] = "mm:ss",
        [46] = "[h]:mm:ss",
        [47] = "mm:ss.0",
        [48] = "##0.0E+0",
        [49] = "@",
    };

    public static string? ResolveBuiltIn(int id, bool includeGeneral)
    {
        if (id == 0)
            return includeGeneral ? "General" : null;

        return BuiltInWithoutGeneral.GetValueOrDefault(id);
    }

    public static (bool Calendar, bool Clock, bool Elapsed, bool Recognized) AnalyzeFormat(string format)
    {
        bool date = false;
        bool month = false;
        bool clock = false;
        bool elapsed = false;
        bool recognized = format.Equals("General", StringComparison.OrdinalIgnoreCase);

        for (int i = 0; i < format.Length; i++)
        {
            char symbol = char.ToLowerInvariant(format[i]);
            if (symbol == '"')
            {
                int end = format.IndexOf('"', i + 1);
                if (end < 0)
                    break;
                i = end;
                continue;
            }

            if (symbol is '\\' or '_' or '*')
            {
                i++;
                continue;
            }

            if (symbol == '[')
            {
                int end = format.IndexOf(']', i + 1);
                if (end < 0)
                    break;
                if (end - i == 2 && char.ToLowerInvariant(format[i + 1]) is 'h' or 'm' or 's')
                    elapsed = true;
                i = end;
                continue;
            }

            date |= symbol is 'd' or 'y';
            month |= symbol == 'm';
            clock |= symbol is 'h' or 's';
            recognized |= symbol is '0' or '#' or '?' or 'h' or 's';
        }

        return (date || (month && !clock && !elapsed), clock, elapsed, recognized);
    }

    public static bool HasCalendarDate(int numFmtId, string? formatCode)
    {
        if (numFmtId is >= 14 and <= 17 or 22)
            return true;
        if (string.IsNullOrEmpty(formatCode))
            return false;

        return AnalyzeFormat(formatCode).Calendar;
    }

    public static bool IsDateOrTimeFormat(int numFmtId, string? formatCode)
    {
        if (numFmtId is >= 14 and <= 22 or >= 45 and <= 47)
            return true;
        if (string.IsNullOrEmpty(formatCode))
            return false;

        (bool calendar, bool clock, bool elapsed, _) = AnalyzeFormat(formatCode);
        return calendar || clock || elapsed;
    }

    /// <summary>
    /// A serial number to take apart into a date and a time for showing it. The part of
    /// a day that stands for a time is seldom exact: 01:00 may be stored a hair too low,
    /// and cut off at the minute that says 00:59. This adds a tenth of a millisecond,
    /// more than such an error and less than any format shows.
    /// </summary>
    public static double ToShow(double serial) => serial + 0.0001 / 86_400;

    public static double Normalize1904Serial(double serial)
    {
        double shifted = serial + 1462;
        return shifted < 61 ? shifted - 1 : shifted;
    }
}
