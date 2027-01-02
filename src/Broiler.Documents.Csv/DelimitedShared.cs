using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Broiler.Documents.Model;
using Broiler.Documents.Tables;
using Broiler.Documents.Text;

namespace Broiler.Documents.Csv;

/// <summary>
/// Shared internal probing, request validation, rectangular table building, and
/// body/table serialization for the CSV and TSV codecs.
/// </summary>
internal static class DelimitedCodecHelper
{
    public static DocumentProbeResult Probe(
        DocumentProbeRequest request,
        DocumentFormatDescriptor descriptor,
        string mediaType,
        string formatLabel,
        Func<string, bool> looksTabular,
        string gridDiagnostic,
        string nonGridDiagnostic)
    {
        ArgumentNullException.ThrowIfNull(request);

        DocumentSourceHints hints = request.Hints;
        bool hinted = descriptor.MatchesExtension(Path.GetExtension(hints.FileName)) ||
            descriptor.MatchesMimeType(WithoutParameters(hints.MimeType));
        if (!hinted)
            return DocumentProbeResult.NoMatch();

        if (PrefixText(request.Prefix.Span) is not string text)
            return DocumentProbeResult.NoMatch($"Named as {formatLabel}, but the content is not text.");

        return looksTabular(WithoutPartialLastLine(text))
            ? DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                descriptor.Name,
                mediaType,
                diagnostic: gridDiagnostic)
            : DocumentProbeResult.Match(
                DocumentProbeConfidence.Medium,
                descriptor.Name,
                mediaType,
                diagnostic: nonGridDiagnostic);
    }

    public static DocumentReadResult ReadRequest(
        DocumentReadRequest request,
        string codecName,
        Func<DocumentCodecOptionsValidator, bool>? _unused,
        char? forcedDelimiter,
        Func<Stream, CsvReadOptions, CancellationToken, Encoding?, DocumentReadResult> readCore)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CancellationToken.IsCancellationRequested)
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.Cancelled, "The read was cancelled before it began.");

        CsvReadOptions baseOptions = CsvReadOptions.From(request.Options);
        bool hasHeader = baseOptions.HasHeaderRow;
        if (MediaTypeHeader.TryGetParameter(request.Hints.MimeType, "header", out string? headerVal) &&
            string.Equals(headerVal, "present", StringComparison.OrdinalIgnoreCase))
        {
            hasHeader = true;
        }

        Encoding? explicitEncoding = null;
        if (MediaTypeHeader.TryGetParameter(request.Hints.MimeType, "charset", out string? charsetVal))
            explicitEncoding = MediaTypeHeader.ResolveEncoding(charsetVal);

        CsvReadOptions effective = new(baseOptions.Limits, forcedDelimiter ?? baseOptions.Delimiter, hasHeader);

        try
        {
            using Stream source = request.Input.OpenStream();
            return readCore(source, effective, request.CancellationToken, explicitEncoding);
        }
        catch (OperationCanceledException)
        {
            return DocumentReadResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The read was cancelled before it produced a usable document.");
        }
    }

    public static DocumentWriteResult WriteRequest(
        DocumentWriteRequest request,
        Func<RichTextDocument, Stream, CsvWriteOptions, CancellationToken, DocumentWriteResult> writeCore)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CancellationToken.IsCancellationRequested)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The write was cancelled before any byte reached the destination.");
        }

        if (request.RequireAtomic && !request.IsStaged)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.CommitAtomicRequired,
                "The write request requires atomic commit, but the destination has no staging capability.");
        }

        try
        {
            return writeCore(
                request.Document,
                request.Destination,
                CsvWriteOptions.From(request.Options),
                request.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The write was cancelled before any byte reached the destination.");
        }
    }

    public static (byte[] Bytes, bool Truncated) ReadAllBytes(
        Stream source,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        BoundedReadBuffer result = BoundedStreamReader.Read(source, maxBytes, cancellationToken);
        return (result.Bytes, result.Truncated);
    }

    private static string? PrefixText(ReadOnlySpan<byte> prefix)
    {
        if (CsvTextDecoder.ByteOrderMark(prefix) is (Encoding encoding, int length))
            return CsvTextDecoder.Lenient(encoding).GetString(prefix[length..]);

        if (prefix.Contains((byte)0))
            return null;

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetString(prefix);
    }

    private static string WithoutPartialLastLine(string text)
    {
        int last = text.LastIndexOfAny(['\r', '\n']);
        return last < 0 ? text : text[..(last + 1)];
    }

    private static string? WithoutParameters(string? mimeType)
    {
        if (mimeType is null)
            return null;

        int semicolon = mimeType.IndexOf(';', StringComparison.Ordinal);
        return semicolon < 0 ? mimeType : mimeType[..semicolon];
    }

    public readonly struct DocumentCodecOptionsValidator;
}

