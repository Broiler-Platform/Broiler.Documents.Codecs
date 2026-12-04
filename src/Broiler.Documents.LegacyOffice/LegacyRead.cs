using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.Model;

namespace Broiler.Documents.LegacyOffice;

internal class LegacyDiagnostics
{
    private readonly List<DocumentDiagnostic> _items = [];
    private readonly HashSet<string> _codes = new(StringComparer.Ordinal);

    public IReadOnlyList<DocumentDiagnostic> Items => _items;

    public bool IsPartial { get; private set; }

    public void Warn(string code, string message, long? offset = null) =>
        Add(DocumentDiagnosticSeverity.Warning, code, message, offset);

    public void Omit(string code, string message, long? offset = null)
    {
        IsPartial = true;
        Warn(code, message, offset);
    }

    public void AddError(string code, string message, long? offset = null) =>
        Add(DocumentDiagnosticSeverity.Error, code, message, offset);

    private void Add(DocumentDiagnosticSeverity severity, string code, string message, long? offset)
    {
        if (_codes.Add(code))
        {
            _items.Add(new DocumentDiagnostic(
                severity,
                code,
                message,
                offset is long at ? new DocumentDiagnosticLocation(byteOffset: at) : null));
        }
    }
}

internal abstract class LegacyFormatException(string code, string message, long? offset = null) : Exception(message)
{
    public string Code { get; } = code;

    public long? Offset { get; } = offset;
}

internal static class LegacyRead
{
    internal static async ValueTask<TResult> Run<TResult, TDiagnostics>(
        DocumentReadRequest request,
        LegacyOfficeFormat format,
        string formatLabel,
        TDiagnostics diagnostics,
        Func<CompoundFile, DocumentReadRequest, TDiagnostics, TResult> read,
        Func<TDiagnostics, string, string, long?, TResult> reject,
        bool useAsync)
        where TDiagnostics : LegacyDiagnostics
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Options.GetType() != typeof(DocumentReadOptions))
        {
            return reject(
                diagnostics,
                DocumentDiagnosticCodes.OptionsInvalid,
                $"The {formatLabel} reader takes shared document read options.",
                null);
        }

        try
        {
            using CompoundFile file = useAsync
                ? await LegacyOfficeClassifier.OpenForReadAsync(request, format).ConfigureAwait(false)
                : LegacyOfficeClassifier.OpenForRead(request, format);
            return read(file, request, diagnostics);
        }
        catch (CompoundFileException exception)
        {
            DocumentDiagnostic diagnostic = exception.Classification.Diagnostic!;
            return reject(diagnostics, diagnostic.Code, diagnostic.Message, null);
        }
        catch (LegacyFormatException exception)
        {
            return reject(diagnostics, exception.Code, exception.Message, exception.Offset);
        }
        catch (DocumentLimitExceededException exception)
        {
            return reject(diagnostics, DocumentDiagnosticCodes.InputTooLarge, exception.Message, null);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
            return reject(diagnostics, DocumentDiagnosticCodes.Cancelled, $"The {formatLabel} read was cancelled.", null);
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException)
        {
            return reject(diagnostics, DocumentDiagnosticCodes.InputUnreadable, $"The {formatLabel} input could not be read.", null);
        }
    }
}
