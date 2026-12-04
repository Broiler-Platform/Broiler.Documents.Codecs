# Phase 1 Cross-Codec Architecture Analysis: `LegacyOffice`, `Doc`, and `Xls` Cross-Check

All **25 `.cs` files** across `Broiler.Documents.LegacyOffice` (6), `Broiler.Documents.Doc` (8), and `Broiler.Documents.Xls` (11) were read completely from line 1 to EOF, and cross-checked against `src/Shared`, `Docx`, `Rtf`, `Xlsx`, and `Cli`. No files were modified.

---

## 1. Explicit File Inventory (Exact Line Counts & Roles)

### A. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.LegacyOffice` (6 files, 1,244 lines)
| # | File Path | Lines | Role Summary |
|---|-----------|------:|--------------|
| 1 | `...\Broiler.Documents.LegacyOffice\CompoundFile.cs` | 406 | Read-only MS-CFB v3/v4 container index, FAT/DIFAT/MiniFAT chain validator, root directory walker, and `CompoundStream` reader. |
| 2 | `...\Broiler.Documents.LegacyOffice\CompoundFileSource.cs` | 119 | Origin-relative `Stream` wrapper handling non-seekable `MemoryStream` buffering, input-length caps, read-byte budgets, cancellation, and position reset. |
| 3 | `...\Broiler.Documents.LegacyOffice\CompoundFileWriter.cs` | 197 | Deterministic MS-CFB v3 binary builder (`Build`) emitting header, FAT, DIFAT, MiniFAT, mini-stream, and balanced red-black directory tree, plus `Put16`/`Put32`. |
| 4 | `...\Broiler.Documents.LegacyOffice\LegacyOfficeClassification.cs` | 117 | Public `LegacyOfficeFormat` and `LegacyOfficeStatus` enums, `LegacyOfficeClassification` routing/diagnostic struct, and internal `CompoundFileException`. |
| 5 | `...\Broiler.Documents.LegacyOffice\LegacyOfficeClassifier.cs` | 328 | Content-based CFB family classifier and reader opener (`Classify`, `ClassifyAsync`, `ReadIfCompoundFile`, `Probe`, `OpenForRead`, `OpenForReadAsync`) checking BIFF BOF, Word FIB, and `EncryptedPackage`. |
| 6 | `...\Broiler.Documents.LegacyOffice\LegacyWrite.cs` | 77 | Shared write pipeline (`LegacyWrite.Run`, `LegacyWriteException`) handling options/atomic validation, metadata-dropped warning, exception-to-rejection mapping, and chunked stream output. |

### B. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Doc` (8 files, 2,149 lines)
| # | File Path | Lines | Role Summary |
|---|-----------|------:|--------------|
| 7 | `...\Broiler.Documents.Doc\DocDocumentCodec.cs` | 91 | `DOC` (`application/msword`, `.doc`) `DocumentCodec` entry point wiring `LegacyOfficeClassifier`, `DocReader`, `LegacyWrite.Run`, and `DocWriter`, plus `DocFormatException`. |
| 8 | `...\Broiler.Documents.Doc\DocReader.cs` | 262 | Partial `DocReader` core: validates FIB protection/template flags, checks CFB storages/property sets, reads CLX piece table (`FcCompressed` vs UTF-16LE), and defines stream/span/budget/diagnostic helpers. |
| 9 | `...\Broiler.Documents.Doc\DocFormatting.cs` | 371 | Partial `DocReader`: reads 512-byte FKP formatting pages, binary-searches runs, parses SPRMs (`NextProperty`), and applies paragraph/character/tab/section/page-geometry properties, `ico` colors, and `COLORREF`. |
| 10 | `...\Broiler.Documents.Doc\DocStyles.cs` | 252 | Partial `DocReader`: parses `STSH` style records (with cycle-checked inheritance), `SttbfFfn` font table, and `PlfLst`/`PlfLfo` list definitions and level overrides. |
| 11 | `...\Broiler.Documents.Doc\DocTables.cs` | 188 | Partial `DocReader`: parses `sprmTDefTable` (`RowGrid`) and cell-margin SPRMs, and projects rectangular/horizontally-merged tables (`TableProjection`) or flattens unsupported grids. |
| 12 | `...\Broiler.Documents.Doc\DocProjection.cs` | 326 | Partial `DocReader`: walks body CPs across pieces/runs, resolves list styles, tracks complex fields (`0x13`/`0x14`/`0x15`) and `HYPERLINK` targets, filters revisions/anchors/controls, validates surrogates, and builds `RichTextDocument`. |
| 13 | `...\Broiler.Documents.Doc\DocWriter.cs` | 314 | Partial `DocWriter`: validates export subset, emits body/table text and `HYPERLINK` fields (`PlcfFldMom`), writes FIB + `WordDocument` + `1Table`, and packages via `CompoundFileWriter.Build`. |
| 14 | `...\Broiler.Documents.Doc\DocWriterFormatting.cs` | 345 | Partial `DocWriter`: encodes character/paragraph/section SPRMs, single-level list `PlfLst`/`PlfLfo`, `SttbfFfn` fonts, minimal `STSH`, `Dop`, 512-byte FKP pages, and twip/half-point/240th-line unit helpers. |