internal static class DelimitedTableBuilder
{
    public const int CancellationStride = 1024;

    public static RichTextDocument Build(
        Func<int, List<string>?> readRecord,
        int recordCount,
        int columns,
        CsvReadOptions options,
        List<DocumentDiagnostic> diagnostics,
        CancellationToken cancellationToken,
        bool splitFieldLines)
    {
        DocumentLimits limits = options.Limits;
        var paragraphs = new List<RichTextParagraph>();
        var rows = new List<TableRow>();
        int paddedRows = 0;
        bool runTruncated = false;

        for (int r = 0; r < recordCount; r++)
        {
            if (r % CancellationStride == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int extraParagraphs = limits.MaxParagraphCount - paragraphs.Count - columns;
            if (extraParagraphs < 0 || readRecord(extraParagraphs) is not List<string> record)
            {
                diagnostics.Add(DocumentDiagnostic.Warning(
                    CsvDiagnosticCodes.LimitParagraphs,
                    string.Create(CultureInfo.InvariantCulture,
                        $"The records exceeded MaxParagraphCount; {recordCount - r} of {recordCount} were dropped.")));
                break;
            }

            var cells = new List<TableCell>(columns);
            for (int c = 0; c < columns; c++)
            {
                if (c % CancellationStride == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                int start = paragraphs.Count;
                if (c < record.Count)
                {
                    if (splitFieldLines)
                    {
                        foreach (string line in Lines(record[c], cancellationToken))
                            AddBoundedParagraph(paragraphs, line, limits.MaxRunLength, ref runTruncated);
                    }
                    else
                    {
                        AddBoundedParagraph(paragraphs, record[c], limits.MaxRunLength, ref runTruncated);
                    }
                }
                else
                {
                    paragraphs.Add(RichTextParagraph.Empty);
                }

                cells.Add(new TableCell(start, paragraphs.Count - start, c));
            }

            if (record.Count < columns)
                paddedRows++;

            rows.Add(new TableRow(cells, isHeader: options.HasHeaderRow && r == 0));
        }

        if (runTruncated)
        {
            diagnostics.Add(DocumentDiagnostic.Warning(
                CsvDiagnosticCodes.LimitRun,
                "A field held a line longer than MaxRunLength; it was truncated."));
        }

        if (paddedRows > 0)
        {
            diagnostics.Add(DocumentDiagnostic.Info(
                CsvDiagnosticCodes.RowRagged,
                string.Create(CultureInfo.InvariantCulture,
                    $"{paddedRows} record(s) had fewer fields than the widest; they were padded with empty cells to {columns} columns.")));
        }

        if (rows.Count == 0)
            return RichTextDocument.Empty;

        return RichTextDocument.FromParagraphs(paragraphs)
            .WithTables([new DocumentTable(0, paragraphs.Count, rows)]);
    }

    private static void AddBoundedParagraph(
        List<RichTextParagraph> paragraphs,
        string line,
        int maxRunLength,
        ref bool runTruncated)
    {
        if (line.Length > maxRunLength)
        {
            int limit = maxRunLength;
            if (limit > 0 && char.IsHighSurrogate(line[limit - 1]))
                limit--;
            line = line[..limit];
            runTruncated = true;
        }

        paragraphs.Add(RichTextParagraph.Plain(line));
    }

    private static IEnumerable<string> Lines(string field, CancellationToken cancellationToken)
    {
        int start = 0;
        long nextCancellationCheck = CancellationStride;
        for (int i = 0; i < field.Length; i++)
        {
            if (i >= nextCancellationCheck)
            {
                cancellationToken.ThrowIfCancellationRequested();
                nextCancellationCheck = (long)i + CancellationStride;
            }

            char c = field[i];
            if (c is not ('\r' or '\n'))
                continue;

            yield return field[start..i];
            if (c == '\r' && i + 1 < field.Length && field[i + 1] == '\n')
                i++;
            start = i + 1;
        }

        yield return field[start..];
    }
}

internal sealed class DelimitedTableWriter
{
    private const char SoftBreak = (char)0x2028;
    private const char ObjectReplacement = (char)0xFFFC;
    internal const int MaxColumns = 16384;

    private readonly RichTextDocument _document;
    private readonly CsvWriteOptions _options;
    private readonly CancellationToken _cancellationToken;
    private readonly bool _isTsv;
    private readonly string _formatLabel;
    private readonly StringBuilder _output = new();
    private readonly List<DocumentDiagnostic> _diagnostics = [];
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private int _escapedFormulas;

    private DelimitedTableWriter(
        RichTextDocument document,
        CsvWriteOptions options,
        CancellationToken cancellationToken,
        bool isTsv)
    {
        _document = document;
        _options = options;
        _cancellationToken = cancellationToken;
        _isTsv = isTsv;
        _formatLabel = isTsv ? "TSV" : "CSV";
    }

    public static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        CsvWriteOptions options,
        bool isTsv,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);

        bool revised = RevisionDisplay.HasRevisions(document);
        if (revised)
            document = RevisionDisplay.WithoutDeletions(document);

        var writer = new DelimitedTableWriter(document, options, cancellationToken, isTsv);
        if (revised)
        {
            writer._diagnostics.Add(DocumentDiagnostic.Info(
                CsvDiagnosticCodes.RevisionAccepted,
                $"Tracked changes were written accepted: the deleted text was left out and the inserted text written as plain text; {writer._formatLabel} holds a cell's text only."));
        }

        byte[] bytes = writer.Build();

        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(bytes, 0, bytes.Length);
        return new DocumentWriteResult(bytes.Length, writer._diagnostics, DocumentWriteResult.StatusFrom(writer._diagnostics));
    }

