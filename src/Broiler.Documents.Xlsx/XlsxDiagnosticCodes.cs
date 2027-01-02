namespace Broiler.Documents.Xlsx;

/// <summary>
/// The diagnostic codes the XLSX codec reports.
/// </summary>
public static class XlsxDiagnosticCodes
{
    /// <summary>The XLSX ZIP package is corrupt or could not be read.</summary>
    public const string Corrupt = "xlsx.corrupt";

    /// <summary>The package contains no workbook part.</summary>
    public const string MissingWorkbook = "xlsx.missing-workbook";

    /// <summary>A declared worksheet relationship or part could not be resolved.</summary>
    public const string MissingWorksheet = "xlsx.missing-sheet";

    /// <summary>The workbook XML part is invalid or empty.</summary>
    public const string WorkbookXmlInvalid = "xlsx.xml";

    /// <summary>The shared strings part is invalid or empty.</summary>
    public const string SharedStringsInvalid = "xlsx.sst";

    /// <summary>The styles part is invalid or empty.</summary>
    public const string StylesInvalid = "xlsx.styles";

    /// <summary>A worksheet XML part is invalid or empty.</summary>
    public const string SheetXmlInvalid = "xlsx.sheet";

    /// <summary>A package relationships part is invalid or empty.</summary>
    public const string RelationshipsInvalid = "xlsx.rels";

    /// <summary>A shared formula follower could not resolve its master formula.</summary>
    public const string SharedFormulaInvalid = "xlsx.formula.shared";

    /// <summary>A control character that XML cannot represent was dropped.</summary>
    public const string ControlCharacterDropped = "xlsx.text.control";

    /// <summary>The package used Strict namespaces, read as their Transitional equivalents.</summary>
    public const string Strict = "xlsx.strict";

    /// <summary>A gap of blank rows was too large to keep, and the rows below it moved up.</summary>
    public const string BlankRowLimit = "xlsx.limit.blank-rows";

    /// <summary>A sheet is printed smaller or larger than it is, or made to fit its pages, which the model has no room for.</summary>
    public const string PageScale = "xlsx.page.scale";

    /// <summary>A header or footer held something that is no text, such as a picture, and it was left out.</summary>
    public const string HeaderContent = "xlsx.header.content";

    /// <summary>A header or footer was longer than an XLSX takes, and its formatting or its end was left out.</summary>
    public const string HeaderLength = "xlsx.header.length";
}
