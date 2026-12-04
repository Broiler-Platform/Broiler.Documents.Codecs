using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// Reads TSV (tab-separated values) per IANA text/tab-separated-values registration:
/// fields are separated by tabs, records by line breaks, and quotes are plain text.
/// </summary>
internal static class TsvReader
{
    public static TsvReadResult Read(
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

        int recordCount = 0;
        int columns = 0;
        int position = 0;
        long nextCancellationCheck = 0;

        while (position < text.Length)
        {
            int fields = ReadLine(text, ref position, ref nextCancellationCheck, cancellationToken, fields: null);
            recordCount++;
            columns = Math.Max(columns, fields);
        }

        position = 0;
        nextCancellationCheck = 0;
        RichTextDocument document = DelimitedTableBuilder.Build(
            _ =>
            {
                var fields = new List<string>();
                ReadLine(text, ref position, ref nextCancellationCheck, cancellationToken, fields);
                return fields;
            },
            recordCount,
            columns,
            options,
            diagnostics,
            cancellationToken,
            splitFieldLines: false);
        return new TsvReadResult(document, encoding, diagnostics, DocumentReadResult.StatusFrom(diagnostics));
    }

    private static int ReadLine(string text, ref int position, ref long nextCancellationCheck,
        CancellationToken cancellationToken, List<string>? fields)
    {
        int fieldCount = 1;
        int fieldStart = position;

        while (position < text.Length)
        {
            if (position >= nextCancellationCheck)
            {
                cancellationToken.ThrowIfCancellationRequested();
                nextCancellationCheck = (long)position + DelimitedTableBuilder.CancellationStride;
            }

            char c = text[position];
            if (c == '\t')
            {
                fields?.Add(text[fieldStart..position]);
                fieldCount++;
                position++;
                fieldStart = position;
            }
            else if (c is '\r' or '\n')
            {
                fields?.Add(text[fieldStart..position]);
                if (c == '\r' && position + 1 < text.Length && text[position + 1] == '\n')
                    position += 2;
                else
                    position++;
                return fieldCount;
            }
            else
            {
                position++;
            }
        }

        fields?.Add(text[fieldStart..position]);
        return fieldCount;
    }
}