### C. Cross-Checked `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xls` (11 files, 2,314 lines)
| # | File Path | Lines | Role Summary |
|---|-----------|------:|--------------|
| 15 | `...\Broiler.Documents.Xls\BiffCursor.cs` | 163 | Bounded BIFF8 substream record cursor (`Peek`, `Read`, `ReadBof`, `SkipContinuations`, `CheckPadding`), `BiffBytes` LE readers, `BiffType` enum, and `XlsBudget`. |
| 16 | `...\Broiler.Documents.Xls\BiffFormulaWriter.cs` | 151 | Recursive-descent formula parser encoding scalar arithmetic, numbers, booleans, and same-sheet `A1` references into BIFF8 postfix `Ptg` tokens. |
| 17 | `...\Broiler.Documents.Xls\BiffStrings.cs` | 148 | `ref struct` BIFF8 string and `SST` decoder handling `CONTINUE` record character-array width transitions and UTF-16 surrogate validation. |
| 18 | `...\Broiler.Documents.Xls\BiffValues.cs` | 175 | Decodes BIFF8 `RkNumber`, `NUMBER`, `BOOLERR`, and `FORMULA` records (cached values + postfix token decompiler `Translate`). |
| 19 | `...\Broiler.Documents.Xls\XlsDiagnostics.cs` | 43 | Deduplicating `XlsDiagnostics` collector (`Warn`, `Omit`, `Reject` with optional `DocumentDiagnosticLocation` byte offset) and `BiffFormatException`. |
| 20 | `...\Broiler.Documents.Xls\XlsDocumentCodec.cs` | 92 | `XLS` (`application/vnd.ms-excel`, `.xls`) `DocumentCodec` entry point wiring `LegacyOfficeClassifier`, `XlsWorkbookReader`, `LegacyWrite.Run`, and `XlsWriter`. |
| 21 | `...\Broiler.Documents.Xls\XlsReadResult.cs` | 19 | `DocumentReadResult` subclass exposing `SpreadsheetWorkbook? Workbook` alongside its `RichTextDocument` projection. |
| 22 | `...\Broiler.Documents.Xls\XlsSheetReader.cs` | 477 | Reads a BIFF8 worksheet substream (cells, `MULRK`/`MULBLANK`, rows, columns, merges, embedded chart skipping, omission warnings) into `SpreadsheetWorksheet`. |
| 23 | `...\Broiler.Documents.Xls\XlsStyles.cs` | 296 | Reads BIFF8 `FONT`, `FORMAT`, `PALETTE`, and `XF` records, resolves indexed colors via `SpreadsheetIndexedPalette`, and formats numeric/date/elapsed-time display text. |
| 24 | `...\Broiler.Documents.Xls\XlsWorkbookReader.cs` | 232 | Reads BIFF8 workbook globals (`WriteProtect`/`FilePass`/`Template`, `BoundSheet8`, `SST`, `Date1904`, styles), checks CFB container omissions, validates substream bounds, and runs `XlsSheetReader`. |
| 25 | `...\Broiler.Documents.Xls\XlsWriter.cs` | 518 | Serializes `RichTextDocument`/`SpreadsheetWorkbook` into BIFF8 `Workbook` stream (globals, styles, `SST` with `CONTINUE` splits, worksheets, cells, formulas, merges) via `CompoundFileWriter.Build`. |

---

## 2. Cross-Codec & Intra-Codec Duplication / Consolidation Candidates

### Candidate Group A: Codec Shell, `LegacyOffice` Read/Write Pipeline & Container Diagnostics

#### A1. `DocDocumentCodec` vs `XlsDocumentCodec` (`ReadCore`, Stream Overloads, & **Unhandled `DocumentLimitExceededException` Bug in `DocDocumentCodec`**)
- **Exact Locations**:
  - `Broiler.Documents.Doc\DocDocumentCodec.cs`: `Probe` (`L22-23`), `Read(Stream, ...)` (`L26-31`), `Read`/`ReadAsync` (`L34-38`), `Write(RichTextDocument, Stream, ...)` (`L41-42`), `Write`/`WriteAsync` (`L45-50`), `ReadCore` (`L55-85`)
  - `Broiler.Documents.Xls\XlsDocumentCodec.cs`: `Probe` (`L22-23`), `Read(Stream, ...)` (`L26-31`), `Read`/`ReadAsync` (`L34-39`), `Write(RichTextDocument, Stream, ...)` (`L42-43`), `Write`/`WriteAsync` (`L46-51`), `ReadCore` (`L56-91`)
  - `Broiler.Documents.LegacyOffice\LegacyWrite.cs`: `LegacyWrite.Run` (`L15-76`)
  - `Broiler.Documents.LegacyOffice\LegacyOfficeClassifier.cs`: `OpenForReadCore` (`L150-185`)
