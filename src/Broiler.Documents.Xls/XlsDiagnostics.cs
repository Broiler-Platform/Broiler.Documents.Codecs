using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;

namespace Broiler.Documents.Xls;

internal sealed class XlsDiagnostics : LegacyDiagnostics
{
    public XlsReadResult Reject(string code, string message, long? offset = null)
    {
        AddError(code, message, offset);
        return new XlsReadResult(RichTextDocument.Empty, null, Items, DocumentResultStatus.Rejected);
    }
}

// The location is relative to the Workbook stream. Messages contain only
// structure names and never interpolate any data read from the workbook.
internal sealed class BiffFormatException(long offset, string message, string code = "xls.workbook.malformed")
    : LegacyFormatException(code, message, offset)
{
    public new long Offset { get; } = offset;
}
