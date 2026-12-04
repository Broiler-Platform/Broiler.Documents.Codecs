using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.Csv;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Composition;

/// <summary>
/// Applies this command's CSV settings only to CSV. Catalog probing and other
/// codecs still receive shared options; request limits and cancellation survive.
/// Explicit typed options take precedence, including the roundtrip reread dialect.
/// </summary>
internal sealed class ConfiguredCsvCodec(CsvReadOptions read, CsvWriteOptions write)
    : DelegatingDocumentCodec(new CsvDocumentCodec())
{
    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null) =>
        Inner.Read(source, ReadOptions(options));

    public override DocumentReadResult Read(DocumentReadRequest request) =>
        Inner.Read(new DocumentReadRequest(request.Input, ReadOptions(request.Options), request.CancellationToken, request.Hints));

    public override ValueTask<DocumentReadResult> ReadAsync(DocumentReadRequest request) =>
        Inner.ReadAsync(new DocumentReadRequest(request.Input, ReadOptions(request.Options), request.CancellationToken, request.Hints));

    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null) =>
        Inner.Write(document, destination, WriteOptions(options));

    public override DocumentWriteResult Write(DocumentWriteRequest request) =>
        Inner.Write(new DocumentWriteRequest(request.Document, request.Destination,
            WriteOptions(request.Options), request.CancellationToken, request.RequireAtomic, request.IsStaged));

    public override ValueTask<DocumentWriteResult> WriteAsync(DocumentWriteRequest request) =>
        Inner.WriteAsync(new DocumentWriteRequest(request.Document, request.Destination,
            WriteOptions(request.Options), request.CancellationToken, request.RequireAtomic, request.IsStaged));

    private DocumentReadOptions ReadOptions(DocumentReadOptions? options) =>
        options is null || options.GetType() == typeof(DocumentReadOptions)
            ? new CsvReadOptions(options?.Limits, read.Delimiter, read.HasHeaderRow)
            : options;

    private DocumentWriteOptions WriteOptions(DocumentWriteOptions? options) =>
        options is null || options.GetType() == typeof(DocumentWriteOptions)
            ? new CsvWriteOptions(write.Delimiter, write.ByteOrderMark, write.EscapeFormulas, options?.Metadata)
            : options;
}
