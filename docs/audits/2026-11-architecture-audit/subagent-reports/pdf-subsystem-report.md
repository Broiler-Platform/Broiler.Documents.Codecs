# Phase 1 Audit Report — PDF Subsystem (`Broiler.Documents.Pdf`, `Pdf.Fonts`, `Pdf.Images`)

All **76 C# source files** across the three PDF projects (**29,871 lines total**, verified by reading lines `1..EOF` of every file via `read_file`) plus the requested Core/Shared/Pagination/Guard comparison files have been inspected read-only. No files were modified.

---

## 1. Explicit File Inventory (76 `.cs` Files, Exact `read_file` Line Counts)

### 1.1 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf` (63 files — 27,315 lines)

| # | Relative Path | Lines | 1-Line Role Description |
|---|---|---:|---|
| 1 | `PdfCodecServices.cs` | 215 | Immutable service graph composing stream filters, font metrics/program readers, URI policy, ICC reader, and recipient decryptor. |
| 2 | `PdfDecryptionCredentials.cs` | 43 | Redacting credential wrapper holding a user/owner password for `PdfReadOptions`. |
| 3 | `PdfDiagnosticCodes.cs` | 423 | Stable `pdf.*` and `document.*` diagnostic code constants across structure, filters, security, text/fonts/images, limits, writer, and metadata. |
| 4 | `PdfDocumentCodec.cs` | 274 | `DocumentCodec` entry point implementing `%PDF-` prefix probing (up to 1,024-byte preamble), `Read`/`ReadPdf`, and `Write`/`WritePdf`. |
| 5 | `PdfEncryptionInfo.cs` | 164 | Public encryption report models (`PdfEncryptionInfo`, `PdfSecurityHandlerKind`, `PdfCipher`, `PdfAccessLevel`, `PdfPermissions`). |
| 6 | `PdfFeatureTally.cs` | 1541 | Bounded per-document diagnostic aggregator summarizing skipped/reconstructed constructs (OCGs, turned text, artwork fates, images, fonts, links, tables). |
| 7 | `PdfLimits.cs` | 170 | 25 positive-only resource budgets (`MaxInputBytes`, `MaxDecodedStreamBytes`, `MaxWorkUnits`, `MaxXmpBytes`, etc.) with validation. |
| 8 | `PdfOptions.cs` | 242 | `PdfReadOptions`, `PdfWriteOptions` (including `PaginatedArtifact`), and `PdfPageSetup` (`Letter`, `A4`, margins). |
| 9 | `PdfPageFurniture.cs` | 238 | Holds `/Artifact` header/footer bands out of page bodies and settles repeating bands (including `DifferentFirstPage`) into `RunningContent`. |
| 10 | `PdfPageGeometryReader.cs` | 402 | Infers document `PageGeometry` (dominant rotated display size + ink-derived margins and header/footer distances) and reports mixed page sizes. |
| 11 | `PdfReader.cs` | 1080 | End-to-end PDF read pipeline: byte materialization, xref load, security unlock, version/metadata/pages/OCG/StructTree, content interpretation, table/decoration/fill recovery, and model projection. |
| 12 | `PdfResults.cs` | 66 | Typed `PdfReadResult` and `PdfWriteResult` subclasses of `DocumentReadResult` and `DocumentWriteResult`. |
| 13 | `PdfUriPolicy.cs` | 161 | Configurable allowlist URI validator/canonicalizer (`https` default, opt-in `http`/`mailto`, max 2,048 chars, rejects control chars, userinfo, and `#fragment`). |
| 14 | `PdfWorkBudget.cs` | 342 | `PdfLimitExceededException`, running `PdfWorkBudget` counter, and deduplicating page-aware `PdfDiagnosticSink`. |
| 15 | `XmpMetadata.cs` | 660 | Public `XmpDate`, `XmpMetadata`, `XmpReadResult`, and `XmpReader` (bounded DTD-prohibited `XmlReader` over RDF/XML `dc`/`xmp`/`pdf` allowlist + W3C-DTF parser). |
| 16 | `Filters\BuiltInFilters.cs` | 329 | Built-in `FlateDecodeFilter` (zlib/raw deflate + leading whitespace skip), `AsciiHexDecodeFilter`, `Ascii85DecodeFilter`, and `RunLengthDecodeFilter`. |
| 17 | `Filters\IPdfStreamFilter.cs` | 232 | Public stream-filter extension contract (`IPdfStreamFilter`, `PdfFilterContext`, `PdfFilterParameters`, `PdfFilterResult`). |
| 18 | `Filters\LzwDecodeFilter.cs` | 237 | Built-in MSB-first variable-width `LZWDecode` stream filter honouring `EarlyChange` and output byte ceilings. |
| 19 | `Filters\PdfFilterNames.cs` | 84 | Canonical PDF filter names, inline-image abbreviations, image-filter classification, and unsupported-filter diagnostic lookup. |
| 20 | `Filters\PdfFilterPipeline.cs` | 388 | Executes chained stream filters (`Decode` vs `DecodeImage`), enforces expansion/byte budgets, resolves `DecodeParms` (including `JBIG2Globals`), and runs `PdfPredictor`. |
| 21 | `Filters\PdfPredictor.cs` | 264 | Reverses TIFF Predictor 2 (1/2/4/8/16-bit) and PNG row predictors 10–15 (`None`, `Sub`, `Up`, `Average`, `Paeth`). |
| 22 | `Security\IPdfRecipientDecryptor.cs` | 64 | Public extension interface (`IPdfRecipientDecryptor`, `PdfRecipientContext`) for opening CMS `EnvelopedData` in certificate-encrypted PDFs. |
| 23 | `Security\PdfDecryptor.cs` | 397 | Per-object string/stream decryptor (`Identity`, `RC4`, `AES-128-CBC`, `AES-256-CBC`), `/Crypt` filter stripper, MD5 object-key deriver, and plain-XMP detector. |
| 24 | `Security\PdfPasswordEncoding.cs` | 195 | Encodes passwords into legacy byte candidates (PDFDocEncoding, WinAnsi, Latin-1, UTF-8) and Revision 6 candidates (SASLprep RFC 4013/3454 NFKC + raw UTF-8, max 127 bytes). |
| 25 | `Security\PdfPublicKeySecurityHandler.cs` | 298 | Implements `/Adobe.PubSec` (`adbe.pkcs7.s3`/`s4`/`s5`) envelope iteration, SHA-1/SHA-256 seed/envelope digesting, and big-endian permission extraction. |
| 26 | `Security\PdfSecurity.cs` | 572 | Dispatches `/Standard` (R2–R4, R6; refuses R5) and `/Adobe.PubSec`, reads `/CF` crypt filters, verifies `/Perms` vs `/P`, and formats encryption diagnostics. |
| 27 | `Security\PdfStandardSecurityHandler.cs` | 286 | Implements ISO 32000-1 R2–R4 MD5/RC4 key/password algorithms and ISO 32000-2 R6 iterative AES/SHA-256/384/512 hash (Algorithm 2.B) + `/Perms` check. |
| 28 | `Security\Rc4.cs` | 52 | Self-contained RC4 stream cipher used by legacy PDF encryption revisions. |
| 29 | `Structure\PdfMetadataReader.cs` | 527 | Reconciles `/Info`, catalog `/Metadata` XMP packet, and `/Lang` into `DocumentMetadata` (reporting conflicts/drops), plus `D:...` PDF date parser and `PdfDocEncoding`. |
| 30 | `Structure\PdfObjectStore.cs` | 1229 | Cross-reference table & xref-stream loader, `/Prev` revision merger, damaged-file object/trailer scanner, `ObjStm` unpacker, and cycle-safe lazy `PdfObject` resolver. |
| 31 | `Structure\PdfOptionalContent.cs` | 188 | Evaluates `/OCProperties` default configuration (`/D`, `BaseState`, `ON`, `OFF`) and `/OCMD` policies (`AllOn`, `AnyOn`, `AnyOff`, `AllOff`; flags `/VE` undecidable). |
| 32 | `Structure\PdfPageTree.cs` | 280 | Iterative cycle-safe `/Pages` tree walker with attribute inheritance (`Resources`, `MediaBox`, `CropBox`, `Rotate`, `UserUnit`) and `PdfPage.Display` matrix. |
| 33 | `Structure\PdfStructureTree.cs` | 291 | Depth/node-bounded `/StructTreeRoot` walker extracting `(Page, Mcid)` reading-order sequences and block-grouping element IDs. |
| 34 | `Structure\PdfVersion.cs` | 157 | `PdfVersion` value type, header/catalog version resolver, and `/Extensions` declaration reader (`PdfExtensionDeclaration`). |
| 35 | `Syntax\PdfLexer.cs` | 473 | Bounded PDF byte tokenizer for indirect objects and content-stream operators, numbers, names, literal strings, and hex strings. |
| 36 | `Syntax\PdfObject.cs` | 221 | Internal PDF object AST (`PdfNull`, `PdfBoolean`, `PdfNumber`, `PdfName`, `PdfString`, `PdfArray`, `PdfDictionary`, `PdfStream`, `PdfReference`). |
| 37 | `Syntax\PdfObjectParser.cs` | 327 | Non-recursive stack-based `PdfObject` parser with 2-token lookahead (`n g R` indirect references) and stream-offset `Rewind()`. |
| 38 | `Text\PdfCMap.cs` | 355 | Bounded parser and evaluator for `ToUnicode` and Type 0 CMaps (`codespacerange`, `bfchar`, `bfrange`, `usecmap`, `Identity-H`/`V`). |
| 39 | `Text\PdfColorProfile.cs` | 120 | Public ICC colour-profile extension contract (`IPdfColorProfileReader`, `PdfColorTransform`, `PdfColorProfileContext`, `PdfRenderingIntent`). |
| 40 | `Text\PdfContentInterpreter.cs` | 3096 | Content-stream interpreter tracking graphics/text state, Form XObjects, inline images, OCGs, `MCID`/`ActualText`/`Artifact`, paths/marks, and image/mask projection to `BImageResource`. |
| 41 | `Text\PdfEncodings.cs` | 437 | Single-byte encoding tables (`StandardEncoding`, `WinAnsiEncoding`, `MacRomanEncoding`, `Symbol`) and PostScript glyph-name + `uniXXXX`/`uXXXX` mapper. |
| 42 | `Text\PdfFont.cs` | 817 | Font loader for simple, Type 3, and composite Type 0 fonts, resolving text via `ToUnicode`, `IPdfFontProgramReader`, `/Differences`, or base encodings, plus widths and style flags. |
| 43 | `Text\PdfFontMetrics.cs` | 230 | `PdfStandardFont` enum, `PdfStandardFonts` alias resolver, `IPdfFontMetricsProvider`, and deterministic `PdfApproximateFontMetrics`. |
| 44 | `Text\PdfFontProgram.cs` | 156 | Public embedded-font-program extension contract (`IPdfFontProgramReader`, `PdfFontProgramMap`, `PdfFontProgramContext`). |
| 45 | `Text\PdfFontServiceMetricsAdapter.cs` | 108 | Adapts `IOperationFontService` (`ResolvedFontFace`) to `IPdfFontMetricsProvider` in 1/1000 em units with fallback. |
| 46 | `Text\PdfImageSamples.cs` | 305 | Unpacks 1/2/4/8-bit `DeviceGray`, 8-bit `DeviceRGB`, `Indexed`, and `ICCBased` raw image samples (with `/Decode` and colour-key `/Mask`) into straight-alpha RGBA. |
| 47 | `Text\PdfLigatures.cs` | 63 | Expands Unicode alphabetic presentation ligatures `U+FB00`–`U+FB06` (`ﬀ`, `ﬁ`, `ﬂ`, `ﬃ`, `ﬄ`, `ﬅ`, `ﬆ`) into constituent characters. |
| 48 | `Text\PdfLinkRegion.cs` | 243 | `PdfAnnotationReader` reading `/Link` URI regions through `PdfUriPolicy`, flagging `/Redact` as error, dropping `/Dest`/`GoTo`, and tallying active actions. |
| 49 | `Text\PdfMatrix.cs` | 71 | Immutable `double`-precision 2×3 affine matrix `[A B C D E F]` with `Concat`, `Transform`, and `HorizontalScale`/`VerticalScale`. |
| 50 | `Text\PdfModelProjector.cs` | 763 | Groups `PdfTextLine`s and `PdfPlacedImage`s into `RichTextParagraph`s using declared structure blocks or geometric spacing/gutter/list/alignment/indent heuristics. |
| 51 | `Text\PdfPaintedFills.cs` | 207 | Matches coloured filled rectangles beneath text runs as inline `Background` highlights and identifies invisible paper-coloured fills on bare paper. |
| 52 | `Text\PdfPaintedMark.cs` | 53 | Bounding-box and paint-order record for non-text marks used to test whether a paper-coloured fill covers prior content. |
| 53 | `Text\PdfPlacedImage.cs` | 59 | `PdfPlacedImage` (admitted `InlineImage` + CTM box) and `PdfPaintedPicture` (pre-admission decoded `BImageResource` + paint order). |
| 54 | `Text\PdfReadingOrder.cs` | 1069 | Assembles `PdfTextFragment`s into `PdfTextLine`s across rotated `PdfTextFrame`s, multi-column vertical-gutter histograms, or structure-tree declared `MCID` order. |
| 55 | `Text\PdfTableGrid.cs` | 1482 | Reconstructs tables from painted rules/corridors (segment joining, connected-component regions, closed lattices, merged spans, 1-cell frames, baseline inference, nested grids, borders, shading). |
| 56 | `Text\PdfTableProjector.cs` | 448 | Assigns fragments to deepest `PdfTableGrid` cells and projects row-major `DocumentTable`s (including nested tables) interleaved with body paragraphs. |
| 57 | `Text\PdfTextDecorations.cs` | 246 | Matches thin non-lattice horizontal rules near upright text baselines to `Underline` and `Strikethrough` flags on `PdfTextFragment`s. |
| 58 | `Text\PdfTextFragment.cs` | 306 | Contiguous glyph run storing frame-local (`FrameX`/`Y`/`EndX`) and display-page coordinates, style, clip bounds, `Mcid`, `IsArtifact`, and `Order`. |
| 59 | `Text\PdfTextFrame.cs` | 125 | Orthonormalized baseline direction `(Cos, Sin, IsMirrored)` quantized to whole degrees (`Settled`) for grouping rotated/slanted/mirrored text. |
| 60 | `Writing\PdfPageLayout.cs` | 2260 | Standalone deterministic rich-text-to-PDF paginator (sections, columns, tables, shape wrapping, headers/footers, keep/widow/orphan rules, word/tab/grapheme wrapping) + `BuildFromArtifact`. |
| 61 | `Writing\PdfRasterPageWriter.cs` | 270 | `IBPageDocumentWriter` spool writer streaming PDF 1.4 files with banded `ZLibStream`-compressed `/DeviceRGB` rasterized `BPage` images onto non-seekable streams. |
| 62 | `Writing\PdfWinAnsiEncoder.cs` | 68 | Inverse lookup over `PdfEncodings.WinAnsiEncoding` (plus dash/space fallbacks) for encoding standard-14 PDF writer text. |
| 63 | `Writing\PdfWriter.cs` | 942 | Deterministic PDF 1.7 serializer emitting catalog, pages, Flate content streams (text, shapes, ellipses, hatches, gradients, decorations), link annotations, standard-14 fonts, `/Info`, `xref`, and `/ID`. |

