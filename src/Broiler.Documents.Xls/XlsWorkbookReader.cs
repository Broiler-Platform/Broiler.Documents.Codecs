using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Documents.Xls;

internal static class XlsWorkbookReader
{
    public static XlsReadResult Read(CompoundFile file, DocumentReadRequest request, XlsDiagnostics diagnostics)
    {
        var budget = new XlsBudget(request.Options.Limits, request.CancellationToken);
        CompoundFile.CompoundStream stream = file.FindRootStream("Workbook")!;
        var globals = new BiffCursor(stream, 0, stream.Length, budget);
        globals.ReadBof(5);

        // MS-XLS §2.1.7.20.3. FilePass is at the start of globals, possibly
        // after WriteProtect. Reject before interpreting subsequent payloads.
        if (globals.Peek() == BiffType.WriteProtect)
            globals.Read();
        if (globals.Peek() == BiffType.FilePass)
            throw Protected(globals.Position);

        var styles = new XlsStyles(diagnostics);
        var sheets = new List<Sheet>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string>? strings = null;
        bool? date1904 = null;
        bool atEnd = false;
        while (!atEnd)
        {
            BiffType type = globals.Read();
            switch (type)
            {
                case BiffType.Eof:
                    BiffBytes.Exact(globals.Data, 0, globals.Offset);
                    atEnd = true;
                    break;
                case BiffType.FilePass:
                    throw Protected(globals.Offset);
                case BiffType.Template:
                    throw new BiffFormatException(globals.Offset, "The XLS file is a workbook template.", "xls.template");
                case BiffType.BoundSheet:
                    if (sheets.Count >= 1024)
                        throw XlsBudget.Limit();
                    Sheet sheet = ReadSheetEntry(globals, budget, diagnostics);
                    if (!names.Add(sheet.Name))
                        throw new BiffFormatException(globals.Offset, "BIFF8 worksheet names collide in the workbook model.");
                    sheets.Add(sheet);
                    break;
                case BiffType.Sst:
                    if (strings is not null)
                        throw new BiffFormatException(globals.Offset, "The BIFF8 shared string table is defined more than once.");
                    strings = BiffStrings.ReadTable(globals, budget, diagnostics);
                    break;
                case BiffType.Date1904:
                    BiffBytes.Exact(globals.Data, 2, globals.Offset);
                    int mode = BiffBytes.U16(globals.Data, 0);
                    if (mode > 1 || date1904.HasValue)
                        throw new BiffFormatException(globals.Offset, "The BIFF8 workbook date system is invalid.");
                    date1904 = mode == 1;
                    break;
                case BiffType.Font:
                    styles.ReadFont(globals, budget);
                    break;
                case BiffType.Format:
                    styles.ReadFormat(globals, budget);
                    break;
                case BiffType.Palette:
                    styles.ReadPalette(globals);
                    break;
                case BiffType.Xf:
                    styles.ReadXf(globals);
                    break;
                case BiffType.XfExtension:
                    styles.WarnStyle(globals.Offset);
                    globals.SkipContinuations();
                    break;
                case BiffType.SupBook:
                    BiffBytes.Require(globals.Data, 4, globals.Offset);
                    if (!(globals.Data.Length == 4 && BiffBytes.U16(globals.Data, 2) == 0x0401))
                        OmitContent(diagnostics, globals.Offset);
                    globals.SkipContinuations();
                    break;
                case BiffType.Name:
                    // Built-in Print_Area and Print_Titles only affect print layout.
                    if (IsPrintName(globals.Data))
                        WarnPrint(diagnostics, globals.Offset);
                    else
                        OmitContent(diagnostics, globals.Offset);
                    globals.SkipContinuations();
                    break;
                case BiffType.ExternalName or BiffType.DataConnectionReference or BiffType.Connection:
                    OmitContent(diagnostics, globals.Offset);
                    globals.SkipContinuations();
                    break;
                case BiffType.ObProj:
                    WarnMacro(diagnostics, globals.Offset);
                    globals.SkipContinuations();
                    break;
                case BiffType.Bof or BiffType.Continue:
                    throw new BiffFormatException(globals.Offset, "Unexpected BIFF8 substream or continuation in workbook globals.");
                default:
                    globals.SkipContinuations();
                    break;
            }
        }

        NoteContainerOmissions(file, diagnostics);
        var ends = ValidateSheetBounds(sheets, globals.Position, stream, budget);
        var ready = new List<SpreadsheetWorksheet>();
        foreach (Sheet sheet in sheets)
        {
            budget.CheckCancellation();
            if (sheet.Hidden || sheet.Type != 0)
            {
                OmitSheet(diagnostics, sheet.Offset);
                continue;
            }

            var cursor = new BiffCursor(stream, sheet.Offset, ends[sheet.Offset], budget);
            try
            {
                SpreadsheetWorksheet? result = XlsSheetReader.Read(sheet.Name, cursor, strings, styles,
                    date1904.GetValueOrDefault(), budget, diagnostics);
                if (result is null)
                    OmitSheet(diagnostics, sheet.Offset);
                else
                    ready.Add(result);
            }
            catch (BiffFormatException exception) when (exception.Code == "xls.workbook.malformed")
            {
                diagnostics.Omit("xls.sheet.corrupt", "A worksheet was omitted because its BIFF8 records are malformed.", exception.Offset);
            }
        }

        if (ready.Count == 0)
            return diagnostics.Reject("xls.sheet.none", "The XLS workbook has no usable visible worksheet.");

        budget.CheckCancellation();
        var workbook = new SpreadsheetWorkbook(ready);
        RichTextDocument document = workbook.ToRichTextDocument();
        budget.CheckCancellation();
        return new XlsReadResult(document, workbook, diagnostics.Items,
            diagnostics.IsPartial ? DocumentResultStatus.Partial : DocumentResultStatus.Success);
    }

