# Phase 1: Cross-Codec Architecture Analysis — Spreadsheet & Tabular Codecs (`Xlsx`, `Ods`, `Xls`, `Csv`/`Tsv`)

All **45 C# source files** (10,196 total lines) across `Broiler.Documents.Xlsx`, `Broiler.Documents.Ods`, `Broiler.Documents.Xls`, and `Broiler.Documents.Csv` were read completely to EOF, along with the shared/model/sibling context files (`SpreadsheetModel.cs`, `CellFormatting.cs`, `TableFormulaEngine.cs`, `DocumentPackage.cs`, `SpreadsheetIndexedPalette.cs`, `Windows1252.cs`, `DocumentCodec.cs`, `DocumentRequests.cs`, `DocumentReadResult.cs`, `DocumentWriteResult.cs`, `LegacyWrite.cs`, `DocxDocumentCodec.cs`, `DocxPackage.cs`, `DocxDrawingColor.cs`, `OdtDocumentCodec.cs`, `OdtPackage.cs`, `OdtFlatDocument.cs`, `OdtUnits.cs`, `OdtDataStyles.cs`, `ConfiguredCsvCodec.cs`, and the four `.csproj` files). No files were modified.

---

## 1. Explicit File Inventory (All 45 Codec Source Files + Context Files)

### 1.1 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xlsx` (8 files — 2,605 lines)
| # | File | Lines Read | Role |
|---|------|-----------:|------|
| 1 | `XlsxCellAppearance.cs` | 1–125 (125) | Reads/writes SpreadsheetML cell colors (ARGB hex, indexed palette, OOXML theme + HSL tint), fonts (`InlineStyle`), and borders (`CellBorders`). |
| 2 | `XlsxColumnWidth.cs` | 1–19 (19) | Converts column widths between Open XML character-width units (7 px digit width, 1/256th steps) and points. |
| 3 | `XlsxDiagnosticCodes.cs` | 1–31 (31) | Public string constants for XLSX read/write diagnostics (`xlsx.corrupt`, `xlsx.missing-workbook`, `xlsx.xml`, `xlsx.sst`, `xlsx.styles`, `xlsx.sheet`, `xlsx.rels`, `xlsx.text.control`). |
| 4 | `XlsxDocumentCodec.cs` | 1–160 (160) | `DocumentCodec` entry point for `.xlsx`/`.xlsm`/`.xltx`; probes local ZIP headers for `xl/workbook.xml` and delegates `Read`/`Write` to `XlsxReader`/`XlsxWriter`. |
| 5 | `XlsxNamespaces.cs` | 1–25 (25) | `XNamespace`, relationship type URI, and content-type constants for SpreadsheetML and OPC packaging. |
| 6 | `XlsxReader.cs` | 1–1090 (1,090) | Reads `.xlsx` OPC archives (`_rels`, `workbook.xml`, `sharedStrings.xml`, `styles.xml`, theme, worksheets, comments, hyperlinks, conditional formats, validations, autofilters) into `SpreadsheetWorkbook` and `RichTextDocument`. |
| 7 | `XlsxReadResult.cs` | 1–26 (26) | `DocumentReadResult` subclass exposing non-null `SpreadsheetWorkbook Workbook { get; }`. |
| 8 | `XlsxWriter.cs` | 1–1129 (1,129) | Exports `RichTextDocument` via `SpreadsheetWorkbook.FromRichTextDocument` to a deterministic `.xlsx` OPC ZIP archive (styles, dxfs, SST, worksheets, merges, autofilters, conditional formatting, validations, comments, hyperlinks). |

### 1.2 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Ods` (12 files — 2,933 lines)
| # | File | Lines Read | Role |
|---|------|-----------:|------|
| 9 | `OdsCellAppearance.cs` | 1–121 (121) | Value-type mapper reading/writing ODF `table-cell-properties`, `paragraph-properties`, and `text-properties` (fills, CSS-like borders, alignment, fonts, wrap). |
| 10 | `OdsCellStyles.cs` | 1–141 (141) | Resolves ODF `table-cell` parent inheritance chains (`style:parent-style-name`), `office:font-face-decls`, `style:default-style` pool defaults, and `style:text-align-source`. |
| 11 | `OdsDiagnosticCodes.cs` | 1–27 (27) | Public string constants for ODS diagnostics (`ods.corrupt`, `ods.missing-content`, `ods.content`, `ods.missing-spreadsheet`, `ods.text.control`, `ods.number-format`, `ods.styles`). |
| 12 | `OdsDocumentCodec.cs` | 1–180 (180) | `DocumentCodec` entry point for `.ods`/`.ots`; probes uncompressed ODF `mimetype` ZIP entry and delegates `Read`/`Write` to `OdsReader`/`OdsWriter`. |
| 13 | `OdsFormula.cs` | 1–36 (36) | Regex tokenizer translating simple scalar/A1 expressions (`A1`, `TRUE`) to OpenFormula syntax (`[.A1]`, `TRUE()`) on write. |
| 14 | `OdsNamespaces.cs` | 1–22 (22) | `XNamespace` and media-type constants for ODF (`office`, `table`, `text`, `style`, `fo`, `number`, `manifest`, `config`, `ooo`, `calcext`, `dc`, `xlink`). |
| 15 | `OdsNumberStyles.cs` | 1–118 (118) | Bidirectional translator between a restricted subset of Excel format codes (`0`, `#,##0`, decimals, `%`, `$€£¥`, `@`, 3 date patterns) and ODF `number:*-style` XML. |
| 16 | `OdsPrintSetup.cs` | 1–264 (264) | Reads ODF `style:master-page` and `style:page-layout` geometry plus 3-region (`left`/`center`/`right`) running headers/footers and Calc page/sheet/title fields. |
| 17 | `OdsReader.cs` | 1–1153 (1,153) | Reads `.ods` ZIP archives (`content.xml`, `styles.xml`, `settings.xml`, `meta.xml`) including repeated rows/cols/cells, groups, validations, conditional formats, database-range autofilters, annotations, hyperlinks, and print setup. |
| 18 | `OdsReadResult.cs` | 1–26 (26) | `DocumentReadResult` subclass exposing non-null `SpreadsheetWorkbook Workbook { get; }`. |
| 19 | `OdsWriter.cs` | 1–726 (726) | Exports `RichTextDocument` via `SpreadsheetWorkbook.FromRichTextDocument` to deterministic `.ods` ZIP archives (`mimetype`, `META-INF/manifest.xml`, `styles.xml`, `content.xml`, optional `settings.xml`). |
| 20 | `OdsWriteStyles.cs` | 1–119 (119) | Deduplicates and builds `office:automatic-styles` for column/row dimensions, number styles, cell appearances, and conditional format styles on ODS write. |

### 1.3 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xls` (11 files — 2,314 lines)
| # | File | Lines Read | Role |
|---|------|-----------:|------|
| 21 | `BiffCursor.cs` | 1–163 (163) | Bounded BIFF8 record cursor (`BiffCursor`), little-endian primitive readers (`BiffBytes`), record ID enum (`BiffType`), and resource/cancellation budget tracker (`XlsBudget`). |
| 22 | `BiffFormulaWriter.cs` | 1–151 (151) | Pratt parser encoding simple scalar arithmetic and same-sheet A1 cell references into BIFF8 RPN formula tokens (`PtgInt`, `PtgNum`, `PtgBool`, `PtgRefV`, arithmetic `Ptg*`). |
| 23 | `BiffStrings.cs` | 1–148 (148) | `ref struct` reader for BIFF8 `XLUnicodeRichExtendedString`, `ShortXLUnicodeString`, legacy `RString`, and `SST` shared string tables across `Continue` boundaries. |
| 24 | `BiffValues.cs` | 1–175 (175) | Decodes BIFF8 cell values (`RK`, booleans, `BErr`, `Formula` + `String` cache) and decompiles admitted postfix RPN formula tokens to parenthesized A1 strings. |
| 25 | `XlsDiagnostics.cs` | 1–43 (43) | Deduplicating diagnostic collector (`XlsDiagnostics`) tracking partial/rejected state with byte-offset locations, plus `BiffFormatException`. |
| 26 | `XlsDocumentCodec.cs` | 1–92 (92) | `DocumentCodec` entry point for `.xls`; delegates probing/compound-file opening to `LegacyOfficeClassifier` and staged/chunked write execution to `LegacyWrite.Run`. |
| 27 | `XlsReadResult.cs` | 1–19 (19) | `DocumentReadResult` subclass exposing nullable `SpreadsheetWorkbook? Workbook { get; }`. |
| 28 | `XlsSheetReader.cs` | 1–477 (477) | Parses BIFF8 worksheet substreams (cells, `MulRk`/`MulBlank`, `Row`, `ColumnInfo`, `MergeCells`, `Window2`, `WorksheetFlags`, skipping charts/drawings) into `SpreadsheetWorksheet`. |
| 29 | `XlsStyles.cs` | 1–296 (296) | Parses BIFF8 `Font`, `Format`, `Palette`, and `Xf` records, resolves indexed colors/borders/alignments, and formats numeric/date/elapsed-time display strings. |
| 30 | `XlsWorkbookReader.cs` | 1–232 (232) | Reads BIFF8 workbook globals (`BOF`, `FilePass`, `BoundSheet`, `SST`, `Date1904`, styles), validates substream bounds, reads visible worksheets, and projects `RichTextDocument`. |
| 31 | `XlsWriter.cs` | 1–518 (518) | Strict BIFF8 binary workbook/worksheet writer validating grid/model constraints, deduplicating SST/fonts/formats/XFs, and building an OLE Compound File via `CompoundFileWriter`. |

