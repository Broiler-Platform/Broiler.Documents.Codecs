using System;
using System.IO;
using System.Text;
using System.Threading;
using Broiler.Documents.Model;

namespace Broiler.Documents.Csv;

/// <summary>
/// The CSV codec: comma-separated values, read into a table in the rich-text
/// model and written back out from one (ADR 0016).
/// </summary>
/// <remarks>
/// <para>
/// CSV has no signature. Any text with a comma in it is a CSV file of some
/// shape, so content alone would claim every plain-text document - including
/// prose another codec should have had. The probe therefore matches only when
/// the caller's file name or media type says CSV, and uses the content to say
/// how sure it is: a prefix that reads as a grid is a high-confidence match, one
/// that does not is a medium one, and one with NUL bytes in it is not text and
/// not a match. A caller with no hint names the format instead.
/// </para>
/// <para>
/// The confidence for a hinted grid is high on purpose. A spreadsheet's first
/// column often starts with something Markdown reads as a block marker - a
/// numbered "1. Quarter" row - and a file the caller named <c>.csv</c> should not
/// lose to that.
/// </para>
/// </remarks>
public sealed class CsvDocumentCodec : DocumentCodec
{
    private const string TextCsv = "text/csv";

    public CsvDocumentCodec() : base(new DocumentFormatDescriptor("CSV", [TextCsv], [".csv"])) { }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override DocumentProbeResult Probe(DocumentProbeRequest request) =>
        DelimitedCodecHelper.Probe(
            request,
            Descriptor,
            TextCsv,
            "CSV",
            CsvSniffer.LooksTabular,
            "Named as CSV, and the content reads as a grid.",
            "Named as CSV; CSV has no content signature, and this prefix does not read as a grid.");

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= CsvReadOptions.Default;
        if (!TryValidateOptions(options, Name, out CsvReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        return ReadCore(source, CsvReadOptions.From(options), CancellationToken.None);
    }

    /// <summary>
    /// Reads through the request contract, taking hints and cancellation from the request.
    /// </summary>
    public override DocumentReadResult Read(DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryValidateOptions(request.Options, Name, out CsvReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        return DelimitedCodecHelper.ReadRequest(request, Name, null, forcedDelimiter: null, ReadCore);
    }

    /// <summary>Reads a CSV file returning a format-specific <see cref="CsvReadResult"/>.</summary>
    public CsvReadResult ReadCsv(
        Stream source,
        CsvReadOptions? options = null,
        CancellationToken cancellationToken = default,
        Encoding? explicitEncoding = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= CsvReadOptions.Default;
        if (!TryValidateOptions(options, Name, out CsvReadOptions? _, out DocumentReadResult? rejection))
            return (rejection as CsvReadResult) ?? new CsvReadResult(RichTextDocument.Empty, ',', null, rejection?.Diagnostics, DocumentResultStatus.Rejected);

        return ReadCore(source, CsvReadOptions.From(options), cancellationToken, explicitEncoding);
    }

    public override DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        options ??= CsvWriteOptions.Default;
        if (!TryValidateOptions(options, Name, out CsvWriteOptions? _, out DocumentWriteResult? rejection))
            return rejection!;

        return CsvWriter.Write(document, destination, CsvWriteOptions.From(options));
    }

    /// <summary>Writes through the request contract, taking cancellation from the request.</summary>
    public override DocumentWriteResult Write(DocumentWriteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryValidateOptions(request.Options, Name, out CsvWriteOptions? _, out DocumentWriteResult? rejection))
            return rejection!;

        return DelimitedCodecHelper.WriteRequest(request, CsvWriter.Write);
    }

    /// <summary>Writes <paramref name="document"/> to a new byte array.</summary>
    public static byte[] WriteToArray(RichTextDocument document, CsvWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        CsvWriter.Write(document, stream, options ?? CsvWriteOptions.Default);
        return stream.ToArray();
    }

    private static CsvReadResult ReadCore(
        Stream source,
        CsvReadOptions options,
        CancellationToken cancellationToken,
        Encoding? explicitEncoding = null)
    {
        (byte[] bytes, bool truncated) = DelimitedCodecHelper.ReadAllBytes(source, options.Limits.MaxDocumentBytes, cancellationToken);
        return CsvReader.Read(bytes, truncated, options, cancellationToken, explicitEncoding);
    }
}