    private byte[] Build()
    {
        WriteBody();
        ReportDocumentLevel();

        if (_escapedFormulas > 0)
        {
            _diagnostics.Add(DocumentDiagnostic.Info(
                CsvDiagnosticCodes.FormulaEscaped,
                string.Create(CultureInfo.InvariantCulture,
                    $"{_escapedFormulas} field(s) that a spreadsheet would run as a formula were written with a leading apostrophe.")));
        }

        DocumentMetadataReport.Describe(
            _options.Metadata,
            DocumentMetadataReport.StatedFields(_options.Metadata),
            _diagnostics);

        byte[] body = Encoding.UTF8.GetBytes(_output.ToString());
        if (!_options.ByteOrderMark)
            return body;

        byte[] marked = new byte[body.Length + 3];
        marked[0] = 0xEF;
        marked[1] = 0xBB;
        marked[2] = 0xBF;
        body.CopyTo(marked, 3);
        return marked;
    }

    private void WriteBody()
    {
        int index = 0;
        while (index < _document.ParagraphCount)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            if (_document.TableStartingAt(index) is DocumentTable table)
            {
                WriteTable(table);
                index = Math.Max(index + 1, table.ParagraphEnd);
                continue;
            }

            WriteLooseParagraph(index);
            index++;
        }
    }

    private void WriteLooseParagraph(int index)
    {
        string text = ParagraphText(_document.Paragraphs[index]);
        if (text.Length == 0)
            return;

        ReportOnce(
            CsvDiagnosticCodes.TextOutsideTable,
            "Paragraphs outside a table were written as records of one field each.");
        WriteRecord([text]);
    }

    private void WriteTable(DocumentTable table)
    {
        ReportTableLayout(table);
        if (HiddenCells.HoldText(_document, table))
            ReportOnce(CsvDiagnosticCodes.TableHidden, HiddenCells.ShownMessage);

        int columns = 1;
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
                columns = (int)Math.Clamp((long)cell.ColumnIndex + cell.ColumnSpan, columns, MaxColumns);
        }

        var written = new bool[table.ParagraphCount];
        string collisionJoin = _isTsv ? " " : "\n";

        foreach (TableRow row in table.Rows)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            var fields = new string?[columns];
            foreach (TableCell cell in row.Cells)
            {
                if (cell.IsRowSpanContinuation || cell.ColumnSpan > 1 || cell.RowSpan > 1)
                {
                    ReportOnce(
                        CsvDiagnosticCodes.TableSpan,
                        "A merged cell was written as its text in the first column it covers, " +
                        "with empty fields for the rest.");
                }

                if (cell.IsRowSpanContinuation)
                    continue;

                if (cell.Tables.Count > 0)
                {
                    ReportOnce(
                        CsvDiagnosticCodes.TableNested,
                        "A table inside a cell was written as that cell's text, one line per paragraph.");
                }

                string text = CellText(cell, table, written);
                int column = Math.Min(cell.ColumnIndex, columns - 1);
                fields[column] = fields[column] is null ? text : fields[column] + collisionJoin + text;
            }

            WriteRecord(fields);
        }

        for (int i = 0; i < written.Length && table.ParagraphIndex + i < _document.ParagraphCount; i++)
        {
            if (!written[i])
                WriteLooseParagraph(table.ParagraphIndex + i);
        }
    }

    private string CellText(TableCell cell, DocumentTable table, bool[] written)
    {
        var builder = new StringBuilder();
        int end = Math.Min(cell.ParagraphEnd, _document.ParagraphCount);
        for (int index = cell.ParagraphIndex; index < end; index++)
        {
            int offset = index - table.ParagraphIndex;
            if (offset >= 0 && offset < written.Length)
                written[offset] = true;

            string text = ParagraphText(_document.Paragraphs[index]);
            if (_isTsv)
            {
                if (text.Length == 0)
                    continue;
                if (builder.Length > 0)
                    builder.Append(' ');
                builder.Append(text);
            }
            else
            {
                if (index > cell.ParagraphIndex)
                    builder.Append('\n');
                builder.Append(text);
            }
        }

        return builder.ToString();
    }

    private string ParagraphText(RichTextParagraph paragraph)
    {
        if (paragraph.Style != ParagraphStyle.Default)
        {
            ReportOnce(
                CsvDiagnosticCodes.ParagraphStyle,
                "Paragraph formatting (alignment, spacing, lists, indentation, page breaks) was not written.");
        }

        var builder = new StringBuilder(paragraph.Length);
        int offset = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            int length = Math.Min(run.Length, paragraph.Length - offset);
            if (run.Style.IsNote)
            {
                ReportOnce(CsvDiagnosticCodes.NoteOmitted, $"A footnote or endnote was left out with its citation; {_formatLabel} holds a cell's text only.");
                AppendSanitized(builder, paragraph.Text, offset, length, ObjectReplacement);
            }
            else if (run.Style.IsImage)
            {
                ReportOnce(CsvDiagnosticCodes.ImageOmitted, $"A picture was left out; {_formatLabel} holds text only.");
                AppendSanitized(builder, paragraph.Text, offset, length, ObjectReplacement);
            }
            else
            {
                if (run.Style != InlineStyle.Default)
                {
                    ReportOnce(
                        CsvDiagnosticCodes.InlineStyle,
                        "Character formatting and link targets were not written; their text was.");
                }

                AppendSanitized(builder, paragraph.Text, offset, length, null);
            }

            offset += length;
        }

        return builder.ToString();
    }

    private void AppendSanitized(StringBuilder builder, string text, int start, int length, char? dropped)
    {
        for (int i = start; i < start + length; i++)
        {
            char c = text[i];
            if (c == dropped)
                continue;

            if (_isTsv)
            {
                if (c is '\t' or '\r' or '\n' or SoftBreak)
                    builder.Append(' ');
                else
                    builder.Append(c);
            }
            else
            {
                builder.Append(c == SoftBreak ? '\n' : c);
            }
        }
    }

    private void WriteRecord(IReadOnlyList<string?> fields)
    {
        char delimiter = _isTsv ? '\t' : _options.Delimiter;
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0)
                _output.Append(delimiter);

            AppendField(fields[i] ?? string.Empty);
        }

        _output.Append("\r\n");
    }

    private void AppendField(string field)
    {
        if (_options.EscapeFormulas && field.Length > 0 && field[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            field = "'" + field;
            _escapedFormulas++;
        }

        if (_isTsv || !NeedsQuotes(field))
        {
            _output.Append(field);
            return;
        }

        _output.Append('"');
        _output.Append(field.Replace("\"", "\"\"", StringComparison.Ordinal));
        _output.Append('"');
    }

    private bool NeedsQuotes(string field)
    {
        foreach (char c in field)
        {
            if (c == _options.Delimiter || c is '"' or '\r' or '\n')
                return true;
        }

        return false;
    }

    private void ReportTableLayout(DocumentTable table)
    {
        bool layout = table.ColumnWidths.Count > 0 || table.CellPadding != DocumentTable.DefaultCellPadding;
        for (int r = 0; r < table.Rows.Count; r++)
        {
            TableRow row = table.Rows[r];
            layout |= (row.IsHeader && r > 0) || row.MinHeight > 0;
            foreach (TableCell cell in row.Cells)
                layout |= cell.Borders.IsVisible || !cell.Shading.IsEmpty;
        }

        if (layout)
        {
            ReportOnce(
                CsvDiagnosticCodes.TableLayout,
                "Column widths, borders, shading, cell padding, row heights and header rows below the first were not written.");
        }
    }

    private void ReportDocumentLevel()
    {
        if (!_document.RunningContent.IsEmpty)
            ReportOnce(CsvDiagnosticCodes.RunningContent, $"Headers and footers were left out; {_formatLabel} has no page.");

        if (_document.Shapes.Count > 0)
            ReportOnce(CsvDiagnosticCodes.ShapeOmitted, $"Floating shapes were left out; {_formatLabel} holds text only.");
    }

    private void ReportOnce(string code, string message)
    {
        if (_reported.Add(code))
            _diagnostics.Add(DocumentDiagnostic.Warning(code, message));
    }
}