    private static Sheet ReadSheetEntry(BiffCursor cursor, XlsBudget budget, XlsDiagnostics diagnostics)
    {
        // MS-XLS §2.4.28. Serialize order remains workbook order, even if
        // physical sheet substreams occur in a different order.
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Require(data, 8, cursor.Offset);
        long position = BiffBytes.U32(data, 0);
        int visibility = data[4] & 3;
        int type = data[5];
        if (visibility == 3 || type is not (0 or 1 or 2 or 6) || data[6] is 0 or > 31)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 sheet entry contains an invalid type, visibility, or name length.");
        var text = new BiffStrings(cursor, budget, data[6..]);
        string name = text.ReadShort();
        text.CheckEnd();
        if (name.AsSpan().IndexOfAny("\0\u0003:/\\?*[]") >= 0)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 sheet name contains an invalid character.");

        string normalized = name.Trim();
        if (normalized.Length == 0)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 sheet name cannot be represented in the workbook model.");
        if (normalized != name)
            diagnostics.Omit("xls.sheet.name-normalized", "A worksheet name was normalized to fit the workbook model.", cursor.Offset);
        return new Sheet(normalized, position, type, visibility != 0);
    }

    private static Dictionary<long, long> ValidateSheetBounds(List<Sheet> sheets, long globalsEnd,
        CompoundFile.CompoundStream stream, XlsBudget budget)
    {
        Sheet[] ordered = sheets.OrderBy(sheet => sheet.Offset).ToArray();
        var ends = new Dictionary<long, long>(ordered.Length);
        if (ordered.Length > 0 && ordered[0].Offset > globalsEnd && ordered[0].Offset <= stream.Length)
            new BiffCursor(stream, globalsEnd, ordered[0].Offset, budget).CheckPadding();
        for (int i = 0; i < ordered.Length; i++)
        {
            Sheet sheet = ordered[i];
            long end = i + 1 < ordered.Length ? ordered[i + 1].Offset : stream.Length;
            if (sheet.Offset < globalsEnd || end > stream.Length || end - sheet.Offset < 20)
                throw new BiffFormatException(globalsEnd, "BIFF8 sheet offsets do not establish independent substream boundaries.");

            var header = new BiffCursor(stream, sheet.Offset, end, budget);
            header.ReadBof(sheet.Type switch { 0 => 0x0010, 1 => 0x0040, 2 => 0x0020, _ => 0x0006 });
            ends.Add(sheet.Offset, end);
        }
        return ends;
    }

    private static bool IsPrintName(ReadOnlySpan<byte> data) => data.Length >= 16
        && (BiffBytes.U16(data, 0) & 0x20) != 0 && data[3] == 1
        && (data[14] & 1) == 0 && data[15] is 6 or 7;

    private static void NoteContainerOmissions(CompoundFile file, XlsDiagnostics diagnostics)
    {
        if (file.FindRootStream("\u0005SummaryInformation") is not null
            || file.FindRootStream("\u0005DocumentSummaryInformation") is not null)
            diagnostics.Warn(DocumentDiagnosticCodes.MetadataDropped, "Compound-file property sets were omitted.");

        foreach (string name in file.RootStorageNames)
        {
            if (name == "_VBA_PROJECT_CUR")
                WarnMacro(diagnostics);
            if (name.Length == 11 && name.StartsWith("MBD", StringComparison.Ordinal)
                && !name.AsSpan(3).ContainsAnyExcept("0123456789ABCDEF"))
                OmitContent(diagnostics);
        }
    }

    internal static void OmitContent(XlsDiagnostics diagnostics, long? offset = null) =>
        diagnostics.Omit("xls.content.omitted", "Workbook objects, annotations, links, defined names, or interactive features outside the preview were omitted.", offset);

    internal static void WarnPrint(XlsDiagnostics diagnostics, long offset) =>
        diagnostics.Warn("xls.print.omitted", "Worksheet print settings were omitted in the table projection.", offset);

    private static void WarnMacro(XlsDiagnostics diagnostics, long? offset = null) =>
        diagnostics.Warn("xls.macro.omitted", "VBA project data was omitted.", offset);

    private static BiffFormatException Protected(long offset) =>
        new(offset, "The XLS workbook is encrypted or obfuscated.", "xls.protected");

    private static void OmitSheet(XlsDiagnostics diagnostics, long offset) =>
        diagnostics.Omit("xls.sheet.omitted", "A hidden worksheet, dialog sheet, chart sheet, or macro sheet was omitted.", offset);

    private readonly record struct Sheet(string Name, long Offset, int Type, bool Hidden);
}
