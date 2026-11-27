using System.Collections.Generic;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Xls;

/// <summary>An XLS import with a workbook and its rich-text table projection.</summary>
public sealed class XlsReadResult : DocumentReadResult
{
    internal XlsReadResult(RichTextDocument document, SpreadsheetWorkbook? workbook,
        IEnumerable<DocumentDiagnostic> diagnostics, DocumentResultStatus status)
        : base(document, diagnostics, status)
    {
        Workbook = workbook;
    }

    /// <summary>The admitted worksheets, or null when the import was rejected.</summary>
    public SpreadsheetWorkbook? Workbook { get; }
}
