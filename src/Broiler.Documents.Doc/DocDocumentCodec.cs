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

    private static async ValueTask<DocumentReadResult> ReadCore(DocumentReadRequest request, bool useAsync)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Options.GetType() != typeof(DocumentReadOptions))
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.OptionsInvalid, "The DOC reader takes shared document read options.");

        try
        {
            using CompoundFile file = useAsync
                ? await LegacyOfficeClassifier.OpenForReadAsync(request, LegacyOfficeFormat.Doc).ConfigureAwait(false)
                : LegacyOfficeClassifier.OpenForRead(request, LegacyOfficeFormat.Doc);
            return new DocReader(file, request).Read();
        }
        catch (CompoundFileException exception)
        {
            DocumentDiagnostic diagnostic = exception.Classification.Diagnostic!;
            return DocumentReadResult.Rejected(diagnostic.Code, diagnostic.Message);
        }
        catch (DocFormatException exception)
        {
            return DocumentReadResult.Rejected(exception.Code, exception.Message);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.Cancelled, "The DOC read was cancelled.");
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException)
        {
            return DocumentReadResult.Rejected(DocumentDiagnosticCodes.InputUnreadable, "The DOC input could not be read.");
        }
    }
}

internal sealed class DocFormatException(string message, string code = "doc.structure.malformed") : Exception(message)
{
    internal string Code { get; } = code;
}
