# Phase 1 Cross-Codec Architecture Analysis: RTF, HTML, Markdown & CLI

All **72 C# source files** (24,255 total lines) across `Broiler.Documents.Rtf`, `Broiler.Documents.Html`, `Broiler.Documents.Markdown`, and `Broiler.Documents.Cli` were read completely to EOF, along with `Shared\Resources\DocumentImageFormats.cs`, `Shared\Text\Windows1252.cs`, and relevant Core/Graphics types (`DocumentCodec`, `DocumentNote`, `DocumentMetadata`, `DocumentMetadataReport`, `InlineImage`, `RichTextDocument.Pictures`, `PageGeometry`, `SymbolFontText`, `FontMetadataReader`, `CssPointsBridge`, `BImageResource`) for exact cross-referencing.

---

## 1. Explicit File Inventory (All 72 Assigned `.cs` Files + 2 Shared Context Files)

### 1.1 `Broiler.Documents.Codecs\src\Broiler.Documents.Rtf` (21 files, 8,985 lines)
| # | Relative Path (under `src\Broiler.Documents.Rtf\`) | Lines Read | Role Description |
|---|----------------------------------------------------|-----------:|------------------|
| 1 | `RtfCodePage.cs` | 94 | Decodes single/DBCS RTF bytes and maps `\fcharsetN` values to Windows code pages using `Windows1252` and `CodePagesEncodingProvider.Instance`. |
| 2 | `RtfColorTable.cs` | 22 | Stores ordered `BColor` entries parsed from `\colortbl` for `\cfN` / `\highlightN` / `\cbpatN` lookups. |
| 3 | `RtfDateTime.cs` | 50 | Packs and unpacks 32-bit Word `DTTM` bitfields (`\revdttm`, `\revdttmdel`) to/from UTC `DateTimeOffset`. |
| 4 | `RtfDestination.cs` | 96 | Enum of active RTF group destinations (`Normal`, `Skip`, `StyleSheet`, `FontTable`, `Field`, `Shape`, `Note`, `Info*`, etc.). |
| 5 | `RtfDocumentCodec.cs` | 121 | Public `DocumentCodec` entry point for RTF (`{\rtf` signature probing, bounded stream reading, `RtfReader`/`RtfWriter` dispatch). |
| 6 | `RtfFontTable.cs` | 72 | Stores `\fonttbl` family names, charsets, and LibreOffice suffix-based code-page overrides (`" CE"`, `" Cyr"`, etc.). |
| 7 | `RtfFrame.cs` | 93 | Value record and enums representing paragraph-level RTF 1.9.1 positioned frame properties (`\absw`, `\posx`, `\phpg`, etc.). |
| 8 | `RtfLegacyDrawing.cs` | 113 | Reads RTF 1.5 `\do` legacy drawing primitives (`\dprect`, `\dpline`, `\dpellipse`, `\dppolyline`, `\dptxbx`) into `DocumentShape`. |
| 9 | `RtfLists.cs` | 780 | Parses `\listtable`, `\listoverridetable`, `\listtext`, and Word 6/95 `{\*\pn}` numbering into `ListDefinition`/`ListReference`. |
| 10 | `RtfOptions.cs` | 52 | Defines `RtfReadOptions` (default code page) and `RtfWriteOptions` (pins `AsciiOnly = true`). |
| 11 | `RtfPageBorders.cs` | 172 | Parses section page border words (`\pgbrdrt`/`l`/`b`/`r`, `\pgbrdropt`, `\brsp`, `\brdrw`, `\brdrcf`) onto `PageGeometry`. |
| 12 | `RtfReader.cs` | 4,105 | Full token-stream interpreter building `RichTextDocument` (styles, sections, running content, shapes, frames, tables, fields, notes, pictures, revisions). |
| 13 | `RtfShapeGroups.cs` | 244 | Pre-pass over `IReadOnlyList<RtfToken>` flattening `\shpgrp` nested shape groups into transformed standalone `\shp` token sequences. |
| 14 | `RtfStyleSheet.cs` | 419 | Models `\stylesheet` paragraph/character styles, inheritance chains, Writer `"Heading"` defaults, and writerfilter `RtfStyleOwnFormatting` resets. |
| 15 | `RtfTableBuilder.cs` | 721 | Accumulates non-group-scoped `\trowd`/`\cellx`/`\cell`/`\row` state, resolves grid edges and horizontal/vertical merges into `DocumentTable`. |
| 16 | `RtfToken.cs` | 73 | Immutable lexical token struct (`GroupStart`, `GroupEnd`, `ControlWord`, `ControlSymbol`, `HexByte`, `Text`, `Binary`). |
| 17 | `RtfTokenizer.cs` | 221 | Total, bounded byte-stream lexer producing `RtfToken`s while enforcing `MaxDocumentBytes`, `MaxGroupDepth`, `MaxRunLength`, and `MaxBinBytes`. |
| 18 | `RtfTokenizeResult.cs` | 30 | Result envelope holding `Tokens`, `Truncated` flag, and lexer `Diagnostics`. |
| 19 | `RtfTokenType.cs` | 26 | Enum naming the 7 lexical token kinds emitted by `RtfTokenizer`. |
| 20 | `RtfWriteLists.cs` | 188 | Assigns list instances/overrides (`\listtable`, `\listoverridetable`, `\ls`, `\ilvl`) and character style IDs (`\csN`) for `RtfWriter`. |
| 21 | `RtfWriter.cs` | 1,293 | Serializes `RichTextDocument` to ASCII-safe RTF (`\fonttbl`, `\colortbl`, sections, headers/footers, tables, shapes, `\pict` blips, fields, footnotes). |

