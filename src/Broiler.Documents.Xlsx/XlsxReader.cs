using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Packaging;
using Broiler.Documents.SpreadsheetInterop;

namespace Broiler.Documents.Xlsx;

internal static class XlsxReader
{
    private const int MaxWorksheetRows = 1_048_576;
    private const int MaxWorksheetColumns = 16_384;

    public static XlsxReadResult Read(Stream stream, DocumentReadOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<DocumentDiagnostic>();
        var diagnosticOnce = new HashSet<string>(StringComparer.Ordinal);

        MemoryStream? bufferedStream = null;
        if (stream.CanSeek)
        {
            long remaining = stream.Length - stream.Position;
            if (remaining > options.Limits.MaxDocumentBytes)
            {
                throw new DocumentLimitExceededException(
                    $"Document size {remaining} bytes exceeds limit of {options.Limits.MaxDocumentBytes} bytes.");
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
            diagnostics.Add(DocumentDiagnostic.Error(XlsxDiagnosticCodes.Corrupt, "Failed to open XLSX package: " + ex.Message));
            return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
        }

        using (archive)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 1. Locate workbook part from _rels/.rels
            string? workbookPartPath = OpcPackage.FindMainPartPath(
                archive,
                XlsxNamespaces.OfficeDocumentRelationship,
                "xl/workbook.xml",
                options.Limits,
                diagnostics,
                XlsxDiagnosticCodes.RelationshipsInvalid,
                mapRelationshipType: OpcStrict.ToTransitional);
            if (workbookPartPath is null)
            {
                diagnostics.Add(DocumentDiagnostic.Error(XlsxDiagnosticCodes.MissingWorkbook, "Package contains no workbook part."));
                return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            ZipArchiveEntry? workbookEntry = OpcPackage.FindEntry(archive, workbookPartPath);
            if (workbookEntry is null)
            {
                diagnostics.Add(DocumentDiagnostic.Error(XlsxDiagnosticCodes.MissingWorkbook, $"Workbook part '{workbookPartPath}' not found in package."));
                return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            XDocument? workbookXml = LoadPart(workbookEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.WorkbookXmlInvalid, "Workbook XML");
            if (workbookXml?.Root is null)
            {
                return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            // 2. Read workbook relationships
            string workbookBaseDir = OpcPackage.BasePartDirectory(workbookPartPath);
            string workbookRelsPath = OpcPackage.RelationshipsPartPath(workbookPartPath);
            OpcRelationships workbookRels = OpcPackage.ReadRelationships(
                archive,
                workbookRelsPath,
                workbookBaseDir,
                options.Limits,
                diagnostics,
                XlsxDiagnosticCodes.RelationshipsInvalid,
                mapRelationshipType: OpcStrict.ToTransitional,
                inferExternalFromScheme: true);

            // 3. Read shared strings
            var sharedStrings = new List<string>();
            string? sharedStringsRelTarget = workbookRels.FirstTargetOrDefault(r => r.Type.EndsWith("/sharedStrings", StringComparison.OrdinalIgnoreCase));
            if (sharedStringsRelTarget is not null)
            {
                ZipArchiveEntry? sstEntry = OpcPackage.FindEntry(archive, sharedStringsRelTarget);
                if (sstEntry is not null)
                {
                    XDocument? sstXml = LoadPart(sstEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.SharedStringsInvalid, "Shared Strings");
                    if (sstXml?.Root is not null)
                    {
                        int sstCount = 0;
                        foreach (XElement si in sstXml.Root.Elements(XlsxNamespaces.Spreadsheet + "si"))
                        {
                            if ((++sstCount & 255) == 0)
                                cancellationToken.ThrowIfCancellationRequested();
                            sharedStrings.Add(ExtractStringFromSi(si));
                        }
                    }
                }
            }

            // 4. Read styles & number formats
            string? themeTarget = workbookRels.FirstTargetOrDefault(r => r.Type.EndsWith("/theme", StringComparison.OrdinalIgnoreCase));
            XElement? theme = themeTarget is not null && OpcPackage.FindEntry(archive, themeTarget) is { } themeEntry
                ? LoadPart(themeEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.StylesInvalid, "Theme")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "clrScheme")
                : null;
            double digitWidth = SpreadsheetColumnWidth.DefaultMaximumDigitWidth;
            InlineStyle workbookFont = InlineStyle.Default;
            var customFormats = new Dictionary<int, string>();
            var cellStyles = new List<(int NumberFormatId, BColor Fill, CellVerticalAlignment Vertical, TextAlignment? Horizontal, InlineStyle Font, CellBorders Borders, bool WrapText)>();
            var dxfStyles = new List<ConditionalFormatStyle>();
            string? stylesRelTarget = workbookRels.FirstTargetOrDefault(r => r.Type.EndsWith("/styles", StringComparison.OrdinalIgnoreCase));
            if (stylesRelTarget is not null)
            {
                ZipArchiveEntry? stylesEntry = OpcPackage.FindEntry(archive, stylesRelTarget);
                if (stylesEntry is not null)
                {
                    XDocument? stylesXml = LoadPart(stylesEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.StylesInvalid, "Styles");
                    if (stylesXml?.Root is not null)
                    {
                        XElement? numFmts = stylesXml.Root.Element(XlsxNamespaces.Spreadsheet + "numFmts");
                        if (numFmts is not null)
                        {
                            foreach (XElement nf in numFmts.Elements(XlsxNamespaces.Spreadsheet + "numFmt"))
                            {
                                if (int.TryParse((string?)nf.Attribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                                {
                                    string? code = (string?)nf.Attribute("formatCode");
                                    if (!string.IsNullOrEmpty(code))
                                        customFormats[id] = code;
                                }
                            }
                        }

                        XNamespace ns = XlsxNamespaces.Spreadsheet;
                        XElement? indexed = stylesXml.Root.Element(ns + "colors")?.Element(ns + "indexedColors");
                        var fills = new List<BColor>();
                        foreach (XElement fill in stylesXml.Root.Element(ns + "fills")?.Elements(ns + "fill") ?? [])
                        {
                            XElement? pattern = fill.Element(ns + "patternFill");
                            fills.Add((string?)pattern?.Attribute("patternType") == "solid"
                                ? XlsxCellAppearance.ReadColor(pattern?.Element(ns + "fgColor"), theme, indexed)
                                : default);
                        }

                        InlineStyle[] fonts = [.. (stylesXml.Root.Element(ns + "fonts")?.Elements(ns + "font") ?? [])
                            .Select(font => XlsxCellAppearance.ReadFont(font, theme, indexed))];
                        CellBorders[] borders = [.. (stylesXml.Root.Element(ns + "borders")?.Elements(ns + "border") ?? [])
                            .Select(border => XlsxCellAppearance.ReadBorders(border, theme, indexed))];

                        string? normalFontId = (string?)stylesXml.Root.Element(ns + "cellStyleXfs")?
                            .Elements(ns + "xf").FirstOrDefault()?.Attribute("fontId");
                        int.TryParse(normalFontId, out int normalFont);
                        if ((uint)normalFont < (uint)fonts.Length)
                        {
                            workbookFont = InlineStyle.Default with { FontFamily = fonts[normalFont].FontFamily, FontSize = fonts[normalFont].FontSize };
                            digitWidth = SpreadsheetColumnWidth.DigitWidth(workbookFont.FontFamily, workbookFont.FontSize);
                        }

                        XElement? cellXfs = stylesXml.Root.Element(XlsxNamespaces.Spreadsheet + "cellXfs");
                        if (cellXfs is not null)
                        {
                            foreach (XElement xf in cellXfs.Elements(XlsxNamespaces.Spreadsheet + "xf"))
                            {
                                int numFmtId = 0;
                                if (int.TryParse((string?)xf.Attribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedId))
                                    numFmtId = parsedId;
                                int.TryParse((string?)xf.Attribute("fillId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fillId);
                                bool applyAlignment = (string?)xf.Attribute("applyAlignment") is not ("0" or "false");
                                XElement? alignElem = applyAlignment ? xf.Element(ns + "alignment") : null;
                                var vertical = (string?)alignElem?.Attribute("vertical") switch
                                {
                                    "center" => CellVerticalAlignment.Center,
                                    "bottom" => CellVerticalAlignment.Bottom,
                                    _ => CellVerticalAlignment.Top,
                                };
                                TextAlignment? horizontal = (string?)alignElem?.Attribute("horizontal") switch
                                {
                                    "left" => TextAlignment.Left,
                                    "center" or "centerContinuous" => TextAlignment.Center,
                                    "right" => TextAlignment.Right,
                                    "justify" or "distributed" => TextAlignment.Justify,
                                    _ => null,
                                };
                                bool wrapText = (string?)alignElem?.Attribute("wrapText") is "1" or "true";
                                int.TryParse((string?)xf.Attribute("fontId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fontId);
                                int.TryParse((string?)xf.Attribute("borderId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int borderId);
                                cellStyles.Add((numFmtId, (uint)fillId < (uint)fills.Count ? fills[fillId] : default, vertical,
                                    horizontal, (uint)fontId < (uint)fonts.Length ? fonts[fontId] : default,
                                    (uint)borderId < (uint)borders.Length ? borders[borderId] : default, wrapText));
                            }
                        }

                        XElement? dxfsElem = stylesXml.Root.Element(ns + "dxfs");
                        if (dxfsElem is not null)
                        {
                            foreach (XElement dxf in dxfsElem.Elements(ns + "dxf"))
                            {
                                bool? bold = null;
                                bool? italic = null;
                                bool? underline = null;
                                bool? strikethrough = null;
                                BColor? foreground = null;
                                XElement? fontElem = dxf.Element(ns + "font");
                                if (fontElem is not null)
                                {
                                    if (fontElem.Element(ns + "b") is { } b)
                                        bold = (string?)b.Attribute("val") is not ("0" or "false");
                                    if (fontElem.Element(ns + "i") is { } i)
                                        italic = (string?)i.Attribute("val") is not ("0" or "false");
                                    if (fontElem.Element(ns + "u") is { } u)
                                        underline = (string?)u.Attribute("val") is not ("0" or "false" or "none");
                                    if (fontElem.Element(ns + "strike") is { } s)
                                        strikethrough = (string?)s.Attribute("val") is not ("0" or "false");
                                    if (fontElem.Element(ns + "color") is { } c)
                                    {
                                        var clr = XlsxCellAppearance.ReadColor(c, theme, indexed);
                                        if (clr.A > 0) foreground = clr;
                                    }
                                }

                                BColor? shading = null;
                                XElement? fillElem = dxf.Element(ns + "fill");
                                if (fillElem is not null)
                                {
                                    XElement? pattern = fillElem.Element(ns + "patternFill");
                                    if (pattern is not null)
                                    {
                                        var fillClr = XlsxCellAppearance.ReadColor(pattern.Element(ns + "bgColor") ?? pattern.Element(ns + "fgColor"), theme, indexed);
                                        if (fillClr.A > 0)
                                            shading = fillClr;
                                    }
                                }

                                CellBorders? dxfBorders = null;
                                XElement? borderElem = dxf.Element(ns + "border");
                                if (borderElem is not null)
                                {
                                    dxfBorders = XlsxCellAppearance.ReadBorders(borderElem, theme, indexed);
                                }

                                dxfStyles.Add(new ConditionalFormatStyle(shading, foreground, bold, italic, underline, strikethrough, dxfBorders));
                            }
                        }
                    }
                }
            }

            // 5. Read sheets listed in workbook.xml
            var sheets = new List<SpreadsheetWorksheet>();
            int declaredSheetCount = 0;
            int skippedSheetCount = 0;
            var blankRows = new SpreadsheetBlankRows(options.Limits.MaxParagraphCount);
            var documentSheets = new List<SpreadsheetWorksheet>();
            var pages = new List<SheetPage>();
            bool scaled = false;
            bool headerPicture = false;
            XElement? sheetsElem = workbookXml.Root.Element(XlsxNamespaces.Spreadsheet + "sheets");
            bool use1904 = (string?)workbookXml.Root.Element(XlsxNamespaces.Spreadsheet + "workbookPr")?
                .Attribute("date1904") is "1" or "true";
            if (sheetsElem is not null)
            {
                foreach (XElement sheetElem in sheetsElem.Elements(XlsxNamespaces.Spreadsheet + "sheet"))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    declaredSheetCount++;
                    string sheetName = (string?)sheetElem.Attribute("name") ?? $"Sheet{declaredSheetCount}";
                    string? relId = (string?)sheetElem.Attribute(XlsxNamespaces.Relationships + "id");
                    if (string.IsNullOrEmpty(relId))
                    {
                        skippedSheetCount++;
                        diagnostics.Add(DocumentDiagnostic.Error(
                            XlsxDiagnosticCodes.MissingWorksheet,
                            $"Worksheet '{sheetName}' has no relationship identifier and was skipped."));
                        continue;
                    }

                    if (!workbookRels.TryGet(relId, out OpcRelationship? wbRel) || wbRel is null || wbRel.TargetModeExternal || string.IsNullOrEmpty(wbRel.Target))
                    {
                        skippedSheetCount++;
                        diagnostics.Add(DocumentDiagnostic.Error(
                            XlsxDiagnosticCodes.MissingWorksheet,
                            $"Worksheet '{sheetName}' relationship '{relId}' could not be resolved and was skipped."));
                        continue;
                    }

                    string sheetPartTarget = wbRel.Target;
                    ZipArchiveEntry? sheetEntry = OpcPackage.FindEntry(archive, sheetPartTarget);
                    if (sheetEntry is null)
                    {
                        skippedSheetCount++;
                        diagnostics.Add(DocumentDiagnostic.Error(
                            XlsxDiagnosticCodes.MissingWorksheet,
                            $"Worksheet '{sheetName}' part '{sheetPartTarget}' was not found in the package and was skipped."));
                        continue;
                    }

                    XDocument? sheetXml = LoadPart(sheetEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.SheetXmlInvalid, $"Worksheet {sheetName}");
                    if (sheetXml?.Root is null)
                    {
                        skippedSheetCount++;
                        continue;
                    }

                    string sheetBaseDir = OpcPackage.BasePartDirectory(sheetPartTarget);
                    string sheetRelsPath = OpcPackage.RelationshipsPartPath(sheetPartTarget);
                    OpcRelationships sheetRels = OpcPackage.ReadRelationships(
                        archive,
                        sheetRelsPath,
                        sheetBaseDir,
                        options.Limits,
                        diagnostics,
                        XlsxDiagnosticCodes.RelationshipsInvalid,
                        mapRelationshipType: OpcStrict.ToTransitional,
                        inferExternalFromScheme: true);

                    string? commentsTarget = sheetRels.FirstTargetOrDefault(
                        r => r.Type.Equals(XlsxNamespaces.CommentsRelationship, StringComparison.OrdinalIgnoreCase)
                             || r.Type.EndsWith("/comments", StringComparison.OrdinalIgnoreCase));
                    ZipArchiveEntry? commEntry = (commentsTarget is not null ? OpcPackage.FindEntry(archive, commentsTarget) : null)
                        ?? OpcPackage.FindEntry(archive, $"xl/comments{declaredSheetCount}.xml")
                        ?? OpcPackage.FindEntry(archive, $"comments{declaredSheetCount}.xml");
                    var sheetNotes = new Dictionary<CellAddress, CellNote>();
                    if (commEntry is not null)
                    {
                        XDocument? commentsXml = LoadPart(commEntry, options.Limits, diagnostics, XlsxDiagnosticCodes.SheetXmlInvalid, $"Comments {sheetName}");
                        if (commentsXml?.Root is not null)
                        {
                            var authorsList = commentsXml.Root.Element(XlsxNamespaces.Spreadsheet + "authors")?.Elements(XlsxNamespaces.Spreadsheet + "author").Select(a => a.Value).ToList() ?? [];
                            XElement? commentListElem = commentsXml.Root.Element(XlsxNamespaces.Spreadsheet + "commentList");
                            if (commentListElem is not null)
                            {
                                foreach (XElement c in commentListElem.Elements(XlsxNamespaces.Spreadsheet + "comment"))
                                {
                                    string? refAttr = (string?)c.Attribute("ref");
                                    if (!string.IsNullOrEmpty(refAttr) && CellAddress.TryParse(refAttr, out CellAddress addr))
                                    {
                                        int.TryParse((string?)c.Attribute("authorId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int authorId);
                                        string? author = (authorId >= 0 && authorId < authorsList.Count) ? authorsList[authorId] : null;
                                        XElement? textElem = c.Element(XlsxNamespaces.Spreadsheet + "text");
                                        string noteText = textElem is not null ? string.Concat(textElem.Descendants(XlsxNamespaces.Spreadsheet + "t").Select(t => t.Value)) : string.Empty;
                                        sheetNotes[addr] = new CellNote(noteText, author);
                                    }
                                }
                            }
                        }
                    }

                    var sheetHyperlinks = new Dictionary<CellAddress, CellHyperlink>();
                    XElement? hyperlinksElem = sheetXml.Root.Element(XlsxNamespaces.Spreadsheet + "hyperlinks");
                    if (hyperlinksElem is not null)
                    {
                        foreach (XElement hl in hyperlinksElem.Elements(XlsxNamespaces.Spreadsheet + "hyperlink"))
                        {
                            string? refAttr = (string?)hl.Attribute("ref");
                            if (string.IsNullOrEmpty(refAttr) || !CellAddress.TryParse(refAttr, out CellAddress addr))
                                continue;

                            string? rId = (string?)hl.Attribute(XlsxNamespaces.Relationships + "id")
                                ?? (string?)hl.Attribute("id");
                            string? location = (string?)hl.Attribute("location");
                            string? tooltip = (string?)hl.Attribute("tooltip");
                            string? target = null;
                            if (!string.IsNullOrEmpty(rId) && sheetRels.TryGet(rId, out OpcRelationship? hlRel))
                            {
                                target = hlRel!.Target;
                            }
                            if (string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(location))
                            {
                                target = location;
                            }
                            if (SpreadsheetHyperlinks.IsAllowedTarget(target))
                            {
                                sheetHyperlinks[addr] = new CellHyperlink(target!, tooltip);
                            }
                        }
                    }

                    SpreadsheetWorksheet sheet = ReadWorksheet(
                        sheetName,
                        sheetXml.Root,
                        sharedStrings,
                        cellStyles,
                        customFormats,
                        use1904,
                        digitWidth,
                        diagnostics,
                        diagnosticOnce,
                        cancellationToken,
                        dxfStyles,
                        sheetNotes,
                        sheetHyperlinks);
                    sheets.Add(sheet);
                    documentSheets.Add(blankRows.Fill(sheet, BlankRowsOf(sheetXml.Root)));
                    pages.Add(XlsxPageSetup.Read(sheetXml.Root, sheetName, workbookFont, theme, ref headerPicture));
                    scaled |= XlsxPageSetup.IsScaled(sheetXml.Root);
                }
            }

            if (declaredSheetCount > 0 && sheets.Count == 0)
            {
                return new XlsxReadResult(RichTextDocument.Empty, new SpreadsheetWorkbook([]), diagnostics, DocumentResultStatus.Rejected);
            }

            if (sheets.Count == 0)
            {
                sheets.Add(new SpreadsheetWorksheet("Sheet1", []));
                documentSheets.AddRange(sheets);
                pages.Add(SheetPage.Unstated);
            }

            if (scaled)
                diagnostics.Add(DocumentDiagnostic.Warning(XlsxDiagnosticCodes.PageScale,
                    "A sheet is printed smaller or larger than it is, or made to fit its pages. That was left out."));
            if (headerPicture)
                diagnostics.Add(DocumentDiagnostic.Warning(XlsxDiagnosticCodes.HeaderContent, "A picture in a header or footer was left out."));
            if (blankRows.LeftOut)
                diagnostics.Add(DocumentDiagnostic.Warning(XlsxDiagnosticCodes.BlankRowLimit, SpreadsheetBlankRows.LeftOutMessage));

            var workbook = new SpreadsheetWorkbook(sheets);
            RichTextDocument document = SheetPage.Apply(new SpreadsheetWorkbook(documentSheets).ToRichTextDocument(), pages, always: false);

            DocumentResultStatus status = skippedSheetCount > 0 || diagnostics.Exists(diagnostic => diagnostic.Severity != DocumentDiagnosticSeverity.Info)
                ? DocumentResultStatus.Partial
                : DocumentResultStatus.Success;
            return new XlsxReadResult(document, workbook, diagnostics, status);
        }
    }

    /// <summary>
    /// Loads a part with any ISO/IEC 29500 Strict namespace renamed to its
    /// Transitional equivalent, the name the reader asks for.
    /// </summary>
    private static XDocument? LoadPart(
        ZipArchiveEntry entry, DocumentLimits limits, List<DocumentDiagnostic> diagnostics, string diagnosticCode, string description)
    {
        XDocument? xml = DocumentPackage.LoadEntryXml(entry, limits.MaxBinBytes, diagnostics, diagnosticCode, description);
        if (xml is not null && OpcStrict.Normalize(xml) && !diagnostics.Exists(diagnostic => diagnostic.Code == XlsxDiagnosticCodes.Strict))
        {
            diagnostics.Add(DocumentDiagnostic.Info(XlsxDiagnosticCodes.Strict,
                "The package uses the ISO/IEC 29500 Strict namespaces; they were read as their Transitional equivalents."));
        }

        return xml;
    }

    /// <summary>Makes the rows a worksheet leaves out, which <c>zeroHeight</c> hides.</summary>
    private static Func<int, SpreadsheetRow> BlankRowsOf(XElement worksheetRoot)
    {
        bool hidden = (string?)worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "sheetFormatPr")?.Attribute("zeroHeight") is "1" or "true";
        return index => new SpreadsheetRow(index, [], hidden: hidden);
    }

    private static SpreadsheetWorksheet ReadWorksheet(
        string sheetName,
        XElement worksheetRoot,
        IReadOnlyList<string> sharedStrings,
        IReadOnlyList<(int NumberFormatId, BColor Fill, CellVerticalAlignment Vertical, TextAlignment? Horizontal, InlineStyle Font, CellBorders Borders, bool WrapText)> cellStyles,
        IReadOnlyDictionary<int, string> customFormats,
        bool use1904,
        double digitWidth,
        List<DocumentDiagnostic> diagnostics,
        HashSet<string> diagnosticOnce,
        CancellationToken cancellationToken,
        IReadOnlyList<ConditionalFormatStyle>? dxfStyles = null,
        IReadOnlyDictionary<CellAddress, CellNote>? sheetNotes = null,
        IReadOnlyDictionary<CellAddress, CellHyperlink>? sheetHyperlinks = null)
    {
        // Parse sheetPr (summary directions)
        bool summaryBelow = true;
        bool summaryRight = true;
        XElement? sheetPr = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "sheetPr");
        if (sheetPr is not null)
        {
            XElement? outlinePr = sheetPr.Element(XlsxNamespaces.Spreadsheet + "outlinePr");
            if (outlinePr is not null)
            {
                if ((string?)outlinePr.Attribute("summaryBelow") is "0" or "false")
                    summaryBelow = false;
                if ((string?)outlinePr.Attribute("summaryRight") is "0" or "false")
                    summaryRight = false;
            }
        }

        // Parse column widths and outline properties
        var columnWidths = new List<double>();
        var columns = new List<SpreadsheetColumn>();
        XElement? format = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "sheetFormatPr");
        bool statesDefaultWidth = double.TryParse((string?)format?.Attribute("defaultColWidth"),
            NumberStyles.Float, CultureInfo.InvariantCulture, out double defaultWidth) && double.IsFinite(defaultWidth);
        double defaultColumnWidth = statesDefaultWidth
            ? XlsxColumnWidth.ToPoints(defaultWidth, digitWidth)
            : int.TryParse((string?)format?.Attribute("baseColWidth"), NumberStyles.None, CultureInfo.InvariantCulture, out int characters) && characters is > 0 and <= 255
                ? SpreadsheetColumnWidth.Default(digitWidth, characters)
                : SpreadsheetColumnWidth.Default(digitWidth);
        XElement? colsElem = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "cols");
        if (colsElem is not null)
        {
            foreach (XElement col in colsElem.Elements(XlsxNamespaces.Spreadsheet + "col"))
            {
                if (int.TryParse((string?)col.Attribute("min"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int min) &&
                    int.TryParse((string?)col.Attribute("max"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int max)
                    && min >= 1 && max >= min && max <= MaxWorksheetColumns)
                {
                    double? ptWidth = null;
                    bool colHidden = (string?)col.Attribute("hidden") is "1" or "true";
                    if (double.TryParse((string?)col.Attribute("width"), NumberStyles.Float, CultureInfo.InvariantCulture, out double width)
                        && double.IsFinite(width))
                    {
                        ptWidth = XlsxColumnWidth.ToPoints(width, digitWidth);
                        // Excel shows nothing of a column that is 0 wide. It is a hidden one of the usual
                        // width here, since an ODS has no width of 0.
                        if (ptWidth == 0)
                        {
                            colHidden = true;
                            ptWidth = defaultColumnWidth > 0 ? defaultColumnWidth : SpreadsheetColumnWidth.Default(digitWidth);
                        }

                        while (columnWidths.Count < max)
                            columnWidths.Add(defaultColumnWidth);
                        for (int c = min - 1; c < max; c++)
                            columnWidths[c] = ptWidth.Value;
                    }

                    int colOutline = 0;
                    if (int.TryParse((string?)col.Attribute("outlineLevel"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedOl))
                        colOutline = parsedOl;
                    bool colCollapsed = (string?)col.Attribute("collapsed") is "1" or "true";

                    for (int c = min - 1; c <= max - 1; c++)
                    {
                        columns.Add(new SpreadsheetColumn(c, ptWidth, colHidden, colOutline, colCollapsed));
                    }
                }
            }
        }

        // Parse merged cells
        var mergeMap = new Dictionary<CellAddress, (int ColSpan, int RowSpan)>();
        var mergeEvents = new List<MergeEvent>();
        XElement? mergeCellsElem = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "mergeCells");
        if (mergeCellsElem is not null)
        {
            foreach (XElement mergeCell in mergeCellsElem.Elements(XlsxNamespaces.Spreadsheet + "mergeCell"))
            {
                string? refAttr = (string?)mergeCell.Attribute("ref");
                if (!TryParseMergeRange(refAttr.AsSpan(), out CellRangeAddress range))
                    continue;

                mergeMap[range.Start] = (range.EndCol - range.StartCol + 1, range.EndRow - range.StartRow + 1);

                // Split the range around its anchor. Another range can still cover that cell.
                if (range.StartCol < range.EndCol)
                    AddMergeEvents(mergeEvents, range.StartRow, range.StartRow, range.StartCol + 1, range.EndCol);
                if (range.StartRow < range.EndRow)
                    AddMergeEvents(mergeEvents, range.StartRow + 1, range.EndRow, range.StartCol, range.EndCol);
            }
        }

        // Parse rows and cells
        var sequentialRows = new List<SpreadsheetRow>();
        SpreadsheetRow[]? rowsInSourceOrder = null;
        XElement? sheetData = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "sheetData");
        if (sheetData is not null)
        {
            var rowList = EnumerateWorksheetRows(sheetData).ToArray();
            var sharedMasters = CollectSharedFormulaMasters(rowList);

            IEnumerable<(XElement Element, int RowIndex, int Ordinal)> rowElements = rowList;
            MergeCoverage? mergeCoverage = null;
            if (mergeEvents.Count > 0)
            {
                mergeCoverage = new MergeCoverage(mergeEvents);
                var orderedRows = (ValueTuple<XElement, int, int>[])rowList.Clone();
                rowsInSourceOrder = new SpreadsheetRow[orderedRows.Length];
                Array.Sort(orderedRows, static (left, right) =>
                {
                    int compare = left.Item2.CompareTo(right.Item2);
                    return compare == 0 ? left.Item3.CompareTo(right.Item3) : compare;
                });
                rowElements = orderedRows;
            }

            int rowCounter = 0;
            foreach (var (rowElem, rowIndex, ordinal) in rowElements)
            {
                if ((++rowCounter & 63) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                mergeCoverage?.AdvanceToRow(rowIndex);

                double? height = null;
                if (double.TryParse((string?)rowElem.Attribute("ht"), NumberStyles.Float, CultureInfo.InvariantCulture, out double h))
                    height = h;

                bool hidden = false;
                string? hiddenAttr = (string?)rowElem.Attribute("hidden");
                if (hiddenAttr is "1" or "true")
                    hidden = true;

                int rowOutline = 0;
                if (int.TryParse((string?)rowElem.Attribute("outlineLevel"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRol))
                    rowOutline = parsedRol;
                bool rowCollapsed = (string?)rowElem.Attribute("collapsed") is "1" or "true";

                var cells = new List<SpreadsheetCell>();
                int currentSeqCol = 0;

                foreach (XElement cElem in rowElem.Elements(XlsxNamespaces.Spreadsheet + "c"))
                {
                    int colIndex = currentSeqCol;
                    string? rAttr = (string?)cElem.Attribute("r");
                    if (!string.IsNullOrEmpty(rAttr) && CellAddress.TryParse(rAttr, out CellAddress addr))
                    {
                        colIndex = addr.Column;
                    }
                    currentSeqCol = colIndex + 1;

                    var cellAddr = new CellAddress(rowIndex, colIndex);
                    if (mergeCoverage?.ContainsColumn(colIndex) == true)
                        continue;

                    string? formula = null;
                    XElement? fElem = cElem.Element(XlsxNamespaces.Spreadsheet + "f");
                    if (fElem is not null)
                    {
                        string? fType = (string?)fElem.Attribute("t");
                        if (!string.IsNullOrWhiteSpace(fElem.Value))
                        {
                            string fVal = fElem.Value.Trim();
                            formula = fVal.StartsWith('=') ? fVal : "=" + fVal;
                        }
                        else if (string.Equals(fType, "shared", StringComparison.OrdinalIgnoreCase))
                        {
                            if (int.TryParse((string?)fElem.Attribute("si"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int si) &&
                                sharedMasters.TryGetValue(si, out var master))
                            {
                                formula = TranslateSharedFormula(master.Formula, rowIndex - master.Address.Row, colIndex - master.Address.Column);
                            }
                            else
                            {
                                string diagKey = $"{XlsxDiagnosticCodes.SharedFormulaInvalid}:{sheetName}";
                                if (diagnosticOnce.Add(diagKey))
                                {
                                    diagnostics.Add(DocumentDiagnostic.Warning(
                                        XlsxDiagnosticCodes.SharedFormulaInvalid,
                                        $"Worksheet '{sheetName}' contains a shared formula follower with no matching master definition; cached values were retained."));
                                }
                            }
                        }
                    }

                    string? typeAttr = (string?)cElem.Attribute("t");
                    string? valStr = cElem.Element(XlsxNamespaces.Spreadsheet + "v")?.Value;
                    bool statesDate = false;
                    if (typeAttr == "d" && XlsxDateValue.TryRead(valStr, out double dateSerial))
                    {
                        statesDate = true;
                        valStr = dateSerial.ToString("R", CultureInfo.InvariantCulture);
                    }

                    int styleIdx = 0;
                    if (int.TryParse((string?)cElem.Attribute("s"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                        styleIdx = s;

                    var (numFmtId, fill, vertical, horizontal, font, borders, wrapText) = (uint)styleIdx < (uint)cellStyles.Count ? cellStyles[styleIdx] : default;
                    string? formatCode = customFormats.TryGetValue(numFmtId, out string? customCode)
                        ? customCode
                        : SpreadsheetNumberFormats.ResolveBuiltIn(numFmtId, includeGeneral: true);

                    CellValue cellVal;
                    string cachedText;

                    if (typeAttr == "s" && int.TryParse(valStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sstIdx) && sstIdx >= 0 && sstIdx < sharedStrings.Count)
                    {
                        string strVal = sharedStrings[sstIdx];
                        cellVal = CellValue.FromText(strVal);
                        cachedText = strVal;
                    }
                    else if (typeAttr == "inlineStr")
                    {
                        XElement? isElem = cElem.Element(XlsxNamespaces.Spreadsheet + "is");
                        string strVal = isElem is not null ? ExtractStringFromSi(isElem) : string.Empty;
                        cellVal = CellValue.FromText(strVal);
                        cachedText = strVal;
                    }
                    else if (typeAttr == "b")
                    {
                        bool b = valStr == "1" || string.Equals(valStr, "true", StringComparison.OrdinalIgnoreCase);
                        cellVal = CellValue.FromBoolean(b);
                        cachedText = b ? "TRUE" : "FALSE";
                    }
                    else if (typeAttr == "e")
                    {
                        // The model has no name for #NULL!. An unknown error is #N/A, as in LibreOffice.
                        cellVal = CellValue.FromError(
                            string.IsNullOrEmpty(valStr) ? FormulaError.Syntax :
                            FormulaErrorExtensions.TryParse(valStr, out FormulaError known) ? known :
                            valStr == "#NULL!" ? FormulaError.None : FormulaError.NA);
                        cachedText = valStr ?? "#ERROR!";
                    }
                    else if (typeAttr == "str")
                    {
                        string strVal = valStr ?? string.Empty;
                        cellVal = CellValue.FromText(strVal);
                        cachedText = strVal;
                    }
                    else if (!string.IsNullOrEmpty(valStr) && double.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double numVal))
                    {
                        cellVal = CellValue.FromNumber(numVal);
                        if (SpreadsheetNumberFormats.HasCalendarDate(numFmtId, formatCode))
                        {
                            if (use1904 && !statesDate)
                            {
                                // Normalize to the model's 1900 system before any export.
                                cellVal = CellValue.FromNumber(SpreadsheetNumberFormats.Normalize1904Serial(numVal));
                            }

                            if (cellVal.Number is >= 60 and < 61)
                            {
                                cachedText = cellVal.Format();
                            }
                            else
                            {
                                DateTime dt = CellDateSerial.FromSerial(SpreadsheetNumberFormats.ToShow(cellVal.Number));
                                if (dt == DateTime.MinValue || dt == DateTime.MaxValue)
                                {
                                    cachedText = cellVal.Format();
                                }
                                else
                                {
                                    bool hasClock = numFmtId == 22 || (!string.IsNullOrEmpty(formatCode) && SpreadsheetNumberFormats.AnalyzeFormat(formatCode).Clock);
                                    bool hasSeconds = hasClock && (dt.Second != 0 || HasSecondToken(formatCode));
                                    cachedText = dt.ToString(
                                        !hasClock ? "yyyy-MM-dd" : (hasSeconds ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm"),
                                        CultureInfo.InvariantCulture);
                                }
                            }
                        }
                        else if (SpreadsheetNumberFormats.IsDateOrTimeFormat(numFmtId, formatCode))
                        {
                            cachedText = CellNumberFormatter.Format(
                                CellValue.FromNumber(SpreadsheetNumberFormats.ToShow(cellVal.Number)), formatCode).Text;
                        }
                        else
                        {
                            cachedText = valStr;
                        }
                    }
                    else
                    {
                        cellVal = string.IsNullOrEmpty(valStr) ? CellValue.Empty : CellValue.FromText(valStr);
                        cachedText = valStr ?? string.Empty;
                    }

                    TextAlignment resolvedHorizontal = horizontal ?? (
                        cellVal.IsNumber ? TextAlignment.Right :
                        cellVal.IsBoolean || cellVal.IsError ? TextAlignment.Center :
                        TextAlignment.Left);

                    int colSpan = 1;
                    int rowSpan = 1;
                    if (mergeMap.TryGetValue(cellAddr, out var span))
                    {
                        colSpan = span.ColSpan;
                        rowSpan = span.RowSpan;
                    }

                    CellHyperlink? hyperlink = sheetHyperlinks is not null && sheetHyperlinks.TryGetValue(cellAddr, out var sh) ? sh : null;
                    if (hyperlink is not null)
                        font = SpreadsheetHyperlinks.ApplyDefaultLinkStyle(font, hyperlink);

                    cells.Add(new SpreadsheetCell(
                        cellAddr,
                        cellVal,
                        formula: formula,
                        numberFormat: formatCode,
                        cachedText: cachedText,
                        columnSpan: colSpan,
                        rowSpan: rowSpan,
                        shading: fill)
                    {
                        VerticalAlignment = vertical,
                        Alignment = resolvedHorizontal,
                        WrapText = wrapText,
                        Font = font,
                        Borders = borders,
                        Note = sheetNotes is not null && sheetNotes.TryGetValue(cellAddr, out var sn) ? sn : null,
                        Hyperlink = hyperlink
                    });
                }

                var row = new SpreadsheetRow(rowIndex, cells, height, hidden, rowOutline, rowCollapsed);
                if (rowsInSourceOrder is null)
                    sequentialRows.Add(row);
                else
                    rowsInSourceOrder[ordinal] = row;
            }
        }

        IReadOnlyList<SpreadsheetRow> rows = rowsInSourceOrder is null ? sequentialRows : rowsInSourceOrder;

        // Parse sheet views (gridlines, freeze panes, split panes)
        bool showGridlines = true;
        int frozenRows = 0;
        int frozenColumns = 0;
        int splitRows = 0;
        int splitColumns = 0;
        XElement? sheetViewsElem = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "sheetViews");
        if (sheetViewsElem is not null)
        {
            var sheetView = sheetViewsElem.Element(XlsxNamespaces.Spreadsheet + "sheetView");
            if (sheetView is not null)
            {
                string? gridAttr = (string?)sheetView.Attribute("showGridLines");
                if (gridAttr is "0" or "false")
                    showGridlines = false;

                var pane = sheetView.Element(XlsxNamespaces.Spreadsheet + "pane");
                if (pane is not null)
                {
                    int yVal = 0;
                    int xVal = 0;
                    if (int.TryParse((string?)pane.Attribute("ySplit"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ySplit))
                        yVal = Math.Max(0, ySplit);
                    if (int.TryParse((string?)pane.Attribute("xSplit"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int xSplit))
                        xVal = Math.Max(0, xSplit);

                    string? state = (string?)pane.Attribute("state");
                    if (string.Equals(state, "split", StringComparison.OrdinalIgnoreCase))
                    {
                        splitRows = yVal;
                        splitColumns = xVal;
                    }
                    else
                    {
                        frozenRows = yVal;
                        frozenColumns = xVal;
                    }
                }
            }
        }

        var conditionalFormats = new List<ConditionalFormat>();
        foreach (XElement cfElem in worksheetRoot.Elements(XlsxNamespaces.Spreadsheet + "conditionalFormatting"))
        {
            string? sqref = (string?)cfElem.Attribute("sqref");
            if (string.IsNullOrWhiteSpace(sqref))
                continue;

            var ranges = new List<CellRangeAddress>();
            foreach (string token in sqref.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (CellRangeAddress.TryParse(token, out CellRangeAddress range))
                    ranges.Add(range);
            }

            if (ranges.Count == 0)
                continue;

            var rules = new List<ConditionalFormatRule>();
            foreach (XElement ruleElem in cfElem.Elements(XlsxNamespaces.Spreadsheet + "cfRule"))
            {
                string? typeStr = (string?)ruleElem.Attribute("type");
                string? operatorStr = (string?)ruleElem.Attribute("operator");
                int priority = int.TryParse((string?)ruleElem.Attribute("priority"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int prio) ? prio : 0;
                bool stopIfTrue = (string?)ruleElem.Attribute("stopIfTrue") is "1" or "true";

                ConditionalFormatStyle? ruleStyle = null;
                if (int.TryParse((string?)ruleElem.Attribute("dxfId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dxfId) &&
                    dxfStyles is not null && dxfId >= 0 && dxfId < dxfStyles.Count)
                {
                    ruleStyle = dxfStyles[dxfId];
                }

                var formulas = ruleElem.Elements(XlsxNamespaces.Spreadsheet + "formula").Select(f => f.Value).ToList();
                string? formula1 = formulas.Count > 0 ? formulas[0] : null;
                string? formula2 = formulas.Count > 1 ? formulas[1] : null;

                var ruleType = ParseRuleType(typeStr);
                var ruleOp = ParseOperator(operatorStr);

                ColorScaleConfiguration? colorScale = null;
                if (ruleType == ConditionalFormatRuleType.ColorScale)
                {
                    XElement? csElem = ruleElem.Element(XlsxNamespaces.Spreadsheet + "colorScale");
                    if (csElem is not null)
                    {
                        var colors = csElem.Elements(XlsxNamespaces.Spreadsheet + "color")
                            .Select(c => XlsxCellAppearance.ReadColor(c))
                            .ToList();
                        if (colors.Count == 2)
                            colorScale = new ColorScaleConfiguration(colors[0], colors[1]);
                        else if (colors.Count >= 3)
                            colorScale = new ColorScaleConfiguration(colors[0], colors[^1], MidColor: colors[1]);
                    }
                }

                string? textAttr = (string?)ruleElem.Attribute("text");
                if (!string.IsNullOrEmpty(textAttr) && (string.IsNullOrEmpty(formula1) || ruleType == ConditionalFormatRuleType.ContainsText || ruleType == ConditionalFormatRuleType.BeginsWith || ruleType == ConditionalFormatRuleType.EndsWith))
                {
                    formula1 = textAttr;
                }

                rules.Add(new ConditionalFormatRule(
                    ruleType,
                    ruleOp,
                    formula1,
                    formula2,
                    ruleStyle,
                    colorScale,
                    priority,
                    stopIfTrue));
            }

            if (rules.Count > 0)
                conditionalFormats.Add(new ConditionalFormat(ranges, rules));
        }

        var dataValidations = new List<DataValidation>();
        XElement? dvsElem = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "dataValidations");
        if (dvsElem is not null)
        {
            foreach (XElement dvElem in dvsElem.Elements(XlsxNamespaces.Spreadsheet + "dataValidation"))
            {
                string? sqref = (string?)dvElem.Attribute("sqref");
                if (string.IsNullOrWhiteSpace(sqref))
                    continue;

                var ranges = new List<CellRangeAddress>();
                foreach (string token in sqref.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (CellRangeAddress.TryParse(token, out CellRangeAddress range))
                        ranges.Add(range);
                }

                if (ranges.Count == 0)
                    continue;

                DataValidationType type = ParseDataValidationType((string?)dvElem.Attribute("type"));
                DataValidationOperator op = ParseDataValidationOperator((string?)dvElem.Attribute("operator"));
                DataValidationErrorStyle errStyle = ParseDataValidationErrorStyle((string?)dvElem.Attribute("errorStyle"));

                bool allowBlank = (string?)dvElem.Attribute("allowBlank") is "1" or "true";
                bool showDropDown = (string?)dvElem.Attribute("showDropDown") != "1"; // "1" suppresses dropdown
                bool showInput = (string?)dvElem.Attribute("showInputMessage") is "1" or "true";
                bool showError = (string?)dvElem.Attribute("showErrorMessage") is "1" or "true";

                string? inputTitle = (string?)dvElem.Attribute("promptTitle");
                string? inputMsg = (string?)dvElem.Attribute("prompt");
                string? errorTitle = (string?)dvElem.Attribute("errorTitle");
                string? errorMsg = (string?)dvElem.Attribute("error");

                string? f1 = dvElem.Element(XlsxNamespaces.Spreadsheet + "formula1")?.Value;
                string? f2 = dvElem.Element(XlsxNamespaces.Spreadsheet + "formula2")?.Value;

                dataValidations.Add(new DataValidation(
                    ranges,
                    type,
                    op,
                    Formula1: f1,
                    Formula2: f2,
                    AllowBlank: allowBlank,
                    ShowDropdown: showDropDown,
                    ShowInputMessage: showInput,
                    InputTitle: inputTitle,
                    InputMessage: inputMsg,
                    ShowErrorMessage: showError,
                    ErrorTitle: errorTitle,
                    ErrorMessage: errorMsg,
                    ErrorStyle: errStyle));
            }
        }

        SpreadsheetAutoFilter? autoFilter = null;
        XElement? afElem = worksheetRoot.Element(XlsxNamespaces.Spreadsheet + "autoFilter");
        if (afElem is not null)
        {
            string? refAttr = (string?)afElem.Attribute("ref");
            if (!string.IsNullOrEmpty(refAttr) && CellRangeAddress.TryParse(refAttr, out CellRangeAddress afRange))
            {
                var filterColumns = new List<SpreadsheetFilterColumn>();
                foreach (XElement colElem in afElem.Elements(XlsxNamespaces.Spreadsheet + "filterColumn"))
                {
                    if (int.TryParse((string?)colElem.Attribute("colId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int colId))
                    {
                        int absCol = afRange.Start.Column + colId;
                        XElement? filtersElem = colElem.Element(XlsxNamespaces.Spreadsheet + "filters");
                        bool includeBlanks = true;
                        var values = new List<string>();
                        if (filtersElem is not null)
                        {
                            if ((string?)filtersElem.Attribute("blank") is "0" or "false")
                                includeBlanks = false;

                            foreach (XElement f in filtersElem.Elements(XlsxNamespaces.Spreadsheet + "filter"))
                            {
                                string? val = (string?)f.Attribute("val");
                                if (val is not null)
                                    values.Add(val);
                            }
                        }

                        filterColumns.Add(new SpreadsheetFilterColumn(absCol, values, includeBlanks));
                    }
                }

                autoFilter = new SpreadsheetAutoFilter(afRange, filterColumns);
            }
        }

        int lastUsed = rows.SelectMany(row => row.Cells).Select(cell => cell.Address.Column + cell.ColumnSpan)
            .DefaultIfEmpty().Max();
        while (columnWidths.Count < lastUsed)
            columnWidths.Add(defaultColumnWidth);
        if (statesDefaultWidth)
        {
            var specified = columns.Select(column => column.ColumnIndex).ToHashSet();
            for (int c = 0; c < columnWidths.Count; c++)
                if (!specified.Contains(c))
                    columns.Add(new SpreadsheetColumn(c, defaultColumnWidth));
            columns.Sort((left, right) => left.ColumnIndex.CompareTo(right.ColumnIndex));
        }

        return new SpreadsheetWorksheet(sheetName, rows, columnWidths)
        {
            Columns = columns.Count > 0 ? columns : null,
            SummaryRowsBelow = summaryBelow,
            SummaryColumnsRight = summaryRight,
            ShowGridlines = showGridlines,
            FrozenRows = frozenRows,
            FrozenColumns = frozenColumns,
            SplitRows = splitRows,
            SplitColumns = splitColumns,
            ConditionalFormats = conditionalFormats.Count > 0 ? conditionalFormats : null,
            DataValidations = dataValidations.Count > 0 ? dataValidations : null,
            AutoFilter = autoFilter
        };
    }

    private static Dictionary<int, (CellAddress Address, string Formula)> CollectSharedFormulaMasters(
        (XElement Element, int RowIndex, int Ordinal)[] rowList)
    {
        var masters = new Dictionary<int, (CellAddress Address, string Formula)>();
        foreach (var (rowElem, rowIndex, _) in rowList)
        {
            int seqCol = 0;
            foreach (XElement cElem in rowElem.Elements(XlsxNamespaces.Spreadsheet + "c"))
            {
                int colIndex = seqCol;
                string? rAttr = (string?)cElem.Attribute("r");
                if (!string.IsNullOrEmpty(rAttr) && CellAddress.TryParse(rAttr, out CellAddress addr))
                    colIndex = addr.Column;
                seqCol = colIndex + 1;

                XElement? fElem = cElem.Element(XlsxNamespaces.Spreadsheet + "f");
                if (fElem is not null &&
                    string.Equals((string?)fElem.Attribute("t"), "shared", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(fElem.Value) &&
                    int.TryParse((string?)fElem.Attribute("si"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int si))
                {
                    masters.TryAdd(si, (new CellAddress(rowIndex, colIndex), fElem.Value.Trim()));
                }
            }
        }

        return masters;
    }

    private static string TranslateSharedFormula(string masterFormula, int deltaRow, int deltaCol)
    {
        string body = masterFormula.StartsWith('=') ? masterFormula[1..] : masterFormula;
        if (deltaRow == 0 && deltaCol == 0)
            return "=" + body;

        var sb = new StringBuilder(body.Length + 8);
        sb.Append('=');
        int i = 0;
        while (i < body.Length)
        {
            char c = body[i];
            if (c == '"')
            {
                int start = i++;
                while (i < body.Length)
                {
                    if (body[i] == '"')
                    {
                        i++;
                        if (i < body.Length && body[i] == '"')
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                sb.Append(body, start, i - start);
                continue;
            }

            if (c == '\'')
            {
                int start = i++;
                while (i < body.Length)
                {
                    if (body[i] == '\'')
                    {
                        i++;
                        if (i < body.Length && body[i] == '\'')
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                sb.Append(body, start, i - start);
                continue;
            }

            if ((c == '$' || char.IsAsciiLetter(c)) &&
                (i == 0 || !(char.IsLetterOrDigit(body[i - 1]) || body[i - 1] is '_' or '.' or '\\')) &&
                TryScanCellRef(body, i, out int tokenEnd, out bool colFixed, out bool rowFixed, out CellAddress refAddr))
            {
                int newCol = colFixed ? refAddr.Column : refAddr.Column + deltaCol;
                int newRow = rowFixed ? refAddr.Row : refAddr.Row + deltaRow;
                if ((uint)newCol >= MaxWorksheetColumns || (uint)newRow >= MaxWorksheetRows)
                {
                    sb.Append("#REF!");
                }
                else
                {
                    if (colFixed) sb.Append('$');
                    sb.Append(CellAddress.ColumnToLetters(newCol));
                    if (rowFixed) sb.Append('$');
                    sb.Append((newRow + 1).ToString(CultureInfo.InvariantCulture));
                }
                i = tokenEnd;
                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool TryScanCellRef(
        string text,
        int start,
        out int end,
        out bool colFixed,
        out bool rowFixed,
        out CellAddress address)
    {
        end = start;
        colFixed = false;
        rowFixed = false;
        address = default;

        int p = start;
        if (p < text.Length && text[p] == '$')
        {
            colFixed = true;
            p++;
        }

        int colStart = p;
        while (p < text.Length && char.IsAsciiLetter(text[p]))
            p++;
        int colLen = p - colStart;
        if (colLen is < 1 or > 3)
            return false;

        if (p < text.Length && text[p] == '$')
        {
            rowFixed = true;
            p++;
        }

        int rowStart = p;
        if (rowStart >= text.Length || text[rowStart] is < '1' or > '9')
            return false;

        while (p < text.Length && char.IsAsciiDigit(text[p]))
            p++;
        if (p - rowStart > 7)
            return false;

        if (p < text.Length && (char.IsLetterOrDigit(text[p]) || text[p] is '_' or '(' or '.' or '!'))
            return false;

        if (!CellAddress.TryParse(text.AsSpan(start, p - start).ToString(), out address) ||
            (uint)address.Column >= MaxWorksheetColumns ||
            (uint)address.Row >= MaxWorksheetRows)
        {
            return false;
        }

        end = p;
        return true;
    }

    private static bool HasSecondToken(string? format)
    {
        if (string.IsNullOrEmpty(format))
            return false;

        for (int i = 0; i < format.Length; i++)
        {
            char ch = char.ToLowerInvariant(format[i]);
            if (ch == '"')
            {
                int end = format.IndexOf('"', i + 1);
                if (end < 0)
                    break;
                i = end;
                continue;
            }

            if (ch is '\\' or '_' or '*')
            {
                i++;
                continue;
            }

            if (ch == '[')
            {
                int end = format.IndexOf(']', i + 1);
                if (end < 0)
                    break;
                i = end;
                continue;
            }

            if (ch == 's')
                return true;
        }

        return false;
    }

    private static IEnumerable<(XElement Element, int RowIndex, int Ordinal)> EnumerateWorksheetRows(XElement sheetData)
    {
        int nextRow = 0;
        int ordinal = 0;
        foreach (XElement element in sheetData.Elements(XlsxNamespaces.Spreadsheet + "row"))
        {
            int rowIndex = int.TryParse((string?)element.Attribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int row)
                ? row - 1 : nextRow;
            nextRow = rowIndex + 1;
            yield return (element, rowIndex, ordinal++);
        }
    }

    private static bool TryParseMergeRange(ReadOnlySpan<char> reference, out CellRangeAddress range)
    {
        range = default;
        int colon = reference.IndexOf(':');
        ReadOnlySpan<char> first = colon < 0 ? reference : reference[..colon];
        if (!TryParseMergeEndpoint(first, out CellAddress start))
            return false;

        CellAddress end = start;
        if (colon >= 0 && !TryParseMergeEndpoint(reference[(colon + 1)..], out end))
            return false;

        range = new CellRangeAddress(start, end);
        return true;
    }

    private static bool TryParseMergeEndpoint(ReadOnlySpan<char> reference, out CellAddress address)
    {
        address = default;
        reference = reference.Trim();
        ReadOnlySpan<char> coordinate = reference.Length > 0 && reference[0] == '$'
            ? reference[1..] : reference;

        if (coordinate.Length > 3 && char.IsLetter(coordinate[3]))
            return false;

        return CellAddress.TryParse(reference, out address)
            && (uint)address.Row < MaxWorksheetRows && (uint)address.Column < MaxWorksheetColumns;
    }

    private readonly record struct MergeEvent(int Row, int FirstColumn, int LastColumn, int Delta);

    private static void AddMergeEvents(List<MergeEvent> events, int firstRow, int lastRow, int firstColumn, int lastColumn)
    {
        events.Add(new MergeEvent(firstRow, firstColumn, lastColumn, 1));
        events.Add(new MergeEvent(lastRow + 1, firstColumn, lastColumn, -1));
    }

    private sealed class MergeCoverage
    {
        private readonly List<MergeEvent> _events;
        private readonly int[] _columnDeltas;
        private readonly int _firstColumn;
        private int _nextEvent;

        public MergeCoverage(List<MergeEvent> events)
        {
            int first = events[0].FirstColumn;
            int last = events[0].LastColumn;
            foreach (MergeEvent change in events)
            {
                first = Math.Min(first, change.FirstColumn);
                last = Math.Max(last, change.LastColumn);
            }

            events.Sort(static (left, right) => left.Row.CompareTo(right.Row));
            _events = events;
            _firstColumn = first;
            _columnDeltas = new int[last - first + 2];
        }

        public void AdvanceToRow(int row)
        {
            while (_nextEvent < _events.Count && _events[_nextEvent].Row <= row)
            {
                MergeEvent change = _events[_nextEvent++];
                AddColumnDelta(change.FirstColumn, change.Delta);
                AddColumnDelta(change.LastColumn + 1, -change.Delta);
            }
        }

        public bool ContainsColumn(int column)
        {
            if (column < _firstColumn || column - _firstColumn >= _columnDeltas.Length - 1)
                return false;

            int count = 0;
            for (int i = column - _firstColumn + 1; i > 0; i -= i & -i)
                count += _columnDeltas[i];
            return count > 0;
        }

        private void AddColumnDelta(int column, int delta)
        {
            for (int i = column - _firstColumn + 1; i < _columnDeltas.Length; i += i & -i)
                _columnDeltas[i] += delta;
        }
    }

    private static ConditionalFormatRuleType ParseRuleType(string? type) => type switch
    {
        "cellIs" => ConditionalFormatRuleType.CellIs,
        "containsText" => ConditionalFormatRuleType.ContainsText,
        "notContainsText" => ConditionalFormatRuleType.NotContainsText,
        "beginsWith" => ConditionalFormatRuleType.BeginsWith,
        "endsWith" => ConditionalFormatRuleType.EndsWith,
        "expression" => ConditionalFormatRuleType.Expression,
        "duplicateValues" => ConditionalFormatRuleType.DuplicateValues,
        "uniqueValues" => ConditionalFormatRuleType.UniqueValues,
        "containsBlanks" => ConditionalFormatRuleType.Blanks,
        "notContainsBlanks" => ConditionalFormatRuleType.NoBlanks,
        "colorScale" => ConditionalFormatRuleType.ColorScale,
        _ => ConditionalFormatRuleType.CellIs
    };

    private static ConditionalFormatOperator ParseOperator(string? op) => op switch
    {
        "equal" => ConditionalFormatOperator.Equal,
        "notEqual" => ConditionalFormatOperator.NotEqual,
        "greaterThan" => ConditionalFormatOperator.GreaterThan,
        "greaterThanOrEqual" => ConditionalFormatOperator.GreaterThanOrEqual,
        "lessThan" => ConditionalFormatOperator.LessThan,
        "lessThanOrEqual" => ConditionalFormatOperator.LessThanOrEqual,
        "between" => ConditionalFormatOperator.Between,
        "notBetween" => ConditionalFormatOperator.NotBetween,
        _ => ConditionalFormatOperator.None
    };

    private static DataValidationType ParseDataValidationType(string? type) => type switch
    {
        "whole" => DataValidationType.WholeNumber,
        "decimal" => DataValidationType.Decimal,
        "list" => DataValidationType.List,
        "date" => DataValidationType.Date,
        "time" => DataValidationType.Time,
        "textLength" => DataValidationType.TextLength,
        "custom" => DataValidationType.Custom,
        _ => DataValidationType.None
    };

    private static DataValidationOperator ParseDataValidationOperator(string? op) => op switch
    {
        "notBetween" => DataValidationOperator.NotBetween,
        "equal" => DataValidationOperator.Equal,
        "notEqual" => DataValidationOperator.NotEqual,
        "greaterThan" => DataValidationOperator.GreaterThan,
        "lessThan" => DataValidationOperator.LessThan,
        "greaterThanOrEqual" => DataValidationOperator.GreaterThanOrEqual,
        "lessThanOrEqual" => DataValidationOperator.LessThanOrEqual,
        _ => DataValidationOperator.Between
    };

    private static DataValidationErrorStyle ParseDataValidationErrorStyle(string? style) => style switch
    {
        "warning" => DataValidationErrorStyle.Warning,
        "information" => DataValidationErrorStyle.Information,
        _ => DataValidationErrorStyle.Stop
    };

    private static string ExtractStringFromSi(XElement si)
    {
        XElement? t = si.Element(XlsxNamespaces.Spreadsheet + "t");
        if (t is not null)
            return t.Value;

        var sb = new StringBuilder();
        foreach (XElement r in si.Elements(XlsxNamespaces.Spreadsheet + "r"))
        {
            XElement? rt = r.Element(XlsxNamespaces.Spreadsheet + "t");
            if (rt is not null)
                sb.Append(rt.Value);
        }
        return sb.ToString();
    }
}