### 1.4 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Csv` (14 files — 2,344 lines)
| # | File | Lines Read | Role |
|---|------|-----------:|------|
| 32 | `CsvDiagnosticCodes.cs` | 1–68 (68) | Public string constants for 20 CSV/TSV read and write diagnostic codes (`csv.limit.*`, `csv.encoding.*`, `csv.quote.*`, `csv.row.ragged`, loss warnings, `csv.formula.escaped`). |
| 33 | `CsvDocumentCodec.cs` | 1–259 (259) | `DocumentCodec` for `.csv` (`text/csv`); hint-gated tabular probing, `TryValidateOptions`, MIME `header`/`charset` handling, bounded stream reading, and atomic-write guard. |
| 34 | `CsvOptions.cs` | 1–140 (140) | `CsvReadOptions`, `CsvWriteOptions`, and internal `CsvDialect` delimiter candidates (`['\t', ';', ',']`) and delimiter validation. |
| 35 | `CsvParser.cs` | 1–142 (142) | Tolerant RFC 4180 record/field state-machine parser tracking `SawStrayQuote` and `SawUnterminatedQuote`. |
| 36 | `CsvReader.cs` | 1–211 (211) | Decodes CSV bytes, strips `sep=`, sniffs delimiter, parses records, pads ragged rows, splits multiline fields into paragraphs, and builds a single `DocumentTable`. |
| 37 | `CsvReadResult.cs` | 1–39 (39) | `CsvReadResult` (adding `Delimiter` and `Encoding`) and sealed subclass `TsvReadResult` (fixing `Delimiter` to `'\t'`). |
| 38 | `CsvSepDirective.cs` | 1–49 (49) | Detects and extracts Excel's leading `sep=<char>` first-line delimiter directive. |
| 39 | `CsvSniffer.cs` | 1–128 (128) | Samples up to 20 non-empty records via `CsvParser` to infer delimiter (`DetectDelimiter`) and grid consistency (`LooksTabular` / `LooksTabularWith`). |
| 40 | `CsvTextDecoder.cs` | 1–169 (169) | Decodes CSV/TSV bytes via BOM detection, explicit charset with `U+FFFD` replacement, incomplete UTF-8 truncation-tail trimming, strict UTF-8, and `Windows1252` fallback. |
| 41 | `CsvWriter.cs` | 1–368 (368) | Exports `RichTextDocument` tables and loose paragraphs to RFC 4180 CRLF CSV with quoting, optional formula apostrophe escaping, optional UTF-8 BOM, and loss diagnostics. |
| 42 | `MediaTypeHeader.cs` | 1–81 (81) | Parses MIME media-type parameters (`header=present`, `charset=...`) and resolves charset names to `Encoding` instances (including `Windows1252.Instance`). |
| 43 | `TsvDocumentCodec.cs` | 1–213 (213) | `DocumentCodec` for `.tsv`/`.tab` (`text/tab-separated-values`); mirrors `CsvDocumentCodec` while delegating to `TsvReader`/`TsvWriter`. |
| 44 | `TsvReader.cs` | 1–163 (163) | Reads IANA TSV bytes by splitting strictly on `'\t'` and line breaks (treating `"` as literal text) into a single `DocumentTable`. |
| 45 | `TsvWriter.cs` | 1–314 (314) | Exports `RichTextDocument` to IANA TSV, sanitizing `\t`, `\r`, `\n`, and `U+2028` to spaces without quote-wrapping, with optional formula escaping and UTF-8 BOM. |

### 1.5 Context & Reference Files Read
- `Broiler.Documents.Model\Spreadsheets\SpreadsheetModel.cs` (1–513, full)
- `Broiler.Documents.Model\CellFormatting.cs` (1–1251, full)
- `Broiler.Documents.Model\TableFormulaEngine.cs` (1–800: `CellValue`, `CellAddress`, `CellRangeAddress`, `FormulaError`, `FormulaParser`)
- `Broiler.Documents.Codecs\src\Shared\Packaging\DocumentPackage.cs` (1–148, full)
- `Broiler.Documents.Codecs\src\Shared\Spreadsheets\SpreadsheetIndexedPalette.cs` (1–19, full)
- `Broiler.Documents.Codecs\src\Shared\Text\Windows1252.cs` (1–106, full)
- Core & Sibling References: `DocumentCodec.cs` (1–218), `DocumentRequests.cs` (1–147), `DocumentReadResult.cs` (1–127), `DocumentWriteResult.cs` (1–90), `DocumentTimestamp.cs` (1–91), `LegacyWrite.cs` (1–77), `DocxDocumentCodec.cs` (1–177), `DocxPackage.cs` (1–161), `DocxDrawingColor.cs` (1–120), `OdtDocumentCodec.cs` (1–313), `OdtPackage.cs` (1–129), `OdtFlatDocument.cs` (1–172), `OdtUnits.cs` (1–191), `OdtDataStyles.cs` (1–250), `ConfiguredCsvCodec.cs` (1–43).

---

## 2. Cross-Codec & Intra-Codec Duplication / Consolidation Candidates

---

### Candidate 1: Intra-Codec CSV vs. TSV Duplication (`Broiler.Documents.Csv`)

**Files & Line Ranges:**
- `CsvDocumentCodec.cs` (lines 30–259) vs. `TsvDocumentCodec.cs` (lines 18–213)
- `CsvReader.cs` (lines 28–211) vs. `TsvReader.cs` (lines 14–163)
- `CsvWriter.cs` (lines 36–368) vs. `TsvWriter.cs` (lines 15–314)

#### A. Identical / Near-Exact Duplication
1. **`CsvDocumentCodec` vs. `TsvDocumentCodec`**:
   - **Verbatim copy-pasted helpers**:
     - `ReadAllBytes(Stream, long, CancellationToken)`: `CsvDocumentCodec.cs:198-222` == `TsvDocumentCodec.cs:159-183`
     - `PrefixText(ReadOnlySpan<byte>)`: `CsvDocumentCodec.cs:225-236` == `TsvDocumentCodec.cs:185-194`
     - `WithoutPartialLastLine(string)`: `CsvDocumentCodec.cs:241-245` == `TsvDocumentCodec.cs:196-200`
     - `WithoutParameters(string?)`: `CsvDocumentCodec.cs:248-255` == `TsvDocumentCodec.cs:202-209`
     - `GetExtension(string?)`: `CsvDocumentCodec.cs:257-258` == `TsvDocumentCodec.cs:211-212`
   - **Nearly identical entry points**:
     - `Read(Stream, DocumentReadOptions?)`: `CsvDocumentCodec.cs:66-74` vs `TsvDocumentCodec.cs:54-62`
     - `Read(DocumentReadRequest)` (including `MediaTypeHeader` `header=present` and `charset` extraction): `CsvDocumentCodec.cs:79-115` vs `TsvDocumentCodec.cs:64-100`
     - `Write(RichTextDocument, Stream, DocumentWriteOptions?)`: `CsvDocumentCodec.cs:132-142` vs `TsvDocumentCodec.cs:102-112`
     - `Write(DocumentWriteRequest)` (including `RequireAtomic && !IsStaged` check): `CsvDocumentCodec.cs:145-178` vs `TsvDocumentCodec.cs:114-147`