- **Analysis & Semantic Differences**:
  - `Probe` (`LegacyOfficeClassifier.Probe`) and `Write`/`WriteAsync` (`LegacyWrite.Run`) are **already cleanly consolidated** in `LegacyOffice`.
  - However, the **read-side counterpart (`LegacyRead`) is missing**, leaving ~40 lines of near-identical `Read(Stream)` + `Write(..., Stream)` + `ReadCore` exception-mapping boilerplate duplicated between `DocDocumentCodec` and `XlsDocumentCodec`:
    1. Exact options-type check (`request.Options.GetType() != typeof(DocumentReadOptions)` -> `DocumentDiagnosticCodes.OptionsInvalid`).
    2. `LegacyOfficeClassifier.OpenForReadAsync` / `OpenForRead` dispatch on `useAsync`.
    3. Catching `CompoundFileException`, format exception (`DocFormatException` vs `BiffFormatException`), `OperationCanceledException when (request.CancellationToken.IsCancellationRequested)` -> `Cancelled`, and `IOException | NotSupportedException | ObjectDisposedException` -> `InputUnreadable`.
  - **CRITICAL BUG / ASYMMETRY DISCOVERED**:
    - Unlike `LegacyOfficeClassifier.ClassifyCore` (`L110-129`) and `Inspect` (`L131-148`), `LegacyOfficeClassifier.OpenForReadCore` (`L150-185`) does **not** catch `DocumentLimitExceededException` when `request.Input.KnownLength > maxLength` (`L156`), when `CompoundFileSource.Open` overflows `maxLength` (`CompoundFileSource.cs:28, 38, 62`), or when `CompoundFile.Read` exceeds `MaxAllocationTableBytes` / `FollowChain` limits (`CompoundFile.cs:112, 220, 229`).
    - `XlsDocumentCodec.ReadCore` (`L79-82`) explicitly catches `DocumentLimitExceededException` -> `diagnostics.Reject(DocumentDiagnosticCodes.InputTooLarge, exception.Message)`.
    - `DocDocumentCodec.ReadCore` (`L68-84`) **omits `catch (DocumentLimitExceededException)`** (because `DocReader.CheckBudget` at `DocReader.cs:222` throws `DocFormatException(..., DocumentDiagnosticCodes.InputTooLarge)` instead of `DocumentLimitExceededException`). Consequently, calling `DocDocumentCodec.Read` on an input exceeding `MaxDocumentBytes` or CFB chain limits leaks an unhandled `DocumentLimitExceededException` instead of returning a `Rejected` `DocumentReadResult`!
  - **Other Semantic Differences**:
    - **Return type covariance**: `XlsDocumentCodec.Read` returns covariant `XlsReadResult` (`Workbook = null` on rejection via `XlsDiagnostics.Reject`, `XlsDiagnostics.cs:23-27`), requiring `async`/`await` upcast in `XlsDocumentCodec.ReadAsync` (`L38-39`), whereas `DocDocumentCodec.Read` returns `DocumentReadResult`.
    - **Diagnostic byte offset**: `BiffFormatException` carries `long Offset` (Workbook-stream offset) attached as `DocumentDiagnosticLocation(byteOffset: at)` (`XlsDiagnostics.cs:32`, `XlsDocumentCodec.cs:77`); `DocFormatException` (`DocDocumentCodec.cs:88-91`) carries no offset.
  - **Consolidation Recommendation**: Add `LegacyRead.Run<TResult>(...)` in `Broiler.Documents.LegacyOffice` (mirroring `LegacyWrite.Run`) — or wrap `DocumentLimitExceededException` into `CompoundFileException(new(LegacyOfficeStatus.LimitExceeded))` inside `LegacyOfficeClassifier.OpenForReadCore` — to eliminate the duplicated `ReadCore` try/catch pyramid and fix the unhandled `DocumentLimitExceededException` in `DocDocumentCodec`.

#### A2. Deduplicated Diagnostic Collector & Write `Warn`/`Check` Boilerplate
- **Exact Locations**:
  - Read side: `DocReader.cs` (`_diagnostics`, `_diagnosticCodes`, `_partial`, `Warn`, `Loss` at `L22-24, 231-241`) vs `XlsDiagnostics.cs` (`_items`, `_codes`, `IsPartial`, `Warn`, `Omit`, `Reject`, `Add` at `L7-34`).
  - Write side: `DocWriter.cs` (`_warnings`, `Warn`, `Check` at `L19, 289-299`) vs `XlsWriter.cs` (`_warnings`, `Warn`, `Check` at `L22, 507-516`).
- **Semantic Comparison**:
  - **Read side**: Identical state machine — `List<DocumentDiagnostic>` + ordinal `HashSet<string>` code deduplication + `_partial`/`IsPartial` flag flipped by `Loss`/`Omit` + `partial ? DocumentResultStatus.Partial : DocumentResultStatus.Success`. `XlsDiagnostics` generalizes `DocReader` solely by accepting an optional `long? offset = null` for `DocumentDiagnosticLocation(byteOffset: at)`.
  - **Write side**: `DocWriter` (`Warn` / `Check`) and `XlsWriter` (`Warn` / `Check`) are **token-for-token identical** except for the prefix string (`"doc.write."` vs `"xls.write."`). Both belong in `Broiler.Documents.LegacyOffice` (e.g., `LegacyDiagnostics` and `LegacyWriteContext`).

#### A3. CFB Container-Level Omissions, Protection, & Template Diagnostics (`DocReader` vs `XlsWorkbookReader` vs `LegacyOfficeClassifier`)
- **Exact Locations**:
  - `DocReader.cs`: FIB protection/template/edit-restriction checks (`L33-37, 55-56`), root storages & property sets (`L61-72`)
  - `XlsWorkbookReader.cs`: `WriteProtect`/`FilePass`/`Template`/`ObProj` (`L21-24, 41-44, 99-101`), `NoteContainerOmissions` (`L200-214`)
  - `XlsSheetReader.cs`: worksheet-level `FilePass` (`L116-117`)
  - `LegacyOfficeClassifier.cs`: `Identify` / `IdentifyWorkbook` / `IdentifyWord` (`L219-324`)
