using System.IO;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// Writes the model as CSV: every table as its grid of records, and every other
/// paragraph as a record of one field.
/// </summary>
internal static class CsvWriter
{
    internal const int MaxColumns = DelimitedTableWriter.MaxColumns;

    public static DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        CsvWriteOptions options,
        CancellationToken cancellationToken = default) =>
        DelimitedTableWriter.Write(document, destination, options, isTsv: false, cancellationToken);
}
