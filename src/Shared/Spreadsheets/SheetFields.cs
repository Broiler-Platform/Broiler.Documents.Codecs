namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// The fields a sheet's header has and the model does not, as the text Excel shows for them
/// while a header is edited. So they come back as fields when the sheet is saved.
/// </summary>
/// <remarks>
/// The page number and the page count have a field in the model
/// (<see cref="Broiler.Documents.Model.PageField"/>), and the name of the sheet is known when it is read.
/// </remarks>
internal static class SheetFields
{
    /// <summary>The day the sheet is printed.</summary>
    public const string Date = "&[Date]";

    /// <summary>The time the sheet is printed.</summary>
    public const string Time = "&[Time]";

    /// <summary>The name of the file, without its folder.</summary>
    public const string File = "&[File]";

    /// <summary>The folder of the file.</summary>
    public const string Path = "&[Path]";
}
