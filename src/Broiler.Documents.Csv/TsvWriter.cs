using System.IO;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// Writes the model as TSV (tab-separated values) per IANA text/tab-separated-values registration:
/// fields are separated by tabs, records by CRLF, and no quotes are added or escaped.
/// </summary>
internal static class TsvWriter
{
    internal const int MaxColumns = DelimitedTableWriter.MaxColumns;

    public static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        CsvWriteOptions options,
        CancellationToken cancellationToken = default) =>
        DelimitedTableWriter.Write(document, destination, options, isTsv: true, cancellationToken);
}