- **Semantic Differences & Diagnostic Code Inconsistency**:
  1. **CFB Property Sets (`\u0005SummaryInformation` / `\u0005DocumentSummaryInformation`)**:
     - `DocReader.cs:70-72` and `XlsWorkbookReader.cs:202-204` run the **exact same check** with the **exact same message** (`"Compound-file property sets were omitted."`), **BUT** `XlsWorkbookReader` emits shared `DocumentDiagnosticCodes.MetadataDropped` while `DocReader` emits custom `"doc.metadata.omitted"`! (Note `LegacyWrite.cs:27` emits `DocumentDiagnosticCodes.MetadataDropped` for *both* DOC and XLS on write). A helper `CompoundFile.HasSummaryPropertySets` belongs in `LegacyOffice`, and the diagnostic code discrepancy (`MetadataDropped` vs `"doc.metadata.omitted"`) should be consciously aligned or documented.
  2. **Root Storage Name Casing**:
     - `CompoundFile.IndexDirectory` (`CompoundFile.cs:313, 322`) already uppercases all `_rootStorageNames` via `NormalizeName`. `XlsWorkbookReader.cs:208` compares `name == "_VBA_PROJECT_CUR"` (ordinal uppercase), whereas `DocReader.cs:63-66` redundantly uses `StringComparison.OrdinalIgnoreCase` for `"Macros"`, `"_VBA_PROJECT_CUR"`, and `"ObjectPool"`.
  3. **Write-Reservation / Read-Only Recommendation Asymmetry**:
     - `DocReader.cs:55-56` warns `"doc.edit-restriction"` when FIB `fReadOnlyRecommended` / `fWriteReservation` (`flags & 0xC00`) is set.
     - `XlsWorkbookReader.cs:21-22` silently consumes BIFF8 `WriteProtect` (`0x0086`) with no diagnostic.
  4. **Format-Specific Encryption/Template Checks (Should Stay Format-Specific)**:
     - CFB OOXML encryption (`EncryptionInfo` + `EncryptedPackage` -> `"legacy-office.package.encrypted"`) is already centralized in `LegacyOfficeClassifier.Identify` (`L224-225, 234-235`).
     - Binary payload protection (`DocReader.cs:34-35` FIB `flags & 0x8100` -> `"doc.protection.unsupported"`; `XlsWorkbookReader.cs:23-24, 41-42` & `XlsSheetReader.cs:116-117` `BiffType.FilePass` -> `"xls.protected"`) and templates (`DocReader.cs:36-37` FIB `flags & 3` -> `"doc.kind.unsupported"`; `XlsWorkbookReader.cs:43-44` `BiffType.Template` -> `"xls.template"`) depend on format headers/records and rightly remain in `Doc` and `Xls`.
     - Note in `LegacyOfficeClassifier.IdentifyWord` (`L277-279`): `encrypted` checks `(UInt16(header, 10) & 0x0100) != 0` (`fEncrypted`) to skip FIB `csw`/`clw`/`RgFcLcb` validation and route to `DocReader`; XOR-obfuscated files (`0x8000` `fObfuscated` without `0x0100`) still have an unencrypted FIB header so they pass lines `280-317` and then get rejected by `DocReader`'s `0x8100` check.

#### A4. CLI `DocumentIo.Load` Duplicating `LegacyOfficeClassifier.ReadIfCompoundFile` Routing
- **Exact Locations**: `LegacyOfficeClassifier.cs:46-86` (`ReadIfCompoundFile`) vs `Broiler.Documents.Cli\Documents\DocumentIo.cs:89-99, 125-130` (`Load`).
- **Semantic Difference**: `DocumentIo.Load` manually invokes `LegacyOfficeClassifier.Classify` + `SelectCodec` + `Codec.Read` instead of `ReadIfCompoundFile` because `DocumentIo` supports a per-codec `Func<DocumentCodec, DocumentReadOptions>? optionsFor` hook (`L93`) and captures `LoadedDocument` (`Codec` + `Probe` + `Result`).

---

### Candidate Group B: Binary Reading/Writing Primitives & Intra-`LegacyOffice` Constants

#### B1. Little-Endian Span Read/Write Helpers Across `LegacyOffice`, `Doc`, and `Xls`
- **Exact Locations**:
  - `CompoundFile.cs:363-367`: `Int32(bytes, offset)`, `UInt16(bytes, offset)` (unchecked `bytes[offset..]`, `UInt16` returns `int`)
  - `LegacyOfficeClassifier.cs:326-327`: `UInt16(bytes, offset)` (exact duplicate of `CompoundFile.UInt16` in the same assembly!)
  - `CompoundFileWriter.cs:181-185`: `internal static void Put16(Span<byte>, int, int)` and `Put32(Span<byte>, int, int)` (already shared into `DocWriter.cs:8` and `DocWriterFormatting.cs:7` via `using static`)
  - `DocReader.cs:243-253`: `Slice(bytes, at, count)`, `U16` (`ushort`), `I16` (`short`), `U32` (`uint`), `I32` (`int`)
  - `BiffCursor.cs:76-94` (`BiffBytes`): `U16` (`int`), `I32` (`int`), `U32` (`uint`), `Double` (`double`), `Require`, `Exact`
  - `BiffFormulaWriter.cs:90-92, 146-150`: manual byte-shift loops for LE `double` and `ushort` (`Word`) into `List<byte>`
  - *(Also in `src/Shared/Resources`: `EmfRasterizer.cs:901-903` `I32`/`U32` and `WmfRasterizer.cs` `U16`/`I16`/`U32`)*
