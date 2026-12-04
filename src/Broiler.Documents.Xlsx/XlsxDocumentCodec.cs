using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Xlsx;

/// <summary>
/// Document codec for Open XML SpreadsheetML (.xlsx) spreadsheet workbooks.
/// </summary>
public sealed class XlsxDocumentCodec : DocumentCodec
{
    /// <summary>The canonical Open XML SpreadsheetML package MIME type.</summary>
    public const string PackageContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Initializes a new instance of <see cref="XlsxDocumentCodec"/>.</summary>
    public XlsxDocumentCodec() : base(new DocumentFormatDescriptor("XLSX", [PackageContentType], [".xlsx", ".xlsm", ".xltx"]))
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
        bool hasXlsxHint = Descriptor.MatchesExtension(BoundedStreamReader.GetExtension(hints.FileName)) || Descriptor.MatchesMimeType(hints.MimeType);

        if (ZipPrefixScanner.HasLocalHeader(span))
        {
            ZipPartPrefixInfo info = ZipPrefixScanner.InspectForPart(span, "xl/workbook.xml");
            if (info.HasTargetPart)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    PackageContentType,
                    info.BytesConsumed,
                    "Matched an XLSX xl/workbook.xml package part.");
            }

            if (hasXlsxHint)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    PackageContentType,
                    4,
                    "Matched ZIP package signature with XLSX filename/MIME hint.");
            }

            return DocumentProbeResult.NoMatch("ZIP package signature was present, but no XLSX hint or SpreadsheetML part was found.");
        }

        if (hasXlsxHint)
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Low,
                Descriptor.Name,
                PackageContentType,
                diagnostic: "Matched by filename/MIME hint; no ZIP package signature was present.");
        }

        return DocumentProbeResult.NoMatch();
    }

    /// <inheritdoc/>
    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        DocumentReadOptions effective = options ?? DocumentReadOptions.Default;
        if (effective.GetType() != typeof(DocumentReadOptions))
        {
            DocumentReadResult invalid = DocumentReadResult.InvalidOptions(Name, typeof(DocumentReadOptions), effective.GetType());
            return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), invalid.Diagnostics, DocumentResultStatus.Rejected);
        }

        return XlsxReader.Read(source, effective);
    }

    /// <inheritdoc/>
    public override DocumentReadResult Read(DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CancellationToken.IsCancellationRequested)
        {
            return new XlsxReadResult(
                RichTextDocument.Empty,
                new SpreadsheetWorkbook([]),
                [DocumentDiagnostic.Error(DocumentDiagnosticCodes.Cancelled, "The read was cancelled before it began.")],
                DocumentResultStatus.Rejected);
        }

        if (request.Options.GetType() != typeof(DocumentReadOptions))
        {
            DocumentReadResult invalid = DocumentReadResult.InvalidOptions(Name, typeof(DocumentReadOptions), request.Options.GetType());
            return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), invalid.Diagnostics, DocumentResultStatus.Rejected);
        }

        try
        {
            using Stream source = request.Input.OpenStream();
            return XlsxReader.Read(source, request.Options, request.CancellationToken);
        }
        catch (DocumentException e)
        {
            return new XlsxReadResult(
                RichTextDocument.Empty,
                new SpreadsheetWorkbook([]),
                [DocumentDiagnostic.Error(DocumentDiagnosticCodes.InputTooLarge, e.Message)],
                DocumentResultStatus.Rejected);
        }
        catch (OperationCanceledException)
        {
            return new XlsxReadResult(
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
        return XlsxWriter.Write(request);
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
            return XlsxWriter.Write(request);
        }
        catch (OperationCanceledException)
        {
            return DocumentWriteResult.Rejected(
                DocumentDiagnosticCodes.Cancelled,
                "The write was cancelled before any byte reached the destination.");
        }
    }
}
