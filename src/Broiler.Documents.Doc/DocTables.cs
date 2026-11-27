using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Doc;

internal sealed partial class DocReader
{
    private static RowGrid ReadRowGrid(ReadOnlySpan<byte> value)
    {
        int count = Slice(value, 0, 1)[0];
        Require(count is > 0 and <= 63, "A DOC table row has an invalid cell count.");
        var widths = new double[count];
        var flags = new ushort[count];
        int descriptors = 1 + (count + 1) * 2;
        Require(value.Length >= descriptors && (value.Length - descriptors) % 20 == 0,
            "A DOC table row has invalid cell descriptors.");
        for (int i = 0; i < count; i++)
        {
            widths[i] = (I16(value, 3 + i * 2) - I16(value, 1 + i * 2)) / 20d;
            if (value.Length >= descriptors + (i + 1) * 20)
                flags[i] = U16(value, descriptors + i * 20);
        }
        return new RowGrid(widths, flags);
    }

    private sealed record RowGrid(double[] Widths, ushort[] Flags);

    private static CellPaddingChange ReadCellPadding(ReadOnlySpan<byte> operand)
    {
        Require(operand.Length == 6 && operand[0] < operand[1] && operand[1] <= 63 && (operand[2] & 0xf0) == 0
            && operand[3] is 0 or 3, "A DOC cell margin record is malformed.");
        return new CellPaddingChange(operand[0], operand[1], operand[2], operand[3] == 0 ? 0 : U16(operand, 4) / 20d);
    }

    private readonly record struct CellPaddingChange(int First, int End, int Sides, double Size)
    {
        internal TableCellPadding Apply(TableCellPadding padding) => new(
            (Sides & 2) != 0 ? Size : padding.Left,
            (Sides & 1) != 0 ? Size : padding.Top,
            (Sides & 8) != 0 ? Size : padding.Right,
            (Sides & 4) != 0 ? Size : padding.Bottom);
    }

    private sealed class TableProjection(DocReader reader, List<RichTextParagraph> paragraphs, List<DocumentTable> tables)
    {
        private readonly List<(List<TableCell> Cells, ParagraphProperties Row)> _rows = [];
        private List<TableCell> _cells = [];
        private int _start = -1;
        private int _cellStart;
        private bool _flatten;

        internal void Add(RichTextParagraph paragraph, ParagraphProperties properties, char mark)
        {
            if (properties.InTable || properties.TableDepth > 0 || properties.RowEnd)
            {
                if (_start < 0)
                    _start = _cellStart = paragraphs.Count;
                if (properties.TableDepth > 1)
                    _flatten = true;
                if (properties.RowEnd && mark == '\a')
                {
                    if (paragraph.Length != 0)
                    {
                        Append(paragraph);
                        _flatten = true;
                    }
                    if (_cells.Count == 0 || _cellStart != paragraphs.Count)
                        _flatten = true;
                    _rows.Add((_cells, properties));
                    _cells = [];
                    _cellStart = paragraphs.Count;
                    return;
                }
                Append(paragraph);
                if (mark == '\a')
                {
                    _cells.Add(new TableCell(_cellStart, paragraphs.Count - _cellStart, _cells.Count));
                    _cellStart = paragraphs.Count;
                }
                return;
            }

            Finish();
            Require(mark != '\a', "A DOC cell control has no corresponding table properties.");
            Append(paragraph);
        }

        private void Append(RichTextParagraph paragraph)
        {
            CheckBudget(paragraphs.Count + 1, reader._request.Limits.MaxParagraphCount);
            paragraphs.Add(paragraph);
        }

        internal void Finish()
        {
            if (_start < 0)
                return;
            int columns = _rows.Count == 0 ? 0 : _rows[0].Cells.Count;
            double[]? widths = _rows.Count == 0 ? null : _rows[0].Row.Grid?.Widths;
            if (_flatten || _cells.Count != 0 || _cellStart != paragraphs.Count || columns == 0
                || _rows.Exists(row => row.Cells.Count != columns
                    || (row.Row.Grid is RowGrid grid && (grid.Widths.Length != columns
                        || grid.Widths.Any(width => width <= 0)
                        || widths is not null && !widths.SequenceEqual(grid.Widths)))))
            {
                reader.Loss("doc.tables.omitted", "A table outside the simple grid subset was flattened to its cell text.");
            }
            else if (TryMerge(columns, out TableRow[] rows, out List<TableCell> continuations))
            {
                if (continuations.Count != 0)
                    RemoveMergedContinuations(continuations);
                tables.Add(new DocumentTable(_start, paragraphs.Count - _start, rows, widths));
            }
            else
            {
                reader.Loss("doc.tables.omitted", "A table with unsupported merges was flattened to its cell text.");
            }
            _rows.Clear();
            _cells.Clear();
            _start = -1;
            _flatten = false;
        }

        private void RemoveMergedContinuations(List<TableCell> continuations)
        {
            int write = continuations[0].ParagraphIndex;
            int read = write;
            foreach (TableCell continuation in continuations)
            {
                while (read < continuation.ParagraphIndex)
                    paragraphs[write++] = paragraphs[read++];
                read += continuation.ParagraphCount;
            }
            while (read < paragraphs.Count)
                paragraphs[write++] = paragraphs[read++];
            paragraphs.RemoveRange(write, paragraphs.Count - write);
        }

        private bool TryMerge(int columns, out TableRow[] rows, out List<TableCell> continuations)
        {
            rows = new TableRow[_rows.Count];
            continuations = [];
            int removed = 0;
            for (int r = 0; r < _rows.Count; r++)
            {
                var (cells, row) = _rows[r];
                RowGrid? grid = row.Grid;
                var merged = new List<TableCell>();
                for (int c = 0; c < columns;)
                {
                    ushort flags = grid?.Flags[c] ?? 0;
                    // This preview admits horizontal merges with empty trailing cells.
                    if ((flags & 0x60) != 0 || (flags & 3) == 1)
                        return false;
                    TableCell first = cells[c];
                    int paragraphIndex = first.ParagraphIndex - removed;
                    int span = 1;
                    if ((flags & 2) != 0)
                    {
                        while (c + span < columns && ((grid?.Flags[c + span] ?? 0) & 3) == 1)
                        {
                            TableCell continuation = cells[c + span];
                            for (int p = 0; p < continuation.ParagraphCount; p++)
                                if (paragraphs[continuation.ParagraphIndex + p].Length != 0)
                                    return false;
                            continuations.Add(continuation);
                            removed += continuation.ParagraphCount;
                            span++;
                        }
                        if (span == 1)
                            return false;
                    }
                    TableCellPadding padding = row.Padding;
                    if (row.CellPadding is not null)
                        foreach (CellPaddingChange change in row.CellPadding)
                            if (c >= change.First && c < change.End)
                                padding = change.Apply(padding);
                    merged.Add(new TableCell(paragraphIndex, first.ParagraphCount, c, span, padding: padding));
                    c += span;
                }
                rows[r] = new TableRow(merged);
            }
            return true;
        }
    }
}