### 1.2 `Broiler.Documents.Codecs\src\Broiler.Documents.Html` (10 files, 3,792 lines)
| # | Relative Path (under `src\Broiler.Documents.Html\`) | Lines Read | Role Description |
|---|-----------------------------------------------------|-----------:|------------------|
| 22 | `DataUriParser.cs` | 128 | Parses `data:` URIs (base64 and percent-encoded payloads) into media type and byte buffer. |
| 23 | `HtmlCss.cs` | 374 | Parses inline/rule CSS declarations, colors (`#hex`, `rgb()`, named), font families, CSS lengths-to-points, and line heights. |
| 24 | `HtmlDocumentCodec.cs` | 178 | Public `DocumentCodec` entry point for HTML (tag/DOCTYPE prefix probing, bounded stream reading, `HtmlReader`/`HtmlWriter` dispatch). |
| 25 | `HtmlImagePixels.cs` | 46 | Sniffs intrinsic pixel width and height directly from PNG (`IHDR`), GIF, and JPEG (`SOFn`) headers without decoding. |
| 26 | `HtmlPage.cs` | 358 | Reads and formats CSS `@page` rules (`size` named/length/orientation and 1–4 value `margin` shorthands/longhands) to/from `PageGeometry`. |
| 27 | `HtmlPageBackground.cs` | 108 | Extracts root/body `background-image`, `background` `url(...)`, or HTML `background` attribute into a tiled/single `ShapeFill` `ImageFill`. |
| 28 | `HtmlReader.cs` | 1,651 | Walks `Broiler.Dom.Html` DOM trees into `RichTextDocument` (blocks, lists, nested tables, CSS cascade, headers/footers, footnotes, images). |
| 29 | `HtmlReadOptions.cs` | 12 | Format-specific read options carrying a host-authorized `ResolveImage` callback for relative/linked images. |
| 30 | `HtmlStyleSheet.cs` | 261 | Scans `<style>` blocks (stripping `/*...*/` and `<!--`/`-->`) to resolve bare type and 2-element descendant CSS selectors. |
| 31 | `HtmlWriter.cs` | 676 | Builds a `Broiler.Dom` HTML document from `RichTextDocument` (inline CSS, `@page`, tables, `<ol>`/`<ul>`, `data:` `<img>`, post-`<hr>` notes) and serializes UTF-8. |