2. **`CsvReader` vs. `TsvReader`**:
   - Identical `CancellationStride = 1024`, truncation `LimitBytes` error reporting (`CsvReader.cs:40-46` vs `TsvReader.cs:25-31`), `CsvTextDecoder.Decode` call (`48` vs `33`), and `BuildTable` rectangular padding / `LimitParagraphs` / `LimitRun` / `RowRagged` / `isHeader` construction (`CsvReader.cs:90-170` vs `TsvReader.cs:86-162`).
3. **`CsvWriter` vs. `TsvWriter`**:
   - Identical fields (`_document`, `_options`, `_cancellationToken`, `_output`, `_diagnostics`, `_reported`, `_escapedFormulas`), `Write` revision acceptance (`RevisionDisplay.HasRevisions` / `WithoutDeletions`, `CsvWriter.cs:76-93` vs `TsvWriter.cs:46-63`), `Build` (`CsvWriter.cs:95-123` vs `TsvWriter.cs:65-93`: `FormulaEscaped`, `DocumentMetadataReport.Describe`, UTF-8 + optional 3-byte BOM), `WriteBody` (`125-142` vs `95-112`), `WriteLooseParagraph` (`145-155` vs `114-124`), `ParagraphText` run loop (`235-275` vs `203-243`), `ReportTableLayout` (`332-352` vs `281-298`), `ReportDocumentLevel` (`354-361` vs `300-307`), and `ReportOnce` (`363-367` vs `309-313`).

#### B. Subtle Semantic Differences & Divergent Bugs Uncovered
1. **Grammar (RFC 4180 vs. IANA `text/tab-separated-values`)**:
   - **CSV** (`CsvParser.cs:26-142`, `CsvReader.cs:124-135`, `CsvWriter.cs:302-330`): Supports double-quote enclosure (`"..."`), `""` quote escaping, embedded `\r`/`\n` inside quoted fields (projected as multi-paragraph `TableCell`s on read and rejoined with `\n` on write), `sep=` first-line directive (`CsvReader.cs:51-55`), delimiter sniffing (`CsvReader.cs:57`), and `QuoteUnterminated` / `QuoteStray` diagnostics.
   - **TSV** (`TsvReader.cs:53-84`, `TsvWriter.cs:245-279`): Per IANA registration, `"` has no special meaning on read or write; tabs (`\t`) and line breaks (`\r`, `\n`, `U+2028`) cannot appear inside a field, so `TsvReader` always produces 1 paragraph per cell (`TsvReader.cs:126`) and `TsvWriter.AppendSanitized` (`TsvWriter.cs:254-255`) replaces `\t`, `\r`, `\n`, and `SoftBreak` with `' '`.
2. **BUG in `TsvWriter.WriteTable` — Missing `IsRowSpanContinuation` Skip (`TsvWriter.cs:145-157`)**:
   - `CsvWriter.WriteTable` (`CsvWriter.cs:179-189`) reports `CsvDiagnosticCodes.TableSpan` and then executes `if (cell.IsRowSpanContinuation) continue;` (`187-188`).
   - `TsvWriter.WriteTable` (`TsvWriter.cs:146-156`) reports `CsvDiagnosticCodes.TableSpan` ("empty fields after it"), **omits `if (cell.IsRowSpanContinuation) continue;`**, and proceeds to execute `fields[cell.ColumnIndex] = CellText(table, cell, written);` — duplicating or misplacing text into row-spanned continuation cells!
3. **Divergent Table Edge-Case Handling in `CsvWriter` vs. `TsvWriter`**:
   - **Multi-paragraph cells**: `CsvWriter.CellText` (`212-229`) preserves empty paragraphs (`"\n"` between every paragraph); `TsvWriter.CellText` (`190-197`) skips empty paragraphs (`if (text.Length == 0) continue;`) and joins non-empty ones with `' '`.
   - **Out-of-range / colliding `ColumnIndex`**: `CsvWriter` (`198-199`) clamps `Math.Min(cell.ColumnIndex, columns - 1)` and concatenates collisions with `"\n"`; `TsvWriter` (`153-156`) drops `cell.ColumnIndex >= columns` and overwrites collisions.
   - **Uncovered table paragraphs**: `CsvWriter` (`205-209`) bounds-checks `table.ParagraphIndex + i < _document.ParagraphCount` and calls `WriteLooseParagraph` (reporting `TextOutsideTable`); `TsvWriter` (`162-170`) lacks the `_document.ParagraphCount` guard and calls `WriteRecord([text])` directly without reporting `TextOutsideTable`.
   - **Inconsistent diagnostic messages**: `TsvDocumentCodec` / `TsvReader` / `TsvWriter` reuse `CsvDiagnosticCodes` (`csv.*`), and `TsvWriter.cs:179` still says `"CSV holds only one grid"` while lines `55, 219, 224, 303, 306` say `"TSV"`.
4. **BUG in `TsvDocumentCodec.Probe` (`TsvDocumentCodec.cs:41` -> `CsvSniffer.cs:98-127`)**:
   - `TsvDocumentCodec.Probe` calls `CsvSniffer.LooksTabularWith(WithoutPartialLastLine(text), '\t')`. `LooksTabularWith` calls `FieldCounts`, which parses using `new CsvParser(text, '\t')` (`CsvSniffer.cs:115`)! A valid IANA TSV file whose field starts with a literal unclosed `"` (e.g. `"inch\t2.54`) sets `parser.SawUnterminatedQuote = true` and swallows subsequent lines, causing `LooksTabularWith` to return `false` and downgrading TSV probe confidence!
5. **Awkward Option-Type Coupling**:
   - `TsvDocumentCodec` validates `CsvReadOptions` / `CsvWriteOptions` (`TsvDocumentCodec.cs:58, 68, 108, 118`), meaning `InvalidOptions` tells callers `"The TSV codec requires CsvReadOptions..."`, while `TsvReader` and `TsvWriter` silently ignore `CsvReadOptions.Delimiter` and `CsvWriteOptions.Delimiter`!

**Consolidation Recommendation**: Extract a shared internal `DelimitedTextCodecCore` / `DelimitedTableBuilder` / `DelimitedTableWriter` parameterized by a `DelimitedDialect` strategy (RFC 4180 quoted vs. IANA literal-tab), fixing the `TsvWriter` row-span continuation bug and TSV sniffer quote mismatch in one place.

---

### Candidate 2: Workbook `*ReadResult` Wrapper Types (`Xlsx`, `Ods`, `Xls`, `Csv`)

**Files & Line Ranges:**
- `XlsxReadResult.cs` (lines 11–26)
- `OdsReadResult.cs` (lines 11–26)
- `XlsReadResult.cs` (lines 8–19)
- `CsvReadResult.cs` (lines 12–39: `CsvReadResult` & `TsvReadResult`)

#### Comparison & Semantic Divergences
- **`XlsxReadResult` and `OdsReadResult` are 100% identical** except for namespace and type name:
  - Both have a `public` constructor `(RichTextDocument, SpreadsheetWorkbook, IEnumerable<DocumentDiagnostic>?, DocumentResultStatus)` and non-nullable `public SpreadsheetWorkbook Workbook { get; }` initialized via `workbook ?? new SpreadsheetWorkbook([])`.
  - **Subtle side effect**: Because `SpreadsheetWorkbook([])` (`SpreadsheetModel.cs:255-260`) eagerly substitutes `[new SpreadsheetWorksheet("Sheet1", [])]` when given an empty list, **rejected** XLSX and ODS reads (`XlsxReader.cs:74, 84, 91, 97`; `OdsReader.cs:40, 49, 55, 63`) still expose a non-null `Workbook` containing `"Sheet1"` alongside `RichTextDocument.Empty`!
