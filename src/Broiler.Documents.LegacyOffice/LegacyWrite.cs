using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Broiler.Documents.LegacyOffice;

internal sealed class LegacyWriteException(string code, string message) : Exception(message)
{
    internal string Code { get; } = code;
}

internal sealed class LegacyWriteDiagnostics(string prefix, List<DocumentDiagnostic> diagnostics)
{
    private readonly HashSet<string> _warnings = new(StringComparer.Ordinal);

    internal void Warn(string code, string message)
    {
        if (_warnings.Add(code))
            diagnostics.Add(DocumentDiagnostic.Warning(prefix + code, message));
    }

    internal static void Check(string prefix, bool condition, string code, string message)
    {
        if (!condition)
            throw new LegacyWriteException(prefix + code, message);
    }
}

internal static class LegacyWrite
{
    internal static async ValueTask<DocumentWriteResult> Run(DocumentWriteRequest request,
        Func<DocumentWriteRequest, List<DocumentDiagnostic>, byte[]> prepare, bool useAsync)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Options.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions("Legacy Office", typeof(DocumentWriteOptions), request.Options.GetType());
        if (request.RequireAtomic && !request.IsStaged)
            return DocumentWriteResult.Rejected(DocumentDiagnosticCodes.CommitAtomicRequired,
                "Atomic output requires a staged destination.");

        List<DocumentDiagnostic> diagnostics = [];
        if (!request.Options.Metadata.IsEmpty)
            diagnostics.Add(DocumentDiagnostic.Warning(DocumentDiagnosticCodes.MetadataDropped, "The export preview omits document metadata."));
        byte[] bytes;
        try
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            bytes = prepare(request, diagnostics);
            request.CancellationToken.ThrowIfCancellationRequested();
        }
        catch (LegacyWriteException exception)
        {
            return DocumentWriteResult.Rejected(exception.Code, exception.Message);
        }
        catch (OverflowException)
        {
            return DocumentWriteResult.Rejected("legacy-office.write.limit", "An output structure exceeds its size limit.");
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            return DocumentWriteResult.Rejected(DocumentDiagnosticCodes.Cancelled, "The export was cancelled before publication.");
        }

        long completed = 0;
        bool started = false;
        try
        {
            const int chunk = 64 * 1024;
            for (int at = 0; at < bytes.Length;)
            {
                request.CancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(chunk, bytes.Length - at);
                started = true;
                if (useAsync)
                    await request.Destination.WriteAsync(bytes.AsMemory(at, count), request.CancellationToken).ConfigureAwait(false);
                else
                    request.Destination.Write(bytes.AsSpan(at, count));
                completed += count;
                at += count;
            }
            return new DocumentWriteResult(completed, diagnostics, DocumentWriteResult.StatusFrom(diagnostics));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException
            || exception is OperationCanceledException && request.CancellationToken.IsCancellationRequested)
        {
            bool cancelled = exception is OperationCanceledException;
            diagnostics.Add(DocumentDiagnostic.Error(cancelled ? DocumentDiagnosticCodes.Cancelled : "legacy-office.write.destination",
                cancelled ? "The export was cancelled during publication." : "The export destination could not be written."));
            return new DocumentWriteResult(completed, diagnostics, DocumentResultStatus.Rejected,
                started ? DocumentDestinationState.PartialDestination : DocumentDestinationState.NotStarted);
        }
    }
}
