using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// The seven names for errors that XLSX and the formulas of ODF share.
/// </summary>
internal static class SpreadsheetErrors
{
    /// <summary>The name of an error, or of the nearest one for an error that only the model knows.</summary>
    public static string NameOf(FormulaError error) => error switch
    {
        // The model has no name for this one, so the readers take it as an error without one.
        FormulaError.None => "#NULL!",
        // As LibreOffice writes its own errors of these kinds.
        FormulaError.Cycle or FormulaError.Syntax => "#VALUE!",
        _ => error.ToErrorString(),
    };
}