- **Semantic Differences**:
  - **Bounds-checking & exception contract**: `DocReader.U16/I16/U32/I32` wraps **every** primitive read in `Slice(...)` (`DocReader.cs:243-248`), throwing `DocFormatException("A DOC structure is truncated.")` on out-of-bounds. Conversely, `BiffBytes.U16/I32/U32/Double` performs raw `data[offset..]` (which throws `ArgumentOutOfRangeException` if a caller forgets `BiffBytes.Require`/`Exact`) because BIFF errors require `long offset` (`BiffFormatException(offset, ...)`).
  - **Consolidation Recommendation**:
    - **Intra-`LegacyOffice` (definite)**: Deduplicate `UInt16`/`Int32` (`CompoundFile.cs:363-367` vs `LegacyOfficeClassifier.cs:326-327`) AND deduplicate CFB format constants duplicated between `CompoundFile.cs` (`L14-32`: `Signature`, `HeaderSize = 512`, `MiniSectorSize = 64`, `MiniStreamCutoff = 4096`, `FreeSector = -1`, `EndOfChain = -2`, `FatSector = -3`, `DifatSector = -4`) and `CompoundFileWriter.cs` (`L14-19, 116-125, 191`: `new byte[] { 0xd0, 0xcf, ... }`, `Sector = 512`, `MiniSector = 64`, `Free = -1`, `End = -2`, `Fat = -3`, `Difat = -4`, `4096`).
    - **Cross-codec (`DocReader` vs `BiffBytes`)**: Keep `DocReader.Slice/U16/I16/U32/I32` and `BiffBytes` separate because their failure exceptions (`DocFormatException` vs `BiffFormatException(long offset, ...)`) are tied to format error contracts.

#### B2. Stream/Record Cursor & Budget Models (`DocReader` vs `BiffCursor` + `XlsBudget`)
- **Exact Locations**: `DocReader.cs:206-229` (`ReadRange`, `ReadInto`, `CheckBudget`, `Require`) vs `BiffCursor.cs:9-74, 119-163` (`BiffCursor`, `XlsBudget`).
- **Semantic Differences**:
  - `Doc` is **random-access offset/length table-driven** (FIB pairs into `WordDocument`/`1Table`/`0Table`/`Data`, 512-byte FKP pages, variable-length SPRMs in `DocFormatting.NextProperty`), whereas `Xls` is **sequential record-framed** (4-byte BIFF record headers + max 8224-byte payloads + `CONTINUE` `0x003C` continuations). `BiffCursor` is strictly BIFF8-specific and must stay in `Broiler.Documents.Xls`.
  - `XlsBudget` (`BiffCursor.cs:119-163`) tracks **cumulative** consumption (`Charge(ref used, count, max)` with overflow-safe `count > maximum - used`) throwing `DocumentLimitExceededException`, whereas `DocReader.CheckBudget` (`DocReader.cs:219-223`) checks **point-in-time** sizes/counters (`_propertiesRead`, `sourceParagraphCount`, `runs.Count`, `paragraphs.Count`) throwing `DocFormatException(..., DocumentDiagnosticCodes.InputTooLarge)`.

---

### Candidate Group C: Character Encoding — Windows-1252 vs BIFF8 Latin-1 vs UTF-16LE & Surrogates

#### C1. Compressed 8-Bit String Decoding (`DocReader.DecodeCompressed` vs `BiffStrings.ReadCharacters` vs `Windows1252.cs`)
- **Exact Locations**:
  - `src\Shared\Text\Windows1252.cs:24-73` (linked into `Doc`, `Rtf`, `Csv`; **not** linked into `Xls`)
  - `Broiler.Documents.Doc\DocReader.cs:151-164` (`ReadBody` piece loop + `DecodeCompressed`)
  - `Broiler.Documents.Xls\BiffStrings.cs:80-109` (`ReadCharacters`)
- **CRITICAL Semantic Difference (DO NOT MERGE!)**:
  - **MS-DOC §2.4.1 (`FcCompressed`)**: Compressed 8-bit pieces in Word 97–2003 are **neither pure Latin-1 nor full Windows-1252**! Bytes `0x80` (`€` in CP1252), `0x8E` (`Ž`), and `0x9E` (`ž`) remain unmapped Latin-1/C1 `(char)value`, while **only** `0x82..0x8C`, `0x91..0x9C`, and `0x9F` map via Windows-1252 (`DocReader.cs:162-163`: `value is >= 0x82 and <= 0x8c or >= 0x91 and <= 0x9c or 0x9f ? Windows1252.Decode(value) : (char)value`).
  - **MS-XLS §2.5.293 (`XLUnicodeString` `fHighByte == 0`)**: Compressed strings in BIFF8 store **pure ISO-8859-1 / Latin-1** (`U+0000..U+00FF` with high byte `0x00` stripped — `BiffStrings.cs:99`: `(char)text[i]`). Any CP1252-only character like `€` (`U+20AC`) or `“` (`U+201C`) forces `fHighByte = 1` (UTF-16LE) in BIFF8. Decoding BIFF8 compressed strings through `Windows1252.Decode` would **corrupt** valid `U+0080..U+009F` characters!
  - *(Minor note: `Windows1252.cs:19-21` XML doc comment says "because two codecs need it: RTF... and CSV" — outdated comment now that `Doc` also links it!)*

