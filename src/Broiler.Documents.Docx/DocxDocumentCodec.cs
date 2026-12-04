using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Docx;

/// <summary>
/// DOCX codec for Open XML WordprocessingML packages. The first implementation
/// handles the text, paragraph, list, hyperlink, and direct-formatting subset
/// represented by <see cref="RichTextDocument"/>.
/// </summary>
public sealed class DocxDocumentCodec : DocumentCodec
{
    public DocxDocumentCodec() : base(new DocumentFormatDescriptor("DOCX", [DocxNamespaces.PackageContentType], [".docx"])) { }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override DocumentProbeResult Probe(DocumentProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ReadOnlySpan<byte> span = request.Prefix.Span;
        DocumentSourceHints hints = request.Hints;
        bool hasDocxHint = Descriptor.MatchesExtension(BoundedStreamReader.GetExtension(hints.FileName)) || Descriptor.MatchesMimeType(hints.MimeType);

        if (ZipPrefixScanner.HasLocalHeader(span))
        {
            ZipPartPrefixInfo info = ZipPrefixScanner.InspectForPart(span, "word/document.xml");
            if (info.HasTargetPart)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    DocxNamespaces.PackageContentType,
                    info.BytesConsumed,
                    "Matched a DOCX word/document.xml package part.");
            }

            if (hasDocxHint)
            {
                return DocumentProbeResult.Match(
                    DocumentProbeConfidence.High,
                    Descriptor.Name,
                    DocxNamespaces.PackageContentType,
                    4,
                    "Matched ZIP package signature with DOCX filename/MIME hint.");
            }

            return DocumentProbeResult.NoMatch("ZIP package signature was present, but no DOCX hint or WordprocessingML part was found.");
        }

        if (hasDocxHint)
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Low,
                Descriptor.Name,
                DocxNamespaces.PackageContentType,
                diagnostic: "Matched by filename/MIME hint; no ZIP package signature was present.");
        }

        return DocumentProbeResult.NoMatch();
    }

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        DocumentReadOptions effective = options ?? DocumentReadOptions.Default;
        if (effective.GetType() != typeof(DocumentReadOptions))
            return DocumentReadResult.InvalidOptions(Name, typeof(DocumentReadOptions), effective.GetType());

        BoundedReadBuffer input = BoundedStreamReader.Read(source, effective.Limits.MaxDocumentBytes);
        if (input.Truncated)
        {
            return new DocumentReadResult(RichTextDocument.Empty,
                [DocumentDiagnostic.Error("docx.limit.bytes", "DOCX input exceeded MaxDocumentBytes and was not parsed.")], DocumentResultStatus.Rejected);
        }

        return DocxReader.Read(input.Bytes, effective);
    }

    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null)
    {
        DocumentWriteOptions effective = options ?? DocumentWriteOptions.Default;
        if (effective.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), effective.GetType());

        return DocxWriter.Write(document, destination, effective);
    }

    public static byte[] WriteToArray(RichTextDocument document, DocumentWriteOptions? options = null) =>
        DocxWriter.WriteToArray(document, options);
}
