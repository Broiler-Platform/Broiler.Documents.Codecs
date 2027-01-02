using Broiler.Documents.Model;
using Broiler.Documents.SpreadsheetInterop;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Broiler.Documents.Cli.Documents;

/// <summary>
/// Fills in what the header of a sheet only names: the day, the time and the file.
/// </summary>
/// <remarks>
/// The model has no such fields. The XLSX and ODS codecs read them as the text Excel shows for
/// them while a header is edited, such as <c>&amp;[Date]</c>, and write that back as the field.
/// A page, and a format that takes the text as it stands, need what it stands for.
/// </remarks>
internal static class SheetHeaderFields
{
    /// <param name="source">The path the document came from, or <c>-</c> for standard input, which has no name.</param>
    public static RichTextDocument Fill(RichTextDocument document, string source, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.StyleDefaults.PrintsSheets)
            return document;

        bool named = source is not ("" or "-");
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SheetFields.Date] = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [SheetFields.Time] = now.ToString("HH:mm", CultureInfo.InvariantCulture),
            [SheetFields.File] = named ? Path.GetFileName(source) : string.Empty,
            [SheetFields.Path] = named ? Path.Join(Path.GetDirectoryName(Path.GetFullPath(source)), Path.DirectorySeparatorChar.ToString()) : string.Empty,
        };

        RichTextDocument filled = document.WithRunningContent(Fill(document.RunningContent, values));
        return document.Sections.Count == 0
            ? filled
            : filled.WithSections([.. document.Sections.Select(section => section.RunningContent is { } running
                ? new DocumentSection(section.ParagraphIndex, section.ParagraphCount, section.ColumnCount, section.ColumnGap, section.Page,
                    Fill(running, values), section.Background, breakType: section.BreakType)
                : section)]);
    }

    private static readonly Regex Field = new(
        string.Join('|', new[] { SheetFields.Date, SheetFields.Time, SheetFields.File, SheetFields.Path }.Select(Regex.Escape)), RegexOptions.CultureInvariant);

    private static RunningContent Fill(RunningContent running, Dictionary<string, string> values)
    {
        foreach (PageSelection selection in Enum.GetValues<PageSelection>())
        {
            if (running.Header(selection).Any(paragraph => Field.IsMatch(paragraph.Text)))
                running = running.WithHeader(selection, Fill(running.Header(selection), values), running.HeaderShapes(selection), running.HeaderTables(selection));
            if (running.Footer(selection).Any(paragraph => Field.IsMatch(paragraph.Text)))
                running = running.WithFooter(selection, Fill(running.Footer(selection), values), running.FooterShapes(selection), running.FooterTables(selection));
        }

        return running;
    }

    private static IReadOnlyList<RichTextParagraph> Fill(IReadOnlyList<RichTextParagraph> paragraphs, Dictionary<string, string> values) =>
        [.. paragraphs.Select(paragraph =>
        {
            int start = 0;
            var line = new List<(string Text, InlineStyle Style)>();
            foreach (StyleRun run in paragraph.Runs)
            {
                line.Add((Field.Replace(paragraph.Text.Substring(start, run.Length), field => values[field.Value]), run.Style));
                start += run.Length;
            }

            return SheetBand.Paragraph(line, paragraph.Style).WithMarkStyle(paragraph.MarkStyle);
        })];
}
