using System;
using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;

namespace Broiler.Documents.Xls;

/// <summary>Reads and writes the documented subset of unencrypted BIFF8 XLS workbooks.</summary>
public sealed class XlsDocumentCodec() : DocumentCodec(new DocumentFormatDescriptor("XLS", [ContentType], [".xls"]))
{
    /// <summary>The XLS media type.</summary>
    public const string ContentType = "application/vnd.ms-excel";

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override DocumentProbeResult Probe(DocumentProbeRequest request) =>
        LegacyOfficeClassifier.Probe(request, LegacyOfficeFormat.Xls);

    /// <inheritdoc/>
    public override XlsReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var input = DocumentInput.FromStream(source, leaveOpen: true);
        return Read(new DocumentReadRequest(input, options));
    }

    /// <inheritdoc/>
    public override XlsReadResult Read(DocumentReadRequest request) =>
        ReadCore(request, useAsync: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override async ValueTask<DocumentReadResult> ReadAsync(DocumentReadRequest request) =>
        await ReadCore(request, useAsync: true).ConfigureAwait(false);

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
        new XlsWriter(request, diagnostics).Build();

    private static async ValueTask<XlsReadResult> ReadCore(DocumentReadRequest request, bool useAsync)
    {
        ArgumentNullException.ThrowIfNull(request);
        var diagnostics = new XlsDiagnostics();
        if (request.Options.GetType() != typeof(DocumentReadOptions))
            return diagnostics.Reject(DocumentDiagnosticCodes.OptionsInvalid, "The XLS reader takes shared document read options.");

        try
        {
            using CompoundFile file = useAsync
                ? await LegacyOfficeClassifier.OpenForReadAsync(request, LegacyOfficeFormat.Xls).ConfigureAwait(false)
                : LegacyOfficeClassifier.OpenForRead(request, LegacyOfficeFormat.Xls);
            return XlsWorkbookReader.Read(file, request, diagnostics);
        }
        catch (CompoundFileException exception)
        {
            DocumentDiagnostic diagnostic = exception.Classification.Diagnostic!;
            return diagnostics.Reject(diagnostic.Code, diagnostic.Message);
        }
        catch (BiffFormatException exception)
        {
            return diagnostics.Reject(exception.Code, exception.Message, exception.Offset);
        }
        catch (DocumentLimitExceededException exception)
        {
            return diagnostics.Reject(DocumentDiagnosticCodes.InputTooLarge, exception.Message);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            return diagnostics.Reject(DocumentDiagnosticCodes.Cancelled, "The XLS read was cancelled.");
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException)
        {
            return diagnostics.Reject(DocumentDiagnosticCodes.InputUnreadable, "The XLS input could not be read.");
        }
    }
}
