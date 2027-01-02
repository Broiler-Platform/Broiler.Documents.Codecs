using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Ods;

/// <summary>A header's text as nodes: its fields as elements, and the spaces that XML would not keep.</summary>
internal static class OdsHeaderText
{
    private static readonly XNamespace Text = OdsNamespaces.Text;

    // The longer one first: Calc has a field for the file with its folder.
    private static readonly (string Shown, string Element, string? Display)[] Fields =
    [
        (SheetFields.Path + SheetFields.File, "file-name", "full"),
        (SheetFields.Path, "file-name", "path"),
        (SheetFields.File, "file-name", "name-and-extension"),
        (SheetFields.Date, "date", null),
        (SheetFields.Time, "time", null),
    ];

    public static IEnumerable<XNode> Write(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length;)
        {
            (string? shown, string? element, string? display) = FieldAt(text, i);
            int length = shown?.Length ?? 0;
            XElement? node = shown is null ? null : new XElement(Text + element!, display is null ? null : new XAttribute(Text + "display", display));
            if (shown is null && text[i] == ' ')
            {
                while (i + length < text.Length && text[i + length] == ' ')
                    length++;
                // One between two words may stay as it is. At an end or beside a field it would go.
                if (length > 1 || i == start || i + 1 == text.Length || FieldAt(text, i + 1).Shown is not null)
                    node = new XElement(Text + "s", length == 1 ? null : new XAttribute(Text + "c", length));
            }

            if (node is null)
            {
                i++;
                continue;
            }

            if (i > start)
                yield return new XText(text[start..i]);
            yield return node;
            i += length;
            start = i;
        }

        if (start < text.Length)
            yield return new XText(text[start..]);
    }

    private static (string? Shown, string? Element, string? Display) FieldAt(string text, int at) =>
        Fields.FirstOrDefault(field => string.CompareOrdinal(text, at, field.Shown, 0, field.Shown.Length) == 0);
}