#### C2. UTF-16LE Decoding & Surrogate-Pair Validation Across `CompoundFile`, `Doc`, and `Xls`
- **Exact Locations**:
  - `CompoundFile.cs:31, 267-275`: `new UnicodeEncoding(false, false, true)` (`DirectoryEncoding`, throws `DecoderFallbackException` on unpaired surrogates)
  - `DocReader.cs:254`: `Utf16(bytes) => Encoding.Unicode.GetString(bytes)` (non-throwing fallback `U+FFFD` used for font names at `DocStyles.cs:80` and list templates at `DocStyles.cs:217`), while body text in `DocProjection.cs:93-95, 173, 180, 216` uses an `awaitingLowSurrogate` state machine throwing `DocFormatException` on split/unpaired surrogates.
  - `BiffStrings.cs:103-107`: Explicit post-pass surrogate loop (`char.IsSurrogate` / `char.IsSurrogatePair`) throwing `BiffFormatException`.
  - `DocWriter.cs:164-175` (`Text` surrogate + control check) vs `XlsWriter.cs:470-477` (`ValidateText` NUL + surrogate loop).
- **Consolidation Opportunity**: A tiny `HasUnpairedSurrogate(ReadOnlySpan<char>)` helper (or shared `StrictUtf16` `UnicodeEncoding(false, false, true)`) in `LegacyOffice` or `src/Shared/Text` can deduplicate the surrogate validation loops in `BiffStrings.cs:103-107` and `XlsWriter.cs:473-476` (note `DocProjection` also checks that deleted runs, hidden fields, and story anchors don't split surrogate pairs across CP boundaries, which must stay in `DocProjection`).

---

### Candidate Group D: Units, Column Widths, Number Formats, COLORREF & Palettes

#### D1. Spreadsheet Column Width <-> Points Conversion (`Xls` vs `Xlsx`) — **HIGH-VALUE `src/Shared/Spreadsheets` CANDIDATE**
- **Exact Locations**:
  - `Broiler.Documents.Xls\XlsSheetReader.cs:391, 470-471` (`ColumnPoints`, fallback `8.43`)
  - `Broiler.Documents.Xls\XlsWriter.cs:164-167` (`units` in 1/256th characters, fallback `2158` = `8.4296875 * 256`)
  - `Broiler.Documents.Xlsx\XlsxColumnWidth.cs:5-19` (`ToPoints`, `FromPoints`) & `XlsxWriter.cs:528` (fallback `8.43`)
- **Semantic Comparison & Discrepancy**:
  - **Read (`ToPoints` vs `ColumnPoints`)**: With default `digitWidth = 7`, `Math.Truncate(128 / 7d) == 18`, so `XlsSheetReader.ColumnPoints(width)` (`Math.Truncate(Math.Clamp(width, 0, 255) * 7 + 18 * 7 / 256d) * 0.75`) is **mathematically 100% identical** to `XlsxColumnWidth.ToPoints(width)`!
  - **Write (`XlsWriter` vs `XlsxColumnWidth.FromPoints`)**: `XlsWriter.cs:164` computes `Math.Round((points / 0.75 - 5) / 7 * 256)` (properly subtracting Excel's 5-pixel cell padding before dividing by 7px digit width!), whereas `XlsxColumnWidth.FromPoints` (`XlsxColumnWidth.cs:16-18`) computes `Math.Truncate(Math.Clamp(Math.Round(points / 0.75) / 7, 0, 255) * 256) / 256` (**omitting the `- 5` pixel padding**, causing a ~0.71-character / ~3.75pt inflation on XLSX roundtrip!).
  - **Consolidation Recommendation**: Move/unify into `src/Shared/Spreadsheets/SpreadsheetColumnWidth.cs` (alongside `SpreadsheetIndexedPalette.cs`), sharing `ToPoints`, `DefaultCharacterWidth = 8.43`, and reconciled `FromPoints`.

#### D2. Spreadsheet Built-In Number Formats, Format Token Scanner & 1904 Date Serial Shift (`XlsStyles` vs `XlsxReader`) — **HIGH-VALUE `src/Shared/Spreadsheets` CANDIDATE**
- **Exact Locations**:
  - `Broiler.Documents.Xls\XlsStyles.cs`: `BuiltIn` (`L18-27`), `Display` (`L145-200`), `AnalyzeFormat` (`L202-237`)
  - `Broiler.Documents.Xlsx\XlsxReader.cs`: `BuiltinNumberFormats` (`L20-51`), 1904 shift & date formatting (`L568-587`), `HasCalendarDate` & `IsDateFormat` (`L934-959`)
- **Semantic Comparison & Bugs/Discrepancies Found**:
  1. **Built-in format table (`BuiltIn` vs `BuiltinNumberFormats`)**: Nearly identical ECMA-376 §18.8.30 / MS-XLS §2.4.126 IDs (`1..4, 9..22, 37..40, 45..49`). Differences: `XlsxReader` adds `0: "General"` and `44: "_($* #,##0.00_)"`, and has a space before `;` in `37`/`38` (`"#,##0 ;(#,##0)"` vs `"#,##0;(#,##0)"`).
  2. **1904 Date Serial Shift**: Identical logic in `XlsStyles.cs:154-168` and `XlsxReader.cs:570-578` (`serial += 1462; if (serial < 61) serial--;` and retaining serial `>= 60 and < 61` via `.Format()`).
  3. **Format String Analyzer**: `XlsStyles.AnalyzeFormat` (`L202-237`) is an allocation-free single-pass scanner handling `"..."`, `\x`, `_x`, `*x`, `[h]`/`[m]`/`[s]` elapsed-time brackets, and standalone month formats (`mmm`), and formats date+time (`clock == true`, e.g. `numFmtId == 22`) as `"yyyy-MM-dd HH:mm:ss"`. By contrast, `XlsxReader.HasCalendarDate`/`IsDateFormat` (`L934-959`) runs `Regex.Replace` per cell, misses `_x`/`*x` (and `\.` in `IsDateFormat`), misses custom month-only dates (`mmm`), and drops the time component on `numFmtId == 22` (`"yyyy-MM-dd"` at `L578`)! Extracting `SpreadsheetNumberFormats` into `src/Shared/Spreadsheets/` improves both codecs.

#### D3. Twips / Half-Points / Default Page Geometry (`Doc` vs `Xls` vs `Rtf` vs `Docx`)
- **Exact Locations**:
  - **Intra-`Doc` duplication**: `DocFormatting.cs:354` (`DefaultPage = new(612, 792, 90, 90, 72, 72, 36, 36)`) is duplicated verbatim in `DocWriterFormatting.cs:244` (`new PageGeometry(612, 792, 90, 90, 72, 72, 36, 36)`). Consolidate within `Doc` (note Word 97–2003 default L/R margin is 90pt = 1.25in, intentionally distinct from DOCX ECMA-376's 72pt = 1in at `DocxSections.cs:262`).
  - **Twips (`1/20 pt`) & Half-Points (`1/2 pt`)**:
    - Read: `/ 20f` or `/ 20d` in `DocFormatting.cs` (`L112-118, 124, 228, 260, 343-350`), `DocTables.cs` (`L21, 34`), `XlsSheetReader.cs` (`L466`), and `XlsStyles.cs` (`L53` — note BIFF8 `FONT` size is in **twips**, whereas DOC `sprmCHps` at `DocFormatting.cs:172` is in **half-points** `/ 2f`!).
    - Write: `DocWriterFormatting.cs:337-344` (`Twips` / `Units` using `MidpointRounding.AwayFromZero` + `LegacyWriteException` range check) vs `XlsWriter.cs:185-186, 388-389` (`Math.Round` `ToEven` + `LegacyWriteException` range check) vs `RtfWriter.cs:1272` / `DocxWriter.cs:2655` (clamped/unbounded `Math.Round`, no rejection). Because `Doc` and `Xls` reject out-of-range dimensions while `Rtf`/`Docx` clamp, unit validation helpers belong at most in `LegacyOffice`, not `src/Shared`.

#### D4. `COLORREF` & Indexed Palettes (`Doc` vs `Xls` vs `Docx` vs `EmfRasterizer`)
- **Exact Locations**:
  - `DocFormatting.cs:178-180` (`sprmCCv` `0x6870`) & `DocWriterFormatting.cs:41-42` vs `EmfRasterizer.cs:898-899` (`ColorRef(uint)`) vs `XlsStyles.cs:92` (`ReadPalette`):
    - **Keep separate**: MS-DOC `COLORREF` (`sprmCCv`) uses byte 3 (`value[3] == 0` vs `0xFF` `fAuto` -> `default` / `BColor.Empty`), whereas GDI `EmfRasterizer.ColorRef` and BIFF8 `LongRGB` ignore byte 3 and always return an opaque RGB `BColor`.
  - `DocFormatting.cs:204-216` (`IndexedColor(byte)` for Word 1..16 `Ico`) vs `DocxReader.cs:4386-4410` (`TryParseHighlight` for `w:highlight` `ST_HighlightColor`):
    - Same 16 conceptual Word colors, **but semantic RGB divergence exists**: `DocFormatting.IndexedColor` uses exact MS-DOC §2.9.118 `Ico` RGBs (`4: 0x00ff00`, `11: 0x008000`, `16: 0xc0c0c0`), whereas `DocxReader.TryParseHighlight` uses CSS-like values (`"green" => BColor.Green`, `"darkgreen" => (0, 100, 0)`, `"lightgray" => (211, 211, 211)`). Do not merge without verifying `Docx` rendering/golden tests.
    - BIFF8 `XlsStyles.cs:248` & `XlsWriter.cs:378` already share `src\Shared\Spreadsheets\SpreadsheetIndexedPalette.cs` with `XlsxCellAppearance.cs:29` (64-color Excel palette, completely different index order from Word `Ico`).

#### D5. Word `HYPERLINK` Field Instruction Parsing (`DocProjection.ReadFieldTarget` vs `RtfReader.ExtractHyperlink`)
- **Exact Locations**: `DocProjection.cs:263-316` (`ReadFieldTarget`, `ReadFieldArgument`) vs `RtfReader.cs:3848-3878` (`ExtractHyperlink`).
- **Semantic Differences**: Both parse `HYPERLINK` field instructions and enforce `DocumentLinkTarget.IsAllowed(...)`. `DocProjection.ReadFieldTarget` is more complete (handles unquoted targets, escaped-quote rejection, and trailing `HYPERLINK "url" \l "fragment"` -> `url#fragment`), whereas `RtfReader.ExtractHyperlink` requires quotes and only checks `\l` before the first quote. Candidate for a small shared helper in `src/Shared/Text` if desired, provided per-codec diagnostic codes (`"doc.fields.inert"` / `"doc.links.omitted"` vs `"rtf.link"`) are preserved.

---

## 3. Summary Placement Matrix (`LegacyOffice` vs `src/Shared` vs Format-Specific)

| Component / Logic | Current Location(s) | Recommended Home | Rationale |
|---|---|---|---|
| `CompoundFile`, `CompoundFileSource`, `CompoundFileWriter`, `LegacyOfficeClassifier`, `LegacyWrite` | `Broiler.Documents.LegacyOffice` | **Keep in `LegacyOffice`** (deduplicate internal CFB constants & `UInt16`/`Int32` between `CompoundFile`, `CompoundFileWriter`, `LegacyOfficeClassifier`) | Clean zero-cycle shared assembly for CFB codecs; header-only BIFF/FIB checks in `LegacyOfficeClassifier` enable routing & `CapabilityNotComposed` without loading `Doc`/`Xls`. |
| Codec `ReadCore` exception-to-rejection pipeline + stream overloads (`LegacyRead`) | `DocDocumentCodec.cs:26-85`, `XlsDocumentCodec.cs:26-91`, `LegacyOfficeClassifier.cs:150-185` | **Move to `LegacyOffice`** | Eliminates ~40 lines of codec boilerplate **and fixes the unhandled `DocumentLimitExceededException` bug in `DocDocumentCodec`**. |
| Deduplicated `Warn`/`Loss`(`Omit`) read diagnostics & write `Warn`/`Check` | `DocReader.cs:22-24,231-241`, `XlsDiagnostics.cs:7-34`, `DocWriter.cs:289-299`, `XlsWriter.cs:507-516` | **Move to `LegacyOffice`** | Identical state machines; `XlsDiagnostics`'s optional `long? offset = null` cleanly subsumes `DocReader`. |
| CFB `\u0005SummaryInformation` / `\u0005DocumentSummaryInformation` check | `DocReader.cs:70-72`, `XlsWorkbookReader.cs:202-204` | **Helper in `LegacyOffice`** | Identical root-stream check; also surfaces diagnostic code inconsistency (`"doc.metadata.omitted"` vs `DocumentDiagnosticCodes.MetadataDropped`). |
| Excel column width <-> points (`ColumnPoints` / `ToPoints` / `FromPoints`) | `XlsSheetReader.cs:470-471`, `XlsWriter.cs:164-167`, `XlsxColumnWidth.cs:5-19` | **Move to `src/Shared/Spreadsheets/`** | Identical `ToPoints` math across `Xls` and `Xlsx`; fixes missing 5px padding subtraction in `XlsxColumnWidth.FromPoints`. |
| Excel built-in number formats, `AnalyzeFormat`, & 1904 serial shift | `XlsStyles.cs:18-27,152-237`, `XlsxReader.cs:20-51,568-587,934-959` | **Move to `src/Shared/Spreadsheets/`** | Eliminates duplicated format tables, 1904 shift, and per-cell regexes in `XlsxReader` while fixing `numFmtId=22` time loss and format escapes. |
| UTF-16 surrogate-pair validation (`HasUnpairedSurrogate`) | `BiffStrings.cs:103-107`, `XlsWriter.cs:473-476`, `DocWriter.cs:167-173` | **`LegacyOffice` or `src/Shared/Text/`** | Small reusable validation helper (keep `DocProjection` CP-boundary surrogate state machine in `Doc`). |
| `DocReader.DefaultPage` (`612, 792, 90, 90, ...`) | `DocFormatting.cs:354`, `DocWriterFormatting.cs:244` | **Intra-codec in `Doc`** | Deduplicate within `Doc`; keep distinct from `Docx` (90pt Word 97 default vs 72pt ECMA-376 default). |
| `FcCompressed` (partial CP1252) vs BIFF8 `fHighByte==0` (pure Latin-1) | `DocReader.cs:162-163`, `BiffStrings.cs:99` | **Keep Format-Specific** | Spec-mandated semantic difference (MS-DOC §2.4.1 vs MS-XLS §2.5.293); merging would corrupt characters. |
| `BiffCursor` / `BiffStrings` / `BiffValues` / `BiffFormulaWriter` vs `DocReader` CLX / FKP / SPRM / STSH / `TableProjection` | `Broiler.Documents.Xls`, `Broiler.Documents.Doc` | **Keep Format-Specific** | Sequential BIFF8 record+`CONTINUE` model vs random-access FIB/FKP/SPRM/piece-table model have zero structural overlap. |