- **`XlsReadResult` (`XlsReadResult.cs:8-19`)** has an `internal` constructor and a **nullable** `public SpreadsheetWorkbook? Workbook { get; }`, which is `null` when `Status == DocumentResultStatus.Rejected` (`XlsDiagnostics.cs:26`).
- **Missing base constructor parameters**: `DocumentReadResult` (`DocumentReadResult.cs:35-37`) accepts `(document, diagnostics, status, resources, metadata)`. `CsvReadResult` and `TsvReadResult` (`CsvReadResult.cs:12-39`) forward `resources` and `metadata`, whereas `XlsxReadResult`, `OdsReadResult`, and `XlsReadResult` omit `resources` and `metadata` completely (blocking future `docProps/core.xml`, `meta.xml`, or `\u0005SummaryInformation` metadata population).

**Consolidation Recommendation**: Introduce a shared `SpreadsheetReadResult : DocumentReadResult` in `Broiler.Documents.Model.Spreadsheets` (or `Broiler.Documents`) forwarding `resources` and `metadata` (with format-specific subclasses deriving trivially from it if binary/source compatibility requires keeping `XlsxReadResult` / `OdsReadResult` / `XlsReadResult`). Standardize `Workbook` behavior on `Rejected` results.

---

### Candidate 3: Cell Appearance, Colors, Theme/Palette, Borders & Column Widths (`Xlsx`, `Ods`, `Xls`)

**Files & Line Ranges:**
- `XlsxCellAppearance.cs` (11–125), `XlsxColumnWidth.cs` (5–19), `XlsxReader.cs` (157–263, 603–610), `XlsxWriter.cs` (225–394)
- `OdsCellAppearance.cs` (10–121), `OdsCellStyles.cs` (20–141), `OdsWriteStyles.cs` (11–119), `OdsReader.cs` (665–701, 886–940)
- `XlsStyles.cs` (10–296), `XlsSheetReader.cs` (470–471), `XlsWriter.cs` (164–167, 312–405)
- `Shared\Spreadsheets\SpreadsheetIndexedPalette.cs` (6–19)

#### Concrete Comparisons
1. **Hyperlink Default Styling — Exact Duplicate (`XlsxReader` vs. `OdsReader`)**:
   - `XlsxReader.cs:603-610` and `OdsReader.cs:694-700` are **character-for-character identical**:
     ```csharp
     if (font == InlineStyle.Default)
         font = font with { Foreground = new BColor(17, 85, 204), Underline = true, LinkHref = hyperlink.Target };
     else if (!font.IsLink)
         font = font with { LinkHref = hyperlink.Target };
     ```
2. **Excel Column Width Math — Duplicate (`XlsxColumnWidth` vs. `XlsSheetReader` / `XlsWriter`)**:
   - `XlsxColumnWidth.ToPoints` (`XlsxColumnWidth.cs:12-14`):
     `Math.Truncate(Math.Clamp(width, 0, 255) * digitWidth + Math.Truncate(128 / digitWidth) * digitWidth / 256) * 0.75`
   - `XlsSheetReader.ColumnPoints` (`XlsSheetReader.cs:470-471`):
     `Math.Truncate(Math.Clamp(width, 0, 255) * 7 + 18 * 7 / 256d) * 0.75` (identical formula with `digitWidth = 7`, since `Math.Truncate(128 / 7.0) == 18`).
   - Inverse conversion: `XlsxColumnWidth.FromPoints` (`XlsxColumnWidth.cs:16-18`) vs. `XlsWriter.Worksheet` (`XlsWriter.cs:164`: `Math.Round((column.Width.Value / 0.75 - 5) / 7 * 256)`). Moving `SpreadsheetColumnWidth` alongside `SpreadsheetIndexedPalette` in `src/Shared/Spreadsheets/` would share both directions cleanly.
3. **Color & Theme Resolution**:
   - `SpreadsheetIndexedPalette` (`src/Shared/Spreadsheets/SpreadsheetIndexedPalette.cs`) is already shared via `<Compile Include>` in `Broiler.Documents.Xlsx.csproj` and `Broiler.Documents.Xls.csproj`.
     - *Semantic difference*: BIFF8 `PALETTE` (`XlsStyles.cs:79-94, 240-251`) overrides indices `8..63` (`palette[index - 8]`) and treats `0x40`/`0x7FFF` as automatic and `0x41` as white; SpreadsheetML `<indexedColors>` (`XlsxCellAppearance.cs:26-30`) overrides `0..63` directly.
   - **OOXML Theme + HSL Tint (`Xlsx` vs. `Docx`)**: `XlsxCellAppearance.ReadColor` (`XlsxCellAppearance.cs:32-54`) resolves OOXML `clrScheme` slots (`lt1`, `dk1`, `lt2`, `dk2`, `accent1..6`, `hlink`, `folHlink`) and applies HSL luminance tinting independently of `DocxDrawingColor` / `DocxTheme` (`DocxDrawingColor.cs:41-104`).
   - **Intra-ODF Color Parsing (`Ods` vs. `Odt`)**: Implemented **three times**:
     1. `OdsCellAppearance.ReadColor` (`OdsCellAppearance.cs:117-120`): `#RRGGBB` only.
     2. `OdsReader.TryParseOdsColor` (`OdsReader.cs:924-940`): `#RRGGBB` and `#AARRGGBB`.
     3. `OdtUnits.TryParseColor` (`OdtUnits.cs:91-106`): `#RRGGBB` + `FormatColor` (`108-109`).
