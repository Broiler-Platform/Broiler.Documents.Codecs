using System;
using System.Collections.Generic;
using System.Text;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;

namespace Broiler.Documents.Markdown;

internal static class MarkdownReader
{
    public static DocumentReadResult Read(byte[] bytes, DocumentReadOptions options, bool truncated)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(options);

        var diagnostics = new List<DocumentDiagnostic>();
        if (truncated)
        {
            diagnostics.Add(DocumentDiagnostic.Error(
                "markdown.limit.bytes",
                "Markdown input exceeded MaxDocumentBytes and was truncated before parsing."));
        }

        string markdown = DecodeUtf8(bytes);
        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var resources = new DocumentConversionContextBuilder(options.ResourcePolicy);
        var builder = new MarkdownDocumentBuilder(options.Limits, diagnostics, resources);
        var footnotes = ExtractFootnotes(lines, builder, out HashSet<int> footnoteLineIndices);

        var paragraph = new List<string>();
        ParagraphStyle paragraphStyle = ParagraphStyle.Default;
        bool inFence = false;
        string fence = string.Empty;
        var codeLines = new List<string>();

        for (int index = 0; index < lines.Length; index++)
        {
            if (!inFence && footnoteLineIndices.Contains(index))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                paragraphStyle = ParagraphStyle.Default;
                continue;
            }

            string line = lines[index];
            string trimmed = line.TrimStart();

            if (inFence)
            {
                if (IsClosingFence(trimmed, fence))
                {
                    builder.AddParagraph(
                        string.Join(((char)0x2028).ToString(), codeLines),
                        InlineStyle.Default with { FontFamily = "monospace" },
                        ParagraphStyle.Default);
                    codeLines.Clear();
                    inFence = false;
                    fence = string.Empty;
                }
                else
                {
                    codeLines.Add(line);
                }

                continue;
            }

