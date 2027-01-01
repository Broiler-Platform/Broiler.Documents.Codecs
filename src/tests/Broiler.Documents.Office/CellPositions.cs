using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Broiler.Documents.Office;

/// <summary>
/// Which cells of a workbook hold something, taken from its XML without any of the
/// codecs.
/// </summary>
/// <remarks>
/// A re-save is judged by reading both files with the same reader, so what that
/// reader puts in the wrong place stands there on both sides, and they agree. An
/// XLSX leaves out its blank rows, and for as long as the reader closed them up, the
/// value of A5 came out in A3 and every comparison passed.
/// </remarks>
internal static class CellPositions
{
    private static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private sealed record Sheet(string Name, List<Block> Blocks);

    /// <summary>Cells next to and below each other that hold the same, counted from 0.</summary>
    private readonly record struct Block(int Top, int Bottom, int Left, int Right)
    {
        public bool Holds(int row, int column) => row >= Top && row <= Bottom && column >= Left && column <= Right;
    }

    /// <summary>Whether a format, by codec name, is one this reads.</summary>
    public static bool Covers(string format) =>
        string.Equals(format, "XLSX", StringComparison.OrdinalIgnoreCase) || string.Equals(format, "ODS", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The first cell that holds something in <paramref name="saved"/> and nothing in
    /// <paramref name="original"/>, such as <c>A3 of "Data"</c>, or null. A value the new
    /// file does not have at all is left to the other comparisons. So is a file this
    /// cannot read: some samples are damaged on purpose.
    /// </summary>
    public static string? FirstMoved(string original, string saved)
    {
        List<Sheet> before, after;
        try
        {
            before = Read(original);
            after = Read(saved);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or InvalidOperationException or FormatException)
        {
            return null;
        }

        for (int i = 0; i < after.Count; i++)
        {
            Sheet? source = before.Count == after.Count ? before[i] : before.Find(sheet => sheet.Name == after[i].Name);
            if (source is null)
                continue;

            ILookup<int, Block> rows = source.Blocks.Where(block => block.Top == block.Bottom).ToLookup(block => block.Top);
            Block[] repeated = [.. source.Blocks.Where(block => block.Top != block.Bottom)];
            // Our writers repeat nothing, so a block of the new file is one cell.
            foreach (Block block in after[i].Blocks)
            {
                if (!rows[block.Top].Concat(repeated).Any(known => known.Holds(block.Top, block.Left)))
                    return $"{Address(block.Top, block.Left)} of \"{after[i].Name}\"";
            }
        }

        return null;
    }

    private static string Address(int row, int column)
    {
        string letters = string.Empty;
        for (int number = column + 1; number > 0; number = (number - 1) / 26)
            letters = (char)('A' + (number - 1) % 26) + letters;
        return letters + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static List<Sheet> Read(string path)
    {
        using FileStream file = File.OpenRead(path);
        // A flat ODS is one XML file and no package.
        if (file.ReadByte() != 'P')
        {
            file.Position = 0;
            return ReadOds(Load(file));
        }

        file.Position = 0;
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        return package.GetEntry("content.xml") is { } content ? ReadOds(Load(content)) : ReadXlsx(package);
    }

    private static List<Sheet> ReadOds(XElement root)
    {
        var sheets = new List<Sheet>();
        foreach (XElement table in root.Descendants(Office + "spreadsheet").Elements(Table + "table"))
        {
            var blocks = new List<Block>();
            int row = 0;
            foreach (XElement element in Rows(table))
            {
                int rows = Repeat(element, "number-rows-repeated");
                int column = 0;
                foreach (XElement cell in element.Elements().Where(cell => cell.Name == Table + "table-cell" || cell.Name == Table + "covered-table-cell"))
                {
                    int columns = Repeat(cell, "number-columns-repeated");
                    if (cell.Name == Table + "table-cell" && HoldsSomething(cell))
                        blocks.Add(new Block(row, row + rows - 1, column, column + columns - 1));
                    column += columns;
                }

                row += rows;
            }

            sheets.Add(new Sheet((string?)table.Attribute(Table + "name") ?? string.Empty, blocks));
        }

        return sheets;

        static IEnumerable<XElement> Rows(XElement container) => container.Elements().SelectMany(child =>
            child.Name == Table + "table-row" ? [child]
            : child.Name == Table + "table-row-group" || child.Name == Table + "table-header-rows" || child.Name == Table + "table-rows" ? Rows(child)
            : []);

        static int Repeat(XElement element, string name) =>
            int.TryParse((string?)element.Attribute(Table + name), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? Math.Max(1, count) : 1;

        static bool HoldsSomething(XElement cell) =>
            cell.Attribute(Table + "formula") is not null ||
            // A number or a truth value says so even where its value is missing.
            (string?)cell.Attribute(Office + "value-type") is not (null or "string") ||
            cell.Attributes().Any(attribute => attribute.Value.Length > 0 && attribute.Name.Namespace == Office && attribute.Name.LocalName is
                "value" or "boolean-value" or "date-value" or "time-value" or "string-value") ||
            cell.Elements(Text + "p").Any(paragraph => paragraph.HasElements || paragraph.Value.Length > 0);
    }

    private static List<Sheet> ReadXlsx(ZipArchive package)
    {
        string workbook = Targets(package, string.Empty).Values.FirstOrDefault(part => part.EndsWith("workbook.xml", StringComparison.OrdinalIgnoreCase)) ?? "xl/workbook.xml";
        Dictionary<string, string> parts = Targets(package, workbook);
        string[] strings = parts.Values.FirstOrDefault(part => part.EndsWith("sharedStrings.xml", StringComparison.OrdinalIgnoreCase)) is { } shared &&
            package.GetEntry(shared) is { } sharedEntry ? [.. Named(Load(sharedEntry), "si").Select(TextOf)] : [];

        var sheets = new List<Sheet>();
        foreach (XElement element in Named(Load(Entry(package, workbook)), "sheet"))
        {
            string id = element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "id" && attribute.Name.Namespace != XNamespace.None)?.Value ?? string.Empty;
            // A chart sheet has no cells.
            if (!parts.TryGetValue(id, out string? part) || Load(Entry(package, part)) is not { Name.LocalName: "worksheet" } worksheet)
                continue;

            var blocks = new List<Block>();
            int row = -1;
            foreach (XElement rowElement in Named(worksheet, "row"))
            {
                row = int.TryParse((string?)rowElement.Attribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number - 1 : row + 1;
                int column = -1;
                foreach (XElement cell in Named(rowElement, "c"))
                {
                    column = Column((string?)cell.Attribute("r")) ?? column + 1;
                    if (HoldsSomething(cell, strings))
                        blocks.Add(new Block(row, row, column, column));
                }
            }

            sheets.Add(new Sheet((string?)element.Attribute("name") ?? string.Empty, blocks));
        }

        return sheets;

        static bool HoldsSomething(XElement cell, string[] strings)
        {
            if (Named(cell, "f").Any() || Named(cell, "is").Any(text => TextOf(text).Length > 0))
                return true;
            string value = Named(cell, "v").FirstOrDefault()?.Value ?? string.Empty;
            return (string?)cell.Attribute("t") != "s" ? value.Length > 0
                : int.TryParse(value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int index) &&
                    index < strings.Length && strings[index].Length > 0;
        }

        static int? Column(string? reference)
        {
            int column = 0;
            foreach (char letter in reference ?? string.Empty)
            {
                if (!char.IsAsciiLetter(letter))
                    break;
                column = column * 26 + char.ToUpperInvariant(letter) - 'A' + 1;
            }

            return column > 0 ? column - 1 : null;
        }

        static string TextOf(XElement element) => string.Concat(Named(element, "t").Select(text => text.Value));
    }

    /// <summary>The descendants of a name in either namespace SpreadsheetML has, transitional or strict.</summary>
    private static IEnumerable<XElement> Named(XElement element, string name) =>
        element.Descendants().Where(child => child.Name.LocalName == name && child.Name.Namespace == element.Name.Namespace);

    /// <summary>The parts a part points to, by relationship; the empty part is the package.</summary>
    private static Dictionary<string, string> Targets(ZipArchive package, string part)
    {
        string folder = part[..(part.LastIndexOf('/') + 1)];
        return package.GetEntry(folder + "_rels/" + part[folder.Length..] + ".rels") is not { } entry ? []
            : Load(entry).Elements().Where(element => (string?)element.Attribute("TargetMode") != "External")
                .Select(element => (Id: (string?)element.Attribute("Id"), Target: (string?)element.Attribute("Target")))
                .Where(link => link is { Id: not null, Target: not null })
                .DistinctBy(link => link.Id)
                .ToDictionary(link => link.Id!, link => link.Target!.StartsWith('/') ? link.Target[1..] : Resolve(folder + link.Target));

        static string Resolve(string path)
        {
            var names = new List<string>();
            foreach (string name in path.Split('/').Where(name => name != "."))
            {
                if (name == ".." && names.Count > 0)
                    names.RemoveAt(names.Count - 1);
                else
                    names.Add(name);
            }

            return string.Join('/', names);
        }
    }

    private static ZipArchiveEntry Entry(ZipArchive package, string name) =>
        package.GetEntry(name) ?? throw new InvalidDataException("The package has no part " + name + ".");

    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        return Load(stream);
    }

    private static XElement Load(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader, LoadOptions.PreserveWhitespace);
    }
}