4. **Subtle Alignment Defaults Across XLSX, ODS, XLS, and Model**:
   - **Model (`SpreadsheetCell`)**: `VerticalAlignment` defaults to `Top` (`0`); `Alignment` defaults to `Left` (`0`).
   - **Vertical Alignment**:
     - `OdsCellAppearance.Read` (`38-43`) and `XlsStyles.Resolve` (`136, 287`) treat unstated vertical alignment as **`Bottom`** (matching Excel and LibreOffice Calc). On write, `OdsWriteStyles.Cell` (`69-73`) explicitly writes `vertical-align="top"` for `Top` and omits the attribute for `Bottom`.
     - `XlsxReader` (`191-196`) treats unstated `<alignment vertical="..."/>` as **`Top`** (diverging from Excel's spec where unstated is `bottom`! Self-consistent with `XlsxWriter.cs:282, 332`, which explicitly writes `vertical="top"`, but external `.xlsx` files with unstated vertical alignment read as `Top` instead of `Bottom`!).
   - **Value-Dependent Horizontal Alignment ("General")**:
     - `XlsStyles.Appearance.Alignment(CellValue)` (`XlsStyles.cs:288-294`): General (`0`) aligns numbers `Right`, booleans & errors `Center`, text `Left`.
     - `OdsReader` (`OdsReader.cs:667-675`): Unstated / `value-type` alignment aligns `float`/`percentage`/`currency`/`date`/`time`/`boolean` `Right`, text `Left` (and `OdsWriteStyles.cs:67` sets `StatesLeft` + `style:text-align-source="fix"` when a number/boolean is `Left`).
     - `XlsxReader` (`XlsxReader.cs:197-203`): Maps unstated horizontal alignment unconditionally to `TextAlignment.Left` — **never right-aligning numbers or centering booleans/errors on external `.xlsx` files!**
5. **BUG in `OdsWriteStyles.ConditionalFormatStyle` (`OdsWriteStyles.cs:89-116`)**:
   - Line `107` calls `_cells.Add((null, appearance), name)` **without `_cells.TryGetValue(...)` first**! If two conditional formatting rules have the same `ConditionalFormatStyle`, or if a rule's appearance matches an already-registered cell style with `dataStyle == null`, `_cells.Add` throws `System.ArgumentException: An item with the same key has already been added`!

---

### Candidate 4: `RichTextDocument` <-> `SpreadsheetWorkbook` / `DocumentTable` Projection & Reverse Extraction

**Files & Line Ranges:**
- `SpreadsheetModel.cs` (`ToRichTextDocument`: lines 272–402; `FromRichTextDocument`: lines 407–512)
- `XlsxReader.cs` (363–366), `XlsxWriter.cs` (25)
- `OdsReader.cs` (319–370), `OdsWriter.cs` (24)
- `XlsWorkbookReader.cs` (143–147), `XlsWriter.cs` (29–68, 124–136)
- `CsvReader.cs` (90–170), `TsvReader.cs` (86–162), `CsvWriter.cs` (125–275), `TsvWriter.cs` (95–243)

#### Concrete Comparison of Read Projection
- **XLSX & XLS**: Call `workbook.ToRichTextDocument()` (`SpreadsheetModel.cs:272`), producing one `DocumentTable` per sheet (`PageBreakBefore = tables.Count > 0`), `PageGeometry.A4`, `StyleDefaults.PrintsSheets = true`, no `DocumentSection`s, and no `RunningContent`.
- **ODS**: Calls `workbook.ToRichTextDocument()` and enriches it in `OdsReader.Printed(...)` (`OdsReader.cs:339-370`) with `OdsPrintSetup` page geometries, headers/footers, `StyleDefaults` (`FontFamily`, `FontSizePoints`, `PrintsSheets = true`), and per-sheet `DocumentSection`s (`SectionBreakType.NextPage` for sheets > 0).
- **CSV & TSV**: Bypass `SpreadsheetWorkbook` completely (`CsvReader.cs:90-170`, `TsvReader.cs:86-162`), building `RichTextParagraph`s and one `DocumentTable` directly:
  - Leaves `TableCell.Value = null` and `TableCell.Formula = null` (strictly untyped text).
  - Sets `TableRow.IsHeader = options.HasHeaderRow && r == 0` (`CsvReader.cs:147`, `TsvReader.cs:139`) — note that `SpreadsheetRow` has **no `IsHeader` property**, so roundtripping a CSV with `HasHeaderRow = true` through XLSX/ODS/XLS via `FromRichTextDocument` (`SpreadsheetModel.cs:492`) drops `IsHeader`!
  - Leaves `StyleDefaults.PrintsSheets = false` (unlike XLSX/ODS/XLS).

#### Concrete Comparison of Write Extraction (Major Asymmetry Across Writers!)
| Aspect when writing `RichTextDocument` | `XlsxWriter` (`:25`) & `OdsWriter` (`:24`) via `FromRichTextDocument` | `XlsWriter` (`:29-67, 124-136`) | `CsvWriter` (`:125-275`) & `TsvWriter` (`:95-243`) |
|---|---|---|---|
| **Loose paragraphs when `Tables.Count > 0`** | **Silently dropped** (except `ParagraphIndex - 1` used as fallback sheet name at `SpreadsheetModel.cs:432-433`). Zero diagnostics! | **Throws `LegacyWriteException("xls.write.content")`** (`XlsWriter.cs:46-50`) unless paragraph is immediately before table and matches `table.Name`! | Written in body order as 1-field records; emits warning `csv.text.outside-table` (`CsvWriter.cs:151-154`). |
| **Document with `Tables.Count == 0`** | `FromRichTextDocument` (`411-424`) runs **`CellValue.Parse(text)`** (coercing `"123"`, `"10%"`, `"$5"`, `"TRUE"` to typed numbers/booleans!) and **drops `Font` & `Alignment`**! | Custom `PlainRow` (`XlsWriter.cs:65-66, 124-136`) keeps **`CellValue.FromText`** (no type coercion!), **preserves `Font` & `Alignment`**, and warns on mixed runs/lists/headings! | Each non-empty paragraph written as 1-field record with `csv.text.outside-table`. |
| **Mixed inline runs in a cell** | `FromRichTextDocument` (`478-481`) takes `StyleAt(0)` for the whole cell; **silently flattens** subsequent run styles! | In table cells, uses `FromRichTextDocument` (silently flattens); in `PlainRow`, warns `"xls.write.paragraph-style"`. | Concatenates all runs; emits warning `csv.inline-style`. |
| **Shapes / Notes / Images / Revisions / Nested Tables / RunningContent** | **Silently dropped with zero diagnostics!** | Rejects shapes, doc notes, nested tables, inline images/notes/revisions/fields (`30-31, 42, 57-59`); warns on running content (`32-33`). | Accepts revisions (`csv.revision`); omits images/notes/shapes/running content/nested tables with explicit `csv.*` warnings! |
| **Caller `options.Metadata`** | **Silently dropped with zero diagnostics!** | `LegacyWrite.Run` (`LegacyWrite.cs:26-27`) emits `DocumentDiagnosticCodes.MetadataDropped`. | Calls `DocumentMetadataReport.Describe(...)` (`CsvWriter.cs:108-111`). |

**Consolidation Recommendation**: Extract a shared workbook-extraction preflight/helper (used by XLSX, ODS, and XLS) that emits consistent diagnostics for dropped document-level features (loose paragraphs, running content, shapes, inline images/notes, revisions, metadata) and fixes `FromRichTextDocument`'s `Tables.Count == 0` loss of `Font`/`Alignment` and unintended `CellValue.Parse` coercion.

---

### Candidate 5: A1 Cell Reference, Range, and Sheet-Qualified Address Parsing/Formatting

**Files & Line Ranges:**
- `TableFormulaEngine.cs` (`CellAddress`: 238–311; `CellRangeAddress`: 316–441)
- `BiffFormulaWriter.cs` (97–129), `BiffValues.cs` (165–174)
- `OdsFormula.cs` (11–35), `OdsReader.cs` (149–160, 181–206, 772–785, 1016–1023), `OdsWriter.cs` (214, 509, 513, 561)

#### Duplication & Bugs Found
1. **Column Letter Formatting Workaround in `BiffValues.Reference` (`BiffValues.cs:171`)**:
   - Calls `new CellAddress(0, column).Format()[..^1]` instead of `CellAddress.ColumnToLetters(column)` (`TableFormulaEngine.cs:252`), which is already `public static`!
2. **A1 Reference Parsing (`BiffFormulaWriter` vs. `CellAddress`)**:
   - `CellAddress.TryParse` (`TableFormulaEngine.cs:284-310`) parses `$`-prefixed A1 references (`$B$2`), **but discards the `$` absolute/relative flags** because `CellAddress` only stores `(int Row, int Column)`.
   - Consequently, `BiffFormulaWriter.ReferenceOrBoolean` (`BiffFormulaWriter.cs:97-129`) had to hand-roll its own `$`, ASCII column-letter (`1..256`), and row (`1..65536`) parser to preserve `absoluteColumn` (`0x4000`) and `absoluteRow` (`0x8000`) flags for BIFF8 `PtgRefV`. Adding `CellAddress.TryParseReference(ReadOnlySpan<char>, out CellAddress, out bool absCol, out bool absRow)` on `CellAddress` would eliminate manual base-26 loops.
3. **Intra-ODS Duplication & BUG in ODF Sheet-Prefixed Range Parsing (`OdsReader.cs` & `OdsWriter.cs`)**:
   - ODF serializes ranges as `Sheet1.A1:Sheet1.B2` or `Sheet1.A1:B2` (and quotes sheet names with spaces as `'Sheet 1'.A1:'Sheet 1'.B2`). `OdsReader.cs` parses ODF range addresses **three separate times with three incompatible implementations**:
     - **Data Validations (`OdsReader.cs:152-159`)**: Splits on `' '`, strips up to `IndexOf('.')` (`Sheet1.A1:B2` works, **but `Sheet1.A1:Sheet1.B2` fails `CellRangeAddress.TryParse` because the second `Sheet1.` remains!**). Meanwhile `OdsWriter.cs:214` writes `r.Format()` with *no* sheet prefix.
     - **AutoFilter `database-range` (`OdsReader.cs:185-206`)**: Manually locates `dotIdx`, `colonIdx`, and `secondDot = target.IndexOf('.', colonIdx)` to handle both `Sheet1.A1:Sheet1.B2` and `Sheet1.A1:B2` (matches `OdsWriter.cs:561` which writes `$"{sheet.Name}.{af.Range.Start.Format()}:{sheet.Name}.{af.Range.End.Format()}"`).
     - **Conditional Formats (`OdsReader.cs:778-785`) — BUG**: Uses `int dotIdx = token.LastIndexOf('.'); string rangeStr = dotIdx >= 0 ? token[(dotIdx + 1)..] : token;`! **On standard LibreOffice Calc output `Sheet1.A1:Sheet1.B2`, `LastIndexOf('.')` strips `Sheet1.A1:Sheet1.` and parses ONLY `"B2"` as a 1-cell range instead of `A1:B2`!** (It only passes roundtrip tests because `OdsWriter.cs:509` happens to write `$"{sheet.Name}.{r.Format()}"` -> `Sheet1.A1:B2` with one dot!)
   - None of the three handles single-quoted sheet names containing dots or spaces (`'My.Sheet'.A1:'My.Sheet'.B2`). Consolidating into a single `OdsAddress.TryParseRange` / `OdsAddress.FormatRange` fixes all three!

---

### Candidate 6: Formula Normalization & Translation (`Xlsx`, `Ods`, `Xls`, `Csv`/`Tsv`)

**Files & Line Ranges:**
- `XlsxReader.cs` (509–515), `XlsxWriter.cs` (581–603, 762–765)
- `OdsReader.cs` (566, 1001–1028), `OdsWriter.cs` (392–396, 696), `OdsFormula.cs` (6–36)
- `BiffValues.cs` (49–174), `BiffFormulaWriter.cs` (8–151), `XlsWriter.cs` (254–278)
- `CsvWriter.cs` (304–308), `TsvWriter.cs` (269–273)

#### Comparison & Semantic Differences
1. **Leading `'='` Normalization**:
   - Model convention: `SpreadsheetCell.Formula` begins with `'='`.
   - `XlsxReader.cs:513-514` and `OdsReader.cs:1024-1025` ensure a leading `'='` on read.
   - `XlsxWriter.cs:583` and `OdsWriter.cs:394` tolerate formulas with or without `'='` on write via `.TrimStart('=')`, **whereas `BiffFormulaWriter.Encode` (`BiffFormulaWriter.cs:15`) rejects any formula where `expression[0] != '='`** (causing `XlsWriter` to drop the formula with `"xls.write.formula"` if a caller constructed `SpreadsheetCell` with `"A1+B1"` instead of `"=A1+B1"`!).
2. **ODS OpenFormula (`of:=`) Asymmetry (`OdsReader` vs. `OdsFormula`)**:
   - `OdsReader.NormalizeOdsFormula` (`OdsReader.cs:1001-1028`) strips `of:=`, `oooc:=`, and `msoxl:=` prefixes and unwraps `[.A1]` / `[.A1:.B2]` via regex (note: regex also matches inside string literals like `"=[.A1]"` and does not unwrap cross-sheet `[Sheet2.A1]`, nor strip `TRUE()` -> `TRUE` that `OdsFormula` emits!).
   - `OdsFormula.ToOpenFormula` (`OdsFormula.cs:15-35`) only translates formulas matching `SimpleToken()` (numbers, `TRUE`/`FALSE`, same-sheet `A1`, `+-*/^%()`). **Any formula containing a function call or range (`=SUM(A1:A5)`) fails `SimpleToken()` and is written verbatim as `of:=SUM(A1:A5)` without `[.A1:.A5]` brackets** (invalid OpenFormula in Calc), and OpenFormula `;` vs Excel `,` argument separators are not translated!
3. **Shared / Array Formulas**:
   - `Xls` (`BiffValues.cs:56-71`) explicitly detects `shared`, `SharedFormula`, `Array`, and `Table` records, drops the formula, retains the cached value, and emits `"xls.formula.unsupported"`.
   - `XlsxReader` (`XlsxReader.cs:510-515`) ignores `t="shared"` / `si="..."` on `<f>`: the master cell gets the base formula, while **all shared-formula follower cells (which have `<f t="shared" si="0"/>` with empty text) silently get `formula = null` with no coordinate translation and no diagnostic!**

---

### Candidate 7: Number Formats, Date Serials, 1900 Leap-Year Bug & 1904 Date System

**Files & Line Ranges:**
- `CellFormatting.cs` (`CellDateSerial`: 62–121; `CellNumberFormatter`: 450–1251)
- `XlsxReader.cs` (`BuiltinNumberFormats`: 20–51; date/number cell handling: 565–588; `HasCalendarDate`/`IsDateFormat`: 934–959), `XlsxWriter.cs` (298–305)
- `XlsStyles.cs` (`BuiltIn`: 18–27; `Display`: 145–200; `AnalyzeFormat`: 202–237), `XlsWriter.cs` (248–250, 324–328)
- `OdsNumberStyles.cs` (9–118), `OdsReader.cs` (90–95, 616–620, 645–659), `OdsWriter.cs` (398–405), `OdsWriteStyles.cs` (40–58)
- Reference: `OdtDataStyles.cs` (42–621)

#### Duplication & Subtle Semantic Divergences
1. **Built-in Format Table Duplication (`XlsxReader.BuiltinNumberFormats` vs. `XlsStyles.BuiltIn`)**:
   - `XlsxReader.cs:20-51` (28 entries) and `XlsStyles.cs:18-27` (26 entries) define the exact same ECMA-376 / BIFF8 built-in `numFmtId` 0–49 lookup table!
   - Minor drift: `XlsxReader` includes `0: "General"` and `44: "_($* #,##0.00_)"` and has trailing spaces before `;` in IDs 37–38 (`"#,##0 ;(#,##0)"` vs `"#,##0;(#,##0)"`). Should be a single shared table (e.g. on `CellFormatPresets` / `SpreadsheetBuiltinFormats`), which `XlsxWriter` (`301`) and `XlsWriter` (`327`) can also consult instead of writing standard formats as custom `numFmtId >= 164`!
2. **Four Separate Date-Format Detectors**:
   - `CellNumberFormatter.IsDateTimePattern` (`CellFormatting.cs:1205-1211`)
   - `XlsxReader.HasCalendarDate` / `IsDateFormat` (`XlsxReader.cs:934-959`) — misses month-only custom date formats like `"mmm"`!
   - `XlsStyles.AnalyzeFormat` (`XlsStyles.cs:202-237`) — cleanest single-pass scanner handling `""`, `\`, `_`, `*`, `[h]`/`[m]`/`[s]`, and `mmm`.
   - `OdsNumberStyles.IsDate` (`OdsNumberStyles.cs:99-108`) — recognizes **only 3 hardcoded strings** (`yyyy-mm-dd`, `dd.mm.yyyy`, `mm/dd/yyyy`).
3. **1904 Date System & 1900 Leap-Year Bug (Serial `60` = `1900-02-29`)**:
   - **Duplicated 1904 -> 1900 shift**: `XlsxReader.cs:570-575` and `XlsStyles.cs:154-160` implement identical `serial = numVal + 1462; if (serial < 61) serial--;`.
   - **Serial 60 handling**: Both keep `serial is >= 60 and < 61` as numeric text (`"60"`), with `XlsStyles.cs:166` emitting warning `"xls.date.serial-60"` and `XlsxReader.cs:576` doing so silently. On ODS write, `OdsWriter.cs:401-402` increments `if (serial < 60 && OdsNumberStyles.IsDate(cell.NumberFormat)) serial++;` to align pre-1900-03-01 dates with ODF's `1899-12-30` null-date, while `OdsWriteStyles.cs:41-44` omits the date format and warns on `serial is >= 60 and < 61`.
4. **Inconsistent Display Formatting & ODS Date Typing Bug**:
   - `XlsxReader` (`578`) formats **all** calendar dates as `"yyyy-MM-dd"` (ignoring `formatCode`, e.g. dropping hours/minutes on `numFmtId = 22` `"yyyy-mm-dd hh:mm"`, whereas `XlsStyles.cs:176` includes `" HH:mm:ss"` when `clock` is true!) and leaves non-date numbers as raw XML `valStr` (`586`, e.g. `"0.5"` for a `"0%"` cell instead of `"50%"`, whereas `XlsStyles.cs:194` formats via `CellNumberFormatter.Format`!).
   - **`OdsReader` Date Value-Type Bug (`OdsReader.cs:616-620, 647-659`)**: When an ODS cell has `office:value-type="date"`, line `619` initializes `cellVal = CellValue.FromText(cachedText)`. Lines `647-659` only convert `projectedValue` to a numeric serial if `OdsNumberStyles.IsDate(numberFormat)` is true (i.e., ONLY for the 3 hardcoded date styles!). Any ODS date cell using a default date style, custom date style (which sets `numberFormat = null`), or ISO date with time stays `CellValueType.Text` instead of `CellValueType.Number`! And on write, `OdsWriter.cs:398-405` writes dates as `office:value-type="float"` instead of `office:value-type="date"`.
   - Compare `OdsNumberStyles.cs` (118 lines) with `OdtDataStyles.cs` (621 lines in ODT, which already parses ODF `office:date-value` via `TryParseDateValue` and formats full ODF `number:*-style` elements!).

---

### Candidate 8: OPC Packaging in `Xlsx` (vs. `Docx`) & ODF Packaging/Units/Print in `Ods` (vs. `Odt`)

#### A. OPC Packaging & ZIP Probing (`Broiler.Documents.Xlsx` vs. `Broiler.Documents.Docx`)
1. **ZIP Local-Header Probe (`XlsxDocumentCodec.cs:92-160` vs. `DocxDocumentCodec.cs:113-176`)**:
   - `InspectZipPrefix`, `StartsWith`, `ReadUInt16`, `ReadUInt32`, `DecodeAsciiName`, and the 3-tier `Probe` logic are **nearly 100% identical**, differing only in the target part name (`"xl/workbook.xml"` vs `"word/document.xml"`).
2. **OPC Relationships & Path Normalization (`XlsxReader.cs:977-1089` vs. `DocxPackage.cs:15-161`)**:
   - `FindEntry`, `GetBaseDirectory`/`BasePartDirectory`, `GetRelationshipsPartPath`/`RelationshipsPartPath`, `NormalizePath`/`NormalizePackagePath`, and `ReadRelationships` are duplicated verbatim.
   - **SECURITY / ROBUSTNESS BUG in `XlsxReader.FindWorkbookPartPath` (`XlsxReader.cs:979-984`)**:
     ```csharp
     using Stream s = rootRelsEntry.Open();
     XDocument relsDoc = XDocument.Load(s);
     ```
     Unlike every other XML load in the solution (which goes through `DocumentPackage.LoadEntryXml`), `_rels/.rels` is loaded directly via `XDocument.Load(s)` **with no `MaxBinBytes` zip-bomb cap, no `DtdProcessing.Prohibit` setting, and no `try/catch (XmlException)`** — a corrupt `_rels/.rels` throws an unhandled `XmlException` out of `XlsxDocumentCodec.Read(Stream)`!
   - Also, `DocxPackage` normalizes ISO/IEC 29500 Strict namespaces (`DocxStrict`), which `XlsxReader` lacks, and `XlsxReader.cs:294` hardcodes `xl/comments{sheets.Count + 1}.xml` by index instead of resolving `XlsxNamespaces.CommentsRelationship` from `sheetRels`!
   - **Dead Code**: `XlsxWriter.WriteContentTypesOld` (`XlsxWriter.cs:136-163`) is completely unreferenced dead code.
3. **Deterministic ZIP XML Writing (`XlsxWriter.cs:18, 1003-1065` == `OdsWriter.cs:17, 610-672`)**:
   - `ZipTimestamp` (`1980-01-01T00:00:00Z`), `WriteXmlEntry`, `AddDiagnosticOnce`, and surrogate-aware `XmlText` control-character stripping are **100% line-for-line identical** between `XlsxWriter` and `OdsWriter` (and parallel `DocxWriter` / `OdtWriter`). They belong in `src/Shared/Packaging/DocumentPackage.cs`.

#### B. ODF Packaging, Units, Styles & Print Setup (`Broiler.Documents.Ods` vs. `Broiler.Documents.Odt`)
1. **ODF ZIP Probe & `.ots` Template Bug (`OdsDocumentCodec.cs:31-180` vs. `OdtDocumentCodec.cs:32-313`)**:
   - Both duplicate `InspectZipPrefix`, `StartsWith`, `ReadUInt16`, `ReadUInt32`, `DecodeAsciiName`, and `GetExtension`.
   - **BUG in `OdsDocumentCodec.Probe` (`OdsDocumentCodec.cs:20, 56-69`)**: `OdsDocumentCodec` registers `.ots` in its `DocumentFormatDescriptor` (`line 20`) and `OdsNamespaces.cs:21` defines `TemplateMediaType = "application/vnd.oasis.opendocument.spreadsheet-template"`, **yet `Probe` (`lines 58-68`) only checks `info.MediaType.Equals(PackageMediaType)` and returns `NoMatch` for `TemplateMediaType`!** Contrast with `OdtDocumentCodec.cs:75-83`, which explicitly matches `TemplateMediaType`!
   - **Missing Fallbacks & Flat ODF (`.fods`)**: `OdtDocumentCodec` falls back to `HasContentPart && HasManifest` when `mimetype` is missing/compressed (`OdtDocumentCodec.cs:91-99`) and supports flat XML via `OdtFlatDocument.cs` (`.fodt`, `office:document` + `office:mimetype`). Generalizing `OdtFlatDocument` + `OdtDocumentCodec.InspectZipPrefix` into `Shared/Odf/` would give ODS both manifest/content fallback probing and `.fods` support!
2. **ODF Package Manifest & Encryption (`OdtPackage.cs:79-129` vs. `OdsReader.cs`)**:
   - `OdtPackage.ReadManifest` detects `manifest:encryption-data` to reject encrypted ODF packages cleanly and uses `XmlImpliedPrefixes`. `OdsReader` ignores `META-INF/manifest.xml` completely and duplicates `FindEntry` (`OdsReader.cs:1030-1034`).
   - Also note `OdsReader.cs:261` passes a raw screaming-snake-case string `"ODS_SETTINGS_INVALID"` instead of an `ods.*` constant in `OdsDiagnosticCodes`!
3. **ODF Units (`OdsReader.TryParseLength` vs. `OdtUnits`)**:
   - `OdsReader.TryParseLength` (`OdsReader.cs:404-432`) duplicates `OdtUnits.TryParseLength` (`OdtUnits.cs:25-62`), **without `OdtUnits`'s `MaxLengthPoints = 20000.0` safety clamp** (allowing hostile/corrupt ODS column widths or row heights like `1e100in` that are finite `double`s or `1e20in` to reach layout!).
4. **ODF Print Setup (`OdsPrintSetup.cs` vs. `OdtStyles` / `OdtReader`)**:
   - Page-layout margin/dimension parsing and `text:page-number`/`text:page-count`/`text:s`/`text:tab` field walking overlap with ODT, **with two intentional Calc-specific semantic differences** (`OdsPrintSetup.cs:22-30, 131-182`):
     1. Calc includes header/footer spacing (`fo:margin-bottom`/`top`) *inside* `fo:min-height` (default 2 cm margin, 7.5 mm band), whereas Writer adds spacing to the band height.
     2. Calc headers/footers have three horizontal regions (`style:region-left`, `region-center`, `region-right`, laid out via center/right tab stops) and support `<text:sheet-name/>`.

---

### Candidate 9: Codec Entry-Point Contract (`Probe`, `Read`, `Write`, Options, Limits, Cancellation, `DocumentDestinationState`)

**Files & Line Ranges:**
- `DocumentCodec.cs` (33–218), `DocumentRequests.cs` (25–147), `DocumentWriteResult.cs` (17–90), `LegacyWrite.cs` (13–77)
- `XlsxDocumentCodec.cs` (29–90), `OdsDocumentCodec.cs` (31–99), `XlsDocumentCodec.cs` (22–91), `CsvDocumentCodec.cs` (40–196), `TsvDocumentCodec.cs` (28–157)

#### Cross-Codec Audit Matrix
| Contract Requirement | `XlsxDocumentCodec` | `OdsDocumentCodec` | `XlsDocumentCodec` | `CsvDocumentCodec` / `TsvDocumentCodec` |
|---|---|---|---|---|
| **Foreign Options Rejection (`TryValidateOptions`)** | **MISSING** (silently ignores wrong option types!) | **MISSING** (silently ignores wrong option types!) | Enforced (`XlsDocumentCodec.cs:60`, `LegacyWrite.cs:19`) | Enforced (`TryValidateOptions` on Read & Write) |
| **`MaxDocumentBytes` on Non-Seekable Stream** | **MISSING** (`if (stream.CanSeek ...)` only, `XlsxReader.cs:60`!) | **MISSING** (`if (stream.CanSeek ...)` only, `OdsReader.cs:26`!) | Enforced via `CompoundFileSource` | Enforced via `ReadAllBytes` (`CsvDocumentCodec.cs:198`) |
| **Behavior when `MaxDocumentBytes` Exceeded** | Throws `DocumentLimitExceededException` on `Read(Stream)`; `Rejected` on `Read(Request)` | Throws `DocumentLimitExceededException` on `Read(Stream)`; `Rejected` on `Read(Request)` | Always returns `Rejected` (`input.too-large`) | Truncates & emits `Error(LimitBytes)` -> **`Status = Partial`** (not `Rejected`!) |
| **`CancellationToken` Support** | Only pre-read/pre-write check in base `DocumentCodec`; **ignored inside reader/writer** | Only pre-read/pre-write check in base `DocumentCodec`; **ignored inside reader/writer** | Checked per BIFF record/row & 64 KB write chunk (`XlsBudget`, `LegacyWrite`) | Checked every 1,024 records/rows & before destination write |
| **Atomic Write & `DocumentDestinationState`** | Base checks `RequireAtomic && !IsStaged`, **but `ZipArchive` writes directly to `Destination`** (mid-write failure leaves partial bytes without `PartialDestination`) | Same as XLSX: writes directly to `Destination` via `ZipArchive` without memory staging | `LegacyWrite.Run` buffers in memory, writes 64 KB chunks, reports **`PartialDestination` vs `NotStarted`** on I/O or cancel failure! | Buffers `byte[]` in memory, writes in one call (`destination.Write`), never sets `PartialDestination` on `IOException` |
| **Sync-over-Async Hygiene** | Uses base sync `ValueTask.FromResult` | Uses base sync `ValueTask.FromResult` | Calls `.GetAwaiter().GetResult()` on `useAsync: false` `ValueTask` (`XlsDocumentCodec.cs:35, 47`) | Uses base sync `ValueTask.FromResult` |

**Consolidation Recommendation**:
1. Add `TryValidateOptions<DocumentReadOptions>` / `TryValidateOptions<DocumentWriteOptions>` to `XlsxDocumentCodec` and `OdsDocumentCodec`.
2. Enforce `MaxDocumentBytes` on non-seekable streams in `Xlsx` and `Ods` using a shared bounded stream-reading helper (matching `DocxDocumentCodec.ReadAllBytes` / `OdtDocumentCodec.ReadAllBytes` / `DocumentPackage`).
3. Share `LegacyWrite.Run`'s in-memory staging + chunked destination commit + `PartialDestination` error handling as a general `StagedStreamCommit` helper for `XlsxWriter`, `OdsWriter`, `CsvWriter`, and `TsvWriter` so failed/cancelled writes never leave silent half-written ZIP/text prefixes.

---

### Candidate 10: Text Encoding, BOM, `Windows1252` & MIME Header Handling (`Broiler.Documents.Csv`)

**Files & Line Ranges:**
- `CsvTextDecoder.cs` (28–169)
- `MediaTypeHeader.cs` (8–81)
- `Shared\Text\Windows1252.cs` (24–106)

#### Findings & Subtle Edge Cases
1. **Shared Candidates**:
   - `Windows1252` (`src/Shared/Text/Windows1252.cs`) is already cleanly shared across CSV and RTF without `CodePagesEncodingProvider` global state.
   - `MediaTypeHeader` (`TryGetParameter`, `ResolveEncoding`) and `CsvTextDecoder` (BOM detection for UTF-32 LE/BE, UTF-8, UTF-16 LE/BE + strict UTF-8 + `Windows1252` fallback + `WithoutIncompleteUtf8Tail`) have zero CSV-specific logic apart from two diagnostic code strings (`csv.encoding.invalid`, `csv.encoding.fallback`) and are prime candidates for `src/Shared/Text/` (reusable by HTML, Markdown, and plain-text codecs).
2. **Two Subtle Bugs in `CsvTextDecoder` + `MediaTypeHeader`**:
   - **Silent replacement instead of `csv.encoding.invalid` on explicit `charset=` (`MediaTypeHeader.cs:43-75` -> `CsvTextDecoder.cs:51-64`)**: `MediaTypeHeader.ResolveEncoding` returns `Encoding.UTF8`, `Encoding.ASCII`, `Encoding.Unicode`, `Encoding.BigEndianUnicode`, `Encoding.UTF32`, and `Encoding.GetEncoding(trimmed)` — **all of which default to `DecoderReplacementFallback` (`throwOnInvalidBytes: false`) in .NET!** Therefore, in `CsvTextDecoder.Decode` (`lines 53-57`), `explicitEncoding.GetString(bytes)` **never throws `DecoderFallbackException`** for invalid bytes under e.g. `text/csv; charset=utf-8` or `charset=us-ascii`: it silently substitutes `U+FFFD` (or `'?'` for ASCII!) without emitting `CsvDiagnosticCodes.EncodingInvalid`! Cloning `explicitEncoding` with `DecoderFallback.ExceptionFallback` first fixes both silent replacement and ASCII `'?'` corruption.
   - **Skipped UTF-8 tail trimming when `explicitEncoding` is UTF-8 and `truncated == true` (`CsvTextDecoder.cs:51-70`)**: `if (truncated) bytes = WithoutIncompleteUtf8Tail(bytes);` is placed at lines `69-70` *after* the `explicitEncoding` block (`51-64`), so a truncated `text/csv; charset=utf-8` stream splits a multi-byte character at `MaxDocumentBytes` into a trailing `U+FFFD`.

---

## 3. High-Impact Consolidation Summary (Prioritized)

1. **`src/Shared/Packaging/` (`DocumentPackage` + `OpcPackage` + `OdfPackage`)**:
   - Move `WriteXmlEntry`, `ZipTimestamp`, `AddDiagnosticOnce`, and surrogate-safe `XmlText` (`XlsxWriter` == `OdsWriter`) into `DocumentPackage`.
   - Extract `ZipPrefixScanner` (`InspectZipPrefix`, `StartsWith`, `ReadUInt16`, `ReadUInt32`, `DecodeAsciiName`) shared by `XlsxDocumentCodec`, `DocxDocumentCodec`, `OdsDocumentCodec`, and `OdtDocumentCodec` (fixing `.ots` `TemplateMediaType` rejection in `OdsDocumentCodec`!).
   - Extract `OpcPackage` (`FindEntry`, `ReadRelationships`, `RelationshipsPartPath`, `BasePartDirectory`, `NormalizePackagePath`) shared by `Docx` and `Xlsx` (fixing `XlsxReader.FindWorkbookPartPath`'s unsafe raw `XDocument.Load` and removing dead `WriteContentTypesOld`).
   - Share `OdfUnits` (`OdtUnits`), `OdfManifest` (`OdtPackage.ReadManifest`), `OdfAddress` (fixing `OdsReader` CF `LastIndexOf('.')` range bug!), and `OdfFlatDocument` (`.fodt`/`.fods`) between `Odt` and `Ods`.
2. **`Broiler.Documents.Csv` Unified Delimited Engine**:
   - Consolidate `CsvDocumentCodec`/`TsvDocumentCodec`, `CsvReader`/`TsvReader`, and `CsvWriter`/`TsvWriter` over an internal dialect abstraction while preserving RFC 4180 vs. IANA TSV semantics (fixing `TsvWriter`'s missing `IsRowSpanContinuation` check and `TsvDocumentCodec.Probe`'s RFC-quote sniffer bug).
3. **`Broiler.Documents.Model.Spreadsheets` & `src/Shared/Spreadsheets/`**:
   - Unify `SpreadsheetReadResult` (forwarding `resources` & `metadata`), `SpreadsheetBuiltinFormats` (IDs `0..49`), `SpreadsheetColumnWidth` (`ToPoints`/`FromPoints` shared by XLSX & XLS), `CellDateSerial` 1904->1900 normalization, format-code date analysis (`XlsStyles.AnalyzeFormat` + `CellNumberFormatter`), hyperlink default font helper, and diagnostic-aware `RichTextDocument` -> `SpreadsheetWorkbook` extraction.
4. **Codec Entry-Point Hardening (`Xlsx`, `Ods`, `Csv`/`Tsv`)**:
   - Enforce `TryValidateOptions`, non-seekable `MaxDocumentBytes` bounds, `DocumentMetadataReport.Describe`, and staged destination writes (`PartialDestination` reporting).