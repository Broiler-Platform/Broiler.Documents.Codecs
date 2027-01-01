using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Xunit;

namespace Broiler.Documents.Xlsx.Tests;

/// <summary>
/// ISO/IEC 29500 Strict workbooks, which Excel saves as "Strict Open XML Spreadsheet":
/// the same SpreadsheetML under the <c>http://purl.oclc.org/ooxml/</c> namespaces. The
/// reader only knew the Transitional names, found no sheet, and reported an empty
/// workbook as a success.
/// </summary>
public sealed partial class XlsxStrictTests
{
    private readonly XlsxDocumentCodec _codec = new();

    [Fact]
    public void A_Strict_Workbook_Reads_Like_The_Same_One_In_Transitional()
    {
        byte[] transitional = Workbook();
        byte[] strict = Strict(transitional);

        XlsxReadResult expected = Read(transitional);
        XlsxReadResult actual = Read(strict);

        Assert.Equal("Title\n1.5\nlinked\n3", expected.Document.PlainText);
        Assert.Equal(expected.Document.PlainText, actual.Document.PlainText);
        Assert.Equal(DocumentResultStatus.Success, actual.Status);
        // Whatever the reader took in, its writer puts out again.
        Assert.Equal(Parts(Write(expected.Document)), Parts(Write(actual.Document)));
        SpreadsheetWorksheet sheet = Assert.Single(actual.Workbook.Sheets);
        Assert.Equal(2, sheet[0, 0]!.ColumnSpan);
        Assert.Equal("a note", sheet[0, 0]!.Note?.Text);
        Assert.Equal("https://example.org/", sheet[1, 1]!.Hyperlink?.Target);
        Assert.Equal("=A2*2", sheet[2, 0]!.Formula);
        Assert.Equal(BColor.FromArgb(255, 221, 0), sheet[2, 0]!.Shading);
    }

    [Fact]
    public void It_Says_So_Once_And_The_Read_Is_Still_Whole()
    {
        XlsxReadResult result = Read(Strict(Workbook()));

        DocumentDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(XlsxDiagnosticCodes.Strict, diagnostic.Code);
        Assert.Equal(DocumentDiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Empty(Read(Workbook()).Diagnostics);
    }

    [Fact]
    public void The_Workbook_Is_Found_By_Its_Strict_Relationship()
    {
        // Nowhere near the usual name, which the reader would try without one.
        byte[] moved = Rebuild(Strict(Workbook()),
            name => name.Replace("xl/", "other/", StringComparison.Ordinal).Replace("workbook.xml", "book.xml", StringComparison.Ordinal),
            (name, text) => name is "_rels/.rels" ? text.Replace("xl/workbook.xml", "other/book.xml", StringComparison.Ordinal) : text);

        Assert.Equal("Title\n1.5\nlinked\n3", Read(moved).Document.PlainText);
    }

    /// <summary>A workbook with what comes from each of the parts the reader loads.</summary>
    private byte[] Workbook()
    {
        SpreadsheetCell Cell(int row, int column, CellValue value, string? formula = null, int columns = 1) =>
            new(new CellAddress(row, column), value, formula, columnSpan: columns);
        var title = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("Title"), columnSpan: 2)
        {
            Font = new InlineStyle { FontFamily = "Georgia", FontSize = 15, Bold = true },
            Note = new CellNote("a note", "someone"),
        };
        var link = new SpreadsheetCell(new CellAddress(1, 1), CellValue.FromText("linked")) { Hyperlink = new CellHyperlink("https://example.org/") };
        var sum = new SpreadsheetCell(new CellAddress(2, 0), CellValue.FromNumber(3), "=A2*2", "0.00", shading: BColor.FromArgb(255, 221, 0));
        return Write(new SpreadsheetWorkbook([new SpreadsheetWorksheet("Data", [
            new SpreadsheetRow(0, [title], height: 30),
            new SpreadsheetRow(1, [Cell(1, 0, CellValue.FromNumber(1.5)), link]),
            new SpreadsheetRow(2, [sum]),
        ], [90, 60])]).ToRichTextDocument());
    }

    /// <summary>The same package under the names Strict gives its namespaces and relationship types.</summary>
    private static byte[] Strict(byte[] package) => Rebuild(package, name => name, (name, text) => name == "[Content_Types].xml" ? text
        : TransitionalName().Replace(text, match => "http://purl.oclc.org/ooxml/" + match.Groups[1].Value + "/" + match.Groups[2].Value));

    /// <summary>Package relationships and markup compatibility keep their names in Strict.</summary>
    [GeneratedRegex(@"http://schemas\.openxmlformats\.org/(?!package|markup-compatibility)(\w+)/2006/([\w/]+)")]
    private static partial Regex TransitionalName();

    private static byte[] Rebuild(byte[] package, Func<string, string> rename, Func<string, string, string> edit)
    {
        using var result = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        using (var target = new ZipArchive(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                using var writer = new StreamWriter(target.CreateEntry(rename(entry.FullName)).Open());
                writer.Write(edit(entry.FullName, reader.ReadToEnd()));
            }
        }

        return result.ToArray();
    }

    private static SortedDictionary<string, string> Parts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return new SortedDictionary<string, string>(archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }), StringComparer.Ordinal);
    }

    private byte[] Write(RichTextDocument document)
    {
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, _codec.Write(document, stream).Status);
        return stream.ToArray();
    }

    private XlsxReadResult Read(byte[] package) => Assert.IsType<XlsxReadResult>(_codec.Read(new MemoryStream(package)));
}
