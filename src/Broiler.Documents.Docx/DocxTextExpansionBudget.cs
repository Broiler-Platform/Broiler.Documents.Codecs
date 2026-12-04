using System.Collections.Generic;
using System.Linq;

namespace Broiler.Documents.Docx;

/// <summary>Bounds generated run text and line-break nodes across DOCX field refreshes.</summary>
internal sealed class DocxTextExpansionBudget(long remainingBytes, List<DocumentDiagnostic> diagnostics)
{
    private bool _reported;

    public bool TryReserve(string value)
    {
        long cost = value.Length * 2L + 128L * (1L + value.Count(c => c is '\r' or '\n'));
        if (cost <= remainingBytes)
        {
            remainingBytes -= cost;
            return true;
        }

        if (!_reported)
        {
            diagnostics.Add(DocumentDiagnostic.Warning(
                "docx.limit.field-expansion",
                "DOCX field refresh exceeded the text expansion budget. Affected fields kept their saved values."));
            _reported = true;
        }

        return false;
    }
}