### 1.2 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf.Fonts` (3 files — 762 lines)

| # | Relative Path | Lines | 1-Line Role Description |
|---|---|---:|---|
| 64 | `CffGlyphNames.cs` | 413 | Bounded parser for bare CFF (`Type1C`) Name/Top DICT/String/CharStrings INDEXes and format 0/1/2 charsets (refusing CID-keyed ROS fonts). |
| 65 | `CffStandardStrings.cs` | 96 | 391-entry CFF standard string identifier (SID) lookup table. |
| 66 | `GraphicsFontProgramReader.cs` | 253 | `IPdfFontProgramReader` adapter dispatching bare CFF to `CffGlyphNames` and sfnt (`FontFile2` / `FontFile3 /OpenType`) to `BFontProgramInspector` for glyph-to-Unicode recovery. |

### 1.3 `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf.Images` (10 files — 1,794 lines)

| # | Relative Path | Lines | 1-Line Role Description |
|---|---|---:|---|
| 67 | `CcittFaxStreamFilter.cs` | 90 | `IPdfStreamFilter` adapter around `Broiler.Media.Image.Managed.CcittFax.CcittFaxDecoder`. |
| 68 | `IccColorProfileReader.cs` | 67 | `IPdfColorProfileReader` entry point parsing ICC v2/v4 profiles (`IccProfile` + `IccTransform`) under byte ceiling. |
| 69 | `IccCurve.cs` | 191 | Evaluates ICC `curv` (identity, 8.8 gamma, sampled) and `para` (types 0–4) tone curves into 4,097-entry lookup tables. |
| 70 | `IccLut.cs` | 400 | Parses and multilinearly interpolates ICC `mft1` (`lut8Type`), `mft2` (`lut16Type`), and `mAB ` (`lutAtoBType`) tables up to 4 inputs. |
| 71 | `IccProfile.cs` | 221 | Bounded ICC v2/v4 header (`acsp`, class, `GRAY`/`RGB `/`CMYK`, `XYZ `/`Lab `, D50 illuminant) and tag-table parser. |
| 72 | `IccSrgb.cs` | 141 | Computes 3×3 linear Bradford chromatic adaptation + XYZ-to-linear-sRGB matrix and 65,536-entry sRGB transfer-function LUT. |
| 73 | `IccTransform.cs` | 229 | `PdfColorTransform` converting Gray/RGB/CMYK via `A2B0`/`A2B1`/`A2B2` LUTs or matrix/TRC tags through XYZ/CIELAB PCS to sRGB. |
| 74 | `Jbig2StreamFilter.cs` | 57 | `IPdfStreamFilter` adapter around `Broiler.Media.Image.Managed.Jbig2.Jbig2Decoder` (forwarding decoded `JBIG2Globals`). |
| 75 | `JpegStreamFilter.cs` | 313 | `IPdfStreamFilter` adapter around `JpegImageCodec` enforcing cleared SOF0/SOF1/SOF2 8-bit 1/3-component tuples and reconciling Adobe APP14 vs `/ColorTransform`. |
| 76 | `JpxStreamFilter.cs` | 85 | `IPdfStreamFilter` adapter around `JpxCodestreamReader`/`JpxImageDecoder` enforcing JPEG 2000 Part 1 `Rsiz` gate and tuple diagnostics. |

