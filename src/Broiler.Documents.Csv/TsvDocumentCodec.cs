using System;
using System.IO;
using System.Text;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// The TSV codec: tab-separated values, read into a table in the rich-text
/// model and written back out from one (ADR 0016).
/// </summary>
/// <remarks>
/// Per the IANA <c>text/tab-separated-values</c> registration, fields are
/// separated by tabs, records by line breaks, and quotes are treated as plain text
/// rather than quoting or escaping syntax.
/// </remarks>
public sealed class TsvDocumentCodec : DocumentCodec
{
    private const string TextTsv = "text/tab-separated-values";

    public TsvDocumentCodec() : base(new DocumentFormatDescriptor("TSV", [TextTsv], [".tsv", ".tab"])) { }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override DocumentProbeResult Probe(DocumentProbeRequest request) =>
        DelimitedCodecHelper.Probe(
            request,
            Descriptor,
            TextTsv,
            "TSV",
            CsvSniffer.LooksTabularTsv,
            "Named as TSV, and the content reads as a tab-separated grid.",
            "Named as TSV; TSV has no content signature, and this prefix does not read as a tab-separated grid.");

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= CsvReadOptions.Default;
        if (!TryValidateOptions(options, Name, out CsvReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        return ReadCore(source, CsvReadOptions.From(options), CancellationToken.None);
    }

    public override DocumentReadResult Read(DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryValidateOptions(request.Options, Name, out CsvReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        return DelimitedCodecHelper.ReadRequest(request, Name, null, forcedDelimiter: '\t', ReadCore);
    }

    public override DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        options ??= CsvWriteOptions.Default;
        if (!TryValidateOptions(options, Name, out CsvWriteOptions? _, out DocumentWriteResult? rejection))
            return rejection!;

        return TsvWriter.Write(document, destination, CsvWriteOptions.From(options));
    }

    public override DocumentWriteResult Write(DocumentWriteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryValidateOptions(request.Options, Name, out CsvWriteOptions? _, out DocumentWriteResult? rejection))
            return rejection!;

        return DelimitedCodecHelper.WriteRequest(request, TsvWriter.Write);
    }

    private static TsvReadResult ReadCore(
        Stream source,
        CsvReadOptions options,
        CancellationToken cancellationToken,
        Encoding? explicitEncoding = null)
    {
        (byte[] bytes, bool truncated) = DelimitedCodecHelper.ReadAllBytes(source, options.Limits.MaxDocumentBytes, cancellationToken);
        return TsvReader.Read(bytes, truncated, options, cancellationToken, explicitEncoding);
    }
}
