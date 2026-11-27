using System;
using System.Collections.Generic;
using Broiler.Documents.Model;

namespace Broiler.Documents.Xls;

internal sealed class XlsDiagnostics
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

    public XlsReadResult Reject(string code, string message, long? offset = null)
    {
        Add(DocumentDiagnosticSeverity.Error, code, message, offset);
        return new XlsReadResult(RichTextDocument.Empty, null, _items, DocumentResultStatus.Rejected);
    }

    private void Add(DocumentDiagnosticSeverity severity, string code, string message, long? offset)
    {
        if (_codes.Add(code))
            _items.Add(new DocumentDiagnostic(severity, code, message, offset is long at ? new DocumentDiagnosticLocation(byteOffset: at) : null));
    }
}

// The location is relative to the Workbook stream. Messages contain only
// structure names and never interpolate any data read from the workbook.
internal sealed class BiffFormatException(long offset, string message, string code = "xls.workbook.malformed")
    : Exception(message)
{
    public long Offset { get; } = offset;
    public string Code { get; } = code;
}