---

## 2. Guard-Test & Packaging Constraints Governing Consolidation

Verified directly against the guard test suite in `D:\Broiler\Broiler.Documents.Codecs\src\tests\Broiler.Documents.Codecs.Tests\`:

1. **`PdfDeliveryGuardTests.cs` (`The_Pdf_Codec_References_No_Third_Party_Runtime_Dependency`, lines 80–93)**:
   - Asserts `Broiler.Documents.Pdf.csproj` has `PackageReference`s equal to `["Broiler.Documents", "Broiler.Documents.Model"]` and `Assert.Empty(project.Descendants("ProjectReference"))`.
   - **Crucial finding**: It does **NOT** forbid `<Compile Include="..\Shared\..." />` items! Compiling pure BCL/Model source files from `src\Shared\` into `Broiler.Documents.Pdf.csproj` passes `PdfDeliveryGuardTests` with zero change to assembly dependencies.
   - Note also: `Broiler.Documents.Model` transitively exposes `Broiler.Graphics` value/data types (`BColor`, `BPixelBuffer`, `BImageResource`, `BPage`, `IBPageDocumentWriter`, all already used directly in `PdfContentInterpreter.cs` and `PdfRasterPageWriter.cs`), whereas `Broiler.Documents.Pdf` intentionally avoids direct dependencies on `Broiler.Graphics` font parsers (`Pdf.Fonts`), `Broiler.Media.Image` codecs (`Pdf.Images`), and `Broiler.Documents.Pagination`.
2. **`PdfPhaseZeroGuardTests.cs` (`Shared_Components_Do_Not_Expose_Pdf_Specific_Types_Or_Namespaces` & `Shared_Packages_Do_Not_Expose_Pdf_Specific_Types_Or_References`, lines 102–155)**:
   - Scans `src/Shared/*.cs` and `src/Shared/*.csproj` (plus exported types/references of `Broiler.Documents`, `Broiler.Documents.Model`, `Broiler.Graphics`, `Broiler.Media.Image`) and fails if any file contains `namespace Broiler.Documents.Pdf` or matches `\b(?:class|record|struct|interface|enum)\s+Pdf[A-Z]` (or exports `^Pdf[A-Z]`).
   - **Implication**: Any helper promoted into `src/Shared`, `Broiler.Documents`, or `Broiler.Documents.Model` **must use format-neutral naming** (never `Pdf*`).
3. **`PdfWriterConformanceGuardTests.cs` (lines 22–165)**:
   - Hard-codes `src/Broiler.Documents.Pdf/Writing/PdfWriter.cs` and verifies: (a) every `/[A-Z][A-Za-z0-9]*` dictionary key literal in `PdfWriter.cs` (except `NotKeys`) is listed in `tests/pdf/writer-conformance.json`, and (b) every checklist row's `emits.source` method name literally appears in `PdfWriter.cs` (`source.Contains(method)`).
   - **Implication**: Refactoring `PdfWriter.cs` must preserve checklist-cited method names and `/Key` literals (or update `tests/pdf/writer-conformance.json` in lockstep). Notably, `PdfRasterPageWriter.cs` is **not** currently covered by `PdfWriterConformanceGuardTests`.
4. **Public Surface**: `Broiler.Documents.Pdf`, `Pdf.Fonts`, and `Pdf.Images` are `<IsPackable>true</IsPackable>`. Types like `XmpDate`, `XmpMetadata`, `XmpReadResult`, `XmpReader`, `PdfUriPolicy`, `PdfStandardFont`, `IPdfFontMetricsProvider`, `IPdfFontProgramReader`, `IPdfColorProfileReader`, and `IPdfStreamFilter` are `public`.

---

## 3. Cross-Codec Duplication & Consolidation Candidates

### 3.1 XMP / XML / W3C-DTF Timestamps / Metadata Reporting
- **`XmpDate` vs `DocumentDate` (Near-Verbatim Clone)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\XmpMetadata.cs` (`public readonly struct XmpDate`, lines 20–58)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents\DocumentMetadata.cs` (`public readonly struct DocumentDate`, lines 19–57)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Structure\PdfMetadataReader.cs` (`ToDocumentDate`, lines 174–180)
  - **Comparison**: `XmpDate` and `DocumentDate` have **identical** state (`DateTimeOffset Value`, `bool HasUtcOffset`), factory methods (`WithOffset`, `WithoutOffset`), equality, hash code, operators, and `ToString()` (`yyyy-MM-ddTHH:mm:sszzz` vs `yyyy-MM-ddTHH:mm:ss`). `PdfMetadataReader.ToDocumentDate` exists solely to copy between them (`date.Value.HasUtcOffset ? DocumentDate.WithOffset(date.Value.Value) : DocumentDate.WithoutOffset(date.Value.Value.DateTime)`). Since `XmpDate` is `public`, it can either carry `ToDocumentDate()` / implicit conversion or share core formatting with `DocumentDate`.
- **W3C-DTF / ISO-8601 Timestamp Parsing (`XmpReader.TryParseDate` vs `DocumentTimestamp.TryParse`)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\XmpMetadata.cs` (`XmpReader.OffsetFormats`, `LocalFormats`, `TryParseDate`, `StatesOffset`, lines 314–369)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents\DocumentTimestamp.cs` (`DocumentTimestamp.TryParse`, `StatesZone`, lines 31–90)
  - *(Note also PDF-specific `D:YYYYMMDDHHmmSSOHH'mm'` parser in `PdfMetadataReader.TryParsePdfDate`, `Structure\PdfMetadataReader.cs` lines 225–304, which is genuinely PDF-specific.)*
  - **Semantic Differences**:
    1. **Reduced-precision W3C-DTF dates**: `XmpReader.LocalFormats` (`lines 322–331`) explicitly parses W3C-DTF year-only (`"yyyy"`), year-month (`"yyyy-MM"`), and date-only (`"yyyy-MM-dd"`) via `DateTimeOffset.TryParseExact`; `DocumentTimestamp.TryParse` (`lines 55–69`) uses general `DateTime.TryParse`, which **rejects** `"2026"` and `"2026-11"` (even though ODF/OOXML `dc:date`/`dcterms:created` also legally permit W3C-DTF reduced precision!).
    2. **Zone-presence detection**: `XmpReader.StatesOffset` (`lines 356–369`) checks trailing `'Z'`/`'z'` or `value.Length >= 6 && value[^6] is '+' or '-' && value[^3] == ':'` (missing `±HHMM` without colon); `DocumentTimestamp.StatesZone` (`lines 76–90`) scans past `'T'`/`'t'` for `'Z'`, `'+'`, or `'-'`.
    3. **Permissiveness**: `DocumentTimestamp.TryParse` accepts arbitrary culture-invariant `DateTime.TryParse` inputs (e.g. slash dates or space-separated timestamps), whereas `XmpReader.TryParseDate` strictly enforces the 9 W3C-DTF `OffsetFormats`/`LocalFormats`.
  - **Consolidation**: Add strict W3C-DTF `TryParseW3cDtf(string?, out DocumentDate)` on `DocumentTimestamp` in `Broiler.Documents`, and have `XmpReader.TryParseDate` delegate to it.
- **XML Settings & Packet Parsing (`XmpReader` vs `DocumentPackage.LoadXml`)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\XmpMetadata.cs` (`XmpReader.Read`, `ReadPacket`, `SettingsFor`, lines 111–251, 371–388)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Packaging\DocumentPackage.cs` (`LoadXml`, `Parse`, lines 81–125)
  - **Semantic Differences**: Both enforce `DtdProcessing.Prohibit`, `XmlResolver = null`, `IgnoreComments = true`, `IgnoreProcessingInstructions = true`. However, `DocumentPackage.LoadXml` materializes a full `XDocument` (with `XmlImpliedPrefixes` retry for loose Office XML), whereas `XmpReader` streams forward-only via `XmlReader` with `MaxCharactersInDocument = maxBytes`, `MaxDepth = 32`, `MaxProperties = 512`, `MaxItems = 128`, `MaxValueLength = 4096` and strips `<?xpacket ...?>` wrappers (`TrimPacket`, lines 284–312). Keep `XmpReader` streaming, but note `XmpReader` itself is reusable if DOCX/ODT/HTML ever inspect embedded XMP packets (if moved to `src/Shared`, its namespace cannot be `Broiler.Documents.Pdf` per `PdfPhaseZeroGuardTests`).
- **Metadata Emission Diagnostics (`PdfWriter` vs `DocumentMetadataReport`)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Writing\PdfWriter.cs` (`WriteCatalog` line 235; `WriteInfo` lines 458–479)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents\DocumentMetadataReport.cs` (`DocumentMetadataReport.Describe`, lines 39–90)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Structure\PdfMetadataReader.cs` (`Read`, lines 51–106)
  - **Semantic Differences**:
    - On **write**, `PdfWriter.WriteInfo` emits `/Title`, `/Author`, `/Subject`, `/Keywords`, `/Creator`, `/Producer`, `/CreationDate`, `/ModDate` (and `WriteCatalog` emits `/Lang`) when `!metadata.IsEmpty`, **without calling `DocumentMetadataReport.Describe(metadata, "PDF")`**. Consequently, `PdfDocumentCodec.Write` never emits `DocumentDiagnosticCodes.MetadataEmitted` (`"document.metadata.emitted"`), unlike the other codecs!
    - On **read**, `PdfMetadataReader` reconciles two internal PDF sources (XMP vs `/Info`, emitting `pdf.metadata.conflict`) and emits `document.metadata.dropped` for custom `/Info` keys and unmapped XMP properties.

---

### 3.2 Windows-1252 / WinAnsi / Password Encodings
- **Files & Locations**:
  1. `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Text\Windows1252.cs` (`Windows1252.High` lines 27–37; `Decode` line 43; `Encode` lines 47–60; `Windows1252Encoding` lines 62–105)
  2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfEncodings.cs` (`BuildWinAnsi`, lines 213–253; compare `BuildSymbol`, line 211, which **already** delegates to `SymbolFontText.CopyTable()` in `Broiler.Documents.Model\Text\SymbolFontText.cs:42`!)
  3. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Writing\PdfWinAnsiEncoder.cs` (`PdfWinAnsiEncoder`, lines 24–68)
  4. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Security\PdfPasswordEncoding.cs` (`TryWinAnsi`, lines 155–168; `TryPdfDoc`, lines 140–153)
- **Exact Semantic Differences**:
  1. **C0 controls (`0x00–0x1F`, `0x7F`) and the 5 undefined C1 slots (`0x81, 0x8D, 0x8F, 0x90, 0x9D`)**:
     - `Windows1252.Decode(byte)` (`Windows1252.cs:31, 43`) passes all of them through as `(char)value` (`High` stores `\u0081`, `\u008D`, `\u008F`, `\u0090`, `\u009D`).
     - `PdfEncodings.BuildWinAnsi()` (`PdfEncodings.cs:215–252`) leaves `0x00–0x1F`, `0x7F`, and `0x81/0x8D/0x8F/0x90/0x9D` as `'\0'` (unmapped). This is **load-bearing** for PDF reading: `'\0'` causes `PdfFont` to report `pdf.font.encoding-unmapped` rather than silently emitting C0/C1 control characters into document text!
     - Note on bullets (`0x95`) and `0xA0`/`0xAD`: In ISO 32000-1 Annex D.2, `WinAnsiEncoding` maps `0x95` to `'•'` (`U+2022`), `0xA0` to `U+00A0` (space fallback), and `0xAD` to `U+00AD` (soft hyphen); `PdfEncodings.BuildWinAnsi` assigns `0x95 = '•'` and `0xA0..0xFF = (char)i`, matching the 27 defined `0x80–0x9F` characters in `Windows1252.High`.
  2. **Writer Typography Fallbacks (`PdfWinAnsiEncoder` vs `Windows1252.Encode`)**:
     - `Windows1252.Encode(ReadOnlySpan<char>)` (`Windows1252.cs:47–60`) encodes undefined characters to `'?'` (`0x3F`) and encodes C0/C1 controls (`< 0x80` or `0x81` etc.) directly.
     - `PdfWinAnsiEncoder` (`PdfWinAnsiEncoder.cs:31–67`) builds a `Dictionary<char, byte>` from `PdfEncodings.WinAnsiEncoding[0x20..0xFF]`, rejects unencodable chars (`TryEncodeByte` returns `false`, triggering `'?'` + a tallied warning in `PdfPageLayout`/`PdfWriter`), and normalizes `\u2011`/`\u2212` → `'-'` and `\u00A0`/`\u2007`/`\u202F`/`\t` → `' '` (`0x20`, deliberately avoiding `0xA0` because some PDF viewers leave `0xA0` unmapped in Standard-14 fonts).
  3. **Password Encoding (`PdfPasswordEncoding.TryWinAnsi`, lines 155–168)**:
     - Uses `Array.IndexOf(table, password[i], 1)` in a loop ($O(N \times 256)$ linear scan over `PdfEncodings.WinAnsiEncoding` per char) rather than an $O(1)$ lookup table (`Windows1252` or a `FrozenDictionary`/`PdfWinAnsiEncoder` strict lookup without typography normalization).
- **Consolidation**: `Broiler.Documents.Pdf.csproj` can `<Compile Include="..\Shared\Text\Windows1252.cs" Link="Shared\Text\Windows1252.cs" />` (passes `PdfDeliveryGuardTests` and `PdfPhaseZeroGuardTests`!) and expose `Windows1252.TryDecodeDefined(byte, out char)` / `Windows1252.TryEncodeDefined(char, out byte)` (rejecting C0, `0x7F`, and the 5 undefined C1 slots), eliminating duplicate `0x80–0x9F` tables in `PdfEncodings.BuildWinAnsi` and the linear scan in `PdfPasswordEncoding.TryWinAnsi`, while keeping `PdfWinAnsiEncoder`'s explicit writer typography fallbacks on top.

---

### 3.3 Font Parsing, Metrics & Standard-14 Fallback
- **Verbatim Duplicate Character-Class Width Table (`PdfApproximateFontMetrics` vs `ResolvedFontFace`)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfFontMetrics.cs` (`PdfApproximateFontMetrics.GetAdvanceWidth` & `ClassWidth`, lines 169–229)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Fonts\ResolvedFontFace.cs` (`ResolvedFontFace.GetAdvanceFUnits`, lines 164–201)
  - **Comparison**: Both contain the **exact same 10-bucket proportional fallback width table**:
    - `' '` → `0.278`, `'i'/'l'/'I'/...` → `0.250`, `'f'/'j'/'r'/'t'` → `0.320`, `'('/'-'/...` → `0.380`, `'0'..'9'` → `0.556`, `'m'/'w'` → `0.833`, `'M'/'W'` → `0.889`, `'A'..'Z'` → `0.690`, `'a'..'z'` → `0.556`, CJK/other `> 0x7F` (`ClassWidth` checks `>= 0x2E80`; `ResolvedFontFace` checks `> 0xFF && IsLetter`) → `1.0` / `0.580` (`ResolvedFontFace` uses `0.556`).
    - **Subtle Drift**: `PdfApproximateFontMetrics` (`lines 187–192`) multiplies bold by `1.04` and serif (`Times`) by `0.94` (and `Courier` fixed `600`); `ResolvedFontFace.GetAdvanceFUnits` (`line 199`) multiplies bold by `1.05`, ignores serif, and uses `0.6` for monospace.
- **Duplicate PDF-Unit-to-Point Conversions**:
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Fonts\FontMetricConversions.cs` (`PdfUnitsToPoints`, lines 75–76: `pdfUnits * fontSizePt / 1000.0`)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfFontServiceMetricsAdapter.cs` (lines 31–107 — **already** uses `ResolvedFontFace.GetAdvancePdfUnits` and `GetVerticalMetricsPdfUnits`!)
  - Inline duplicates in `Writing\PdfPageLayout.cs` (`PdfFontLayout.CharacterWidth`, lines 1968–1971: `_metrics.GetAdvanceWidth(_font, ch) / 1000d * fontSize`) and `Writing\PdfWriter.cs` (`AppendParagraph` lines 345–346 and `AppendTextDecorations` lines 426–427: `metrics.GetAscent(font) / 1000d * run.FontSize`, `GetDescent`).
- **`GraphicsFontProgramReader` / `CffGlyphNames` / `BFontProgramInspector` vs `FontMetadataReader` (Intentional Architectural Split)**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf.Fonts\GraphicsFontProgramReader.cs` (lines 47–253) + `CffGlyphNames.cs` (lines 26–413) + `CffStandardStrings.cs` (lines 1–96)
  - `D:\Broiler\Broiler.Graphics\src\Broiler.Graphics\Text\BFontProgramInspector.cs` (lines 133–493)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfFont.cs` (`ResolveFontProgram`, `ResolveGlyphText`, lines 546–582, 659–711) & `PdfFontProgram.cs` (lines 15–156)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Fonts\FontMetadataReader.cs` (lines 40–449)
  - **Semantic & Threat-Model Differences**:
    1. **Purpose**: `FontMetadataReader` parses sfnt/TTC `name`, `head`, `hhea`, `OS/2`, and `post` tables to extract family/style names, vertical metrics, and `fsType` embedding rights for **trusted/host-provisioned fonts** (and does **not** parse `cmap` or CFF). Conversely, `GraphicsFontProgramReader` + `BFontProgramInspector` + `CffGlyphNames` inspect **untrusted embedded PDF font streams** (`/FontFile2`, `/FontFile3` `/Type1C` or `/OpenType`) **exclusively to invert glyph-ID → Unicode mappings** when a PDF lacks a `ToUnicode` CMap (parsing zero metrics, zero names, zero outlines).
    2. **Security Gate**: `BFontProgramInspector.TryInspect` (`BFontProgramInspector.cs:152–254`) refuses TTC collections (`ttcf`), WOFF/WOFF2, variable fonts (`fvar`/`gvar`/`cvar`/`CFF2`), colour/bitmap tables (`COLR`/`SVG `/`CBDT`/`sbix`), Graphite, and AAT, and bounds `MaxTables = 512`, `MaxCharacterMapSegments = 16384`, `MaxMappings = 65536` (`GraphicsFontProgramReader` further narrows to BMP codepoints `<= 0xFFFF` and rejects surrogates, `GraphicsFontProgramReader.cs:126–164`). `FontMetadataReader` accepts `ttcf` collections (`FontMetadataReader.cs:71–116`) and ignores unknown tables.
    3. **Packaging**: `Pdf.Fonts` exists specifically so `Broiler.Documents.Pdf` does not reference `Broiler.Graphics` directly (`PdfDeliveryGuardTests`). **Do NOT merge `FontMetadataReader` and `BFontProgramInspector`** (explicitly warned against in `BFontProgramInspector.cs:108–125`), though both hand-roll identical big-endian `U16`/`U32`/4-byte ASCII tag helpers (`FontMetadataReader.cs:426–448` vs `BFontProgramInspector.cs:487–492`).

---

### 3.4 Layout, Pagination, PDF Writers & Raster/Image Helpers
- **`PdfPageLayout.cs` vs `Broiler.Documents.Pagination` & `Broiler.Documents.Model.Text`**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Writing\PdfPageLayout.cs` (2,260 lines)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Pagination\DocumentLayout.cs` (6,520 lines), `DocumentPaginator.cs` (209 lines), `LineWrapper.cs` (423 lines), `Drawing\DisplayListBridge.cs` (434 lines)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Text\ParagraphComposer.cs` (161 lines), `ParagraphTabGeometry.cs` (20 lines)
  - **Overlap Breakdown**:
    - `PdfPageLayout.Build` (`lines 91–646`) is a **second, standalone rich-text paginator** implementing section breaks + even/odd blank parity pages (`lines 315–361`), multi-column flow + column separators (`lines 182–264`), table column sizing / rowspans / cell borders / exact heights / header-row repetition (`lines 900–1281`), floating shape wrap exclusions via `TextWrapExclusions` (`lines 130, 478–509, 1526–1534` — already sharing `Model.TextWrapExclusions`), `ParagraphPagination.LinesThatFit` keep/widow/orphan rules (`lines 552–606` — already sharing `Model.ParagraphPagination`), running headers/footers (`lines 769–822`), and greedy word/tab/grapheme wrapping (`BreakParagraph`, `SplitOversizedWord`, `NextTabStop`, `lines 1636–1953`).
    - **Why two exist & Artifact Bridge**: `Broiler.Documents.Pdf` cannot reference `Broiler.Documents.Pagination` (`PdfDeliveryGuardTests`), and `PdfDocumentCodec.Write` must work with zero host fonts using `PdfApproximateFontMetrics`. When a caller *does* have `Broiler.Documents.Pagination`, `PdfWriteOptions.PaginatedArtifact` routes to `PdfPageLayout.BuildFromArtifact(IPaginatedDocumentArtifact, ...)` (`PdfPageLayout.cs:648–749`), bypassing `PdfPageLayout`'s own pagination!
    - **Actionable Consolidation & Semantic Divergences**:
      1. `PdfPageLayout.BreakParagraph` / `SplitOversizedWord` / `NextTabStop` (`lines 1636–1953`) duplicate `ParagraphComposer.ComposeLines` / `ParagraphComposer.SplitText` (`Broiler.Documents.Model\Text\ParagraphComposer.cs:32–160`) and `ParagraphTabGeometry.NextStop` (`ParagraphTabGeometry.cs:9–10`), **which already live in `Broiler.Documents.Model`** (already referenced by `Broiler.Documents.Pdf`!).
      2. **Tab-stop fallback drift**: `PdfPageLayout.TabStopWidth` is **`48d` pt** (`PdfPageLayout.cs:116`), whereas `LineWrapper` / OOXML / `DocumentLayout` default tab interval is **`36d` pt** (0.5 in)!
      3. **Dropped inline images on PDF write**: Both `PdfPageLayout.Build` and `PdfPageLayout.BuildFromArtifact` (`line 699`: `if (piece.IsImage || string.IsNullOrEmpty(piece.Text)) continue;`) drop inline `InlineImage`s (emitting only shapes/fills/text in `PdfWriter`), whereas `DisplayListBridge` renders images onto `BPage` (which `PdfRasterPageWriter` then writes as rasterized PDF pages).
- **Shape/Fill Painting (`PdfWriter` vs `DisplayListBridge` / `FillGeometry`)**:
  - `Writing\PdfWriter.cs` (`AppendShape`, `AppendFill`, `AppendLinearGradient`, `AppendNonLinearGradient`, `BoxFillColor`, lines 604–772)
  - `Broiler.Documents\src\Broiler.Documents.Pagination\Drawing\DisplayListBridge.cs` (lines 170–433)
  - `Broiler.Documents\src\Broiler.Documents.Model\FillGeometry.cs` (`Tiles`, `Hatching`, lines 12–63)
  - **Comparison**: `PdfWriter.AppendFill` (`line 697`) **already shares `FillGeometry.Hatching`**, whereas `AppendShape` (`line 628`, `const double k = 0.5522847498307936` cubic Bezier ellipse approximation), `AppendLinearGradient` / `AppendNonLinearGradient` (64-band / 48×48-cell gradient subdivision, `lines 707–745`), and `BoxFillColor` (`lines 760–766`, alpha-over-white compositing, duplicated again in `PdfRasterPageWriter.OverWhite` line 168!) re-implement geometry/blending logic parallel to raster/display-list painters.
- **ZLib / PNG Encoding / JPEG & PNG Header Sniffing Across Codecs**:
  - **PNG / ZLib**:
    - `Shared\Resources\EmfRasterizer.cs` (`EncodePng`, `Crc`, lines 905–954) and `Broiler.Documents.Docx\DocxVmlPath.cs` (`EncodePng`, lines 251–278) are verbatim duplicates encoding `BBitmap` to PNG via `ZLibStream(CompressionLevel.Fastest)`.
    - In PDF: **Read path** (`PdfContentInterpreter.BuildImageResource`, `Text\PdfContentInterpreter.cs:2195–2216`) wraps decoded RGBA bytes via `BImageResource.FromPixels(pixelBuffer)` (zero PNG re-encoding). **Write path** uses `ZLibStream(CompressionLevel.Optimal)` for PDF `/FlateDecode` content streams (`PdfWriter.Deflate`, `Writing\PdfWriter.cs:894–906`) and streamed `ZLibStream(CompressionLevel.Fastest)` for `/DeviceRGB` page rasters (`PdfRasterPageWriter.WritePageImage`, `Writing\PdfRasterPageWriter.cs:111`), while **read Flate** (`BuiltInFilters.FlateDecodeFilter`, `Filters\BuiltInFilters.cs:26–99`) strips leading PDF whitespace (`0x00, 0x09, 0x0A, 0x0C, 0x0D, 0x20`), tests the RFC 1950 zlib CMF/FLG `(b0 * 256 + b1) % 31 == 0` header, and falls back from `ZLibStream` to raw `DeflateStream` under bounded chunked reads.
  - **JPEG / Image Dimension Sniffing**:
    - `Pdf.Images\JpegStreamFilter.cs` (`line 119`) delegates to `JpegImageCodec.TryReadFrameHeader` in `Broiler.Media.Image.Managed.Jpeg` (full marker scan returning `Width`, `Height`, `Precision`, `Components`, `FrameMarker`, `HasAdobeMarker`, `AdobeTransform`).
    - Meanwhile, `Broiler.Documents.Html\HtmlImagePixels.cs` (`Read`, lines 13–46) and `Broiler.Documents.Odt\OdtImageFormats.cs` (`StatedSize`, lines 33–95) contain two separate hand-rolled PNG `IHDR` + JPEG `0xFFD8` `SOFn` header walkers in `Broiler.Documents.Codecs` (which don't skip `0xFF` fill-byte runs or standalone `TEM`/`RST0–RST7` markers!). Those two HTML/ODT helpers belong in `src/Shared/Resources/DocumentImageFormats.cs` (`66 lines`, currently magic-byte MIME sniffing only), though `Pdf.Images` properly uses `JpegImageCodec.TryReadFrameHeader` because it already references `Broiler.Media.Image`.

---

### 3.5 Table Grid Reconstruction vs `TableTopologyMap`
- **Files & Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfTableGrid.cs` (1,482 lines; especially `Merge`, `_anchors`, `_columnSpans`, `_rowSpans`, `IsCovered`, `AnchorAt`, lines 115–145, 1299–1352)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Text\PdfTableProjector.cs` (448 lines)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Tables\TableTopologyMap.cs` (347 lines)
- **Semantic Comparison**:
  - **NOT duplicates — they solve inverse problems**:
    - `PdfTableGrid` solves **2D geometric lattice discovery** from unlabelled PDF vector strokes and text runs: collinear stroke merging (`Join`), union-find connected-component clustering (`Regions`, `lines 564–623`), outer box closure (`IsBounded`), text-corridor/baseline row & column inference for partly ruled tables (`Infer`, `lines 833–1084`), nested child-grid containment (`Nest`, `lines 320–400`), and **inferring merged spans from missing interior rule segments** (`Merge`, `lines 1299–1352`: expanding `columnSpan`/`rowSpan` while `!Covers(...)` and checking rectangular closure).
    - `TableTopologyMap<TCell>` takes **already-declared** logical `(Row, Column, RowSpan, ColumnSpan, TCell)` cells (from HTML/DOCX/ODT/Markdown/DocumentTable) and resolves overlapping span collisions by shifting subsequent cells rightward.
  - **Minor Post-Discovery Overlap**: Once `PdfTableGrid.Merge` computes non-overlapping `(r, c, rowSpan, columnSpan)` rectangles, its `_anchors`/`_columnSpans`/`_rowSpans` arrays and `IsCovered`/`AnchorAt` queries (`PdfTableGrid.cs:115–145`) represent the same 2D occupancy map as `TableTopologyMap<TCell>` (`TableTopologyMap.cs:40–106`), though `PdfTableGrid` constructs it in-place during geometric span discovery with zero overlap shifting.

---

### 3.6 URI Policy (`PdfUriPolicy` vs `DocumentLinkTarget`)
- **Files & Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\PdfUriPolicy.cs` (`PdfUriPolicy`, `TryValidate`, lines 39–161)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents\DocumentLinkTarget.cs` (`DocumentLinkTarget.IsAllowed`, `ValidateOrNull`, lines 62–133)
- **Intentional Policy Differences (Explicitly Cross-Referenced in `PdfUriPolicy.cs:28–37` & `DocumentLinkTarget.cs:53–60`)**:
  1. **Default Scheme Allowlist**: `PdfUriPolicy.Default` admits **only `https`** (`AllowHttp = false`, `AllowMailto = false` opt-in properties); `DocumentLinkTarget.IsAllowed` unconditionally admits `http`, `https`, and `mailto`.
  2. **Same-Document `#fragment` Targets**: `DocumentLinkTarget` admits valid `#fragment` targets (no whitespace, `"`, or second `#`); `PdfUriPolicy` rejects **all** non-absolute URIs including `#fragment` (`PdfWriter` only emits `/S /URI` external actions, never named destinations, and `PdfAnnotationReader` drops `/Dest`/`GoTo` under `pdf.import.link-destination-dropped`).
  3. **Canonicalization & Hardening**: `PdfUriPolicy.TryValidate` trims outer whitespace, enforces `MaxLength = 2048` both before parsing and after `uri.AbsoluteUri` percent-encoding (`lines 82, 134`), rejects non-empty `uri.UserInfo` (`lines 121–125`), rejects empty `uri.Host` (`lines 115–119`), outputs canonical `uri.AbsoluteUri`, and returns a human-readable rejection `reason` for diagnostics. `DocumentLinkTarget` does not trim, canonicalize, cap length, or reject `UserInfo`, **but** `DocumentLinkTarget` explicitly rejects unpaired UTF-16 surrogates (`DocumentLinkTarget.cs:90–97`, guarding XML 1.0 writers), whereas `PdfUriPolicy` relies on `Uri.TryCreate` + control-char checks (`c <= 0x1F || c == 0x7F`, `lines 87–95`).
  - **Recommendation**: Keep policies distinct as designed, **except** consider adding the unpaired-surrogate check (`char.IsSurrogate` validation) to `PdfUriPolicy.TryValidate` (or sharing a low-level character-sanity helper) for defence in depth.

---

### 3.7 Bounded Stream Materialization & Diagnostic Divergence (`PdfReader.ReadAllBytes` vs `DocumentInput.Materialize`)
- **Files & Locations**:
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\PdfReader.cs` (`ReadAllBytes`, lines 1050–1079)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\PdfDocumentCodec.cs` (`Read(DocumentReadRequest)` lines 140–150 vs `ReadPdf(Stream, ...)` lines 162–181)
  - `D:\Broiler\Broiler.Documents\src\Broiler.Documents\DocumentInput.cs` (`Materialize`, `StreamDocumentInput.MaterializeCore`, lines 84–94, 287–310)
  - `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Packaging\DocumentPackage.cs` (`ReadEntryBytes`, lines 13–32)
- **Findings**:
  1. `PdfReader.ReadAllBytes` (`PdfReader.cs:1050–1079`) duplicates `DocumentInput.FromStream(source).Materialize(maxBytes)` (reading in 8 KB `new byte[8192]` chunks vs `DocumentInput`'s pooled 80 KB `ArrayPool<byte>.Shared` buffer).
  2. **Diagnostic Code Inconsistency**: When an input exceeds `MaxInputBytes`, `PdfDocumentCodec.Read(DocumentReadRequest)` (`PdfDocumentCodec.cs:143–148`) catches `DocumentException` from `DocumentInput.Materialize` and returns **`DocumentDiagnosticCodes.InputTooLarge`** (`"document.input.too-large"`), whereas `PdfDocumentCodec.Read(Stream)` / `ReadPdf(Stream)` (`PdfDocumentCodec.cs:123–124, 165–178`) catches `PdfLimitExceededException` from `PdfReader.ReadAllBytes` and returns **`PdfDiagnosticCodes.Limit`** (`"pdf.limit.exceeded"`), with a `PdfReadResult` instead of `RejectedRead`!
  3. Also, `PdfDocumentCodec.Read(DocumentReadRequest)` calls `.ToArray()` on `ReadOnlyMemory<byte>` (`line 143`), copying the entire PDF buffer even when `DocumentInput.FromBytes` already holds an immutable array (`PdfReader.Read` can accept `ReadOnlyMemory<byte>` or `byte[]`).

---

## 4. Intra-Codec Duplication & Consolidation Candidates (`Pdf`, `Pdf.Fonts`, `Pdf.Images`)

### 4.1 Dual Independent PDF File Serializers (`PdfWriter.cs` vs `PdfRasterPageWriter.cs`)
- `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Writing\PdfWriter.cs` (942 lines)
- `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf\Writing\PdfRasterPageWriter.cs` (270 lines; `PdfRasterPageWriter`, private `PdfFileWriter` lines 191–244, `CountingStream` lines 246–269)
- **Duplication & Divergences**:
  - Both independently serialize `%PDF-1.x` + binary comment `%\xE2\xE3\xCF\xD3`, indirect `N 0 obj ... endobj` wrappers, `/Catalog` + `/Pages` + `/Page` dictionaries, `/Info` metadata dictionaries, `ZLibStream` `/FlateDecode` streams, classic 20-byte-entry `xref` tables, `trailer`, and `startxref` + `%%EOF`.
  - **Semantic Differences**:
    - Version & Streaming: `PdfWriter` buffers in memory, writes `%PDF-1.7`, computes a deterministic content-hashed `/ID` (`ComputeFileId`, `PdfWriter.cs:908–924`), and formats `/Info` text strings via `EncodeTextString` (`PdfWinAnsiEncoder` literal string if ASCII/WinAnsi, else UTF-16BE `FE FF` octal-escaped literal string, `lines 792–852`). `PdfRasterPageWriter` streams sequentially to non-seekable outputs via `CountingStream` + indirect `/Length` objects, writes `%PDF-1.4`, omits `/ID`, only writes `/Title` + `/Author` + `/Creator` in `/Info` (ignoring `Subject`, `Keywords`, `Producer`, `Created`, `Modified`, `Language`!), and encodes `/Info` strings as `<FEFF...>` hex UTF-16BE (`TextString`, `PdfRasterPageWriter.cs:182–188`).
    - Sharing low-level `xref`/trailer/`/Info`/text-string primitives (respecting `PdfWriterConformanceGuardTests` method-name checks on `PdfWriter.cs`) would remove ~120 lines of duplicated PDF syntax emission and bring `PdfRasterPageWriter`'s `/Info` & `/ID` handling up to parity.

### 4.2 PDF Text-String / UTF-16 / `PdfDocEncoding` Decoding (4 Sites in `Broiler.Documents.Pdf`)
1. `Structure\PdfMetadataReader.cs` (`ReadText` + `Decode` + `PdfDocEncoding`, lines 333–365, 402–526): Checks `FE FF` (UTF-16BE), `FF FE` (UTF-16LE), and falls back to `PdfDocEncoding.ToChar`, stripping `\0`.
2. `Text\PdfContentInterpreter.cs` (`DecodeTextString`, lines 951–965, used for `/ActualText`): Checks `FE FF` (UTF-16BE) and falls back to `PdfMetadataReader.PdfDocEncoding.ToChar`, **omitting `FF FE` (UTF-16LE) and UTF-8 `EF BB BF` (PDF 2.0)**!
3. `Text\PdfLinkRegion.cs` (`PdfAnnotationReader.ReadUriValue`, lines 214–225): Decodes `/URI` byte strings via a manual `PdfMetadataReader.PdfDocEncoding.ToChar` loop (ISO 32000 specifies `/URI` is 7-bit ASCII, or UTF-8/text string in wild files).
4. `Text\PdfCMap.cs` (`Utf16BigEndian`, lines 314–325): Manually shifts `(char)((bytes[i] << 8) | bytes[i + 1])` instead of `Encoding.BigEndianUnicode.GetString(bytes)`.
- **Consolidation**: Extract a single internal `PdfTextString.Decode(ReadOnlySpan<byte>, bool allowPdf20Utf8 = true)` helper in `Broiler.Documents.Pdf` used by `PdfMetadataReader`, `PdfContentInterpreter` (`/ActualText`), and `PdfLinkRegion`.

### 4.3 Filter-Chain Name Extraction & Canonicalization (3 Copies in `Broiler.Documents.Pdf`)
1. `Filters\PdfFilterPipeline.cs` (`ReadFilterNames`, lines 290–311): Reads `Filter` ?? `F` (`PdfName` or `PdfArray`), resolves indirect items via `PdfObjectStore`, canonicalizes via `PdfFilterNames.Canonicalize`.
2. `Text\PdfContentInterpreter.cs` (`FilterNames` + `DescribeFilters`, lines 1515–1538): Identical `PdfName` / `PdfArray` walk + `PdfFilterNames.Canonicalize` + `string.Join("+", names)` (checks `"Filter"` only, not `"F"`).
3. `Structure\PdfMetadataReader.cs` (`DescribeFilters`, lines 306–326): Identical `PdfName` / `PdfArray` walk + `PdfFilterNames.Canonicalize` + `string.Join("+", names)`.
- **Consolidation**: Make `PdfFilterPipeline.ReadFilterNames(PdfDictionary, PdfObjectStore, bool allowInlineAbbreviations = false)` and `PdfFilterPipeline.DescribeFilters(...)` `internal static` and delete the copies in `PdfContentInterpreter` and `PdfMetadataReader`.

### 4.4 PDF 4-Number Rectangle Parsing (`ReadRectangle` — 2 Verbatim Copies + 1 Inline)
1. `Structure\PdfPageTree.cs` (`Inherited.ReadRectangle`, lines 263–278)
2. `Text\PdfLinkRegion.cs` (`PdfAnnotationReader.ReadRectangle`, lines 227–242)
3. `Text\PdfContentInterpreter.cs` (`ClipToFormBox`, lines 1063–1074 — inline 4-element `/BBox` `PdfArray` finite-double extraction + normalization)
- **Comparison**: `PdfPageTree.Inherited.ReadRectangle` and `PdfAnnotationReader.ReadRectangle` are **character-for-character identical** (resolving a 4-element `PdfArray`, checking `double.IsFinite`, normalizing `Math.Min`/`Math.Max`, returning `PdfRectangle?`). Move to `PdfRectangle.TryRead(PdfDictionary, string key, PdfObjectStore?, out PdfRectangle)` on `PdfPageTree.cs` (where `readonly record struct PdfRectangle` is defined at lines 12–28).

### 4.5 MSB-First Sub-Byte Bit Unpacking (1/2/4/8-Bit Samples — 3 Copies in `Broiler.Documents.Pdf`)
1. `Filters\PdfPredictor.cs` (`ReadComponent`, lines 151–160 — handles 1, 2, 4, 8, 16 bits)
2. `Text\PdfImageSamples.cs` (`Sample`, lines 263–272 — handles 1, 2, 4, 8 bits)
3. `Text\PdfContentInterpreter.cs` (`MaskSamples.At`, lines 2742–2764 — handles 1, 2, 4, 8 bits)
- **Consolidation**: Centralize `ReadPackedSample(ReadOnlySpan<byte> row, int index, int bitsPerComponent)` in `PdfImageSamples` (or `PdfPredictor`).

### 4.6 Expected Image Sample-Byte & Row-Stride Formulas (4 Sites in `Broiler.Documents.Pdf`)
1. `Filters\PdfFilterPipeline.cs` (`DeclaredSampleBytes`, lines 238–258: `((width * components * bpc) + 7L) / 8L * height`)
2. `PdfFeatureTally.cs` (`DecodedImageGroup.ExpectedSampleBytes`, lines 1428–1455: identical `((width * components * bpc) + 7L) / 8L * height` + component count switch)
3. `Text\PdfImageSamples.cs` (`PdfSampleFormat.ExpectedBytes` & `RowBytes`, lines 107–110: `((Width * Components * BitsPerComponent) + 7) / 8`)
4. `Text\PdfContentInterpreter.cs` (inline stride computations at lines 2131 and 2487)
- **Consolidation**: Share one overflow-checked `PdfImageSamples.TryComputeByteCount(int width, int height, int components, int bpc, out long bytes)` helper.

### 4.7 `%PDF-` Header Scanning & Security Key-Length Normalization
- **Header Scan (2 sites)**:
  - `PdfDocumentCodec.Probe` (`PdfDocumentCodec.cs`, lines 88–100) and `PdfObjectStore.FindHeader` (`Structure\PdfObjectStore.cs`, lines 1190–1204) both scan the first `Math.Min(length, 1024)` bytes for `"%PDF-"` (`PdfDocumentCodec.Probe` uses `Span.IndexOf("%PDF-"u8)` and validates `major.minor` digits; `PdfObjectStore.FindHeader` uses a manual `for` loop checking `data[i..i+4]`). `PdfObjectStore.FindHeader` can use `data[..limit].IndexOf("%PDF-"u8)`.
- **Security Key-Length Bit/Byte Normalization (2 verbatim sites)**:
  - `Security\PdfPublicKeySecurityHandler.cs` (`KeyBytes`, lines 293–297) and `Security\PdfSecurity.cs` (`KeyLength.Bytes`, lines 405–409) implement the exact same `int bytes = declared <= 16 ? declared : declared / 8; return bytes is >= 5 and <= 16 ? bytes : 0;`. Share via `PdfSecurity`.

### 4.8 Binary Endian Helpers, `Latin1` Decoding, and Affine/Colorimetric Matrix Math
- **Big-Endian Helpers & `Latin1`**:
  - Manual byte-shift loops appear in `Structure\PdfObjectStore.cs` (`ReadField`, lines 556–563 — variable 1..8-byte xref stream fields, intentionally variable-width), `Pdf.Fonts\CffGlyphNames.cs` (`Offset`, lines 287–294 — variable 1..4-byte CFF offsets, intentionally variable-width; 2-byte shifts at lines 102, 267, 307), and `Filters\BuiltInFilters.cs` (`Ascii85DecodeFilter.WriteBigEndian`, lines 262–273, replaceable with `BinaryPrimitives.WriteUInt32BigEndian`), whereas `Pdf.Images\IccProfile.cs`, `IccLut.cs`, `IccCurve.cs`, and `PdfPublicKeySecurityHandler.cs` already use `BinaryPrimitives`.
  - `Syntax\PdfLexer.cs` (`Latin1`, lines 462–472) loops `StringBuilder.Append((char)data[i])`, replaceable by `Encoding.Latin1.GetString(data)`.
- **Matrix Math (`PdfMatrix` vs `EmfRasterizer` vs `BMatrix3x2` vs `IccSrgb`)**:
  - `Text\PdfMatrix.cs` (lines 11–71): Immutable `double` 2×3 row-vector affine matrix `[A B C D E F]`.
  - `Shared\Resources\EmfRasterizer.cs` (`Multiply`, `ToDevice`, lines 859–889): `double[6]` row-vector affine matrix with identical multiplication formulas to `PdfMatrix.Concat` (`PdfMatrix.cs:31–44`).
  - `Broiler.Graphics.Geometry.BMatrix3x2` (used in `DisplayListBridge.cs:192`, `EmfRasterizer.cs:625`): `float`-precision 3×2 affine matrix (`PdfMatrix` deliberately uses `double` to preserve PDF user-space coordinate precision before page-boundary projection).
  - `Pdf.Images\IccSrgb.cs` (`Multiply`, `Invert`, lines 108–140): `double[9]` 3×3 linear colorimetric matrix (Bradford chromatic adaptation + XYZ→sRGB), distinct from 2D affine transforms.

### 4.9 `Pdf.Images` Stream Filter Exception Boundary Inconsistency & Dead Field
- **Files & Locations**:
  - `Pdf.Images\JpegStreamFilter.cs` (lines 100, 112–158)
  - `Pdf.Images\CcittFaxStreamFilter.cs` (lines 50–89)
  - `Pdf.Images\Jbig2StreamFilter.cs` (lines 22–56)
  - `Pdf.Images\JpxStreamFilter.cs` (lines 50–84)
- **Important Findings**:
  1. **Missing `try/catch` fault isolation in `Jbig2StreamFilter` and `JpxStreamFilter`**: Both `JpegStreamFilter.Decode` (`lines 139–149`) and `CcittFaxStreamFilter.Decode` (`lines 75–79`) wrap their `Broiler.Media.Image.Managed` decoder calls in `catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException or OperationCanceledException))` and return `PdfFilterResult.Malformed($"... ({ex.GetType().Name}).")` so a decoder bug/fault on untrusted bytes skips only that image rather than crashing `PdfReader` or leaking data in exception messages. **`Jbig2StreamFilter.Decode` (`line 47`: `Jbig2Decoder.TryDecode(...)`) and `JpxStreamFilter.Decode` (`line 76`: `JpxImageDecoder.TryDecode(...)`) omit this `try/catch` guard!** Extracting a shared `PdfImageFilterGuard.RunDecode(...)` helper inside `Broiler.Documents.Pdf.Images` both deduplicates the wrapper and closes that untrusted-input fault-isolation gap.
  2. **Unused field**: `JpegStreamFilter._codec` (`JpegStreamFilter.cs:100`: `private readonly JpegImageCodec _codec = new();`) is never read because lines 119 and 137 invoke static methods on `JpegImageCodec`.

### 4.10 Ligature Expansion (`PdfLigatures.cs`) vs NFKC (`PdfPasswordEncoding.cs`)
- `Text\PdfLigatures.cs` (`Expand`, lines 15–62): Fast zero-allocation-unless-matched lookup expanding only `U+FB00`–`U+FB06` (`ﬀ`, `ﬁ`, `ﬂ`, `ﬃ`, `ﬄ`, `ﬅ`, `ﬆ`) during glyph-run decoding (`PdfFont.cs:587`).
- `Security\PdfPasswordEncoding.cs` (`TrySaslPrep`, lines 92–128): Uses `string.Normalize(NormalizationForm.FormKC)` for RFC 4013 SASLprep.
- **Semantic Note**: Keep `PdfLigatures.Expand` targeted rather than replacing it with general `NormalizationForm.FormKC` — general NFKC would destructively rewrite superscripts (`²` → `2`), fractions (`½` → `1⁄2`), non-breaking spaces (`U+00A0` → `' '`), compatibility CJK ideographs, and mathematical symbols in extracted document text!