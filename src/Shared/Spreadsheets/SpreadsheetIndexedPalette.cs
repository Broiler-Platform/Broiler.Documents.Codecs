using System;
using Broiler.Graphics.Color;

namespace Broiler.Documents.SpreadsheetInterop;

internal static class SpreadsheetIndexedPalette
{
    // The Excel default indexed palette used by BIFF8 and Open XML.
    private static readonly byte[] Colors = Convert.FromHexString(
        "000000FFFFFFFF000000FF000000FFFFFF00FF00FF00FFFF000000FFFFFFFF000000FF000000FFFFFF00FF00FF00FFFF800000008000000080808000800080008080C0C0C08080809999FF993366FFFFCCCCFFFF660066FF80800066CCCCCCCC000080FF00FFFFFF0000FFFF8000808000000080800000FF00CCFFCCFFFFCCFFCCFFFF9999CCFFFF99CCCC99FFFFCC993366FF33CCCC99CC00FFCC00FF9900FF6600666699969696003366339966003300333300993300993366333399333333");

    public static BColor Get(int index)
    {
        if ((uint)index >= Colors.Length / 3)
            return default;
        int start = index * 3;
        return new BColor(Colors[start], Colors[start + 1], Colors[start + 2]);
    }
}
