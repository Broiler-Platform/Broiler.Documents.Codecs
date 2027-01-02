using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Broiler.Documents.Model;

namespace Broiler.Documents.SpreadsheetInterop;

internal enum SheetBandArea { Left, Centre, Right }

/// <summary>
/// A header or footer of a sheet: lines of text in three areas, at the left edge, in the
/// middle and at the right edge, as both XLSX and ODS state it.
/// </summary>
/// <remarks>
/// The model has paragraphs. An area that stands alone is a paragraph for each of its lines,
/// aligned as the area is. Several share their lines, set at a centred tab in the middle and
/// a right one at the edge, as the header of a text document is.
/// </remarks>
internal sealed class SheetBand
{
    private readonly List<List<(string Text, InlineStyle Style)>>[] _areas = [[], [], []];

    /// <summary>Whether <see cref="From"/> met something that no header of a sheet can have, such as a picture.</summary>
    public bool LeftOut { get; private set; }

    public bool IsEmpty => !Enum.GetValues<SheetBandArea>().Any(Has);

    /// <summary>The lines of an area. A run without text only says how tall its line is.</summary>
    public IReadOnlyList<IReadOnlyList<(string Text, InlineStyle Style)>> Lines(SheetBandArea area) => _areas[(int)area];

    /// <summary>Whether an area shows something.</summary>
    public bool Has(SheetBandArea area) => _areas[(int)area].Any(line => line.Any(run => run.Text.Length > 0));

    /// <summary>Adds text to the last line of an area.</summary>
    public void Add(SheetBandArea area, string text, InlineStyle style) =>
        Line(area, Math.Max(0, _areas[(int)area].Count - 1)).Add((text, style));

    /// <summary>Ends the last line of an area, or an empty first one, and starts another.</summary>
    public void Break(SheetBandArea area, InlineStyle style) =>
        Line(area, Math.Max(1, _areas[(int)area].Count)).Add((string.Empty, style));

    /// <param name="width">The width between the margins, which the tabs divide.</param>
    public IReadOnlyList<RichTextParagraph> ToParagraphs(double width)
    {
        SheetBandArea[] shown = [.. Enum.GetValues<SheetBandArea>().Where(Has)];
        if (shown.Length == 0)
            return [];

        if (shown.Length == 1)
        {
            ParagraphStyle aligned = ParagraphStyle.Default with
            {
                Alignment = shown[0] switch
                {
                    SheetBandArea.Left => TextAlignment.Left,
                    SheetBandArea.Centre => TextAlignment.Center,
                    _ => TextAlignment.Right,
                },
            };
            return [.. _areas[(int)shown[0]].Select(line => Paragraph(line, aligned))];
        }

        ParagraphStyle tabbed = ParagraphStyle.Default with
        {
            TabStops = new ParagraphTabStops(
            [
                new ParagraphTabStop(width / 2, TabAlignment.Center),
                new ParagraphTabStop(width, TabAlignment.Right),
            ]),
        };
        return [.. Enumerable.Range(0, _areas.Max(area => area.Count)).Select(index =>
        {
            List<(string Text, InlineStyle Style)>[] parts = [.. _areas.Select(area => index < area.Count ? area[index] : [])];
            (string, InlineStyle) tab = ("\t", parts.SelectMany(part => part).Select(run => run.Style with { PageField = null }).FirstOrDefault(InlineStyle.Default));
            return Paragraph([.. parts[0], tab, .. parts[1], tab, .. parts[2]], tabbed);
        })];
    }

    /// <summary>
    /// The areas a header's paragraphs fill. Text stands in the area its paragraph is aligned
    /// to, and after a tab in the one that the tab's stop is aligned to.
    /// </summary>
    public static SheetBand From(IReadOnlyList<RichTextParagraph> paragraphs)
    {
        var band = new SheetBand();
        int line = 0;
        foreach (RichTextParagraph paragraph in paragraphs)
        {
            SheetBandArea start = paragraph.Style.Alignment switch
            {
                TextAlignment.Center => SheetBandArea.Centre,
                TextAlignment.Right => SheetBandArea.Right,
                _ => SheetBandArea.Left,
            };
            SheetBandArea area = start;
            ParagraphTabStops? stops = paragraph.Style.TabStops;
            int tab = 0;
            int offset = 0;
            band.Line(area, line).Add((string.Empty, paragraph.MarkStyle));
            foreach (StyleRun run in paragraph.Runs)
            {
                string text = paragraph.Text.Substring(offset, run.Length);
                offset += run.Length;
                if (run.Style.Hidden || run.Style.IsDeleted)
                    continue;
                if (run.Style.IsImage || run.Style.IsNote)
                {
                    band.LeftOut = true;
                    continue;
                }

                var piece = new StringBuilder();
                void Flush()
                {
                    if (piece.Length > 0)
                        band.Line(area, line).Add((piece.ToString(), run.Style));
                    piece.Clear();
                }

                foreach (char character in text)
                {
                    if (character is '\n' or '\v' or '\u2028')
                    {
                        Flush();
                        (area, tab, line) = (start, 0, line + 1);
                        band.Line(area, line).Add((string.Empty, run.Style));
                    }
                    else if (character != '\t')
                    {
                        piece.Append(character);
                    }
                    else if (tab < stops?.Count && stops[tab++].Alignment is var stop and (TabAlignment.Center or TabAlignment.Right))
                    {
                        Flush();
                        area = stop == TabAlignment.Center ? SheetBandArea.Centre : SheetBandArea.Right;
                    }
                    else
                    {
                        piece.Append(' ');
                    }
                }

                Flush();
            }

            line++;
        }

        return band;
    }

    private List<(string Text, InlineStyle Style)> Line(SheetBandArea area, int index)
    {
        List<List<(string Text, InlineStyle Style)>> lines = _areas[(int)area];
        while (lines.Count <= index)
            lines.Add([]);
        return lines[index];
    }

    /// <summary>A line as a paragraph, which is as tall as the line even where it has no text.</summary>
    public static RichTextParagraph Paragraph(IReadOnlyList<(string Text, InlineStyle Style)> line, ParagraphStyle style)
    {
        (string Text, InlineStyle Style)[] runs = [.. line.Where(run => run.Text.Length > 0)];
        RichTextParagraph paragraph = runs.Length > 0 ? Join(0, runs.Length) : RichTextParagraph.Empty;
        if (paragraph.Length == 0 && line.Count > 0)
            paragraph = paragraph.WithMarkStyle(line[^1].Style);
        return paragraph.WithParagraphStyle(style);

        // By halves: each step copies what it joins, and a header may have been made with very many runs.
        RichTextParagraph Join(int start, int count) => count == 1
            ? RichTextParagraph.Create(runs[start].Text, runs[start].Style)
            : Join(start, count / 2).Append(Join(start + (count / 2), count - (count / 2)));
    }
}