### 1.3 `Broiler.Documents.Codecs\src\Broiler.Documents.Markdown` (7 files, 1,334 lines)
| # | Relative Path (under `src\Broiler.Documents.Markdown\`) | Lines Read | Role Description |
|---|---------------------------------------------------------|-----------:|------------------|
| 32 | `DataUriParser.cs` | 128 | Exact copy of `Html\DataUriParser.cs` parsing `data:` URIs into media type and byte buffer. |
| 33 | `MarkdownDocumentBuilder.cs` | 53 | Accumulates `RichTextParagraph`s from `MarkdownSegment` runs while enforcing `MaxParagraphCount` and `MaxRunLength`. |
| 34 | `MarkdownDocumentCodec.cs` | 167 | Public `DocumentCodec` entry point for Markdown (conservative block/inline marker probing, bounded reading, `MarkdownReader`/`MarkdownWriter`). |
| 35 | `MarkdownInlineParser.cs` | 290 | Parses inline CommonMark/GFM syntax (`**`/`__`, `*`/`_`, `~~`, `` ` ``, `[text](url)`, `![alt](data:...)`, `[^fn]`) into `MarkdownSegment`s. |
| 36 | `MarkdownReader.cs` | 344 | Line-based block parser for headings, fenced code blocks, blockquotes, lists, hard breaks, and `[^id]:` footnote definitions. |
| 37 | `MarkdownSegment.cs` | 5 | Single-line `readonly record struct MarkdownSegment(string Text, InlineStyle Style)`. |
| 38 | `MarkdownWriter.cs` | 347 | Serializes `RichTextDocument` to UTF-8 CommonMark/GFM (`#` headings, lists, inline markers, base64 `data:` images, `[^id]:` footnotes). |

### 1.4 `Broiler.Documents.Codecs\src\Broiler.Documents.Cli` (34 files, 10,144 lines)
| # | Relative Path (under `src\Broiler.Documents.Cli\`) | Lines Read | Role Description |
|---|----------------------------------------------------|-----------:|------------------|
| 39 | `Program.cs` | 199 | `broilerdoc` CLI entry point, command registry wiring, exception-to-`ExitCode` mapping, and `--json` envelope output. |
| 40 | `Commands\CompareCommand.cs` | 410 | Implements `compare`: structural model diff (`DocumentComparison`) and pixel diff (`ImageComparison` / `RenderPipeline`). |
| 41 | `Commands\DocumentCommands.cs` | 773 | Implements `new`, `edit`, `convert`, and `dump` (including 300-line LibreOffice-compatible `LabelledText` exporter). |
| 42 | `Commands\ExtractCommand.cs` | 239 | Implements `extract` / `extract-tables` / `extract-table` CLI command over `TableExtractor`. |
| 43 | `Commands\InspectCommands.cs` | 299 | Implements `formats`, `probe`, `info`, and `version` inspection commands. |
| 44 | `Commands\RenderCommand.cs` | 168 | Implements `render` (rasterizes pages via `RenderPipeline`, supports `--allow-local-images` sibling resolver and JSON manifest). |
| 45 | `Commands\RoundtripCommand.cs` | 419 | Implements `roundtrip`: writes a document through one or more `--via` codecs, re-reads it, and compares structure + optional pixels. |
| 46 | `Commands\TablesCommand.cs` | 207 | Implements `tables`: reports table grid dimensions, spans, data types, formulas, and box-drawing grids via `TableIntrospection`. |
| 47 | `Comparison\DocumentComparison.cs` | 953 | LCS-aligned paragraph/run/style and `TableGrid` structural comparator between two `RichTextDocument`s. |
| 48 | `Comparison\ImageComparison.cs` | 288 | Pixel-by-pixel RGBA comparator computing MAE/RMSE/bounds and generating `Overlay`, `Mask`, or `Heat` diff bitmaps. |
| 49 | `Composition\CodecComposition.cs` | 202 | Explicit codec catalog composition root (registers 12 document codecs, `PasswordedPdfCodec`, format aliases, and `BImageCodecs`). |
| 50 | `Composition\ConfiguredCsvCodec.cs` | 43 | `DocumentCodec` wrapper injecting CLI `CsvReadOptions` / `CsvWriteOptions` defaults only when untyped base options are passed. |
| 51 | `Composition\ReadOnlyCodec.cs` | 47 | `DocumentCodec` wrapper suppressing `CanWrite` (and throwing on stream `Write`) to keep PDF read-only in CLI. |
| 52 | `Documents\DocumentIo.cs` | 414 | Handles file/stdin/stdout I/O, `LegacyOfficeClassifier` dispatch, codec selection, and staged/atomic file writes. |
| 53 | `Documents\DocumentOptions.cs` | 387 | Parses shared CLI flags into `DocumentLimits`, `DocumentReadOptions`, `DocumentWriteOptions`, `CsvDialectPreset`, and sheet isolation. |
| 54 | `Documents\DocumentReport.cs` | 343 | Formats `DocumentDiagnostic`s to text/JSON, evaluates `--fail-on`, and measures 24 structural counters (`DocumentStatistics`). |
| 55 | `Documents\EditOperations.cs` | 832 | Parses and applies the `verb:field:...` document editing mini-language (`append`, `insert`, `replace`, `inline`, `para`, `image`, etc.). |
| 56 | `Documents\ModelJson.cs` | 220 | Produces a deterministic, lossless `JsonObject` dump of `RichTextDocument` paragraphs, runs, inline/paragraph styles, notes, and images. |
| 57 | `Documents\PictureEncoding.cs` | 148 | Re-encodes decoded-sample `InlineImage`s (e.g., from PDF reads) as PNGs before passing a document to a format writer. |
| 58 | `Documents\TableExtraction.cs` | 647 | Extracts `DocumentTable` ranges/formulas into `ExtractedTable` and renders to CSV, TSV, JSON, Markdown, HTML, or Unicode text grid. |
| 59 | `Documents\TableIntrospection.cs` | 892 | Inspects `DocumentTable` topology, merges, data types, and formula DAGs, and renders Unicode box-drawing grids. |
| 60 | `Infrastructure\ColorText.cs` | 99 | Parses (`#RGB`, `#RGBA`, `#RRGGBB`, `#RRGGBBAA`, CSS names, `default`) and formats (`#RRGGBBAA` / `default`) `BColor` values. |
| 61 | `Infrastructure\CommandContext.cs` | 85 | Encapsulates stdout/stderr streams, `--json`/`--quiet`/`--verbose` modes, and JSON result accumulation per command run. |
| 62 | `Infrastructure\CommandLine.cs` | 195 | Validates and parses `--flag`, `--opt val`, `--opt=val`, `--`, and positional arguments against a `CommandSpec`. |
| 63 | `Infrastructure\CommandRegistry.cs` | 77 | Ordered command lookup table with Levenshtein edit-distance (`Suggest`) typo hints. |
| 64 | `Infrastructure\CommandSpec.cs` | 74 | Declarative option (`OptionSpec`) and command (`CommandSpec`) metadata definitions including global flags. |
| 65 | `Infrastructure\ExitCode.cs` | 40 | Defines process exit code constants (`Ok=0`, `Usage=1`, `Input=2`, `Read=3`, `Write=4`, `Different=5`, `Diagnostics=6`, `Internal=70`). |
| 66 | `Infrastructure\HelpText.cs` | 103 | Formats top-level overview and per-command help screens from `CommandRegistry` and `CommandSpec`. |
| 67 | `Infrastructure\JsonOutput.cs` | 22 | Shared `JsonSerializerOptions` (`WriteIndented = true`, `UnsafeRelaxedJsonEscaping`). |
| 68 | `Rendering\DocumentRasterizer.cs` | 89 | Replays `DocumentPagePainter` display lists onto `BBitmap` via `BImageRenderer` at `DPI / 72` scale. |
| 69 | `Rendering\FontResolution.cs` | 515 | Maps `--font-file` / `--font-dir` faces into `BSystemFontFiles` and `DocumentFontService`, plus TrueType/hhea metric fallback readers. |
| 70 | `Rendering\PageSetup.cs` | 281 | Parses `--page-size`, `--landscape`, `--margin`, `--dpi`, and `--background` into layout-point `DocumentPageBox` geometry. |
| 71 | `Rendering\PageSetupLayout.cs` | 20 | Extension method bridging `DocumentLayout.Layout(document, setup.ToPageBox())`. |
| 72 | `Rendering\RenderPipeline.cs` | 414 | Unifies page setup, font installation, layout, page-range filtering, image encoding, and JSON render manifests across commands. |

### 1.5 Shared Context Files Read
| Path | Lines Read | Role Description |
|------|-----------:|------------------|
| `src\Shared\Resources\DocumentImageFormats.cs` | 66 | Shared raster extension <-> MIME type mapping and leading-byte signature sniffing (PNG, JPEG, GIF, BMP, TIFF, WebP, ICO). |
| `src\Shared\Text\Windows1252.cs` | 106 | Process-state-free Windows-1252 byte/span decoder, encoder, and `Encoding` subclass (`Windows1252.Instance`). |

---

## 2. Cross-Codec & Intra-Codec Duplication / Consolidation Candidates

### Candidate 1: Exact Duplicate `DataUriParser` (HTML vs Markdown)
- **Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Html\DataUriParser.cs` (`internal static class DataUriParser`, `TryParse` lines 8–113, `CleanBase64` lines 115–127)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Markdown\DataUriParser.cs` (`internal static class DataUriParser`, `TryParse` lines 8–113, `CleanBase64` lines 115–127)
- **Semantic Differences**:
  - **None (0% logic diff).** Lines 6–128 are character-for-character identical; only line 4 differs (`namespace Broiler.Documents.Html;` vs `namespace Broiler.Documents.Markdown;`).
  - Shared quirk to be aware of if generalized: lines 60–63 default an omitted media type (`data:,...` or `data:;base64,...`) to `"image/png"` rather than RFC 2397's `"text/plain;charset=US-ASCII"`.
- **Consolidation Target**: Move to `src\Shared\Resources\DataUriParser.cs` (`namespace Broiler.Documents.Resources`) and link into `Broiler.Documents.Html.csproj` and `Broiler.Documents.Markdown.csproj` (note: `Markdown.csproj` currently links zero `Shared` files). Also include a `FormatBase64(string contentType, ReadOnlySpan<byte> data)` helper to unify `HtmlWriter.CreateImageElement` (`HtmlWriter.cs` line 499) and `MarkdownWriter.FormatImageRun` (`MarkdownWriter.cs` line 281).

---

### Candidate 2: Image Signature/MIME Sniffing, Pixel-Header Sniffing, & Resource Gate Boilerplate
#### 2A. Re-invented Image Signature & Extension Tables (`DocumentImageFormats` vs CLI)
- **Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Resources\DocumentImageFormats.cs` (`ContentTypeForExtension` lines 9–25, `ContentTypeForSignature` lines 32–48, `ExtensionForContentType` lines 51–62)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Cli\Documents\EditOperations.cs` (`EditOperations.ContentTypeFor`, lines 397–429)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Cli\Commands\CompareCommand.cs` (`CompareCommand.ImageExtensions` lines 22–23, `LooksLikeImage` line 365)
- **Semantic Differences**:
  - `RtfReader.ReadPicture` (`RtfReader.cs` line 2755), `HtmlReader.ReadImageElement` (`HtmlReader.cs` line 1254), and `HtmlPageBackground.Picture` (`HtmlPageBackground.cs` line 52) already use `DocumentImageFormats.ContentTypeForSignature`.
  - `EditOperations.ContentTypeFor` (`EditOperations.cs` lines 397–429) re-invents both signature sniffing and extension lookup with subtle divergences:
    1. **PNG**: checks 4 bytes (`89 50 4E 47` with `span.Length >= 8`, line 401) vs `DocumentImageFormats`'s full 8-byte PNG header (`89 50 4E 47 0D 0A 1A 0A`, line 34).
    2. **GIF**: checks 3 bytes (`47 49 46` `"GIF"`, line 405) vs `"GIF87a"` / `"GIF89a"` (line 38).
    3. **TIFF**: omits byte-signature sniffing entirely (`DocumentImageFormats` checks `II*\0` and `MM\0*` on lines 42–43), only matching `.tif`/`.tiff` by extension (line 423).
    4. **Extensions**: adds `.svg` -> `"image/svg+xml"` (line 424) while omitting `.jpe`, `.dib`, and `.ico` (`DocumentImageFormats` lines 17, 19, 22).
  - `CompareCommand.ImageExtensions` (`CompareCommand.cs` lines 22–23) hardcodes `[".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"]`, omitting `.tif`/`.tiff`, `.jpe`, `.dib`, `.ico`.

#### 2B. Intrinsic Image Dimension Sniffing (`HtmlImagePixels.cs` vs `BImageResource.FromEncoded` across HTML, Markdown, RTF)
- **Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Html\HtmlImagePixels.cs` (`HtmlImagePixels.Read`, lines 13–46)
  - `D:\Broiler\Broiler.Graphics\src\Broiler.Graphics\Imaging\BImageResource.cs` (`FromEncoded` lines 135–139, `Inspect` lines 185–197)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Html\HtmlReader.cs` (`ReadImageElement`, lines 1305–1316)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Html\HtmlPageBackground.cs` (`Picture`, lines 65, 80–82)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Markdown\MarkdownInlineParser.cs` (`Parse`, lines 110–140)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Rtf\RtfReader.cs` (`ReadPicture`, lines 2767–2780)
- **Semantic Differences & Cross-Codec Defect**:
  - `BImageResource.FromEncoded(bytes, mediaType)` ONLY populates `PixelWidth`/`PixelHeight` when `BImageCodecs.IsRegistered` is true (process-wide registration, which library codecs do not perform per ADR 0003). When unregistered, `PixelWidth` and `PixelHeight` remain `null`!
  - `HtmlImagePixels.Read` sniffs PNG (`IHDR`), GIF, and JPEG (`SOFn`) headers directly without `BImageCodecs`, but:
    1. It omits BMP, WebP, and TIFF headers.
    2. `HtmlReader.cs` (lines 1305–1316) only uses `HtmlImagePixels.Read` when one dimension is a CSS/attribute `%`, and still calls 2-arg `BImageResource.FromEncoded(data, mediaType)` (without passing `pixelWidth, pixelHeight`)!
    3. `MarkdownInlineParser.cs` (line 111) and `RtfReader.cs` (line 2767) also call 2-arg `BImageResource.FromEncoded`, so when `BImageCodecs.IsRegistered` is false, unsized Markdown/HTML/RTF images have `HasIntrinsicSize == false` and fail `TryGetDisplaySize` in `RtfWriter.WritePicture` (`RtfWriter.cs` line 1154) and `HtmlWriter.CreateImageElement` (`HtmlWriter.cs` line 501).
  - Also note in `RtfReader.ReadPicture` (`RtfReader.cs` lines 2758–2759): EMF payloads are rasterized via `EmfRasterizer.RenderPng(data)`, **but `WmfRasterizer` (`Shared\Resources\WmfRasterizer.cs`) is neither linked in `Broiler.Documents.Rtf.csproj` nor checked in `RtfReader.ReadPicture`**, even though RTF `\wmetafile` / WMF pictures are common in RTF!
- **Consolidation Target**: Move an expanded header dimension sniffer (`TryReadPixelSize` supporting PNG, JPEG, GIF, BMP, WebP, TIFF) into `src\Shared\Resources\DocumentImageFormats.cs` (or a `BImageResource` factory helper in `Shared\Resources`) so RTF, HTML, and Markdown all populate `BImageResource.FromEncoded(bytes, mediaType, pixelWidth, pixelHeight)` without global state.

#### 2C. Image Admission & Writer Placeholder-Splitting Boilerplate
- **Reader Admission**: `HtmlReader.ReadImageElement` (`HtmlReader.cs` lines 1278–1342), `HtmlPageBackground.Picture` (`HtmlPageBackground.cs` lines 43–79), and `MarkdownInlineParser.Parse` (`MarkdownInlineParser.cs` lines 88–149) repeat the same 4-step pipeline: `DataUriParser.TryParse` -> `data.Length > limits.MaxBinBytes` -> `try { BImageResource.FromEncoded(...) } catch` -> `resources.TryAdmit(new DocumentResourceRequest(...), ExtractToModel, ...)`.
  - *Differences*: `HtmlPageBackground` line 67 catches only `ArgumentException` (vs `Exception` in `HtmlReader` line 1318 and `MarkdownInlineParser` line 113) and emits no diagnostics; `HtmlReader` deduplicates `html.image.limit` via `AddDiagnosticOnce` while `MarkdownInlineParser` emits `markdown.image.limit` per occurrence and falls back to parsing alt `description` as Markdown inline runs (note stale comment at `MarkdownInlineParser.cs` lines 72–76 claiming *"This reader builds no model image"*).
- **Writer Emission**: `RtfWriter.WriteImageRun` (`RtfWriter.cs` lines 1046–1091), `HtmlWriter.AppendRunContent`/`CreateImageElement` (`HtmlWriter.cs` lines 445–512), and `MarkdownWriter.FormatImageRun` (`MarkdownWriter.cs` lines 260–303) all call `DocumentResourceGate.TryTakeEncodedBytes(..., ByteTransfer, ...)` and manually loop over `text` splitting on `InlineImage.Placeholder` (`\uFFFC`) to interleave text slices with image emission.
  - *Differences*: `RtfWriter` deduplicates `rtf.image.omitted` via `AddOnce` and restricts formats to PNG/JPEG (`\pngblip`/`\jpegblip`, lines 1168–1174); `HtmlWriter` and `MarkdownWriter` emit per-image `Warning` (`*.image.omitted`) on denial and per-image `Info` (`*.image.datauri`) on every embedded image written.

#### 2D. `Cli\Documents\PictureEncoding.cs` vs Core `RichTextDocument.MapPictures`
- **Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Cli\Documents\PictureEncoding.cs` (`PictureEncoding.EncodeDecodedPictures`, lines 53–147)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\RichTextDocument.Pictures.cs` (`RichTextDocument.MapPictures`, lines 18–161)
- **Semantic Differences & Bug**:
  - `PictureEncoding.EncodeDecodedPictures` manually iterates only `document.Paragraphs` (lines 65–99) and manually reconstructs `RichTextDocument` via `.WithRunningContent(...)`..`.WithPageBackground(...)` (lines 107–114).
  - **BUG**: Lines 107–114 omit `.WithNoteNumbering(document.NoteNumbering)` and `.WithShowsRevisions(document.ShowsRevisions)`, silently resetting both properties whenever a document with decoded images is written! It also misses decoded images inside `Shapes`, `RunningContent`, `Notes`, `Sections`, and `PageBackground`.
  - Core `RichTextDocument.MapPictures(Func<InlineImage, InlineImage>)` already handles reference-deduplicated traversal across body paragraphs, running content, notes, shapes, sections, page styles, and image fills while preserving **all** `RichTextDocument` fields! `PictureEncoding` can replace lines 62–116 with a 10-line `document.MapPictures(...)` call.

---

### Candidate 3: Codec Entry-Point Boilerplate & Contract Gaps (`DocumentCodec` Subclasses)
- **Locations**:
  - `Rtf\RtfDocumentCodec.cs` (lines 30–121) & `Rtf\RtfOptions.cs` (lines 1–52)
  - `Html\HtmlDocumentCodec.cs` (lines 51–178) & `Html\HtmlReadOptions.cs` (lines 1–12)
  - `Markdown\MarkdownDocumentCodec.cs` (lines 22–167)
  - `Cli\Composition\ReadOnlyCodec.cs` (lines 28–47)
  - `Cli\Composition\ConfiguredCsvCodec.cs` (lines 12–43)
  - `Cli\Composition\CodecComposition.cs` (`PasswordedPdfCodec`, lines 153–182)
- **Duplications & Semantic Differences**:
  1. **`SkipBomAndWhitespace` & `GetExtension` in `Probe`**:
     - `RtfDocumentCodec.SkipBomAndWhitespace` (lines 97–110), `HtmlDocumentCodec.SkipBomAndWhitespace` (lines 135–148), and `MarkdownDocumentCodec.SkipBomAndWhitespace` (lines 105–115) are **100% identical** (skip UTF-8 BOM `EF BB BF`, then `' '`, `'\t'`, `'\r'`, `'\n'`).
     - *Bug/Asymmetry*: `HtmlReader.DecodeHtml` (`HtmlReader.cs` lines 1224–1233) decodes UTF-16BE (`FE FF`) and UTF-16LE (`FF FE`) BOMs, but `HtmlDocumentCodec.Probe` only skips UTF-8 BOM — UTF-16 HTML inputs fail tag-prefix probing!
     - `GetExtension(string? fileName)` is **100% identical** across `RtfDocumentCodec` (line 119), `HtmlDocumentCodec` (line 174), `MarkdownDocumentCodec` (line 163), `DocxDocumentCodec` (line 171), `OdtDocumentCodec` (line 303), and `CsvDocumentCodec` (line 257).
  2. **Bounded Stream Materialization (`ReadAllBytes`)**:
     - `HtmlDocumentCodec.ReadAllBytes` (`HtmlDocumentCodec.cs` lines 110–133) and `MarkdownDocumentCodec.ReadAllBytes` (`MarkdownDocumentCodec.cs` lines 80–103) are **100% identical** (`8192`-byte chunk buffer, cap at `maxBytes`, return `(Bytes, Truncated)`). Both readers emit an `Error` diagnostic (`html.limit.bytes` / `markdown.limit.bytes`) and still parse the truncated prefix (contrast with `DocxDocumentCodec`/`OdtDocumentCodec`, which immediately return `Rejected` without parsing).
     - `RtfDocumentCodec.ReadAllBytes` (`RtfDocumentCodec.cs` lines 80–95) reads up to one chunk *past* `maxBytes` (`if (total > maxBytes) break;`) so `RtfTokenizer.TokenizeCore` (`RtfTokenizer.cs` lines 33–39) detects overflow, truncates to `MaxDocumentBytes`, and emits a **`Warning`** (`rtf.size`) rather than an `Error`!
  3. **Missing `DocumentCodec.TryValidateOptions` Calls**:
     - `RtfOptions.cs` (lines 19–20) explicitly documents: *"Passing another codec's option type is a structured rejection rather than a silent fallback."* Yet **none** of `RtfDocumentCodec`, `HtmlDocumentCodec`, or `MarkdownDocumentCodec` calls `DocumentCodec.TryValidateOptions` (unlike `CsvDocumentCodec` lines 70, 83, 138, 149)! Passing e.g. `CsvReadOptions` to `RtfDocumentCodec.Read` or `HtmlDocumentCodec.Read` silently succeeds instead of returning `DocumentReadResult.InvalidOptions`.
  4. **Missing `DocumentMetadata` / `DocumentMetadataReport` Integration**:
     - None of `RtfWriter`, `HtmlWriter`, or `MarkdownWriter` checks `options?.Metadata` or calls `DocumentMetadataReport.Describe(...)` — caller-supplied `DocumentMetadata` is silently dropped without `MetadataDropped` diagnostics!
     - Furthermore, `RtfReader.cs` already parses `\info{\title ...}{\author ...}{\subject ...}` into `_infoTitle`, `_infoAuthor`, `_infoSubject` (lines 341–343, 1020–1040, 1879–1893, 2104–2113), but only uses them for empty-result `TITLE`/`AUTHOR`/`SUBJECT` fields (lines 3645–3655) and **never populates `DocumentReadResult.Metadata` on line 573**!
  5. **Incomplete Virtual Overrides in CLI Codec Decorators (`ReadOnlyCodec`, `ConfiguredCsvCodec`, `PasswordedPdfCodec`)**:
     - `ReadOnlyCodec` (`ReadOnlyCodec.cs` lines 28–47) overrides `Write(RichTextDocument, Stream, DocumentWriteOptions)` (throwing `NotSupportedException`) but **omits `Write(DocumentWriteRequest)` and `WriteAsync(DocumentWriteRequest)`**; `PasswordedPdfCodec` (`CodecComposition.cs` lines 153–182) also omits `Write(DocumentWriteRequest)`.
     - `ConfiguredCsvCodec` (`ConfiguredCsvCodec.cs` lines 34–42) drops `options.DefaultCodePage` and `options.ResourcePolicy` when constructing `CsvReadOptions`, and drops `options.AsciiOnly` and `options.Resources` when constructing `CsvWriteOptions`!
     - A `DelegatingDocumentCodec` base class (and promoting `ReadOnlyCodec` to Core `Broiler.Documents`) would eliminate decorator drift.

---

### Candidate 4: CSS, Color, Unit/Length, & Paper Size Parsing (HTML vs CLI vs Core)
#### 4A. Color Parsing & Formatting (`HtmlCss` vs `Cli\Infrastructure\ColorText`)
- **Locations**:
  - `Html\HtmlCss.cs` (`TryParseColor` lines 98–134, `TryParseHexColor` lines 337–354, `TryParseByte` lines 356–373, `FormatColor` lines 320–321)
  - `Cli\Infrastructure\ColorText.cs` (`Parse` lines 25–35, `TryParse` lines 38–78, `Format` lines 81–87)
- **Semantic Differences**:
  - `ColorText.TryParse` supports 3, 4, 6, and 8-digit hex (`#RGB`, `#RGBA`, `#RRGGBB`, `#RRGGBBAA`), `"default"`/`"none"` -> `BColor.Empty`, and `BColor.TryGetNamedColor`, but no `rgb(...)`.
  - `HtmlCss.TryParseColor` supports only 3 and 6-digit hex (`#RGB`, `#RRGGBB` — rejecting CSS Color 4 `#RGBA`/`#RRGGBBAA`), `rgb(r, g, b)` (with integer or `%` channels, no `rgba()`), `"transparent"` -> `BColor.Transparent`, and `BColor.TryGetNamedColor`.
  - `HtmlCss.FormatColor` emits `#RRGGBB` (drops alpha); `ColorText.Format` emits `#RRGGBBAA` (or `"default"`).

#### 4B. Point/Unit Parsing, Point Formatting, & 1–4 Value Box Shorthands
- **Locations**:
  - `Html\HtmlCss.cs` (`TryParsePoints` lines 202–264, `HasLengthUnit` lines 326–335, `FormatPoints` lines 323–324)
  - `Html\HtmlPage.cs` (`Length` lines 143–144, `TryParseMarginShorthand` lines 306–344)
  - `Html\HtmlWriter.cs` (`Points` line 241, `FormatLength` lines 514–515)
  - `Html\HtmlReader.cs` (`ReadCellPadding` lines 737–760, `TryParseDimension` lines 1377–1416)
  - `Cli\Rendering\PageSetup.cs` (`ParseMargins` lines 211–234, `ParseLength`/`ExtractUnit`/`ToPoints` lines 237–280)
  - Core `Broiler.Documents.Pagination\Drawing\CssPointsBridge.cs` (lines 11–30)
- **Semantic Differences**:
  - **4 duplicate point formatters in `Broiler.Documents.Html` alone**: `HtmlCss.FormatPoints(float)` (`0.###pt`), `HtmlPage.Length(double)` (`0.###pt`), `HtmlWriter.FormatLength(double)` (`0.###pt`), and `HtmlWriter.Points(double)` (`0.########pt`).
  - **Unit parsing**: `HtmlCss.TryParsePoints` (`float`) supports `px`, `pt`, `rem` (`12pt`), `em` (`12pt`), `in`, `cm`, `mm`, `pc`, `q`, and unitless (`pt`), **and clamps negative values to `0` (`Math.Max(0, converted)`, line 262)** — which means negative `margin-left` or `text-indent` in HTML is clamped to 0! `PageSetup.ParseLength` (`double`) supports `mm`, `cm`, `in`, `pt`, `px`, and unitless (`pt`) without clamping sign. `HtmlReader.TryParseDimension` (lines 1399–1407) treats unitless numbers as CSS `px` (`* 72/96`) before falling back to `HtmlCss.TryParsePoints`.
  - **Box shorthands**: `HtmlPage.TryParseMarginShorthand` (`HtmlPage.cs` lines 306–344) and `HtmlReader.ReadCellPadding` (`HtmlReader.cs` lines 740–755) both parse 1–4 whitespace-separated CSS lengths independently.
  - **Brace-depth scanning & CSS comment bug**: Block brace-depth scanning is implemented 3 times (`HtmlCss.WithoutNestedBlocks` lines 86–92, `HtmlPage.TryFindRule` lines 175–191, `HtmlStyleSheet.EndOfBlock` lines 145–156). Because `HtmlStyleSheet.WithoutComments` (`HtmlStyleSheet.cs` lines 221–256) is `private`, `HtmlPage.TryRead` (`HtmlReader.cs` line 128) scans raw `styleSheetText` *without* stripping `/*...*/` or `<!--`/`-->` comments!

#### 4C. Named Paper Sizes (`HtmlPage` vs `Cli\Rendering\PageSetup` vs Core `PageGeometry`)
- **Locations**:
  - `Html\HtmlPage.cs` (`NamedSizes`, lines 44–57)
  - `Cli\Rendering\PageSetup.cs` (`NamedSizes`, lines 42–53)
  - Core `Broiler.Documents.Model\PageGeometry.cs` (`PageGeometry.A4`, line 74)
- **Semantic Differences**:
  - `HtmlPage` defines `a3`, `a4`, `a5`, `b4`, `b5`, `jis-b4`, `jis-b5`, `letter`, `legal`, `ledger` (`1224x792` landscape) in points.
  - `PageSetup` defines `a3`, `a4`, `a5`, `b5`, `letter`, `legal`, `tabloid` (`279.4x431.8mm` = `792x1224pt` portrait), `executive` in mm, converted via `mm / 25.4 * 72.0` (yielding minor float differences vs `HtmlPage`'s 3-decimal constants).
  - Standard paper size lookup belongs on `PageGeometry` in `Broiler.Documents.Model`.

#### 4D. Heading Style Ladder (`HtmlReader` vs `MarkdownReader`)
- `HtmlReader.ApplyHeadingInline` (`HtmlReader.cs` lines 859–872) and `MarkdownReader.HeadingStyle` (`MarkdownReader.cs` lines 275–288) share the exact same font-size table (`24f, 20f, 17f, 15f, 13f, 12f`, `Bold = true`).
- *Asymmetry*: `MarkdownReader` (line 88) also sets `ParagraphStyle.HeadingLevel = level` (which `MarkdownWriter` lines 126–129 writes as `#`..`######`), whereas `HtmlReader` (lines 624–639) never sets `ParagraphStyle.HeadingLevel` on `<h1>`..`<h6>` and `HtmlWriter` (line 278) always emits `<p>`, losing heading levels across HTML round-trips and conversions!

---

### Candidate 5: RTF Internal & Cross-Codec Overlaps
1. **Triplicated Border Parsing (`RtfPageBorders.cs` vs `RtfTableBuilder.cs`) & Writer Asymmetry**:
   - `RtfPageBorders.cs` (`MaxBorderTwips = 75`, `DefaultBorderWidth = 0.5`, `Handle` lines 94–115, `Side.ToTableBorder` lines 168–170) and `RtfTableBuilder.cs` (`MaxBorderTwips = 75`, `DefaultBorderWidth = 0.5`, `ApplyBorderWord` lines 233–260, `ApplyRowBorderWord` lines 262–289, `Border.ToTableBorder` lines 585–587) triplicate the exact same border keyword state machine.
   - *Asymmetry*: `RtfWriter.WriteCellBorder` (`RtfWriter.cs` lines 675–685) emits `\brdrdash`, `\brdrdot`, `\brdrdb`, `\brdrs` and unclamped widths, whereas `RtfTableBuilder` and `RtfPageBorders` clamp width to 75 twips (`3.75pt`) and map all styles to `TableBorderStyle.Solid`.
2. **Duplicated Style/Formatting Application & Line Spacing (`RtfStyleSheet.cs` vs `RtfReader.cs`)**:
   - `\sl` / `\slmult` -> `ParagraphStyle` conversion is **100% identical** between `RtfStyleSheet.ComputeParagraphStyle` (`RtfStyleSheet.cs` lines 361–374) and `RtfReader.Worker.ApplyLineSpacing` (`RtfReader.cs` lines 1751–1767).
   - `RtfStyle` -> `InlineStyle` construction is duplicated 3 times: `RtfStyleSheet.ComputeParagraphStyle` (lines 386–399), `RtfStyleSheet.ComputeCharacterStyle` (lines 402–418), and `RtfReader.Worker.ApplyCharacterStyle` (`RtfReader.cs` lines 2303–2319); character property inheritance (`??=`) is duplicated in `RtfStyleSheet.cs` lines 316–325 and 338–347.
   - `RtfReader.HandleStyleSheetControlWord` (`RtfReader.cs` lines 2203–2262) duplicates ~60 control-word cases from `HandleBodyControlWord` (`RtfReader.cs` lines 1253–1383, 1619–1678), omitting `\keepn` even though `RtfStyle.KeepWithNext` exists (`RtfStyleSheet.cs` lines 42, 379).
3. **Twip / EMU / Hex Helpers Scattered Across RTF**:
   - `RtfWriter.cs` defines **two character-for-character identical** methods in the same class: `AppendTwips(StringBuilder, string, double)` (lines 419–421) and `Append(StringBuilder, string, double)` (lines 451–453), plus `Twips(float)` (line 1272) and dozens of inline `* 20` / `/ 20d` expressions across `RtfReader`, `RtfWriter`, `RtfTableBuilder`, `RtfPageBorders`, and `RtfLegacyDrawing`.
   - Hex nibble parsing is duplicated in `RtfTokenizer.HexValue` (`RtfTokenizer.cs` lines 214–220) and `RtfReader.ReadPicture` (`RtfReader.cs` lines 2726–2732).
4. **4x RTF Text/Unicode/CodePage Decoders & Symbol Font Mapping (`RtfCodePage`, `RtfLists`, `RtfReader`, Core `SymbolFontText`)**:
   - `RtfCodePage.cs` cleanly uses `Shared\Text\Windows1252.Decode` for code pages `0`/`1`/`1252`, but token-level decoding (`\uN`, `\ucN` skip count, `\'hh`, DBCS lead-byte pairing) is implemented 4 times: `RtfReader.Worker` (lines 1907–2123), `RtfLists.ReadNumberingText` (lines 284–335, hardcodes `skip = 1` and lacks DBCS), `RtfLists.ReadLevelText` (lines 563–629), and `RtfLists.ReadLevelNumbers` (lines 637–688).
   - `RtfLists.IsSymbolFont` (`RtfLists.cs` lines 177–187) and `RtfReader.IsSymbolFontName` (`RtfReader.cs` lines 3603–3606) duplicate `Symbol`/`Wingdings*`/`Webdings` detection, while `RtfLists.SymbolBullet` (lines 154–175) maps Wingdings/Symbol PUA bullets separately from Core `Broiler.Documents.Model.Text.SymbolFontText` (`SymbolFontText.cs` lines 31–99).
5. **`RtfLists` vs `RtfWriteLists`**:
   - `RtfLists.NumberFormat` (`RtfLists.cs` lines 117–147) maps 40+ `\levelnfc` codes -> `ListNumberFormat`, whereas `RtfWriteLists.WriteLevel` & `HasNativeMarker` (`RtfWriteLists.cs` lines 62–70, 158–167) only recognize `UpperRoman`, `LowerRoman`, `UpperLetter`, `LowerLetter`, `Bullet`, `None`, and `Decimal` — **omitting `LowerAlphabetic` and `UpperAlphabetic`** (which `HtmlReader.cs` lines 590–591 produces for CSS `lower-alpha`/`upper-alpha`, causing HTML->RTF conversion to silently degrade alphabetic lists to decimal `0` with an approximation warning!).
   - `RtfWriteLists` also houses character-style table emission (`CharacterStyle`, `WriteCharacterStyles`, lines 99–123), which is unrelated to lists.
6. **`RtfDateTime.cs` (`FromDttm` / `ToDttm`)**:
   - `RtfDateTime.ToDttm` (lines 37–49) is currently unused in `RtfWriter` (which flattens revisions via `RevisionDisplay.WithoutDeletions`, lines 56–60). Note that the 32-bit Word `DTTM` bitfield format in `RtfDateTime` is identical to Microsoft Word binary `.doc` `DTTM` timestamps (`Broiler.Documents.Doc`).
7. **Group Navigation Helpers (`RtfLists` vs `RtfShapeGroups`)**:
   - `RtfLists.Keyword` / `SkipGroup` (`RtfLists.cs` lines 371–390) and `RtfShapeGroups.Head` (`RtfShapeGroups.cs` lines 43–52) duplicate token-group head-keyword inspection.

---

### Candidate 6: Footnote / Endnote Numbering & Round-Trip Bugs (`Html`, `Markdown`, `Rtf`, `Cli` vs Core `DocumentNote` / `NoteNumberer`)
- **Locations**:
  - Core `Broiler.Documents.Model\DocumentNote.cs` (`DocumentNote` lines 51–135, `NoteNumberer` lines 227–287)
  - `Html\HtmlWriter.cs` (lines 131–153, 401–412) & `Html\HtmlReader.cs` (`ExtractFootnotes`, lines 257–402)
  - `Markdown\MarkdownWriter.cs` (lines 55, 68–81, 191–197) & `Markdown\MarkdownReader.cs` (`ExtractFootnotes`, lines 157–222)
  - `Rtf\RtfWriter.cs` (`WriteNote`, lines 914–949) & `Rtf\RtfReader.cs` (`FinishNote`, lines 797–826)
  - `Cli\Comparison\DocumentComparison.cs` (`DescribeInlineDifference`, lines 680–708)
- **Findings & Semantic Differences**:
  1. **Proper `NoteNumberer` usage on write**: `HtmlWriter` and `MarkdownWriter` both use Core `NoteNumberer` and deduplicate `document.Notes` with `ReferenceEqualityComparer.Instance`. (`RtfWriter` emits `\chftn` for `CustomMark == null` and literal escaped mark for `CustomMark != null`, delegating auto-numbering to the RTF consumer.)
  2. **Round-trip bug in `HtmlReader` and `MarkdownReader`**: When `HtmlWriter` or `MarkdownWriter` writes an auto-numbered note (`CustomMark == null`), `notes.Label(note)` emits `"1"`, `"2"`, etc. On read-back, **both `HtmlReader.ExtractFootnotes` (`HtmlReader.cs` lines 302, 361) and `MarkdownReader.ExtractFootnotes` (`MarkdownReader.cs` line 216) pass `label` as `customMark` (`new DocumentNote(NoteKind.Footnote, paras, label)`)**! That converts every auto-numbered footnote into a fixed `CustomMark` footnote (`CustomMark = "1"`), which:
     - Prevents `NoteNumberer` (`DocumentNote.cs` line 257) from incrementing `_footnotes` or renumbering on edit;
     - Turns endnotes (`NoteKind.Endnote`, e.g. `"i"`) into custom-marked footnotes (`NoteKind.Footnote`, `CustomMark = "i"`);
     - Causes subsequent HTML/Markdown -> RTF conversion (`RtfWriter.cs` line 926) to emit literal `"1"` instead of `\chftn`!
  3. **Blind spot in `Cli\Comparison\DocumentComparison.cs`**: `DescribeInlineDifference` (`DocumentComparison.cs` lines 680–708) compares `Bold`, `Italic`, `Underline`, `Strikethrough`, `Capitalization`, `Shift`, `FontFamily`, `FontSize`, `Foreground`, `Background`, `LinkHref`, `Revision`, and `Image`, **but completely omits `Note` (as well as `Hidden`, `PageField`, `StyleReference`, and `CharacterStyle`)!** Because both note citations put `\uFFFC` in `paragraph.Text`, two documents whose footnote bodies, `NoteKind`, or `CustomMark` differ report **0 differences (`Equal == true`)** in `DocumentComparison`!

---

### Candidate 7: CLI Duplications & Functionality Belonging in Core / `src/Shared`
1. **Exact Duplicate `ParseDiffStyle`**:
   - `Cli\Commands\CompareCommand.cs` (lines 367–377) and `Cli\Commands\RoundtripCommand.cs` (lines 408–418) are 100% identical. Move to `Cli\Comparison\ImageComparison.cs`.
2. **Near-Duplicate Multi-Page Output Path Formatter**:
   - `CompareCommand.DiffPath` (`CompareCommand.cs` lines 330–348) vs `RenderPipeline.PathFor` (`RenderPipeline.cs` lines 358–377) — identical except `PathFor` also checks `destination == DocumentIo.StandardStreamToken` (`"-"`), while `RoundtripCommand.CompareRendered` (lines 353–355) lacks the multi-page `-{page}` fallback when `{page}` is absent.
3. **Duplicate CSV Delimiter Parser**:
   - `ExtractCommand.ParseDelimiter` (`ExtractCommand.cs` lines 224–238) vs `DocumentOptions.ParseDelimiter` (`DocumentOptions.cs` lines 168–182) — identical except `DocumentOptions` supports `"colon" => ':'` (line 176) and `ExtractCommand` rejects it.
4. **Duplicate Unicode Box-Drawing Grid Renderer & Cell-Text Extractor (`TableExtraction` vs `TableIntrospection` vs `DocumentComparison`)**:
   - `ExtractedTable.RenderTextGrid` (`Cli\Documents\TableExtraction.cs` lines 235–301) duplicates `TableIntrospection.RenderGrid` (`Cli\Documents\TableIntrospection.cs` lines 775–891) — ~90 lines of identical box-drawing layout (`┌─┬─┐`, column letters, 40-char `...` truncation), except `TableIntrospection.RenderGrid` adds `╞═╪═╡` double-line separators after header rows (lines 875–881).
   - `DocumentComparison.CellText` (`Cli\Comparison\DocumentComparison.cs` lines 548–569) duplicates `TableIntrospection.GetCellText` (`Cli\Documents\TableIntrospection.cs` lines 726–746). Both belong as a helper on `TableCell` / `RichTextDocument` in `Broiler.Documents.Model`.
   - `ExtractedTable` (`TableExtraction.cs` lines 99–233) also contains standalone CSV (`RenderCsv`/`EscapeCsvField`), HTML (`RenderHtml`), and GFM pipe-table (`RenderMarkdown`) serializers; notably, `TableExtractor` and `TableIntrospection` have no CLI dependencies beyond `UsageException`/`JsonOutput` and belong in `Broiler.Documents.Model` (or a shared tabular library).
5. **Legacy TrueType/sfnt Binary Parsing Left in `Cli\Rendering\FontResolution.cs` vs Core `FontMetadataReader`**:
   - Core `Broiler.Documents.Model.Fonts.FontMetadataReader` (`FontMetadataReader.cs` lines 37–39) explicitly states it consolidates CLI's `FontResolution`, and `FontResolution.AddDirectory` (line 374) already calls `FontMetadataReader.ReadFromFile`.
   - However, `FontResolution.cs` (lines 175–298: `VerticalMetrics`, `LineGap`, `MetricFace`, `ReadHheaLineGap`, `ReadUInt16BigEndian`, `ReadUInt32BigEndian`) still manually parses `ttcf` headers and `hhea` `lineGap` bytes alongside `TrueTypeFont.LoadFromFile`, duplicating `FontMetadataReader.Read` (`FontMetadataReader.cs` lines 72–155, which also honors `OS/2` `USE_TYPO_METRICS`).
6. **300-Line LibreOffice Plain-Text Exporter Buried in `Cli\Commands\DocumentCommands.cs`**:
   - `DocumentCommands.LabelledText` and helpers (`UnlaidNumber`, `RunningShapes`, `ShapeParts`, `StatesTextFrames`, `FirstFrame`, `ReadCellSeparators`, lines 308–646) implement a high-fidelity LibreOffice `SwASCWriter` plain-text exporter inside a CLI command class; this belongs in `Broiler.Documents.Model` (or a dedicated plain-text projection/codec).
7. **State-Dropping Document Rebuilds in CLI (`EditOperations.Apply` & `DocumentOptions.ExtractSheet`)**:
   - `EditOperations.Apply` (`Cli\Documents\EditOperations.cs` line 125) returns `RichTextDocument.FromParagraphs(paragraphs)`, **discarding all `Tables`, `Shapes`, `RunningContent`, `PageGeometry`, `Sections`, `StyleDefaults`, `PageBackground`, `NoteNumbering`, and `ShowsRevisions`** on `broilerdoc edit`!
   - `DocumentOptions.ExtractSheet` (`Cli\Documents\DocumentOptions.cs` lines 296–302) copies `PageGeometry`, `StyleDefaults`, `PageBackground`, and `ShowsRevisions`, but drops `NoteNumbering`.