            if (TryGetOpeningFence(trimmed, out string openingFence))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                inFence = true;
                fence = openingFence;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                paragraphStyle = ParagraphStyle.Default;
                continue;
            }

            if (TryParseHeading(trimmed, out int level, out string headingText))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                builder.AddInlineParagraph(
                    MarkdownInlineParser.Parse(headingText, HeadingStyle(level), diagnostics, options.Limits, resources, footnotes),
                    ParagraphStyle.Default with { HeadingLevel = level });
                paragraphStyle = ParagraphStyle.Default;
                continue;
            }

            string blockquoteLine = UnwrapBlockquote(line, out int quoteDepth);
            if (quoteDepth > 0)
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                paragraphStyle = ParagraphStyle.Default with { IndentLevel = quoteDepth };
                paragraph.Add(blockquoteLine.Trim());
                continue;
            }

            if (TryParseListItem(line, out ListKind kind, out int indent, out string itemText))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                builder.AddInlineParagraph(
                    MarkdownInlineParser.Parse(itemText, InlineStyle.Default, diagnostics, options.Limits, resources, footnotes),
                    ParagraphStyle.Default with { ListKind = kind, IndentLevel = Math.Max(1, indent + 1) });
                paragraphStyle = ParagraphStyle.Default;
                continue;
            }

            if (index + 1 < lines.Length &&
                TryParseTableHeader(line, lines[index + 1], out var header, out var alignments))
            {
                FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
                paragraphStyle = ParagraphStyle.Default;
                index = ReadTable(lines, index + 2, header, alignments, builder, footnotes, footnoteLineIndices) - 1;
                continue;
            }

            paragraph.Add(line.TrimStart());
        }

        if (inFence)
        {
            diagnostics.Add(DocumentDiagnostic.Warning(
                "markdown.fence",
                "A fenced code block was not closed; remaining lines were imported as code."));
            builder.AddParagraph(
                string.Join(((char)0x2028).ToString(), codeLines),
                InlineStyle.Default with { FontFamily = "monospace" },
                ParagraphStyle.Default);
        }

        FlushParagraph(builder, paragraph, paragraphStyle, options.Limits, resources, footnotes);
        return new DocumentReadResult(builder.Build(), diagnostics, DocumentReadResult.StatusFrom(diagnostics), resources.Build());
    }

    private static bool TryParseTableHeader(string line, string delimiter, out List<string> header, out TextAlignment[] alignments)
    {
        header = [];
        alignments = [];
        if (IsIndentedCode(line) || IsIndentedCode(delimiter) || !SplitTableRow(line, header))
            return false;

        var markers = new List<string>();
        SplitTableRow(delimiter, markers);
        if (markers.Count != header.Count)
            return false;

        alignments = new TextAlignment[markers.Count];
        for (int i = 0; i < markers.Count; i++)
        {
            ReadOnlySpan<char> marker = markers[i].AsSpan();
            bool left = marker.StartsWith(":");
            bool right = marker.EndsWith(":");
            ReadOnlySpan<char> dashes = marker.Trim(':');
            if (dashes.Length == 0 || dashes.IndexOfAnyExcept('-') >= 0 ||
                marker.Length != dashes.Length + (left ? 1 : 0) + (right ? 1 : 0))
                return false;

            alignments[i] = right ? (left ? TextAlignment.Center : TextAlignment.Right) : TextAlignment.Left;
        }

        return true;
    }

    private static int ReadTable(
        string[] lines, int index, List<string> header, TextAlignment[] alignments,
        MarkdownDocumentBuilder builder, IReadOnlyDictionary<string, DocumentNote> footnotes,
        HashSet<int> footnoteLineIndices)
    {
        int start = builder.ParagraphCount;
        var rows = new List<TableRow>();
        AddRow(header, isHeader: true);
        var cells = new List<string>();
        while (index < lines.Length && !footnoteLineIndices.Contains(index))
        {
            string line = lines[index];
            string trimmed = line.TrimStart();
            if (IsIndentedCode(line) || TryGetOpeningFence(trimmed, out _) ||
                TryParseHeading(trimmed, out _, out _) || trimmed.StartsWith('>') ||
                TryParseListItem(line, out _, out _, out _) || !SplitTableRow(line, cells))
                break;

            AddRow(cells, isHeader: false);
            cells.Clear();
            index++;
        }

        if (rows.Count > 0)
            builder.AddTable(start, rows);
        return index;

        void AddRow(List<string> values, bool isHeader)
        {
            // Reserve a whole row so every cell references a real paragraph.
            if (!builder.CanAddParagraphs(alignments.Length))
                return;

            var row = new TableCell[alignments.Length];
            var style = InlineStyle.Default with { Bold = isHeader };
            for (int column = 0; column < row.Length; column++)
            {
                row[column] = new TableCell(builder.ParagraphCount, 1, column);
                string text = column < values.Count ? values[column] : string.Empty;
                var segments = MarkdownInlineParser.Parse(text, style, builder.Diagnostics, builder.Limits, builder.Resources, footnotes);
                builder.AddInlineParagraph(segments, ParagraphStyle.Default with { Alignment = alignments[column] });
            }
            rows.Add(new TableRow(row, isHeader));
        }
    }

    private static bool IsIndentedCode(string line) =>
        line.StartsWith("    ", StringComparison.Ordinal) || line.StartsWith('\t');

    private static bool SplitTableRow(string line, List<string> cells)
    {
        ReadOnlySpan<char> text = line.AsSpan().Trim();
        if (text.IsEmpty)
            return false;

        bool leadingPipe = text[0] == '|';
        bool foundPipe = leadingPipe;
        var cell = new StringBuilder();
        for (int i = leadingPipe ? 1 : 0; i < text.Length; i++)
        {
            char current = text[i];
            if (current == '\\' && i + 1 < text.Length)
            {
                char next = text[++i];
                if (next != '|')
                    cell.Append(current);
                cell.Append(next);
            }
            else if (current == '|')
            {
                foundPipe = true;
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                if (i == text.Length - 1)
                    return true;
            }
            else
            {
                cell.Append(current);
            }
        }

        cells.Add(cell.ToString().Trim());
        return foundPipe;
    }

    private static void FlushParagraph(
        MarkdownDocumentBuilder builder,
        List<string> paragraph,
        ParagraphStyle style,
        DocumentLimits limits,
        DocumentConversionContextBuilder resources,
        IReadOnlyDictionary<string, DocumentNote>? footnotes = null)
    {
        if (paragraph.Count == 0)
            return;

        var text = new StringBuilder();
        for (int i = 0; i < paragraph.Count; i++)
        {
            if (i > 0)
                text.Append(IsHardBreakLine(paragraph[i - 1]) ? (char)0x2028 : ' ');

            string line = TrimHardBreakMarker(paragraph[i]);
            text.Append(line);
        }

        builder.AddInlineParagraph(
            MarkdownInlineParser.Parse(text.ToString(), InlineStyle.Default, builder.Diagnostics, limits, resources, footnotes),
            style);
        paragraph.Clear();
    }

    private static Dictionary<string, DocumentNote> ExtractFootnotes(
        string[] lines,
        MarkdownDocumentBuilder builder,
        out HashSet<int> lineIndices)
    {
        var footnotes = new Dictionary<string, DocumentNote>(StringComparer.Ordinal);
        lineIndices = [];
        bool inFence = false;
        string fence = string.Empty;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].TrimStart();
            if (inFence)
            {
                if (IsClosingFence(trimmed, fence))
                {
                    inFence = false;
                    fence = string.Empty;
                }
                continue;
            }

            if (TryGetOpeningFence(trimmed, out string openingFence))
            {
                inFence = true;
                fence = openingFence;
                continue;
            }

            if (trimmed.StartsWith("[^", StringComparison.Ordinal))
            {
                int close = trimmed.IndexOf("]:", StringComparison.Ordinal);
                if (close > 2)
                {
                    string label = trimmed.Substring(2, close - 2);
                    string firstLine = trimmed.Substring(close + 2).TrimStart();
                    lineIndices.Add(i);
                    var noteParagraphs = new List<RichTextParagraph>();
                    var currentLines = new List<string>();
                    if (!string.IsNullOrEmpty(firstLine))
                        currentLines.Add(firstLine);
                    int j = i + 1;
                    while (j < lines.Length)
                    {
                        string nextLine = lines[j];
                        if (string.IsNullOrWhiteSpace(nextLine))
                        {
                            if (j + 1 < lines.Length && (lines[j + 1].StartsWith("    ", StringComparison.Ordinal) || lines[j + 1].StartsWith("\t", StringComparison.Ordinal)))
                            {
                                if (currentLines.Count > 0)
                                {
                                    noteParagraphs.Add(BuildNoteParagraph(currentLines, builder));
                                    currentLines.Clear();
                                }
                                lineIndices.Add(j);
                                j++;
                                continue;
                            }
                            break;
                        }
                        if (nextLine.StartsWith("    ", StringComparison.Ordinal) || nextLine.StartsWith("\t", StringComparison.Ordinal))
                        {
                            lineIndices.Add(j);
                            string unindented = nextLine.StartsWith("\t", StringComparison.Ordinal) ? nextLine[1..] : nextLine[4..];
                            currentLines.Add(unindented.TrimStart());
                            j++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    if (currentLines.Count > 0)
                        noteParagraphs.Add(BuildNoteParagraph(currentLines, builder));
                    if (noteParagraphs.Count == 0)
                        noteParagraphs.Add(RichTextParagraph.Empty);
                    footnotes[label] = new DocumentNote(NoteKind.Footnote, noteParagraphs, label);
                    i = j - 1;
                }
            }
        }
        return footnotes;
    }

    private static bool TryGetOpeningFence(string trimmed, out string fence)
    {
        if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
        {
            char marker = trimmed[0];
            int count = 0;
            while (count < trimmed.Length && trimmed[count] == marker)
                count++;
            fence = new string(marker, count);
            return true;
        }

        fence = string.Empty;
        return false;
    }

    private static bool IsClosingFence(string trimmed, string fence)
    {
        if (fence.Length == 0 || !trimmed.StartsWith(fence, StringComparison.Ordinal))
            return false;
        char marker = fence[0];
        int i = fence.Length;
        while (i < trimmed.Length && trimmed[i] == marker)
            i++;
        while (i < trimmed.Length && trimmed[i] is ' ' or '\t')
            i++;
        return i == trimmed.Length;
    }

    private static RichTextParagraph BuildNoteParagraph(
        List<string> lines,
        MarkdownDocumentBuilder builder)
    {
        var text = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0)
                text.Append(IsHardBreakLine(lines[i - 1]) ? (char)0x2028 : ' ');
            text.Append(TrimHardBreakMarker(lines[i]));
        }
        var segments = MarkdownInlineParser.Parse(text.ToString(), InlineStyle.Default, builder.Diagnostics, builder.Limits, builder.Resources);
        return builder.BuildParagraph(segments, ParagraphStyle.Default);
    }

    private static bool IsHardBreakLine(string line) =>
        line.EndsWith("  ", StringComparison.Ordinal) || line.EndsWith('\\');

    private static string TrimHardBreakMarker(string line)
    {
        line = line.TrimEnd();
        if (line.EndsWith('\\'))
            line = line[..^1].TrimEnd();
        return line;
    }

    private static bool TryParseHeading(string trimmed, out int level, out string text)
    {
        level = 0;
        text = string.Empty;
        while (level < trimmed.Length && level < 6 && trimmed[level] == '#')
            level++;

        if (level == 0 || level >= trimmed.Length || trimmed[level] != ' ')
            return false;

        text = trimmed[(level + 1)..].Trim();
        int hashStart = text.Length;
        while (hashStart > 0 && text[hashStart - 1] == '#')
            hashStart--;
        if (hashStart < text.Length && (hashStart == 0 || text[hashStart - 1] is ' ' or '\t'))
            text = text[..hashStart].TrimEnd();
        return true;
    }

    private static InlineStyle HeadingStyle(int level)
    {
        float size = level switch
        {
            1 => 24f,
            2 => 20f,
            3 => 17f,
            4 => 15f,
            5 => 13f,
            _ => 12f,
        };

        return InlineStyle.Default with { Bold = true, FontSize = size };
    }

    private static string UnwrapBlockquote(string line, out int depth)
    {
        depth = 0;
        string current = line.TrimStart();
        while (current.StartsWith('>'))
        {
            depth++;
            current = current[1..].TrimStart();
        }

        return current;
    }

    private static bool TryParseListItem(
        string line,
        out ListKind kind,
        out int indent,
        out string text)
    {
        kind = ListKind.None;
        indent = 0;
        text = string.Empty;

        int leading = line.Length - line.TrimStart(' ', '\t').Length;
        string trimmed = line.TrimStart();
        indent = leading / 2;

        if (trimmed.Length >= 2 && (trimmed[0] == '-' || trimmed[0] == '*' || trimmed[0] == '+') && trimmed[1] == ' ')
        {
            kind = ListKind.Bullet;
            text = trimmed[2..].Trim();
            return true;
        }

        int i = 0;
        while (i < trimmed.Length && char.IsDigit(trimmed[i]))
            i++;

        if (i > 0 && i + 1 < trimmed.Length && (trimmed[i] == '.' || trimmed[i] == ')') && trimmed[i + 1] == ' ')
        {
            kind = ListKind.Numbered;
            text = trimmed[(i + 2)..].Trim();
            return true;
        }

        return false;
    }

    private static string DecodeUtf8(byte[] bytes)
    {
        string text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false)
            .GetString(bytes);
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }
}
