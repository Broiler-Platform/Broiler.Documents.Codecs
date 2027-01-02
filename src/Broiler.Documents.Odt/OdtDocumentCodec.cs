using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Odt;

/// <summary>
/// ODT codec for OASIS OpenDocument text packages (ODF 1.0 through 1.3,
/// ISO/IEC 26300). It handles the text, paragraph, list, table, hyperlink,
/// style, and picture subset represented by <see cref="RichTextDocument"/>.
/// It also reads the flat single-file form (<c>.fodt</c>), which holds the same
/// content in one XML file; it writes packages only.
/// </summary>
public sealed class OdtDocumentCodec : DocumentCodec
{
    public OdtDocumentCodec() : base(new DocumentFormatDescriptor("ODT", [OdtNamespaces.PackageMediaType], [".odt"])) { }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    /// <summary>
    /// Judges a byte prefix. ODF makes this unusually cheap: the first entry of
    /// the package is a stored, uncompressed <c>mimetype</c> holding the media
    /// type in plain text, which is exactly what part 2 section 3.3 put it there
    /// for. A label that was compressed or moved when the package was repacked is
    /// read as well, and without one the manifest states the type. The filename
    /// and MIME hints only matter for a package whose prefix holds neither.
    /// </summary>
    public override DocumentProbeResult Probe(DocumentProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ReadOnlySpan<byte> span = request.Prefix.Span;
        DocumentSourceHints hints = request.Hints;
        string? extension = Path.GetExtension(hints.FileName);
        bool hasOdtHint = Descriptor.MatchesExtension(extension) ||
            OdtFlatDocument.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase) ||
            Descriptor.MatchesMimeType(hints.MimeType);

        if (!ZipPrefixScanner.HasLocalHeader(span))
        {
            DocumentProbeResult? flat = ProbeFlat(span, hasOdtHint);
            if (flat is not null)
                return flat;

            if (hasOdtHint)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.Low,
                    Descriptor.Name,
                    OdtNamespaces.PackageMediaType,
                    diagnostic: "Matched by filename/MIME hint; no ZIP package signature was present.");
            }

            return DocumentProbeResult.NoMatch();
        }

        OdfZipPrefixInfo info = OdfZipPrefixScanner.Inspect(span);

        if ((info.MediaType ?? info.ManifestMediaType) is { } mediaType)
        {
            if (mediaType.Equals(OdtNamespaces.PackageMediaType, StringComparison.Ordinal))
            {
                return DocumentProbeResult.Match(
                    info.MediaType is null ? DocumentProbeConfidence.High : DocumentProbeConfidence.Certain,
                    Descriptor.Name,
                    OdtNamespaces.PackageMediaType,
                    info.BytesConsumed,
                    info.MediaType is null
                        ? "Matched the OpenDocument text media type in the package manifest."
                        : "Matched the OpenDocument text mimetype entry.");
            }

            if (mediaType.Equals(OdtNamespaces.TemplateMediaType, StringComparison.Ordinal))
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    OdtNamespaces.TemplateMediaType,
                    info.BytesConsumed,
                    "Matched an OpenDocument text template, which holds the same body a document does.");
            }

            return DocumentProbeResult.NoMatch(
                "The package declared a non-text OpenDocument media type.");
        }

        if (info.HasContentPart && info.HasManifest)
        {
            // Every OpenDocument type has this layout, so only the hint tells them apart.
            return DocumentProbeResult.Match(
                hasOdtHint ? DocumentProbeConfidence.High : DocumentProbeConfidence.Medium,
                Descriptor.Name,
                OdtNamespaces.PackageMediaType,
                info.BytesConsumed,
                "Matched an OpenDocument package layout that did not state its media type within the prefix.");
        }

        if (hasOdtHint)
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                OdtNamespaces.PackageMediaType,
                4,
                "Matched ZIP package signature with ODT filename/MIME hint.");
        }

        return DocumentProbeResult.NoMatch(
            "ZIP package signature was present, but no ODT hint or OpenDocument package evidence was found.");
    }

    private DocumentProbeResult? ProbeFlat(ReadOnlySpan<byte> span, bool hasOdtHint)
    {
        OdfFlatPrefixInfo info = OdtFlatDocument.InspectPrefix(span);
        if (!info.IsDocumentRoot)
            return null;

        if (info.MediaType is null)
        {
            return DocumentProbeResult.Match(
                hasOdtHint ? DocumentProbeConfidence.High : DocumentProbeConfidence.Medium,
                Descriptor.Name,
                OdtNamespaces.PackageMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument root that did not state its media type within the prefix.");
        }

        if (info.MediaType.Equals(OdtNamespaces.PackageMediaType, StringComparison.Ordinal))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Certain,
                Descriptor.Name,
                OdtNamespaces.PackageMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument text document.");
        }

        if (info.MediaType.Equals(OdtNamespaces.TemplateMediaType, StringComparison.Ordinal))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                OdtNamespaces.TemplateMediaType,
                info.BytesConsumed,
                "Matched a flat OpenDocument text template, which holds the same body a document does.");
        }

        return DocumentProbeResult.NoMatch(
            "The flat OpenDocument file declared a non-text media type.");
    }

    public override DocumentReadResult Read(DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CancellationToken.IsCancellationRequested)
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.Cancelled, "The read was cancelled before it began.");

        try
        {
            using Stream source = request.Input.OpenStream();
            return ReadCore(source, request.Options, request.CancellationToken);
        }
        catch (DocumentException e)
        {
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.InputTooLarge, e.Message);
        }
        catch (OperationCanceledException)
        {
            return DocumentReadResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The read was cancelled before it produced a usable document.");
        }
    }

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ReadCore(source, options, default);
    }

    private DocumentReadResult ReadCore(
        Stream source,
        DocumentReadOptions? options,
        System.Threading.CancellationToken cancellationToken)
    {
        DocumentReadOptions effective = options ?? DocumentReadOptions.Default;
        if (!TryValidateOptions(effective, Name, out OdtReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        BoundedReadBuffer input = BoundedStreamReader.Read(source, effective.Limits.MaxDocumentBytes, cancellationToken);
        if (input.Truncated)
        {
            return new DocumentReadResult(
                RichTextDocument.Empty,
                [
                    DocumentDiagnostic.Error(
                        "odt.limit.bytes",
                        "ODT input exceeded MaxDocumentBytes and was not parsed."),
                ],
                DocumentResultStatus.Rejected);
        }

        return OdtReader.Read(input.Bytes, effective, cancellationToken);
    }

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

        DocumentWriteOptions effective = request.Options ?? DocumentWriteOptions.Default;
        if (effective.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), effective.GetType());

        try
        {
            return OdtWriter.Write(request.Document, request.Destination, effective, request.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The write was cancelled before any byte reached the destination.");
        }
    }

    public override DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        DocumentWriteOptions effective = options ?? DocumentWriteOptions.Default;
        if (effective.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), effective.GetType());

        return OdtWriter.Write(document, destination, effective, default);
    }

    public static byte[] WriteToArray(RichTextDocument document, DocumentWriteOptions? options = null) =>
        OdtWriter.WriteToArray(document, options);
}
