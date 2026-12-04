using System;
using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;

namespace Broiler.Documents.Doc;

/// <summary>Reads and writes the documented subset of unencrypted Word binary documents.</summary>
public sealed class DocDocumentCodec() : DocumentCodec(new DocumentFormatDescriptor("DOC", [ContentType], [".doc"]))
{
    /// <summary>The DOC media type.</summary>
    public const string ContentType = "application/msword";

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override DocumentProbeResult Probe(DocumentProbeRequest request) =>
        LegacyOfficeClassifier.Probe(request, LegacyOfficeFormat.Doc);

    /// <inheritdoc/>
    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var input = DocumentInput.FromStream(source, leaveOpen: true);
        return Read(new DocumentReadRequest(input, options));
    }

    /// <inheritdoc/>
    public override DocumentReadResult Read(DocumentReadRequest request) =>
        ReadCore(request, useAsync: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override ValueTask<DocumentReadResult> ReadAsync(DocumentReadRequest request) => ReadCore(request, useAsync: true);

    /// <inheritdoc/>
    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null) =>
        Write(new DocumentWriteRequest(document, destination, options));

    /// <inheritdoc/>
    public override DocumentWriteResult Write(DocumentWriteRequest request) =>
        LegacyWrite.Run(request, PrepareWrite, useAsync: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override ValueTask<DocumentWriteResult> WriteAsync(DocumentWriteRequest request) =>
        LegacyWrite.Run(request, PrepareWrite, useAsync: true);

    private static byte[] PrepareWrite(DocumentWriteRequest request, System.Collections.Generic.List<DocumentDiagnostic> diagnostics) =>
        new DocWriter(request, diagnostics).Build();

    private static ValueTask<DocumentReadResult> ReadCore(DocumentReadRequest request, bool useAsync) =>
        LegacyRead.Run(
            request,
            LegacyOfficeFormat.Doc,
            "DOC",
            new LegacyDiagnostics(),
            static (file, req, diag) => new DocReader(file, req, diag).Read(),
            static (diag, code, message, offset) =>
            {
                diag.AddError(code, message, offset);
                return new DocumentReadResult(RichTextDocument.Empty, diag.Items, DocumentResultStatus.Rejected);
            },
            useAsync);
}

internal sealed class DocFormatException(string message, string code = "doc.structure.malformed")
    : LegacyFormatException(code, message);
