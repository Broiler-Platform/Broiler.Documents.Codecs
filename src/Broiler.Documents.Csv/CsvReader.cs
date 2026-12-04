using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// Reads CSV into the model: one table, one row per record, one cell per field.
/// </summary>
internal static class CsvReader
{
    public static CsvReadResult Read(
        ReadOnlySpan<byte> bytes,
        bool truncated,
        CsvReadOptions options,
        CancellationToken cancellationToken,
        Encoding? explicitEncoding = null)
    {
        var diagnostics = new List<DocumentDiagnostic>();
        if (truncated)
        {
            diagnostics.Add(DocumentDiagnostic.Error(
                CsvDiagnosticCodes.LimitBytes,
                "The input exceeded MaxDocumentBytes; only the records before the limit were read."));
        }

        (string text, Encoding encoding) = CsvTextDecoder.Decode(bytes, truncated, diagnostics, explicitEncoding);

        char? sepDelimiter = null;
        if (CsvSepDirective.TryExtract(text, out char sep, out string remainingText))
        {
            sepDelimiter = sep;
            text = remainingText;
        }

        char delimiter = options.Delimiter ?? sepDelimiter ?? CsvSniffer.DetectDelimiter(text, cancellationToken);

        var scanner = new CsvParser(text, delimiter, cancellationToken);
        int recordCount = 0;
        int columns = 0;
        // The entire input determines the width and quote diagnostics, even if only a prefix fits.
        while (scanner.TryCountRecord(out int fields, out _))
        {
            recordCount++;
            columns = Math.Max(columns, fields);
        }

        if (scanner.SawUnterminatedQuote)
        {
            diagnostics.Add(DocumentDiagnostic.Warning(
                CsvDiagnosticCodes.QuoteUnterminated,
                "A quoted field was still open at the end of the input, so it ran to the end; " +
                "the records after its opening quote may have been read into it."));
        }

        if (scanner.SawStrayQuote)
        {
            diagnostics.Add(DocumentDiagnostic.Info(
                CsvDiagnosticCodes.QuoteStray,
                "A quote stood inside an unquoted field or after a closing quote; it was kept as text."));
        }

        var parser = new CsvParser(text, delimiter, cancellationToken);
        RichTextDocument document = DelimitedTableBuilder.Build(
            parser.ReadRecord,
            recordCount,
            columns,
            options,
            diagnostics,
            cancellationToken,
            splitFieldLines: true);
        return new CsvReadResult(document, delimiter, encoding, diagnostics, DocumentReadResult.StatusFrom(diagnostics));
    }
}
