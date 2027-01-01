using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Broiler.Documents.OpenDocument;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Packaging;
using Broiler.Documents.SpreadsheetInterop;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Ods;

internal static class OdsReader
{
    private const int MaxSheetRows = 1_048_576;
    private const int MaxSheetColumns = 16_384;

    public static OdsReadResult Read(Stream stream, DocumentReadOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<DocumentDiagnostic>();

        MemoryStream? bufferedStream = null;
        if (stream.CanSeek)
        {
            long remainingLength = stream.Length - stream.Position;
            if (remainingLength > options.Limits.MaxDocumentBytes)
            {
                throw new DocumentLimitExceededException(
                    $"Document size {remainingLength} bytes exceeds limit of {options.Limits.MaxDocumentBytes} bytes.");
            }

            long startPos = stream.Position;
            Span<byte> prefix = stackalloc byte[64];
            int prefixRead = stream.Read(prefix);
            stream.Position = startPos;

            ReadOnlySpan<byte> prefixSpan = prefix[..prefixRead];
            if (!ZipPrefixScanner.HasLocalHeader(prefixSpan) && OdfFlatDocument.LooksLikeXml(prefixSpan))
            {
                BoundedReadBuffer flatInput = BoundedStreamReader.Read(stream, options.Limits.MaxDocumentBytes, cancellationToken);
                if (flatInput.Truncated)
                {
                    throw new DocumentLimitExceededException(
                        $"Document size exceeds limit of {options.Limits.MaxDocumentBytes} bytes.");
                }

                return ReadFlat(flatInput.Bytes, options, diagnostics, cancellationToken);
            }
        }
        else
        {
            BoundedReadBuffer input = BoundedStreamReader.Read(stream, options.Limits.MaxDocumentBytes, cancellationToken);
            if (input.Truncated)
            {
                throw new DocumentLimitExceededException(
                    $"Document size exceeds limit of {options.Limits.MaxDocumentBytes} bytes.");
            }

            if (!ZipPrefixScanner.HasLocalHeader(input.Bytes) && OdfFlatDocument.LooksLikeXml(input.Bytes))
                return ReadFlat(input.Bytes, options, diagnostics, cancellationToken);

            bufferedStream = new MemoryStream(input.Bytes, writable: false);
        }

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(bufferedStream ?? stream, ZipArchiveMode.Read, leaveOpen: bufferedStream is null);
        }
        catch (InvalidDataException ex)
        {
            bufferedStream?.Dispose();
            diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.Corrupt, "Failed to open ODS package: " + ex.Message));
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
        }

        using (archive)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OdfManifest manifest = OdfPackage.ReadManifest(archive, options.Limits, diagnostics, OdsDiagnosticCodes.Corrupt);
            if (manifest.IsEncrypted)
            {
                diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.Corrupt, "The ODS package is encrypted; this codec does not decrypt packages."));
                return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            ZipArchiveEntry? contentEntry = OdfPackage.FindEntry(archive, "content.xml");
            if (contentEntry is null)
            {
                diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.MissingContent, "Package contains no content.xml entry."));
                return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            XDocument? contentXml = DocumentPackage.LoadEntryXml(contentEntry, options.Limits.MaxBinBytes, diagnostics, OdsDiagnosticCodes.ContentXmlInvalid, "Content XML", LoadOptions.PreserveWhitespace);
            if (contentXml?.Root is null)
            {
                return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            XElement? body = contentXml.Root.Element(OdsNamespaces.Office + "body");
            XElement? spreadsheet = body?.Element(OdsNamespaces.Office + "spreadsheet");
            if (spreadsheet is null)
            {
                diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.MissingSpreadsheet, "content.xml contains no office:spreadsheet element."));
                return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            XElement? shared = OdfPackage.FindEntry(archive, "styles.xml") is { } stylesEntry
                ? DocumentPackage.LoadEntryXml(stylesEntry, options.Limits.MaxBinBytes, diagnostics,
                    OdsDiagnosticCodes.StylesInvalid, "Styles XML", LoadOptions.PreserveWhitespace)?.Root
                : null;

            XElement? settingsRoot = OdfPackage.FindEntry(archive, "settings.xml") is { } settingsEntry
                ? DocumentPackage.LoadEntryXml(settingsEntry, options.Limits.MaxBinBytes, diagnostics,
                    OdsDiagnosticCodes.Corrupt, "Settings XML")?.Root
                : null;

            DropLayoutWhitespace(contentXml.Root);
            if (shared is not null)
                DropLayoutWhitespace(shared);

            string? title = ReadTitle(archive, options);
            return ReadSpreadsheet(shared, contentXml.Root, spreadsheet, settingsRoot, title, options, diagnostics, cancellationToken);
        }
    }

    /// <summary>Drops white space alone everywhere but in a data style, where it is part of the format.</summary>
    private static void DropLayoutWhitespace(XElement root)
    {
        foreach (XText text in root.DescendantNodes().OfType<XText>()
            .Where(text => string.IsNullOrWhiteSpace(text.Value) && text.Parent is { } parent && !OdfDataStyles.IsLiteral(parent)).ToList())
            text.Remove();
    }

    private static OdsReadResult ReadFlat(
        byte[] bytes,
        DocumentReadOptions options,
        List<DocumentDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        XDocument? flatDoc = DocumentPackage.LoadXml(bytes, diagnostics, OdsDiagnosticCodes.ContentXmlInvalid, "Flat ODS XML", LoadOptions.PreserveWhitespace);
        if (flatDoc?.Root is not { } root)
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);

        DropLayoutWhitespace(root);
        if (root.Name != OdsNamespaces.Office + "document")
        {
            diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.Corrupt,
                "The XML document was not a flat ODS document: its root element was not office:document."));
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
        }

        string? mediaType = ((string?)root.Attribute(OdsNamespaces.Office + "mimetype"))?.Trim();
        if (mediaType is not null &&
            !mediaType.Equals(OdsNamespaces.PackageMediaType, StringComparison.Ordinal) &&
            !mediaType.Equals(OdsNamespaces.TemplateMediaType, StringComparison.Ordinal))
        {
            diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.Corrupt,
                "The flat OpenDocument file declared a non-spreadsheet media type."));
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
        }

        XElement? body = root.Element(OdsNamespaces.Office + "body");
        XElement? spreadsheet = body?.Element(OdsNamespaces.Office + "spreadsheet");
        if (spreadsheet is null)
        {
            diagnostics.Add(DocumentDiagnostic.Error(OdsDiagnosticCodes.MissingSpreadsheet,
                "Flat ODS document contains no office:spreadsheet element."));
            return new OdsReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
        }

        string? title = root.Element(OdsNamespaces.Office + "meta")?.Descendants(OdsNamespaces.Dc + "title").FirstOrDefault()?.Value;
        XElement? settingsRoot = root.Element(OdsNamespaces.Office + "settings");
        return ReadSpreadsheet(shared: null, contentRoot: root, spreadsheet, settingsRoot, title, options, diagnostics, cancellationToken);
    }

    private static OdsReadResult ReadSpreadsheet(
        XElement? shared,
        XElement contentRoot,
        XElement spreadsheet,
        XElement? settingsRoot,
        string? title,
        DocumentReadOptions options,
        List<DocumentDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var styles = new Dictionary<(string Family, string Name), XElement>();
        var dataStyles = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (XElement? root in new[] { shared, contentRoot })
        {
            foreach (XElement group in root?.Elements().Where(e =>
                e.Name == OdsNamespaces.Office + "styles" || e.Name == OdsNamespaces.Office + "automatic-styles") ?? [])
            {
                foreach (XElement definition in group.Elements())
                {
                    if ((string?)definition.Attribute(OdsNamespaces.Style + "name") is not string name)
                        continue;
                    if (definition.Name.Namespace == OdsNamespaces.Number)
                        dataStyles[name] = definition;
                    else if (definition.Name == OdsNamespaces.Style + "style" &&
                        (string?)definition.Attribute(OdsNamespaces.Style + "family") is string family)
                        styles[(family, name)] = definition;
                }
            }
        }

        // A style's sections are other styles, so read them once all are known.
        Dictionary<string, string?> numberStyles = dataStyles.ToDictionary(
            entry => entry.Key, entry => OdsNumberStyles.Read(entry.Value, dataStyles), StringComparer.Ordinal);

        string? nullDate = (string?)spreadsheet.Element(OdsNamespaces.Table + "calculation-settings")?
            .Element(OdsNamespaces.Table + "null-date")?.Attribute(OdsNamespaces.Table + "date-value");
        if (!DateTime.TryParseExact(nullDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateTime dateBase))
            dateBase = OdsNumberStyles.DefaultDateBase;

        var cellStyles = new OdsCellStyles(shared, contentRoot, styles);
        bool unsupportedFormat = false;
        bool groupDepthExceeded = false;

        var validationsByName = new Dictionary<string, OdsValidationDef>(StringComparer.Ordinal);
        var cvsContainer = spreadsheet.Element(OdsNamespaces.Table + "content-validations");
        if (cvsContainer is not null)
        {
            foreach (XElement cvElem in cvsContainer.Elements(OdsNamespaces.Table + "content-validation"))
            {
                string? name = (string?)cvElem.Attribute(OdsNamespaces.Table + "name");
                if (string.IsNullOrEmpty(name))
                    continue;

                string? cond = (string?)cvElem.Attribute(OdsNamespaces.Table + "condition");
                var (valType, op, f1, f2) = ParseOdsValidationCondition(cond);

                bool allowBlank = (string?)cvElem.Attribute(OdsNamespaces.Table + "allow-empty-cell") != "false";
                bool showDropdown = (string?)cvElem.Attribute(OdsNamespaces.Table + "display-list") != "none";

                XElement? helpElem = cvElem.Element(OdsNamespaces.Table + "help-message");
                bool showInput = (string?)helpElem?.Attribute(OdsNamespaces.Table + "display") == "true";
                string? inputTitle = (string?)helpElem?.Attribute(OdsNamespaces.Table + "title");
                string? inputMsg = helpElem?.Element(OdsNamespaces.Text + "p")?.Value;

                XElement? errElem = cvElem.Element(OdsNamespaces.Table + "error-message");
                bool showError = (string?)errElem?.Attribute(OdsNamespaces.Table + "display") == "true";
                string? errorTitle = (string?)errElem?.Attribute(OdsNamespaces.Table + "title");
                string? errorMsg = errElem?.Element(OdsNamespaces.Text + "p")?.Value;
                DataValidationErrorStyle errStyle = (string?)errElem?.Attribute(OdsNamespaces.Table + "message-type") switch
                {
                    "warning" => DataValidationErrorStyle.Warning,
                    "information" => DataValidationErrorStyle.Information,
                    _ => DataValidationErrorStyle.Stop
                };

                var def = new OdsValidationDef
                {
                    Name = name,
                    Type = valType,
                    Operator = op,
                    Formula1 = f1,
                    Formula2 = f2,
                    AllowBlank = allowBlank,
                    ShowDropdown = showDropdown,
                    ShowInputMessage = showInput,
                    InputTitle = inputTitle,
                    InputMessage = inputMsg,
                    ShowErrorMessage = showError,
                    ErrorTitle = errorTitle,
                    ErrorMessage = errorMsg,
                    ErrorStyle = errStyle
                };

                string? targetRange = (string?)cvElem.Attribute(OdsNamespaces.Calcext + "target-range-address");
                if (!string.IsNullOrWhiteSpace(targetRange))
                    def.ExplicitRanges.AddRange(ParseSheetQualifiedRanges(targetRange));

                validationsByName[name] = def;
            }
        }

        var sheets = new List<SpreadsheetWorksheet>();
        var tableStyles = new List<XElement?>();
        var headerRowSets = new List<HashSet<int>>();
        var gridBudget = new GridReadBudget(options.Limits.MaxParagraphCount);
        foreach (XElement tableElem in spreadsheet.Elements(OdsNamespaces.Table + "table"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string sheetName = (string?)tableElem.Attribute(OdsNamespaces.Table + "name") ?? $"Sheet{sheets.Count + 1}";
            SpreadsheetWorksheet sheet = ReadSheet(
                sheetName,
                tableElem,
                styles,
                cellStyles,
                numberStyles,
                dateBase,
                gridBudget,
                options.Limits.MaxGroupDepth,
                ref unsupportedFormat,
                ref groupDepthExceeded,
                out HashSet<int> headerRows,
                validationsByName,
                cancellationToken);
            sheets.Add(sheet);
            headerRowSets.Add(headerRows);
            tableStyles.Add(styles.GetValueOrDefault(("table", (string?)tableElem.Attribute(OdsNamespaces.Table + "style-name") ?? string.Empty)));
        }

        var dbRangesElem = spreadsheet.Element(OdsNamespaces.Table + "database-ranges");
        if (dbRangesElem is not null)
        {
            foreach (XElement dbRange in dbRangesElem.Elements(OdsNamespaces.Table + "database-range"))
            {
                string? target = (string?)dbRange.Attribute(OdsNamespaces.Table + "target-range-address");
                if (string.IsNullOrEmpty(target) || !OdfAddress.TryParseSheetRange(target, out string? parsedSheet, out CellRangeAddress afRange))
                    continue;

                string sheetPart = parsedSheet ?? string.Empty;

                var filterCols = new List<SpreadsheetFilterColumn>();
                XElement? filterElem = dbRange.Element(OdsNamespaces.Table + "filter");
                if (filterElem is not null)
                {
                    var colsMap = new Dictionary<int, List<string>>();
                    foreach (XElement cond in filterElem.Elements(OdsNamespaces.Table + "filter-condition"))
                    {
                        if (int.TryParse((string?)cond.Attribute(OdsNamespaces.Table + "field-number"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fieldNum))
                        {
                            int absCol = afRange.Start.Column + fieldNum;
                            string? val = (string?)cond.Attribute(OdsNamespaces.Table + "value");
                            if (val is not null)
                            {
                                if (!colsMap.TryGetValue(absCol, out var list))
                                    colsMap[absCol] = list = [];
                                list.Add(val);
                            }
                        }
                    }
                    foreach (var kvp in colsMap)
                        filterCols.Add(new SpreadsheetFilterColumn(kvp.Key, kvp.Value));
                }

                var autoFilter = new SpreadsheetAutoFilter(afRange, filterCols);

                for (int i = 0; i < sheets.Count; i++)
                {
                    if (string.IsNullOrEmpty(sheetPart) || string.Equals(sheets[i].Name, sheetPart, StringComparison.OrdinalIgnoreCase))
                    {
                        var s = sheets[i];
                        sheets[i] = new SpreadsheetWorksheet(s.Name, s.Rows, s.ColumnWidths)
                        {
                            Columns = s.Columns,
                            SummaryRowsBelow = s.SummaryRowsBelow,
                            SummaryColumnsRight = s.SummaryColumnsRight,
                            ShowGridlines = s.ShowGridlines,
                            FrozenRows = s.FrozenRows,
                            FrozenColumns = s.FrozenColumns,
                            SplitRows = s.SplitRows,
                            SplitColumns = s.SplitColumns,
                            ConditionalFormats = s.ConditionalFormats,
                            DataValidations = s.DataValidations,
                            AutoFilter = autoFilter
                        };
                        break;
                    }
                }
            }
        }

        if (settingsRoot is not null)
        {
            var tableMap = settingsRoot.Descendants(OdsNamespaces.Config + "config-item-map-named")
                .FirstOrDefault(e => (string?)e.Attribute(OdsNamespaces.Config + "name") == "Tables");
            if (tableMap is not null)
            {
                for (int i = 0; i < sheets.Count; i++)
                {
                    var s = sheets[i];
                    var sheetEntry = tableMap.Elements(OdsNamespaces.Config + "config-item-map-entry")
                        .FirstOrDefault(e => (string?)e.Attribute(OdsNamespaces.Config + "name") == s.Name);
                    if (sheetEntry is not null)
                    {
                        bool showGrid = true;
                        int vSplitPos = 0;
                        int hSplitPos = 0;
                        short vSplitMode = 2;
                        short hSplitMode = 2;
                        foreach (var item in sheetEntry.Elements(OdsNamespaces.Config + "config-item"))
                        {
                            string? name = (string?)item.Attribute(OdsNamespaces.Config + "name");
                            if (name == "ShowGrid" && bool.TryParse(item.Value, out bool sg))
                                showGrid = sg;
                            else if (name == "VerticalSplitMode" && short.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out short vm))
                                vSplitMode = vm;
                            else if (name == "HorizontalSplitMode" && short.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out short hm))
                                hSplitMode = hm;
                            else if (name == "VerticalSplitPosition" && int.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                                vSplitPos = Math.Max(0, v);
                            else if (name == "HorizontalSplitPosition" && int.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int h))
                                hSplitPos = Math.Max(0, h);
                        }
                        int frozenRows = vSplitMode == 2 ? vSplitPos : 0;
                        int splitRows = vSplitMode == 1 ? vSplitPos : 0;
                        int frozenCols = hSplitMode == 2 ? hSplitPos : 0;
                        int splitCols = hSplitMode == 1 ? hSplitPos : 0;
                        sheets[i] = new SpreadsheetWorksheet(s.Name, s.Rows, s.ColumnWidths)
                        {
                            Columns = s.Columns,
                            SummaryRowsBelow = s.SummaryRowsBelow,
                            SummaryColumnsRight = s.SummaryColumnsRight,
                            ShowGridlines = showGrid,
                            FrozenRows = frozenRows,
                            FrozenColumns = frozenCols,
                            SplitRows = splitRows,
                            SplitColumns = splitCols,
                            ConditionalFormats = s.ConditionalFormats,
                            DataValidations = s.DataValidations,
                            AutoFilter = s.AutoFilter,
                        };
                    }
                }
            }
        }

        if (sheets.Count == 0)
        {
            sheets.Add(new SpreadsheetWorksheet("Sheet1", []));
            headerRowSets.Add([]);
        }

        var workbook = new SpreadsheetWorkbook(sheets);
        var printSetup = new OdsPrintSetup(shared, contentRoot, options.Limits.MaxGroupDepth);
        RichTextDocument document = Printed(workbook.ToRichTextDocument(), workbook, tableStyles, headerRowSets,
            printSetup, cellStyles, title);
        groupDepthExceeded |= printSetup.DepthLimitExceeded;

        if (unsupportedFormat)
            diagnostics.Add(DocumentDiagnostic.Warning(OdsDiagnosticCodes.NumberFormatUnsupported,
                "An unsupported number format was omitted."));
        if (gridBudget.Truncated)
            diagnostics.Add(DocumentDiagnostic.Warning(OdsDiagnosticCodes.GridExpansionLimit,
                "ODS row or cell expansion reached MaxParagraphCount across the workbook. Remaining rows or cells were omitted."));
        if (groupDepthExceeded)
            diagnostics.Add(DocumentDiagnostic.Warning(OdsDiagnosticCodes.GroupDepthLimit,
                "Nested ODS group or header/footer elements exceeded MaxGroupDepth. Deeper elements were omitted."));

        return new OdsReadResult(document, workbook, diagnostics,
            diagnostics.Count == 0 ? DocumentResultStatus.Success : DocumentResultStatus.Partial);
    }

    /// <summary>Reads an <c>office:time-value</c> (<c>PT12H30M00S</c>) as the days a cell counts time in.</summary>
    private static bool TryParseDuration(string? value, out double days)
    {
        days = 0;
        if (string.IsNullOrEmpty(value))
            return false;
        try
        {
            days = System.Xml.XmlConvert.ToTimeSpan(value).TotalDays;
            return true;
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// The projected workbook as Calc prints it: each sheet on the page its
    /// page style states, with that style's header and footer, its text in the
    /// cell defaults Calc's pool states (<c>style:default-style</c>, else
    /// Liberation Sans at 10 pt), and its tables printed as sheets
    /// (<see cref="DocumentStyleDefaults.PrintsSheets"/>). A sheet after the
    /// first starts a page, as Calc starts one for every sheet.
    /// </summary>
    private static RichTextDocument Printed(
        RichTextDocument document,
        SpreadsheetWorkbook workbook,
        IReadOnlyList<XElement?> tableStyles,
        IReadOnlyList<HashSet<int>> headerRowSets,
        OdsPrintSetup print,
        OdsCellStyles cellStyles,
        string? title)
    {
        var pages = new List<(PageGeometry Page, RunningContent Running)>();
        for (int i = 0; i < workbook.Sheets.Count; i++)
            pages.Add(print.For(i < tableStyles.Count ? tableStyles[i] : null, workbook.Sheets[i].Name, title));

        if (document.Tables.Count == workbook.Sheets.Count && headerRowSets.Any(set => set.Count > 0))
        {
            var updatedTables = new List<DocumentTable>(document.Tables.Count);
            for (int i = 0; i < document.Tables.Count; i++)
            {
                DocumentTable table = document.Tables[i];
                SpreadsheetWorksheet sheet = workbook.Sheets[i];
                HashSet<int> headerIndices = headerRowSets[i];
                if (headerIndices.Count == 0 || table.Rows.Count != sheet.Rows.Count)
                {
                    updatedTables.Add(table);
                    continue;
                }

                var updatedRows = new List<TableRow>(table.Rows.Count);
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    TableRow existing = table.Rows[r];
                    bool isHeader = headerIndices.Contains(sheet.Rows[r].RowIndex);
                    updatedRows.Add(isHeader && !existing.IsHeader
                        ? new TableRow(
                            existing.Cells,
                            isHeader: true,
                            minHeight: existing.MinHeight,
                            canSplit: existing.CanSplit,
                            exactHeight: existing.ExactHeight,
                            keepWithNext: existing.KeepWithNext,
                            isHidden: existing.IsHidden,
                            outlineLevel: existing.OutlineLevel,
                            isCollapsed: existing.IsCollapsed)
                        : existing);
                }

                updatedTables.Add(new DocumentTable(
                    paragraphIndex: table.ParagraphIndex,
                    paragraphCount: table.ParagraphCount,
                    rows: updatedRows,
                    columnWidths: table.ColumnWidths,
                    cellPadding: table.CellPadding,
                    position: table.Position,
                    keepWithNext: table.KeepWithNext,
                    preferredWidth: table.PreferredWidth,
                    widthPercent: table.WidthPercent,
                    alignment: table.Alignment,
                    leftIndent: table.LeftIndent,
                    pageBreakBefore: table.PageBreakBefore,
                    columnBreakBefore: table.ColumnBreakBefore,
                    autoFit: table.AutoFit,
                    keepTogether: table.KeepTogether,
                    name: table.Name,
                    spacingBefore: table.SpacingBefore,
                    spacingAfter: table.SpacingAfter)
                {
                    ShowGridlines = table.ShowGridlines,
                    FrozenRows = table.FrozenRows,
                    FrozenColumns = table.FrozenColumns,
                    SplitRows = table.SplitRows,
                    SplitColumns = table.SplitColumns,
                    ConditionalFormats = table.ConditionalFormats,
                    DataValidations = table.DataValidations,
                    AutoFilter = table.AutoFilter,
                    SummaryRowsBelow = table.SummaryRowsBelow,
                    SummaryColumnsRight = table.SummaryColumnsRight,
                    Columns = table.Columns,
                });
            }

            document = document.WithTables(updatedTables);
        }

        document = document
            .WithPageGeometry(pages[0].Page)
            .WithRunningContent(pages[0].Running)
            .WithStyleDefaults(document.StyleDefaults with
            {
                FontFamily = cellStyles.DefaultFontFamily,
                FontSizePoints = cellStyles.DefaultFontSize,
                PrintsSheets = true,
            });

        if (document.Tables.Count == workbook.Sheets.Count && workbook.Sheets.Count > 1)
        {
            var sections = new List<DocumentSection>(document.Tables.Count);
            for (int i = 0; i < document.Tables.Count; i++)
            {
                DocumentTable table = document.Tables[i];
                sections.Add(new DocumentSection(table.ParagraphIndex, table.ParagraphCount, 1, 0, pages[i].Page, pages[i].Running,
                    breakType: i == 0 ? SectionBreakType.Continuous : SectionBreakType.NextPage));
            }

            document = document.WithSections(sections);
        }

        return document;
    }

    /// <summary>The document's title (<c>dc:title</c> in <c>meta.xml</c>), for the header field that shows it.</summary>
    private static string? ReadTitle(ZipArchive archive, DocumentReadOptions options)
    {
        if (FindEntry(archive, "meta.xml") is not { } entry)
            return null;

        XDocument? meta = DocumentPackage.LoadEntryXml(entry, options.Limits.MaxBinBytes, [],
            OdsDiagnosticCodes.StylesInvalid, "Meta XML");
        return meta?.Root?.Descendants(OdsNamespaces.Dc + "title").FirstOrDefault()?.Value;
    }

    private static double? ReadDimension(XElement? style, string family, string property)
    {
        string? length = (string?)style?.Element(OdsNamespaces.Style + (family + "-properties"))?
            .Attribute(OdsNamespaces.Style + property);
        return TryParseLength(length, out double points) && double.IsFinite(points) && points > 0 ? points : null;
    }

    private static bool MarksUsedRange(SpreadsheetCell cell) =>
        !cell.Value.IsEmpty || !string.IsNullOrEmpty(cell.Formula) || cell.Shading.A != 0 ||
        cell.Borders.IsVisible || cell.ColumnSpan > 1 || cell.RowSpan > 1 || cell.Note is not null;

    private static bool StyleMarksUsedRange(OdsCellStyles cellStyles, string? styleName)
    {
        if (string.IsNullOrEmpty(styleName))
            return false;
        OdsCellAppearance appearance = OdsCellAppearance.Read(cellStyles.Resolve(styleName));
        return appearance.Fill.A != 0 || appearance.Borders.IsVisible;
    }

    /// <summary>An ODF length (in, cm, mm, pt, pc, px) in points.</summary>
    internal static bool TryParseLength(string? value, out double points) =>
        OdfUnits.TryParseLength(value, out points);

    private sealed class GridReadBudget(int limit)
    {
        private int _remainingRows = limit;
        private int _remainingCells = limit;

        public int Limit { get; } = limit;

        public bool Truncated { get; private set; }

        public void MarkTruncated() => Truncated = true;

        public int TakeRows(int count) => Take(ref _remainingRows, count);

        public int TakeCells(int count) => Take(ref _remainingCells, count);

        private int Take(ref int remaining, int count)
        {
            int admitted = Math.Min(remaining, count);
            remaining -= admitted;
            Truncated |= admitted < count;
            return admitted;
        }
    }

    private readonly record struct ColumnRun(
        int StartColumn,
        int EndColumnExclusive,
        double Width,
        string? DefaultCellStyle,
        bool Hidden,
        int OutlineLevel,
        bool Collapsed);

    private static string? FindColumnCellStyle(List<ColumnRun> runs, int colIndex)
    {
        for (int i = 0; i < runs.Count; i++)
        {
            ColumnRun run = runs[i];
            if (colIndex < run.StartColumn)
                return null;
            if (colIndex < run.EndColumnExclusive)
                return run.DefaultCellStyle;
        }

        return null;
    }

    private static SpreadsheetWorksheet ReadSheet(
        string sheetName,
        XElement tableElem,
        Dictionary<(string Family, string Name), XElement> styles,
        OdsCellStyles cellStyles,
        Dictionary<string, string?> numberStyles,
        DateTime dateBase,
        GridReadBudget gridBudget,
        int maxGroupDepth,
        ref bool unsupportedFormat,
        ref bool groupDepthExceeded,
        out HashSet<int> headerRowIndices,
        Dictionary<string, OdsValidationDef>? validationsByName = null,
        CancellationToken cancellationToken = default)
    {
        bool localUnsupportedFormat = false;
        bool localDepthExceeded = false;
        var referencedValidations = new List<string>();
        var referencedValidationSet = new HashSet<string>(StringComparer.Ordinal);
        var sheetValidationCells = new Dictionary<string, List<CellRangeAddress>>(StringComparer.Ordinal);
        var headerRows = new HashSet<int>();

        var columnRuns = new List<ColumnRun>();
        int currentDeclColIndex = 0;

        void ReadColumns(XElement container, int outlineDepth, int groupDepth, bool parentCollapsed)
        {
            foreach (XElement child in container.Elements())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (child.Name == OdsNamespaces.Table + "table-column-group")
                {
                    if (groupDepth >= maxGroupDepth)
                    {
                        localDepthExceeded = true;
                        continue;
                    }

                    string? display = (string?)child.Attribute(OdsNamespaces.Table + "display");
                    bool collapsed = parentCollapsed || (display is "false");
                    ReadColumns(child, outlineDepth + 1, groupDepth + 1, collapsed);
                }
                else if (child.Name == OdsNamespaces.Table + "table-header-columns" ||
                         child.Name == OdsNamespaces.Table + "table-columns")
                {
                    if (groupDepth >= maxGroupDepth)
                    {
                        localDepthExceeded = true;
                        continue;
                    }

                    ReadColumns(child, outlineDepth, groupDepth + 1, parentCollapsed);
                }
                else if (child.Name == OdsNamespaces.Table + "table-column")
                {
                    if (currentDeclColIndex >= MaxSheetColumns)
                        continue;

                    int repeated = 1;
                    if (int.TryParse((string?)child.Attribute(OdsNamespaces.Table + "number-columns-repeated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r))
                        repeated = Math.Max(1, r);

                    int count = Math.Min(repeated, MaxSheetColumns - currentDeclColIndex);
                    string? styleName = (string?)child.Attribute(OdsNamespaces.Table + "style-name");
                    double width = ReadDimension(styles.GetValueOrDefault(("table-column", styleName ?? string.Empty)),
                        "table-column", "column-width") ?? 72.0;
                    string? defaultCellStyle = (string?)child.Attribute(OdsNamespaces.Table + "default-cell-style-name");
                    string? visibility = (string?)child.Attribute(OdsNamespaces.Table + "visibility");
                    bool hidden = visibility is "collapse" or "filter";

                    columnRuns.Add(new ColumnRun(
                        currentDeclColIndex,
                        currentDeclColIndex + count,
                        width,
                        defaultCellStyle,
                        hidden,
                        outlineDepth,
                        parentCollapsed));
                    currentDeclColIndex += count;
                }
            }
        }

        ReadColumns(tableElem, 0, 0, false);

        bool anyColumnDefaultMarksUsed = false;
        foreach (ColumnRun run in columnRuns)
        {
            if (StyleMarksUsedRange(cellStyles, run.DefaultCellStyle))
            {
                anyColumnDefaultMarksUsed = true;
                break;
            }
        }

        var rows = new List<SpreadsheetRow>();
        int currentRowIndex = 0;

        void ReadRows(XElement container, int outlineDepth, int groupDepth, bool parentCollapsed, bool inHeader)
        {
            foreach (XElement child in container.Elements())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (child.Name == OdsNamespaces.Table + "table-row-group")
                {
                    if (groupDepth >= maxGroupDepth)
                    {
                        localDepthExceeded = true;
                        continue;
                    }

                    string? display = (string?)child.Attribute(OdsNamespaces.Table + "display");
                    bool collapsed = parentCollapsed || (display is "false");
                    ReadRows(child, outlineDepth + 1, groupDepth + 1, collapsed, inHeader);
                }
                else if (child.Name == OdsNamespaces.Table + "table-header-rows")
                {
                    if (groupDepth >= maxGroupDepth)
                    {
                        localDepthExceeded = true;
                        continue;
                    }

                    ReadRows(child, outlineDepth, groupDepth + 1, parentCollapsed, inHeader: true);
                }
                else if (child.Name == OdsNamespaces.Table + "table-rows")
                {
                    if (groupDepth >= maxGroupDepth)
                    {
                        localDepthExceeded = true;
                        continue;
                    }

                    ReadRows(child, outlineDepth, groupDepth + 1, parentCollapsed, inHeader);
                }
                else if (child.Name == OdsNamespaces.Table + "table-row")
                {
                    ReadRow(child, outlineDepth, parentCollapsed, inHeader);
                }
            }
        }

        void ReadRow(XElement rowElem, int outlineDepth, bool parentCollapsed, bool inHeader)
        {
            int rowRepeated = 1;
            if (int.TryParse((string?)rowElem.Attribute(OdsNamespaces.Table + "number-rows-repeated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rr))
                rowRepeated = Math.Max(1, rr);

            if (currentRowIndex >= MaxSheetRows)
                return;

            int logicalRowRepeat = Math.Min(rowRepeated, MaxSheetRows - currentRowIndex);

            string rowStyle = (string?)rowElem.Attribute(OdsNamespaces.Table + "style-name") ?? string.Empty;
            double? height = ReadDimension(styles.GetValueOrDefault(("table-row", rowStyle)), "table-row", "row-height");
            string? rowDefaultCellStyle = (string?)rowElem.Attribute(OdsNamespaces.Table + "default-cell-style-name");
            bool rowDefaultMarksUsed = StyleMarksUsedRange(cellStyles, rowDefaultCellStyle);
            string? visibility = (string?)rowElem.Attribute(OdsNamespaces.Table + "visibility");
            bool hidden = visibility is "collapse" or "filter";
            var cellElements = rowElem.Elements().ToList();

            bool hasNonEmptyCell = false;
            bool hasStyledBlankCell = false;
            foreach (XElement c in cellElements)
            {
                if (c.Name == OdsNamespaces.Table + "table-cell")
                {
                    if (c.Attribute(OdsNamespaces.Office + "value") is not null ||
                        c.Attribute(OdsNamespaces.Office + "boolean-value") is not null ||
                        c.Attribute(OdsNamespaces.Office + "date-value") is not null ||
                        c.Attribute(OdsNamespaces.Office + "time-value") is not null ||
                        c.Attribute(OdsNamespaces.Office + "string-value") is not null ||
                        c.Attribute(OdsNamespaces.Table + "formula") is not null ||
                        c.Attribute(OdsNamespaces.Table + "content-validation-name") is not null ||
                        c.Attribute(OdsNamespaces.Table + "number-columns-spanned") is not null ||
                        c.Attribute(OdsNamespaces.Table + "number-rows-spanned") is not null ||
                        c.Element(OdsNamespaces.Office + "annotation") is not null ||
                        c.Elements(OdsNamespaces.Text + "p").Any(p => !string.IsNullOrEmpty(p.Value) || p.Descendants(OdsNamespaces.Text + "a").Any()))
                    {
                        hasNonEmptyCell = true;
                        break;
                    }

                    if ((string?)c.Attribute(OdsNamespaces.Table + "style-name") is string cStyle)
                    {
                        hasStyledBlankCell = true;
                        if (StyleMarksUsedRange(cellStyles, cStyle))
                        {
                            hasNonEmptyCell = true;
                            break;
                        }
                    }
                }
            }

            if (rowRepeated > logicalRowRepeat && hasNonEmptyCell)
                gridBudget.MarkTruncated();

            // Sparse empty row run (>10 rows with no content/outline/visibility):
            // advance logical row coordinate without materializing empty rows or consuming budget.
            if (!hasNonEmptyCell && !hasStyledBlankCell && !rowDefaultMarksUsed && !anyColumnDefaultMarksUsed &&
                !hidden && outlineDepth == 0 && !inHeader && logicalRowRepeat > 10)
            {
                currentRowIndex += logicalRowRepeat;
                return;
            }

            int rowsToMaterialize = logicalRowRepeat;
            if (!hasNonEmptyCell && rowsToMaterialize > 10)
                rowsToMaterialize = 1;

            int admittedRows = gridBudget.TakeRows(rowsToMaterialize);
            int skippedRowTail = logicalRowRepeat - admittedRows;

            for (int ri = 0; ri < admittedRows; ri++)
            {
                if ((ri & 63) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                int rIdx = currentRowIndex++;
                var cells = new List<SpreadsheetCell>();
                int currentColIndex = 0;

                foreach (XElement cElem in cellElements)
                {
                    if (currentColIndex >= MaxSheetColumns)
                        break;

                    bool isCovered = cElem.Name == OdsNamespaces.Table + "covered-table-cell";
                    int rawColRepeated = 1;
                    if (int.TryParse((string?)cElem.Attribute(OdsNamespaces.Table + "number-columns-repeated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cr))
                        rawColRepeated = Math.Max(1, cr);

                    int logicalColRepeat = Math.Min(rawColRepeated, MaxSheetColumns - currentColIndex);

                    if (isCovered)
                    {
                        currentColIndex += logicalColRepeat;
                        continue;
                    }

                    string? ownStyleName = (string?)cElem.Attribute(OdsNamespaces.Table + "style-name");
                    string? cvName = (string?)cElem.Attribute(OdsNamespaces.Table + "content-validation-name");

                    int colSpan = 1;
                    if (int.TryParse((string?)cElem.Attribute(OdsNamespaces.Table + "number-columns-spanned"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cs))
                        colSpan = Math.Max(1, cs);

                    int rowSpan = 1;
                    if (int.TryParse((string?)cElem.Attribute(OdsNamespaces.Table + "number-rows-spanned"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rs))
                        rowSpan = Math.Max(1, rs);

                    string? formula = NormalizeOdsFormula((string?)cElem.Attribute(OdsNamespaces.Table + "formula"));
                    string? valueType = (string?)cElem.Attribute(OdsNamespaces.Office + "value-type");
                    string? valueAttr = (string?)cElem.Attribute(OdsNamespaces.Office + "value");
                    string? stringValue = (string?)cElem.Attribute(OdsNamespaces.Office + "string-value");
                    string? boolAttr = (string?)cElem.Attribute(OdsNamespaces.Office + "boolean-value");
                    string? dateAttr = (string?)cElem.Attribute(OdsNamespaces.Office + "date-value");
                    XElement? annotationElem = cElem.Element(OdsNamespaces.Office + "annotation");

                    var sb = new StringBuilder();
                    CellHyperlink? cellHyperlink = null;
                    bool hasParagraph = false;
                    foreach (XElement p in cElem.Elements(OdsNamespaces.Text + "p"))
                    {
                        if (hasParagraph) sb.Append('\n');
                        sb.Append(p.Value);
                        hasParagraph = true;
                        if (cellHyperlink is null)
                        {
                            XElement? aElem = p.Element(OdsNamespaces.Text + "a")
                                ?? p.Descendants(OdsNamespaces.Text + "a").FirstOrDefault();
                            if (aElem is not null)
                            {
                                string? href = (string?)aElem.Attribute(OdsNamespaces.XLink + "href")
                                    ?? (string?)aElem.Attribute("href");
                                if (SpreadsheetHyperlinks.IsAllowedTarget(href))
                                {
                                    string? linkTitle = (string?)aElem.Attribute(OdsNamespaces.Office + "title")
                                        ?? (string?)aElem.Attribute(OdsNamespaces.Table + "title")
                                        ?? (string?)aElem.Attribute("title");
                                    cellHyperlink = new CellHyperlink(href!, linkTitle);
                                }
                            }
                        }
                    }
                    string textContent = sb.ToString();

                    CellValue cellVal;
                    string cachedText;
                    bool parsedIsoDate = false;
                    bool parsedTime = false;

                    if (valueType is "float" or "percentage" or "currency" &&
                        double.TryParse(valueAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out double numVal))
                    {
                        cellVal = CellValue.FromNumber(numVal);
                        cachedText = !string.IsNullOrEmpty(textContent) ? textContent : numVal.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (valueType == "boolean")
                    {
                        bool b = string.Equals(boolAttr, "true", StringComparison.OrdinalIgnoreCase);
                        cellVal = CellValue.FromBoolean(b);
                        cachedText = !string.IsNullOrEmpty(textContent) ? textContent : (b ? "TRUE" : "FALSE");
                    }
                    else if (valueType == "date")
                    {
                        cachedText = !string.IsNullOrEmpty(textContent) ? textContent : (dateAttr ?? string.Empty);
                        if (DateTime.TryParse(dateAttr, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedDate))
                        {
                            cellVal = CellValue.FromNumber(CellDateSerial.ToSerial(parsedDate));
                            parsedIsoDate = true;
                        }
                        else
                        {
                            cellVal = CellValue.FromText(cachedText);
                        }
                    }
                    else if (valueType == "time" && TryParseDuration((string?)cElem.Attribute(OdsNamespaces.Office + "time-value"), out double days))
                    {
                        cachedText = !string.IsNullOrEmpty(textContent) ? textContent : days.ToString(CultureInfo.InvariantCulture);
                        cellVal = CellValue.FromNumber(days);
                        parsedTime = true;
                    }
                    else if ((string?)cElem.Attribute(OdsNamespaces.Calcext + "value-type") == "error" &&
                             FormulaErrorExtensions.TryParse(stringValue ?? textContent, out var formulaErr))
                    {
                        cachedText = stringValue ?? textContent;
                        cellVal = CellValue.FromError(formulaErr);
                    }
                    else
                    {
                        cachedText = hasParagraph ? textContent : stringValue ?? string.Empty;
                        cellVal = stringValue is not null || textContent.Length > 0
                            ? CellValue.FromText(stringValue ?? textContent)
                            : CellValue.Empty;
                    }

                    bool isPlainEmptyGap =
                        ownStyleName is null &&
                        !rowDefaultMarksUsed &&
                        !anyColumnDefaultMarksUsed &&
                        cellVal.IsEmpty &&
                        string.IsNullOrEmpty(formula) &&
                        colSpan == 1 &&
                        rowSpan == 1 &&
                        cellHyperlink is null &&
                        cvName is null &&
                        annotationElem is null;

                    if (isPlainEmptyGap)
                    {
                        if (!hasNonEmptyCell && cells.Count == 0 && currentColIndex == 0)
                        {
                            string fallbackStyleName = rowDefaultCellStyle ?? FindColumnCellStyle(columnRuns, 0) ?? string.Empty;
                            XElement? resolvedEmptyStyle = cellStyles.Resolve(fallbackStyleName);
                            OdsCellAppearance emptyAppearance = OdsCellAppearance.Read(resolvedEmptyStyle);
                            if (!OdsCellStyles.StatesAlignment(resolvedEmptyStyle))
                                emptyAppearance = emptyAppearance with { Alignment = TextAlignment.Left };
                            cells.Add(new SpreadsheetCell(new CellAddress(rIdx, 0), CellValue.Empty, cachedText: string.Empty, shading: emptyAppearance.Fill)
                            {
                                Borders = emptyAppearance.Borders,
                                VerticalAlignment = emptyAppearance.Vertical,
                                Alignment = emptyAppearance.Alignment,
                                Font = emptyAppearance.Font,
                                WrapText = emptyAppearance.WrapText,
                            });
                        }

                        currentColIndex += logicalColRepeat;
                        continue;
                    }

                    if (rawColRepeated > logicalColRepeat)
                        gridBudget.MarkTruncated();

                    int admittedCells = gridBudget.TakeCells(logicalColRepeat);
                    if (admittedCells == 0)
                    {
                        currentColIndex += logicalColRepeat;
                        break;
                    }

                    for (int rep = 0; rep < admittedCells; rep++)
                    {
                        if ((rep & 255) == 255)
                            cancellationToken.ThrowIfCancellationRequested();

                        int cIdx = currentColIndex++;
                        CellValue projectedValue = cellVal;
                        string cellStyleName = ownStyleName ??
                            rowDefaultCellStyle ??
                            FindColumnCellStyle(columnRuns, cIdx) ?? string.Empty;

                        XElement? resolvedStyle = cellStyles.Resolve(cellStyleName);
                        string? dataStyleName = (string?)resolvedStyle?.Attribute(OdsNamespaces.Style + "data-style-name");
                        string? numberFormat = dataStyleName is null ? null : numberStyles.GetValueOrDefault(dataStyleName);
                        localUnsupportedFormat |= dataStyleName is not null && numberFormat is null;
                        if (numberFormat == OdsNumberStyles.General)
                            numberFormat = null;

                        if (OdsNumberStyles.IsDate(numberFormat))
                        {
                            if (!parsedIsoDate && projectedValue.IsNumber)
                            {
                                double serial = projectedValue.Number + (dateBase - OdsNumberStyles.DefaultDateBase).TotalDays;
                                projectedValue = CellValue.FromNumber(serial < 61 ? serial - 1 : serial);
                            }
                        }
                        else if (parsedTime)
                        {
                            numberFormat ??= OdsNumberStyles.IsoTime;
                        }
                        else if (parsedIsoDate)
                        {
                            numberFormat ??= OdsNumberStyles.IsoDate;
                        }

                        // A serial number is no text for a date whose file states none.
                        string shownText = cachedText;
                        if (textContent.Length == 0 && !parsedIsoDate && projectedValue.IsNumber &&
                            numberFormat is not null && OdsNumberStyles.IsDateOrTime(numberFormat) &&
                            CellNumberFormatter.Format(projectedValue, numberFormat).Text is { Length: > 0 } formatted)
                            shownText = formatted;

                        OdsCellAppearance appearance = OdsCellAppearance.Read(resolvedStyle);
                        if (!OdsCellStyles.StatesAlignment(resolvedStyle))
                        {
                            appearance = appearance with
                            {
                                Alignment = valueType is "float" or "percentage" or "currency" or "date" or "time" or "boolean"
                                    ? TextAlignment.Right
                                    : TextAlignment.Left,
                            };
                        }

                        CellNote? cellNote = null;
                        if (rep == 0 && annotationElem is not null)
                        {
                            string? creator = (string?)annotationElem.Element(OdsNamespaces.Dc + "creator");
                            DateTimeOffset? date = null;
                            if (DateTimeOffset.TryParse((string?)annotationElem.Element(OdsNamespaces.Dc + "date"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedNoteDate))
                                date = parsedNoteDate;
                            string noteText = string.Join("\n", annotationElem.Elements(OdsNamespaces.Text + "p").Select(p => p.Value));
                            if (!string.IsNullOrEmpty(noteText) || !string.IsNullOrEmpty(creator))
                                cellNote = new CellNote(noteText, creator, date);
                        }

                        var addr = new CellAddress(rIdx, cIdx);
                        var font = appearance.Font;
                        if (cellHyperlink is not null)
                            font = SpreadsheetHyperlinks.ApplyDefaultLinkStyle(font, cellHyperlink);

                        var cell = new SpreadsheetCell(
                            addr,
                            projectedValue,
                            formula: formula,
                            cachedText: shownText,
                            columnSpan: colSpan,
                            rowSpan: rowSpan,
                            numberFormat: numberFormat,
                            shading: appearance.Fill)
                        {
                            Borders = appearance.Borders,
                            VerticalAlignment = appearance.Vertical,
                            Alignment = appearance.Alignment,
                            Font = font,
                            WrapText = appearance.WrapText,
                            Note = cellNote,
                            Hyperlink = cellHyperlink,
                        };

                        if (cvName is not null && validationsByName is not null && validationsByName.ContainsKey(cvName))
                        {
                            if (referencedValidationSet.Add(cvName))
                                referencedValidations.Add(cvName);
                            if (!sheetValidationCells.TryGetValue(cvName, out List<CellRangeAddress>? fallbackRanges))
                                sheetValidationCells[cvName] = fallbackRanges = [];
                            AppendCellToRanges(fallbackRanges, addr);
                        }

                        if (rep > 0 && ownStyleName is null && !MarksUsedRange(cell))
                            continue;

                        cells.Add(cell);
                    }

                    currentColIndex += logicalColRepeat - admittedCells;
                }

                int minCells = hasNonEmptyCell ? 0 : 1;
                while (cells.Count > minCells && !MarksUsedRange(cells[^1]))
                    cells.RemoveAt(cells.Count - 1);

                if (cells.Count > 0 || hasNonEmptyCell || height.HasValue || hidden || outlineDepth > 0 || inHeader)
                {
                    rows.Add(new SpreadsheetRow(rIdx, cells, height, hidden, outlineDepth, parentCollapsed));
                    if (inHeader)
                        headerRows.Add(rIdx);
                }
            }

            currentRowIndex += skippedRowTail;
        }

        ReadRows(tableElem, 0, 0, false, inHeader: false);

        while (rows.Count > 0 && !rows[^1].Cells.Any(MarksUsedRange) && !headerRows.Contains(rows[^1].RowIndex))
        {
            rows.RemoveAt(rows.Count - 1);
        }

        int usedColumns = 0;
        foreach (SpreadsheetRow row in rows)
        {
            foreach (SpreadsheetCell cell in row.Cells)
                usedColumns = Math.Max(usedColumns, cell.Address.Column + cell.ColumnSpan);
        }

        var columns = new List<SpreadsheetColumn>();
        foreach (ColumnRun run in columnRuns)
        {
            if (run.OutlineLevel > 0 || run.Hidden || run.Collapsed)
            {
                int endCol = Math.Min(run.EndColumnExclusive, Math.Max(usedColumns, Math.Min(run.EndColumnExclusive, 1024)));
                for (int colIdx = run.StartColumn; colIdx < endCol; colIdx++)
                {
                    columns.Add(new SpreadsheetColumn(colIdx, run.Width, run.Hidden, run.OutlineLevel, run.Collapsed));
                    usedColumns = Math.Max(usedColumns, colIdx + 1);
                }
            }
        }

        int materializedWidthCount = Math.Min(usedColumns, Math.Min(currentDeclColIndex, Math.Max(1024, gridBudget.Limit)));
        var columnWidths = new List<double>(materializedWidthCount);
        foreach (ColumnRun run in columnRuns)
        {
            if (columnWidths.Count >= materializedWidthCount)
                break;
            int count = Math.Min(run.EndColumnExclusive, materializedWidthCount) - columnWidths.Count;
            for (int i = 0; i < count; i++)
                columnWidths.Add(run.Width);
        }

        var sheet = new SpreadsheetWorksheet(sheetName, rows, columnWidths);

        var conditionalFormats = new List<ConditionalFormat>();
        var cfContainer = tableElem.Element(OdsNamespaces.Calcext + "conditional-formats") ??
                          tableElem.Element(OdsNamespaces.Table + "conditional-formats");
        if (cfContainer is not null)
        {
            var cfElements = cfContainer.Elements(OdsNamespaces.Calcext + "conditional-format")
                .Concat(cfContainer.Elements(OdsNamespaces.Table + "conditional-format"));

            foreach (XElement cfElem in cfElements)
            {
                string? target = (string?)cfElem.Attribute(OdsNamespaces.Calcext + "target-range-address") ??
                                 (string?)cfElem.Attribute(OdsNamespaces.Table + "target-range-address");
                if (string.IsNullOrWhiteSpace(target))
                    continue;

                List<CellRangeAddress> ranges = OdfAddress.ParseRangeList(target);
                if (ranges.Count == 0)
                    continue;

                var rules = new List<ConditionalFormatRule>();

                foreach (XElement csElem in cfElem.Elements(OdsNamespaces.Calcext + "color-scale"))
                {
                    var entries = csElem.Elements(OdsNamespaces.Calcext + "color-scale-entry").ToList();
                    var colors = new List<BColor>();
                    foreach (var entry in entries)
                    {
                        string? clrStr = (string?)entry.Attribute(OdsNamespaces.Calcext + "color");
                        if (!string.IsNullOrEmpty(clrStr) && TryParseOdsColor(clrStr, out var clr))
                            colors.Add(clr);
                    }
                    if (colors.Count == 2)
                        rules.Add(new ConditionalFormatRule(ConditionalFormatRuleType.ColorScale, ColorScale: new ColorScaleConfiguration(colors[0], colors[1])));
                    else if (colors.Count >= 3)
                        rules.Add(new ConditionalFormatRule(ConditionalFormatRuleType.ColorScale, ColorScale: new ColorScaleConfiguration(colors[0], colors[^1], MidColor: colors[1])));
                }

                var condElements = cfElem.Elements(OdsNamespaces.Calcext + "condition")
                    .Concat(cfElem.Elements(OdsNamespaces.Table + "condition"));

                foreach (XElement condElem in condElements)
                {
                    string? styleName = (string?)condElem.Attribute(OdsNamespaces.Calcext + "apply-style-name") ??
                                        (string?)condElem.Attribute(OdsNamespaces.Table + "apply-style-name");
                    ConditionalFormatStyle? ruleStyle = null;
                    if (!string.IsNullOrEmpty(styleName) && styles.TryGetValue(("table-cell", styleName), out XElement? styleDef))
                    {
                        ruleStyle = ParseOdsConditionalFormatStyle(styleDef);
                    }

                    string? condVal = (string?)condElem.Attribute(OdsNamespaces.Calcext + "value") ??
                                      (string?)condElem.Attribute(OdsNamespaces.Table + "value") ??
                                      (string?)condElem.Attribute(OdsNamespaces.Table + "condition");

                    var (ruleType, op, f1, f2) = ParseOdsCondition(condVal);
                    rules.Add(new ConditionalFormatRule(ruleType, op, f1, f2, ruleStyle));
                }

                if (rules.Count > 0)
                    conditionalFormats.Add(new ConditionalFormat(ranges, rules));
            }
        }

        var sheetValidations = new List<DataValidation>();
        if (validationsByName is not null)
        {
            var emittedValidationNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (string vName in referencedValidations)
            {
                if (!validationsByName.TryGetValue(vName, out var vDef))
                    continue;

                List<CellRangeAddress> targetRanges;
                if (vDef.ExplicitRanges.Count > 0)
                {
                    targetRanges = vDef.ExplicitRanges
                        .Where(r => r.SheetName is null || string.Equals(r.SheetName, sheetName, StringComparison.OrdinalIgnoreCase))
                        .Select(r => r.Range)
                        .ToList();
                    if (targetRanges.Count == 0 && sheetValidationCells.TryGetValue(vName, out var cellFallback))
                        targetRanges = cellFallback;
                }
                else if (sheetValidationCells.TryGetValue(vName, out var fallbackRanges))
                {
                    targetRanges = fallbackRanges;
                }
                else
                {
                    continue;
                }

                if (targetRanges.Count > 0 && emittedValidationNames.Add(vName))
                {
                    sheetValidations.Add(CloneValidation(vDef, targetRanges));
                }
            }

            foreach (var (vName, vDef) in validationsByName)
            {
                if (emittedValidationNames.Contains(vName) || vDef.ExplicitRanges.Count == 0)
                    continue;

                List<CellRangeAddress> matchingExplicit = vDef.ExplicitRanges
                    .Where(r => r.SheetName is not null && string.Equals(r.SheetName, sheetName, StringComparison.OrdinalIgnoreCase))
                    .Select(r => r.Range)
                    .ToList();
                if (matchingExplicit.Count > 0)
                    sheetValidations.Add(CloneValidation(vDef, matchingExplicit));
            }
        }

        bool summaryRowsBelow = true;
        if (string.Equals((string?)tableElem.Attribute(OdsNamespaces.Table + "summary-rows-below"), "false", StringComparison.OrdinalIgnoreCase))
            summaryRowsBelow = false;

        bool summaryColumnsRight = true;
        if (string.Equals((string?)tableElem.Attribute(OdsNamespaces.Table + "summary-columns-right"), "false", StringComparison.OrdinalIgnoreCase))
            summaryColumnsRight = false;

        unsupportedFormat |= localUnsupportedFormat;
        groupDepthExceeded |= localDepthExceeded;
        headerRowIndices = headerRows;
        return new SpreadsheetWorksheet(sheet.Name, sheet.Rows, sheet.ColumnWidths)
        {
            Columns = columns.Count > 0 ? columns : null,
            SummaryRowsBelow = summaryRowsBelow,
            SummaryColumnsRight = summaryColumnsRight,
            ShowGridlines = sheet.ShowGridlines,
            FrozenRows = sheet.FrozenRows,
            FrozenColumns = sheet.FrozenColumns,
            SplitRows = sheet.SplitRows,
            SplitColumns = sheet.SplitColumns,
            ConditionalFormats = conditionalFormats.Count > 0 ? conditionalFormats : null,
            DataValidations = sheetValidations.Count > 0 ? sheetValidations : null,
            AutoFilter = sheet.AutoFilter
        };
    }

    private static DataValidation CloneValidation(OdsValidationDef vDef, List<CellRangeAddress> ranges) =>
        new(
            ranges,
            vDef.Type,
            vDef.Operator,
            Formula1: vDef.Formula1,
            Formula2: vDef.Formula2,
            AllowBlank: vDef.AllowBlank,
            ShowDropdown: vDef.ShowDropdown,
            ShowInputMessage: vDef.ShowInputMessage,
            InputTitle: vDef.InputTitle,
            InputMessage: vDef.InputMessage,
            ShowErrorMessage: vDef.ShowErrorMessage,
            ErrorTitle: vDef.ErrorTitle,
            ErrorMessage: vDef.ErrorMessage,
            ErrorStyle: vDef.ErrorStyle);

    private static void AppendCellToRanges(List<CellRangeAddress> ranges, CellAddress addr)
    {
        if (ranges.Count > 0)
        {
            CellRangeAddress last = ranges[^1];
            if (last.StartRow == addr.Row && last.EndRow == addr.Row && last.EndCol + 1 == addr.Column)
            {
                ranges[^1] = new CellRangeAddress(last.Start, addr);
                return;
            }

            if (last.StartCol == addr.Column && last.EndCol == addr.Column && last.EndRow + 1 == addr.Row)
            {
                ranges[^1] = new CellRangeAddress(last.Start, addr);
                return;
            }
        }

        ranges.Add(new CellRangeAddress(addr, addr));
    }

    private static List<(string? SheetName, CellRangeAddress Range)> ParseSheetQualifiedRanges(string rawList)
    {
        var results = new List<(string? SheetName, CellRangeAddress Range)>();
        int i = 0;
        while (i < rawList.Length)
        {
            while (i < rawList.Length && (char.IsWhiteSpace(rawList[i]) || rawList[i] == ','))
                i++;
            if (i >= rawList.Length)
                break;

            int start = i;
            bool inQuotes = false;
            while (i < rawList.Length)
            {
                char c = rawList[i];
                if (c == '\'')
                {
                    if (inQuotes && i + 1 < rawList.Length && rawList[i + 1] == '\'')
                    {
                        i += 2;
                        continue;
                    }

                    inQuotes = !inQuotes;
                    i++;
                    continue;
                }

                if (!inQuotes && (char.IsWhiteSpace(c) || c == ','))
                    break;

                i++;
            }

            if (OdfAddress.TryParseSheetRange(rawList.AsSpan(start, i - start), out string? sheetName, out CellRangeAddress range))
                results.Add((sheetName, range));
        }

        return results;
    }

    private static ConditionalFormatStyle ParseOdsConditionalFormatStyle(XElement styleDef)
    {
        XElement? cellProp = styleDef.Element(OdsNamespaces.Style + "table-cell-properties");
        XElement? textProp = styleDef.Element(OdsNamespaces.Style + "text-properties");

        BColor? shading = null;
        if ((string?)cellProp?.Attribute(OdsNamespaces.Fo + "background-color") is string bgStr &&
            TryParseOdsColor(bgStr, out var bgClr))
        {
            shading = bgClr;
        }

        BColor? fgColor = null;
        if ((string?)textProp?.Attribute(OdsNamespaces.Fo + "color") is string fgStr &&
            TryParseOdsColor(fgStr, out var fgClr))
        {
            fgColor = fgClr;
        }

        bool? bold = null;
        if ((string?)textProp?.Attribute(OdsNamespaces.Fo + "font-weight") is string fw)
            bold = fw is "bold" or "bolder" or "700" or "800" or "900";

        bool? italic = null;
        if ((string?)textProp?.Attribute(OdsNamespaces.Fo + "font-style") is string fs)
            italic = fs is "italic" or "oblique";

        bool? underline = null;
        if ((string?)textProp?.Attribute(OdsNamespaces.Style + "text-underline-style") is string us)
            underline = us is not "none";

        bool? strikethrough = null;
        if ((string?)textProp?.Attribute(OdsNamespaces.Style + "text-line-through-style") is string ls)
            strikethrough = ls is not "none";

        return new ConditionalFormatStyle(shading, fgColor, bold, italic, underline, strikethrough);
    }

    private static bool TryParseOdsColor(string text, out BColor color) =>
        OdfUnits.TryParseColorWithAlpha(text, out color);

    private static (ConditionalFormatRuleType Type, ConditionalFormatOperator Operator, string? Formula1, string? Formula2) ParseOdsCondition(string? condVal)
    {
        if (string.IsNullOrWhiteSpace(condVal))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.None, null, null);

        string s = condVal.Trim();
        if (s.StartsWith("cell-content-is-between(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(')'))
        {
            string inner = s[24..^1];
            int comma = inner.IndexOf(',');
            if (comma >= 0)
                return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Between, inner[..comma].Trim(), inner[(comma + 1)..].Trim());
        }
        if (s.StartsWith("cell-content-is-not-between(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(')'))
        {
            string inner = s[28..^1];
            int comma = inner.IndexOf(',');
            if (comma >= 0)
                return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.NotBetween, inner[..comma].Trim(), inner[(comma + 1)..].Trim());
        }
        if (s.StartsWith("cell-content()>=", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.GreaterThanOrEqual, s[16..].Trim(), null);
        if (s.StartsWith("cell-content()>", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.GreaterThan, s[15..].Trim(), null);
        if (s.StartsWith("cell-content()<=", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.LessThanOrEqual, s[16..].Trim(), null);
        if (s.StartsWith("cell-content()<", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.LessThan, s[15..].Trim(), null);
        if (s.StartsWith("cell-content()!=", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.NotEqual, s[16..].Trim(), null);
        if (s.StartsWith("cell-content()<>", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.NotEqual, s[16..].Trim(), null);
        if (s.StartsWith("cell-content()=", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Equal, s[15..].Trim(), null);

        if (s.StartsWith("is-text-contains(\"", StringComparison.OrdinalIgnoreCase) && s.EndsWith("\")"))
            return (ConditionalFormatRuleType.ContainsText, ConditionalFormatOperator.None, s[18..^2], null);
        if (s.StartsWith("not-is-text-contains(\"", StringComparison.OrdinalIgnoreCase) && s.EndsWith("\")"))
            return (ConditionalFormatRuleType.NotContainsText, ConditionalFormatOperator.None, s[22..^2], null);
        if (s.StartsWith("is-begins-with(\"", StringComparison.OrdinalIgnoreCase) && s.EndsWith("\")"))
            return (ConditionalFormatRuleType.BeginsWith, ConditionalFormatOperator.None, s[16..^2], null);
        if (s.StartsWith("is-ends-with(\"", StringComparison.OrdinalIgnoreCase) && s.EndsWith("\")"))
            return (ConditionalFormatRuleType.EndsWith, ConditionalFormatOperator.None, s[14..^2], null);

        if (s.Equals("is-duplicate", StringComparison.OrdinalIgnoreCase) || s.StartsWith("is-duplicate()", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.DuplicateValues, ConditionalFormatOperator.None, null, null);
        if (s.Equals("is-unique", StringComparison.OrdinalIgnoreCase) || s.StartsWith("is-unique()", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.UniqueValues, ConditionalFormatOperator.None, null, null);
        if (s.Equals("is-empty", StringComparison.OrdinalIgnoreCase) || s.StartsWith("is-empty()", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.Blanks, ConditionalFormatOperator.None, null, null);
        if (s.Equals("is-not-empty", StringComparison.OrdinalIgnoreCase) || s.StartsWith("is-not-empty()", StringComparison.OrdinalIgnoreCase))
            return (ConditionalFormatRuleType.NoBlanks, ConditionalFormatOperator.None, null, null);

        if (s.StartsWith("is-true-formula(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(')'))
            return (ConditionalFormatRuleType.Expression, ConditionalFormatOperator.None, s[16..^1].Trim(), null);

        return (ConditionalFormatRuleType.Expression, ConditionalFormatOperator.None, s, null);
    }

    private static readonly Regex OpenFormulaRefRegex = new(
        @"\[\.(\$?[A-Za-z]+\$?[0-9]+)(:\.(\$?[A-Za-z]+\$?[0-9]+))?\]",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static string? NormalizeOdsFormula(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula))
            return null;

        string trimmed = formula.Trim();

        if (trimmed.StartsWith("of:=", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[4..];
        else if (trimmed.StartsWith("oooc:=", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[6..];
        else if (trimmed.StartsWith("msoxl:=", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[7..];

        trimmed = ReplaceUnquotedOpenFormulaRefs(trimmed);

        if (!trimmed.StartsWith('='))
            trimmed = "=" + trimmed;

        return trimmed;
    }

    private static string ReplaceUnquotedOpenFormulaRefs(string expression)
    {
        if (!expression.Contains("[.", StringComparison.Ordinal))
            return expression;

        if (!expression.Contains('"'))
            return ReplaceOpenFormulaRefsSegment(expression);

        var sb = new StringBuilder(expression.Length);
        int segmentStart = 0;
        int i = 0;
        while (i < expression.Length)
        {
            if (expression[i] == '"')
            {
                if (i > segmentStart)
                    sb.Append(ReplaceOpenFormulaRefsSegment(expression[segmentStart..i]));

                int quoteStart = i++;
                while (i < expression.Length)
                {
                    if (expression[i] == '"')
                    {
                        i++;
                        if (i < expression.Length && expression[i] == '"')
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }

                sb.Append(expression, quoteStart, i - quoteStart);
                segmentStart = i;
            }
            else
            {
                i++;
            }
        }

        if (segmentStart < expression.Length)
            sb.Append(ReplaceOpenFormulaRefsSegment(expression[segmentStart..]));

        return sb.ToString();
    }

    private static string ReplaceOpenFormulaRefsSegment(string segment) =>
        OpenFormulaRefRegex.Replace(segment, static match =>
            match.Groups[3].Success
                ? $"{match.Groups[1].Value}:{match.Groups[3].Value}"
                : match.Groups[1].Value);

    private static ZipArchiveEntry? FindEntry(ZipArchive archive, string path) =>
        OdfPackage.FindEntry(archive, path);

    private sealed class OdsValidationDef
    {
        public string Name { get; init; } = "";
        public DataValidationType Type { get; init; }
        public DataValidationOperator Operator { get; init; }
        public string? Formula1 { get; init; }
        public string? Formula2 { get; init; }
        public bool AllowBlank { get; init; } = true;
        public bool ShowDropdown { get; init; } = true;
        public bool ShowInputMessage { get; init; } = true;
        public string? InputTitle { get; init; }
        public string? InputMessage { get; init; }
        public bool ShowErrorMessage { get; init; } = true;
        public string? ErrorTitle { get; init; }
        public string? ErrorMessage { get; init; }
        public DataValidationErrorStyle ErrorStyle { get; init; } = DataValidationErrorStyle.Stop;
        public List<(string? SheetName, CellRangeAddress Range)> ExplicitRanges { get; } = [];
    }

    private static (DataValidationType Type, DataValidationOperator Operator, string? F1, string? F2) ParseOdsValidationCondition(string? cond)
    {
        if (string.IsNullOrWhiteSpace(cond))
            return (DataValidationType.None, DataValidationOperator.Between, null, null);

        if (cond.Contains("cell-content-is-in-list", StringComparison.OrdinalIgnoreCase))
        {
            int start = cond.IndexOf('(');
            int end = cond.LastIndexOf(')');
            string? f1 = (start >= 0 && end > start) ? cond.Substring(start + 1, end - start - 1) : null;
            return (DataValidationType.List, DataValidationOperator.Between, f1, null);
        }

        DataValidationType valType = DataValidationType.None;
        if (cond.Contains("whole-number", StringComparison.OrdinalIgnoreCase))
            valType = DataValidationType.WholeNumber;
        else if (cond.Contains("decimal", StringComparison.OrdinalIgnoreCase))
            valType = DataValidationType.Decimal;
        else if (cond.Contains("date", StringComparison.OrdinalIgnoreCase))
            valType = DataValidationType.Date;
        else if (cond.Contains("text-length", StringComparison.OrdinalIgnoreCase))
            valType = DataValidationType.TextLength;
        else
            valType = DataValidationType.Custom;

        DataValidationOperator op = DataValidationOperator.Between;
        string? f1Val = null, f2Val = null;

        if (cond.Contains("not-between", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.NotBetween;
            ExtractTwoArgs(cond, "not-between", out f1Val, out f2Val);
        }
        else if (cond.Contains("between", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.Between;
            ExtractTwoArgs(cond, "between", out f1Val, out f2Val);
        }
        else if (cond.Contains("not-equal", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.NotEqual;
            ExtractOneArg(cond, "not-equal", out f1Val);
        }
        else if (cond.Contains("equal", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.Equal;
            ExtractOneArg(cond, "equal", out f1Val);
        }
        else if (cond.Contains("greater-than-or-equal", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.GreaterThanOrEqual;
            ExtractOneArg(cond, "greater-than-or-equal", out f1Val);
        }
        else if (cond.Contains("greater-than", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.GreaterThan;
            ExtractOneArg(cond, "greater-than", out f1Val);
        }
        else if (cond.Contains("less-than-or-equal", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.LessThanOrEqual;
            ExtractOneArg(cond, "less-than-or-equal", out f1Val);
        }
        else if (cond.Contains("less-than", StringComparison.OrdinalIgnoreCase))
        {
            op = DataValidationOperator.LessThan;
            ExtractOneArg(cond, "less-than", out f1Val);
        }

        return (valType, op, f1Val, f2Val);
    }

    private static void ExtractTwoArgs(string text, string keyword, out string? a, out string? b)
    {
        a = null; b = null;
        int idx = text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return;
        int start = text.IndexOf('(', idx);
        int end = text.IndexOf(')', start >= 0 ? start : idx);
        if (start >= 0 && end > start)
        {
            string inside = text.Substring(start + 1, end - start - 1);
            string[] parts = inside.Split(',', 2);
            a = parts[0].Trim();
            if (parts.Length > 1) b = parts[1].Trim();
        }
    }

    private static void ExtractOneArg(string text, string keyword, out string? a)
    {
        a = null;
        int idx = text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return;
        int start = text.IndexOf('(', idx);
        int end = text.IndexOf(')', start >= 0 ? start : idx);
        if (start >= 0 && end > start)
            a = text.Substring(start + 1, end - start - 1).Trim();
    }
}
