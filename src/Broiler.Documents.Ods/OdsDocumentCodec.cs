using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Ods;

/// <summary>
/// Document codec for OASIS OpenDocument Spreadsheet (.ods) packages.
/// </summary>
public sealed class OdsDocumentCodec : DocumentCodec
{
    private const string FlatExtension = ".fods";

    /// <summary>The canonical OpenDocument Spreadsheet MIME type.</summary>
    public const string PackageMediaType = "application/vnd.oasis.opendocument.spreadsheet";

    /// <summary>Initializes a new instance of <see cref="OdsDocumentCodec"/>.</summary>
    public OdsDocumentCodec() : base(new DocumentFormatDescriptor("ODS", [PackageMediaType], [".ods", ".ots"]))
    {
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override DocumentProbeResult Probe(DocumentProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ReadOnlySpan<byte> span = request.Prefix.Span;
        DocumentSourceHints hints = request.Hints;
        string? extension = BoundedStreamReader.GetExtension(hints.FileName);
        bool hasOdsHint = Descriptor.MatchesExtension(extension) ||
            FlatExtension.Equals(extension, StringComparison.OrdinalIgnoreCase) ||
            Descriptor.MatchesMimeType(hints.MimeType);

        if (!ZipPrefixScanner.HasLocalHeader(span))
        {
            DocumentProbeResult? flat = ProbeFlat(span, hasOdsHint);
            if (flat is not null)
                return flat;

            if (hasOdsHint)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.Low,
                    Descriptor.Name,
                    PackageMediaType,
                    diagnostic: "Matched by filename/MIME hint; no ZIP package signature was present.");
            }

            return DocumentProbeResult.NoMatch();
        }

        OdfZipPrefixInfo info = ZipPrefixScanner.InspectOdf(span);
        if (info.MediaType is not null)
        {
            if (info.MediaType.Equals(PackageMediaType, StringComparison.Ordinal))
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.Certain,
                    Descriptor.Name,
                    PackageMediaType,
                    info.BytesConsumed,
                    "Matched the standard uncompressed ODF mimetype entry.");
            }

            if (info.MediaType.Equals(OdsNamespaces.TemplateMediaType, StringComparison.Ordinal))
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    OdsNamespaces.TemplateMediaType,
                    info.BytesConsumed,
                    "Matched an OpenDocument spreadsheet template mimetype entry.");
            }

            return DocumentProbeResult.NoMatch($"ZIP package mimetype was '{info.MediaType}', not ODS.");
        }

        if (info.HasContentPart && info.HasManifest)
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                PackageMediaType,
                info.BytesConsumed,
                "Matched an OpenDocument package layout with no mimetype entry.");
        }

        if (hasOdsHint)
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                PackageMediaType,
                4,
                "Matched ZIP package signature with ODS filename/MIME hint.");
        }

        return DocumentProbeResult.NoMatch("ZIP signature was present, but no ODS hint or mimetype entry was found.");
    }

    private DocumentProbeResult? ProbeFlat(ReadOnlySpan<byte> span, bool hasOdsHint)
    {
        OdfFlatPrefixInfo info = OdfFlatDocument.InspectPrefix(span);
        if (!info.IsDocumentRoot)
            return null;

        if (info.MediaType is null)
        {
            if (!hasOdsHint)
                return null;

            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                PackageMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument root with ODS hint.");
        }

        if (info.MediaType.Equals(PackageMediaType, StringComparison.Ordinal))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Certain,
                Descriptor.Name,
                PackageMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument spreadsheet document.");
        }

        if (info.MediaType.Equals(OdsNamespaces.TemplateMediaType, StringComparison.Ordinal))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                OdsNamespaces.TemplateMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument spreadsheet template.");
        }

        return DocumentProbeResult.NoMatch($"Flat OpenDocument media type was '{info.MediaType}', not ODS.");
    }

    /// <inheritdoc/>
    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        DocumentReadOptions effective = options ?? DocumentReadOptions.Default;
        if (effective.GetType() != typeof(DocumentReadOptions))
        {
            DocumentReadResult invalid = DocumentReadResult.InvalidOptions(Name, typeof(DocumentReadOptions), effective.GetType());
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), invalid.Diagnostics, DocumentResultStatus.Rejected);
        }

        return OdsReader.Read(source, effective);
    }

    /// <inheritdoc/>
    public override DocumentReadResult Read(DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CancellationToken.IsCancellationRequested)
        {
            return new OdsReadResult(
                RichTextDocument.Empty,
                new SpreadsheetWorkbook([]),
                [DocumentDiagnostic.Error(DocumentDiagnosticCodes.Cancelled, "The read was cancelled before it began.")],
                DocumentResultStatus.Rejected);
        }

        if (request.Options.GetType() != typeof(DocumentReadOptions))
        {
            DocumentReadResult invalid = DocumentReadResult.InvalidOptions(Name, typeof(DocumentReadOptions), request.Options.GetType());
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), invalid.Diagnostics, DocumentResultStatus.Rejected);
        }

        try
        {
            using Stream source = request.Input.OpenStream();
            return OdsReader.Read(source, request.Options, request.CancellationToken);
        }
        catch (DocumentException e)
        {
            return new OdsReadResult(
                RichTextDocument.Empty,
                new SpreadsheetWorkbook([]),
                [DocumentDiagnostic.Error(DocumentDiagnosticCodes.InputTooLarge, e.Message)],
                DocumentResultStatus.Rejected);
        }
        catch (OperationCanceledException)
        {
            return new OdsReadResult(
                RichTextDocument.Empty,
                new SpreadsheetWorkbook([]),
                [DocumentDiagnostic.Error(DocumentDiagnosticCodes.Cancelled, "The read was cancelled before it produced a usable document.")],
                DocumentResultStatus.Rejected);
        }
    }

    /// <inheritdoc/>
    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);
        DocumentWriteOptions effective = options ?? DocumentWriteOptions.Default;
        if (effective.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), effective.GetType());

        var request = new DocumentWriteRequest(document, destination, effective);
        return OdsWriter.Write(request);
    }

    /// <inheritdoc/>
    public override DocumentWriteResult Write(DocumentWriteRequest request)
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

        if (request.Options.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), request.Options.GetType());

        try
        {
            return OdsWriter.Write(request);
        }
        catch (OperationCanceledException)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The write was cancelled before any byte reached the destination.");
        }
    }
}
