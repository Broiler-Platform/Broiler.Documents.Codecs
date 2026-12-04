using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Xlsx;

internal static class XlsxColumnWidth
{
    public static double ToPoints(double width, double digitWidth = SpreadsheetColumnWidth.DefaultMaximumDigitWidth) =>
        SpreadsheetColumnWidth.ToPoints(width, digitWidth);

    public static double FromPoints(double points) =>
        SpreadsheetColumnWidth.ToOoxmlWidth(points);
}
