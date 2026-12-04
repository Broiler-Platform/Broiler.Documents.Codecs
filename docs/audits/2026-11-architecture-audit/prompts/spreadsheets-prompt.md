# Phase 1 Research Task Brief — Spreadsheet Codecs

```text
The following is a <SYSTEM_MESSAGE> not actually sent by the user. It is provided by the system as important information to pay attention to.

<SYSTEM_MESSAGE>
[Message] timestamp=2026-11-27T16:17:16Z sender=b6bea282-a158-4328-9b42-07685e65fa35 priority=MESSAGE_PRIORITY_HIGH content=You are assisting with Phase 1 (Cross-Codec Architecture Analysis) of the Broiler.Documents audit. Do NOT modify any files.

Your assigned scope is ALL 45 C# source files in the four spreadsheet/tabular codec projects:
1. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xlsx` (8 `.cs` files)
2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Ods` (12 `.cs` files)
3. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xls` (11 `.cs` files)
4. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Csv` (14 `.cs` files)

Also read `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Spreadsheets\SpreadsheetModel.cs`, `CellFormatting.cs` (at least public surface), `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Packaging\DocumentPackage.cs`, and `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Spreadsheets\SpreadsheetIndexedPalette.cs` for context.

Execution rules:
- You MUST read EVERY SINGLE `.cs` file across all 4 codec directories completely (for files >800 lines like `OdsReader.cs`, `XlsxReader.cs`, `XlsxWriter.cs`, read all line ranges to EOF). Do not skip any file.
- Batch `read_file` calls in parallel (10-15 per turn) to work efficiently.

Identify and report in detail:
1. **Explicit File Inventory**: List all 45 files with exact line counts read and a 1-line role description.
2. **Cross-Codec & Intra-Codec Duplication / Consolidation Candidates**:
   - Exact or near-exact duplicates (e.g., `XlsxCellAppearance.cs` vs `OdsCellAppearance.cs` vs `XlsStyles.cs`!; `CsvDocumentCodec`/`CsvReader`/`CsvWriter` vs `TsvDocumentCodec`/`TsvReader`/`TsvWriter`!; `XlsxReadResult` vs `OdsReadResult` vs `XlsReadResult` vs `CsvReadResult`!)
   - Spreadsheet-to-`RichTextDocument` / `DocumentTable` / `SpreadsheetWorkbook` projection and reverse extraction (how tables/sheets are read from and written into `RichTextDocument` across XLSX, ODS, XLS, CSV/TSV)
   - A1 cell reference / range / column-letter parsing and formatting across XLSX, ODS, XLS, and Model (`SpreadsheetModel` / `TableFormulaEngine`)
   - Formula normalization (`=` prefix, `of:=` in ODS, shared formulas, etc.)
   - Number format / date serial / OADate conversion logic across XLSX, ODS, XLS
   - OPC packaging in XLSX (`.rels`, `[Content_Types].xml`, ZIP probe, ZIP writing) — note overlaps with DOCX
   - ODF packaging, units, styles, print setup in ODS (`mimetype`, `META-INF/manifest.xml`, `.fods`, `OdsUnits`/`OdsPrintSetup`/`OdsNumberStyles`) — note overlaps with ODT
   - Codec entry-point patterns (`Probe`, `Read`, `Write`, options validation, stream/limit handling, `DocumentDestinationState`)
   - Encoding / BOM / Windows-1252 / media-type header handling in CSV/TSV

For EVERY candidate, provide:
- Exact file paths, class/method names, and exact line numbers.
- Concrete comparison of identical logic vs. subtle format-specific semantic differences (e.g., CSV RFC 4180 quoting vs TSV literal escapes, 1900 leap-year bug in Excel serial dates, etc.).
</SYSTEM_MESSAGE>
```n