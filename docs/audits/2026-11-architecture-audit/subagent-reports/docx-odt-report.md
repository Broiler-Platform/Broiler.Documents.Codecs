# Phase 1 Cross-Codec Architecture Analysis: `Broiler.Documents.Docx` & `Broiler.Documents.Odt`

All **58 C# source files** across `Broiler.Documents.Docx` (36 files, 16,972 lines) and `Broiler.Documents.Odt` (22 files, 15,899 lines) — **32,871 lines total** — plus `Shared\Packaging\DocumentPackage.cs` (148 lines) and `Shared\Resources\DocumentImageFormats.cs` (66 lines) (and `Shared\Resources\EmfRasterizer.cs` around `EncodePng`) were read completely from line 1 to EOF in strictly read-only mode.

---

## 1. Explicit 58-File Inventory (Exact Line Counts & Roles)

### Context Files (`src\Shared`)
- `Shared\Packaging\DocumentPackage.cs` (**148 lines**) — Shared bounded ZIP entry byte reader (`ReadEntryBytes`), DTD-prohibited XML loader (`LoadEntryXml`, `LoadXml`), and `XmlImpliedPrefixes` retry wrapper.
- `Shared\Resources\DocumentImageFormats.cs` (**66 lines**) — Shared image MIME/extension mapping and magic-byte header sniffing (`DetectContentType` for PNG, JPEG, GIF, BMP, WebP, TIFF, ICO).

### `src\Broiler.Documents.Docx` (36 `.cs` files — 16,972 lines)
1. `DocxActiveX.cs` (**211 lines**) — Parses MS-CFB compound files and MS-OFORMS `MorphDataControl` streams to render ActiveX check boxes and option buttons.
2. `DocxAlternateContent.cs` (**47 lines**) — Selects the supported `mc:Choice` or `mc:Fallback` branch of `mc:AlternateContent` (preferring VML fallback over `wpc` canvas).
3. `DocxChartBars.cs` (**729 lines**) — Partial `DocxChartPreview` rendering clustered 2D/3D bar/column and combo line charts with heuristic title/legend/axis plot layout.
4. `DocxChartPreview.cs` (**615 lines**) — Partial `DocxChartPreview` dispatching and rendering area, pie, stacked/percent-stacked, and fallback column charts plus OOXML `AutoScale`.
5. `DocxCoreBindings.cs` (**315 lines**) — Evaluates restricted XPath `w:dataBinding` expressions on `w:sdt` content controls against OPC core, extended, and `customXml` parts.
6. `DocxDiagram.cs` (**322 lines**) — Loads cached SmartArt `dsp:spTree` drawings (or synthesized process diagrams) and converts them into WordprocessingGroup/Shape XML.
7. `DocxDocumentBuilder.cs` (**967 lines**) — Assembles `RichTextDocument` flows for DOCX, handling inline/block/section breaks, field-code paragraph joins, `REF` carrying, contextual spacing, compat cell-end trimming, nested table sinks, and once-per-document diagnostics.
8. `DocxDocumentCodec.cs` (**177 lines**) — Public `DocumentCodec` entry point for DOCX (`Probe` via ZIP local-header scan for `word/document.xml`, bounded `ReadAllBytes`, `Read`, `Write`, `WriteToArray`).
9. `DocxDocumentVariables.cs` (**134 lines**) — Loads `w:settings/w:docVars` (decoding `_xHHHH_` escapes) and evaluates simple/complex `DOCVARIABLE` fields.
10. `DocxDrawingColor.cs` (**419 lines**) — Resolves DrawingML color models (`srgbClr`, `sysClr`, `schemeClr`, `prstClr`, `scrgbClr`, `hslClr`), gamma-2.3/HSL/alpha transforms, and Word byte luminance (`ApplyWordLuminance`).
11. `DocxDropCapTracker.cs` (**13 lines**) — Holds a pending `w:framePr` drop-cap paragraph element to prepend to the following body host paragraph.
12. `DocxFields.cs` (**473 lines**) — Tracks nested complex fields (`w:fldChar`/`w:instrText`) and evaluates `PAGE`/`NUMPAGES`/`SECTIONPAGES`, `STYLEREF`, `TOC`, `REF`, `FORMDROPDOWN`, `SET`/`ASK`, `IF`, `EQ` ruby, `SYMBOL`, and `MACROBUTTON`.
13. `DocxFrameAccumulator.cs` (**384 lines**) — Reads `w:framePr` frame/drop-cap geometry and merges consecutive identically-framed paragraphs/tables into floating `DocumentShape`s.
14. `DocxImages.cs` (**723 lines**) — `DocxImageLoader` and `IDocxImageDiagnostics`; loads DrawingML/VML pictures, chart previews, ActiveX controls, crops/masks/shadows/rotations, EMF/WMF rasterization, and resource gate admission.
15. `DocxMetadata.cs` (**155 lines**) — Reads and builds OPC `docProps/core.xml` and `docProps/app.xml` to/from `DocumentMetadata`.
16. `DocxNamespaces.cs` (**77 lines**) — Defines OOXML, OPC, DrawingML, WordprocessingShape/Group, and VML `XNamespace`, relationship URI, and content-type constants.
17. `DocxNotes.cs` (**245 lines**) — Loads `footnotes.xml`/`endnotes.xml` with per-part `.rels`, recovers broken note IDs in citation order, and reads `NoteNumbering`.
18. `DocxNumbering.cs` (**361 lines**) — Loads `numbering.xml` (`w:abstractNum`, `w:num`, `w:lvlOverride`, style links) and maps `w:numFmt` and Symbol/Wingdings PUA bullets to `ListDefinition`/`ListReference`.
19. `DocxPackage.cs` (**161 lines**) — OPC package helpers: case-insensitive `FindEntry`, `LoadEntryXml` (with `DocxStrict.Normalize`), `.rels` parsing (`DocxRelationships`), and relative OPC path resolution.
20. `DocxPresetGeometry.cs` (**146 lines**) — Computes normalized polygon outlines for selected DrawingML `a:prstGeom` shapes (`triangle`, `rtTriangle`, `diamond`, `star5`, arrows) with `a:avLst` guides and flips.
21. `DocxProcessDiagram.cs` (**134 lines**) — Synthesizes `dsp:spTree` shapes for uncached Basic Timeline (`hProcess11`) SmartArt diagrams from `dgm:dataModel`.
22. `DocxReadContext.cs` (**82 lines**) — Defines `RunningBand` and immutable `DocxReadContext` state passed down DOCX block, paragraph, and run walkers.
23. `DocxReader.cs` (**4,412 lines**) — Main DOCX reader orchestrating OPC parts, settings, sections, running headers/footers, page borders, notes, blocks, paragraphs, runs, hyperlinks, pictures, DrawingML shapes/groups, and VML shapes/WordArt.
24. `DocxRevisions.cs` (**101 lines**) — Parses WordprocessingML tracked changes (`w:ins`, `w:del`, `w:moveTo`, `w:moveFrom`, `w:rPrChange`, `w:pPrChange`) and `w:revisionView` visibility.
25. `DocxSections.cs` (**583 lines**) — Pre-scans and advances through body `w:sectPr` elements, reading page geometry, gutters, text grids, line numbering, and columns into `DocumentSection`s.
26. `DocxShapeStyle.cs` (**58 lines**) — Resolves `wps:style` format-matrix references (`a:fillRef`, `a:lnRef`) and `phClr` placeholders against `DocxTheme`.
27. `DocxStrict.cs` (**142 lines**) — Normalizes ISO/IEC 29500 Strict XML namespaces and relationship URIs to Transitional OOXML in place.
28. `DocxStyles.cs` (**762 lines**) — Loads `word/styles.xml` (`DocxStyles`) and `word/theme/theme1.xml` (`DocxTheme`), resolving `w:docDefaults`, `w:basedOn` chains, conditional table styles, and contextual spacing.
29. `DocxTableConditions.cs` (**183 lines**) — Defines `TableConditions` flags and `DocxTableLook` (`w:tblLook` hex bitmask/attributes and LibreOffice conditional-format precedence).
30. `DocxTableReader.cs` (**1,003 lines**) — Reads `w:tbl` grids, column/row spans (`w:gridSpan`, `w:vMerge`), conditional table formatting, cell borders/shading/padding, and floating `w:tblpPr` tables.
31. `DocxValueReader.cs` (**134 lines**) — Parses `w:val`, `xml:space`-aware `RunText`, 6-digit hex colors, twips (with 16-bit clamp), half-points, and ISO 29500 universal unit measures.
32. `DocxVml.cs` (**357 lines**) — Reads VML `w:background` and shape `v:fill` paints (solid, linear/axial gradient, radial/pattern/image fallbacks), VML colors, CSS `style` maps, stroke weights, lengths, and opacities.
33. `DocxVmlPath.cs` (**453 lines**) — Evaluates VML `v:formulas` opcodes, parses VML `path` commands/curves/arcs, rasterizes shapes to `BBitmap`, and encodes PNGs (`EncodePng`).
34. `DocxVmlShapeWalker.cs` (**303 lines**) — Resolves `v:shapetype` prototypes and flattens nested `v:group` coordinate spaces/flips/rotations into point-space VML shapes.
35. `DocxWordColor.cs` (**46 lines**) — Resolves WordprocessingML theme attributes (`w:themeColor`/`w:themeFill` + byte `Tint`/`Shade`), RGB fallback, and `w:shd` shading.
36. `DocxWriter.cs` (**2,982 lines**) — Serializes `RichTextDocument` to a deterministic DOCX OPC ZIP archive (`[Content_Types].xml`, `.rels`, `document.xml`, `styles.xml`, `numbering.xml`, `settings.xml`, headers/footers, notes, media, metadata).

### `src\Broiler.Documents.Odt` (22 `.cs` files — 15,899 lines)
37. `OdtChartPreview.cs` (**517 lines**) — Renders embedded ODF 2D clustered column charts (`office:chart`/`chart:bar`) from `local-table` cell ranges using `EmfRasterizer.EncodePng`.
38. `OdtCustomShapePath.cs` (**353 lines**) — Evaluates `draw:enhanced-geometry` modifiers (`$n`) and infix recursive-descent `draw:equation` formulas (`?fN`) into normalized polygon outlines (`M`, `L`, `Z`, `N`).
39. `OdtDataStyles.cs` (**621 lines**) — Formats numbers, currencies, percentages, booleans, and dates through ODF `number:*-style` definitions and `style:map` conditions using embedded LibreOffice locale tables.
40. `OdtDocumentBuilder.cs` (**524 lines**) — Assembles `RichTextDocument` flows for ODT with ODF whitespace collapsing, open-paragraph suspend/resume for deletions, contextual spacing, soft page markers, nested sections, table sinks, and once-per-code diagnostics.
41. `OdtDocumentCodec.cs` (**313 lines**) — Public `DocumentCodec` entry point for `.odt` and `.fodt` (`Probe` via ZIP `mimetype`/`content.xml`/`manifest.xml` or flat XML root, bounded `ReadAllBytes`, `Read`, `Write`, `WriteToArray`).
42. `OdtFlatDocument.cs` (**172 lines**) — Probes and recognizes flat OpenDocument XML (`.fodt`, `office:document` root and `office:mimetype`) without full XML parsing.
43. `OdtGradientAngle.cs` (**61 lines**) — Converts between ODF gradient angles (from down) and model/OOXML gradient angles (from +x) via `(90 - degrees) % 360`.
44. `OdtImageFormats.cs` (**96 lines**) — Normalizes ODT manifest image MIME types and sniffs DPI-stated point sizes (`StatedSize`) from JPEG JFIF `APP0` and PNG `IHDR`/`pHYs` headers.
45. `OdtImages.cs` (**700 lines**) — `OdtImageLoader` and `IOdtImageDiagnostics`; ranks multiple `draw:image` representations, decodes `office:binary-data` or package/sibling files, rasterizes SVM/WMF/EMF/SVG and `OdtChartPreview`, synthesizes audio/OLE icons, and gates resources.
46. `OdtMetadata.cs` (**320 lines**) — Reads/builds `meta.xml` (`DocumentMetadata`), reports unsupported/narrowed metadata fields, and parses `meta:generator` versions for legacy Writer layout quirks.
47. `OdtNamespaces.cs` (**122 lines**) — Defines ODF, `loext`, XSL-FO, SVG, XLink, Dublin Core, Form, Field, and Config `XNamespace`s, `ImpliedPrefixes`, media types, and part constants.
48. `OdtPackage.cs` (**129 lines**) — ODF ZIP package helpers (`FindEntry`, `LoadEntryXml` with `ImpliedPrefixes`, `ReadEntryBytes`, `NormalizePath`, and `META-INF/manifest.xml` reader with encryption detection).
49. `OdtReadContext.cs` (**193 lines**) — Holds per-flow ODT read state, active tracked-change stack, list continuation registries, and `fo:break-after` break carryover.
50. `OdtReader.cs` (**5,043 lines**) — Main ODT/FODT reader handling package/flat loading, master-page sequences, page layouts/grids/line-register, running bands, blocks, lists, sections, indexes, paragraphs, spans, fields, notes, deletions, form controls, shapes/groups, and frames/pictures.
51. `OdtReadOptions.cs` (**24 lines**) — Subclasses `DocumentReadOptions` with `ResolveLinkedImage` callback for opt-in `../filename` sibling image resolution.
52. `OdtRevisions.cs` (**146 lines**) — Parses `text:tracked-changes` (`OdtChangedRegion`) and `settings.xml` `config:config-item` boolean flags (`Shown`, `ConfigFlag`, `ConfigFlagIsOff`).
53. `OdtStyles.cs` (**1,456 lines**) — Collects and resolves ODF named, automatic, default, list/outline, data, gradient/hatch/fill-image, and built-in Writer pool styles across `styles.xml` and `content.xml`.
54. `OdtTableReader.cs` (**595 lines**) — Reads `table:table` columns (fixed and `*` proportional), rows, spans/`covered-table-cell`s, `OdtDataStyles` cell value display, padding/shading, and CSS-shorthand `fo:border*` edges.
55. `OdtUnits.cs` (**191 lines**) — Parses and formats ODF XSL-FO/CSS lengths, percentages, `#rrggbb` colors, and ODF 1.2/1.3 angles.
56. `OdtWriter.cs` (**3,093 lines**) — Serializes `RichTextDocument` to a deterministic ODT ZIP package (stored `mimetype`, `content.xml`, `styles.xml`, `meta.xml`, `settings.xml`, `Pictures/*`, `META-INF/manifest.xml`).
57. `Resources\SvgRasterizer.cs` (**1,000 lines**) — Pure-managed SVG-to-PNG rasterizer (`namespace Broiler.Documents.Resources`) supporting basic shapes/paths, transforms, `viewBox`, CSS/presentation paint, and polygon-expanded strokes.
58. `Resources\SvmRasterizer.cs` (**768 lines**) — StarView Metafile (`VCLMTF`) to PNG rasterizer (`namespace Broiler.Documents.Resources`) supporting map modes, polygons/Beziers, rotated/DX/stretched text, and plain/`ZCOMPRESS` DIB blits.

---

## 2. Cross-Codec & Intra-Codec Duplication / Consolidation Candidates

### 2.1 Codec Entry-Point Boilerplate & ZIP Prefix Probing

#### Candidate 2.1a — Bounded Stream Reader (`ReadAllBytes` + `*ReadInput`) & `Read`/`Write` Boilerplate
- **Locations**:
  - `Broiler.Documents.Docx\DocxDocumentCodec.cs`: `Read` (`L68-L80`), `Write` (`L82-L84`), `WriteToArray` (`L86`), `ReadAllBytes` (`L88-L111`), `DocxReadInput` (`L174`); `DocxWriter.cs`: `Write` (`L21-L27, L104`), `WriteToArray` (`L107-L112`); `DocxReader.cs`: `StatusFrom` (`L150`).
  - `Broiler.Documents.Odt\OdtDocumentCodec.cs`: `Read` (`L162-L180`), `Write` (`L182-L188`), `WriteToArray` (`L190`), `ReadAllBytes` (`L191-L214`), `OdtReadInput` (`L306`); `OdtWriter.cs`: `Write` (`L30-L39, L101`), `WriteToArray` (`L104-L109`); `OdtReader.cs`: `StatusFrom` (`L260`).
- **What is Identical**:
  - `ReadAllBytes(Stream source, long maxBytes)` (`DocxDocumentCodec.cs:L88-L111` vs `OdtDocumentCodec.cs:L191-L214`) and `readonly record struct *ReadInput(byte[] Bytes, bool Truncated)` (`DocxDocumentCodec.cs:L174` vs `OdtDocumentCodec.cs:L306`) are **100% line-for-line identical**: 8,192-byte chunked loop reading up to `maxBytes`, copying `allowed` bytes before returning `Truncated: true`. This is almost certainly duplicated across XLSX/ODS/HTML/RTF/PDF codecs as well.
  - `Read(Stream, DocumentReadOptions?)` (`DocxDocumentCodec.cs:L68-L80` vs `OdtDocumentCodec.cs:L162-L180`) follows the exact same pattern: `ArgumentNullException.ThrowIfNull(source)`, `options ?? DocumentReadOptions.Default`, `ReadAllBytes(source, effective.Limits.MaxDocumentBytes)`, returning `new DocumentReadResult(RichTextDocument.Empty, [DocumentDiagnostic.Error("<prefix>.limit.bytes", ...)], DocumentResultStatus.Rejected)` on overflow.
  - `WriteToArray` (`DocxWriter.cs:L107-L112` vs `OdtWriter.cs:L104-L109`) is identical (`using var stream = new MemoryStream(); Write(document, stream, options); return stream.ToArray();`).
  - Neither codec overrides `Read(DocumentReadRequest)` or `Write(DocumentWriteRequest)` (relying on `DocumentCodec` base class), and neither checks `destination.CanWrite` beyond `ArgumentNullException.ThrowIfNull(destination)` (`DocxWriter.cs:L25-L27`, `OdtWriter.cs:L38-L39`). Both derive result status via `DocumentReadResult.StatusFrom(diagnostics)` / `DocumentWriteResult.StatusFrom(diagnostics)`.
- **Format-Specific Differences**:
  - Diagnostic codes/messages (`"docx.limit.bytes"` vs `"odt.limit.bytes"`).
  - `OdtDocumentCodec` additionally accepts `OdtReadOptions` (`OdtReadOptions.cs:L1-L24`, downcast via `options as OdtReadOptions` in `OdtReader.cs:L64, L144`) for `ResolveLinkedImage`.

#### Candidate 2.1b — Allocation-Free ZIP Local-Header Prefix Walker (`InspectZipPrefix`)
- **Locations**:
  - `Broiler.Documents.Docx\DocxDocumentCodec.cs`: `ZipLocalHeader` (`L14`), `Probe` (`L35-L66`), `InspectZipPrefix` (`L113-L144`), `StartsWith` (`L146-L147`), `ReadUInt16` (`L149-L150`), `ReadUInt32` (`L152-L156`), `DecodeAsciiName` (`L158-L167`), `GetExtension` (`L169-L172`).
  - `Broiler.Documents.Odt\OdtDocumentCodec.cs`: `ZipLocalHeader` (`L17`), `Probe` (`L35-L118`), `InspectZipPrefix` (`L221-L276`), `StartsWith` (`L278-L279`), `ReadUInt16` (`L281-L282`), `ReadUInt32` (`L284-L288`), `DecodeAsciiName` (`L290-L299`), `GetExtension` (`L301-L304`), `OdtPrefixInspection` (`L308-L312`).
- **What is Identical**:
  - `ZipLocalHeader` (`[0x50, 0x4B, 0x03, 0x04]`), `StartsWith`, `ReadUInt16`, `ReadUInt32`, `DecodeAsciiName`, `GetExtension`, and the local-header cursor math (`offset + 30 <= prefix.Length`, `flags` at `+6`, `compressedSize` at `+18`, `fileNameLength` at `+26`, `extraLength` at `+28`, bit-3 `0x0008` data-descriptor break, overflow guard `next <= offset || next > int.MaxValue`) are **identical** and directly shareable across **DOCX, ODT, XLSX, and ODS** via a shared `ZipPrefixScanner` in `Shared\Packaging`.
- **Format-Specific Differences**:
  - **DOCX** (`DocxDocumentCodec.cs:L43-L65, L130-L131`) checks only whether any local header's name equals `"word/document.xml"` (`OrdinalIgnoreCase`, `Confidence.High`) or falls back to ZIP signature + `.docx` extension (`Confidence.Medium`) or ZIP signature alone (`Confidence.Low`), and immediately rejects non-ZIP prefixes (`L40-L41`).
  - **ODT** (`OdtDocumentCodec.cs:L42-L118, L239-L263`) inspects the **first** local entry (`entryIndex == 0`): if `name == "mimetype"` (`Ordinal`), `method == 0` (stored), and `compressedSize is > 0 and <= 128`, it reads the uncompressed payload to return `Confidence.Certain` for `application/vnd.oasis.opendocument.text`, `Confidence.High` for `...-template`, or **hard `NoMatch`** (`RejectedByMimetype`, `L74-L80`) if it names another ODF format (e.g., `.ods`/`.odp`, even if misnamed `.odt`!). Without `mimetype`, ODT requires `HasContentPart && HasManifest` (`content.xml` + `META-INF/manifest.xml`) for `High`. Finally, when the prefix is **not** a ZIP, ODT falls through to `OdtFlatDocument.InspectPrefix` (`OdtDocumentCodec.cs:L43-L59, L120-L160`; `OdtFlatDocument.cs:L25-L171`) to probe `.fodt` XML.

---

### 2.2 ZIP Packaging, OPC `.rels` / `[Content_Types].xml`, ODF `mimetype` / `manifest.xml`, and XML Sanitization

#### Candidate 2.2a — Intra-DOCX Missed Reuse of `DocumentPackage.ReadEntryBytes`
- **Locations**:
  - `Shared\Packaging\DocumentPackage.cs`: `ReadEntryBytes` (`L13-L32`).
  - `Broiler.Documents.Docx\DocxImages.cs`: `DocxImageLoader.ReadEntryBytes` (`L587-L606`), called at `L554`.
  - `Broiler.Documents.Odt\OdtPackage.cs`: `ReadEntryBytes` (`L50-L51`, already delegates to `DocumentPackage.ReadEntryBytes`).
- **What is Identical vs. Different**:
  - `DocxImageLoader.ReadEntryBytes` (`DocxImages.cs:L587-L606`) manually re-implements bounded `ZipArchiveEntry` reading instead of calling `DocumentPackage.ReadEntryBytes` (`DocumentPackage.cs:L13-L32`).
  - Even better, `DocumentPackage.ReadEntryBytes` bounds each `stream.Read` call to `Math.Min(buffer.Length, remaining + 1)` so a lying ZIP header cannot allocate or buffer more than 1 byte past `maxBytes`, whereas `DocxImageLoader.ReadEntryBytes` reads a full 8,192-byte chunk before checking `total > maxBytes` (and `DocxImages.cs:L545` also pre-checks `entry.Length > limits.MaxBinBytes`, which trusts the uncompressed header length to reject early). `DocxImages` can directly call `DocumentPackage.ReadEntryBytes`.

#### Candidate 2.2b — `FindEntry`, Path Normalization, OPC Plumbing (DOCX + XLSX) & ODF Plumbing (ODT + ODS)
- **Locations**:
  - `Broiler.Documents.Docx\DocxPackage.cs`: `FindEntry` (`L17-L21`), `LoadEntryXml` (`L28-L41`), `LoadRelationships` (`L45-L60`), `ResolvePartPath` (`L65-L78`), `RelationshipsPartPath` (`L80-L89`), `BasePartDirectory` (`L91-L100`), `NormalizePackagePath` (`L102-L123`), `DocxRelationship` & `DocxRelationships` (`L126-L161`).
  - `Broiler.Documents.Docx\DocxStrict.cs`: `Normalize` (`L83-L130`), `RelationshipType` (`L132-L141`).
  - `Broiler.Documents.Docx\DocxWriter.cs`: `BuildContentTypes` (`L2205-L2273`), `BuildPackageRelationships` (`L2275-L2295`), `BuildDocumentRelationships` (`L2297-L2390`), `BuildPartRelationships` (`L2392-L2411`).
  - `Broiler.Documents.Odt\OdtPackage.cs`: `FindEntry` (`L24-L32`), `LoadEntryXml` (`L41-L49`), `NormalizePath` (`L58-L77`), `ReadManifest` & `OdtManifest` (`L79-L129`).
  - `Broiler.Documents.Odt\OdtWriter.cs`: `AddStoredEntry(archive, "mimetype", ...)` (`L64-L67, L2358-L2366`), `BuildManifest` (`L2308-L2336`).
- **What is Identical / Shareable**:
  - `FindEntry` (`DocxPackage.cs:L17-L21` vs `OdtPackage.cs:L24-L32`) does the same `\` -> `/`, leading `/` trim, `.`/`..` collapse, and `OrdinalIgnoreCase` scan over `archive.Entries`.
  - **OPC Family Sharing (DOCX <-> XLSX)**: `DocxRelationships`, `.rels` loading, `RelationshipsPartPath`, `BasePartDirectory`, `NormalizePackagePath`, `[Content_Types].xml` builder, and `DocxStrict` namespace/relationship normalization (`DocxStrict.cs:L13-L141`, which already includes Spreadsheet/DrawingML/Chart/VML namespaces!) are general ECMA-376 OPC infrastructure directly reusable with `Broiler.Documents.Xlsx`.
  - **ODF Family Sharing (ODT <-> ODS)**: `OdtPackage` (`ReadManifest` with `manifest:encryption-data` detection at `L104-L105`), `OdtFlatDocument` (`OdtFlatDocument.cs:L1-L172`, parameterized by expected ODF media type), `OdtNamespaces` (`OdtNamespaces.cs:L1-L122`), and `OdtWriter`'s stored `mimetype` + `META-INF/manifest.xml` writer are general ODF 1.2/1.3 package infrastructure directly reusable with `Broiler.Documents.Ods`.
- **Format-Specific Semantic Differences (OPC vs. ODF)**:
  - **Relative Path Resolution**: OPC `DocxPackage.NormalizePackagePath(baseDirectory, target)` (`L102-L123`) resolves relative `.rels` targets against the **source part's directory** (e.g., `word/` -> `../customXml/item1.xml` resolves to `customXml/item1.xml`), unless `target.StartsWith('/')`, which is package-root-relative in OPC. ODF `OdtPackage.NormalizePath(path)` (`L58-L77`) has no `baseDirectory` because root parts (`content.xml`, `styles.xml`) sit at the package root, and in `OdtImages.ReadPackageImage` (`OdtImages.cs:L375-L391`), `../filename` targets that escape the package root are intercepted **before** `NormalizePath` to invoke `OdtReadOptions.ResolveLinkedImage`!
  - **XML Whitespace & Strict Normalization**: `DocxPackage.LoadEntryXml` (`L28-L41`) uses `LoadOptions.None` and mutates namespaces via `DocxStrict.Normalize(xml)`. `OdtPackage.LoadEntryXml` (`L41-L49`) passes `OdtNamespaces.ImpliedPrefixes` (for flat ODT fragments lacking inner `xmlns` attributes) and loads `content.xml` with `LoadOptions.PreserveWhitespace` (`OdtReader.cs:L80`) and `styles.xml` with `PreserveWhitespace` + `DropLayoutWhitespace` (`OdtStyles.cs:L466-L492`) so `<text:s/>` and element-adjacent spaces inside `<text:p>`/`<text:h>` inside headers/footers survive.

#### Candidate 2.2c — Deterministic ZIP Archive Entry Writers
- **Locations**:
  - `Broiler.Documents.Docx\DocxWriter.cs`: `ZipTimestamp` (`L19`), `AddXmlEntry` (`L2630-L2643`), `AddBinaryEntry` (`L2645-L2650`).
  - `Broiler.Documents.Odt\OdtWriter.cs`: `ZipTimestamp` (`L24-L25`), `AddXmlEntry` (`L2338-L2349`), `AddDeflatedEntry` (`L2351-L2356`), `AddStoredEntry` (`L2358-L2366`).
- **What is Identical vs. Different**:
  - **100% identical** `ZipTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero)`, `CompressionLevel.Fastest`, `new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)`, `Indent = false`, `NewLineHandling = NewLineHandling.None`.
  - Moving `AddXmlEntry`, `AddDeflatedEntry` (`AddBinaryEntry`), and `AddStoredEntry` into `Shared\Packaging\DocumentPackage.cs` deduplicates DOCX, ODT, XLSX, and ODS writers with zero semantic risk (note: `DocxWriter` creates `XDocument`s with `new XDeclaration("1.0", "utf-8", "yes")` while `OdtWriter` uses `new XDeclaration("1.0", "UTF-8", null)`, which `document.Save(writer)` inside `AddXmlEntry` preserves automatically).

#### Candidate 2.2d — XML 1.0 Control-Character Sanitizer (`XmlText`)
- **Locations**:
  - `Broiler.Documents.Docx\DocxWriter.cs`: `XmlText` (`L1801-L1843`).
  - `Broiler.Documents.Odt\OdtWriter.cs`: `XmlText` (`L1160-L1202`), plus a **third inline copy** inside `OdtWriter.AddInlineContent` (`L1329-L1348`).
- **What is Identical vs. Different**:
  - `DocxWriter.XmlText` (`L1801-L1843`) and `OdtWriter.XmlText` (`L1160-L1202`) are **character-for-character identical** (fast-path scan for `!XmlConvert.IsXmlChar`, followed by surrogate-pair-preserving `StringBuilder` copy), differing only in the once-per-write diagnostic code (`"docx.text.control"` vs `"odt.text.control"`). Extracting `XmlCharacterFilter.Clean(string value, out bool droppedControlChars)` into `Shared` eliminates all copies across DOCX, ODT, XLSX, ODS, and HTML/XML writers.

---

### 2.3 Image Handling, Header Sniffing, Vector Rasterizers, PNG Encoding & Resource Gating

#### Candidate 2.3a — Image MIME Normalization & Intrinsic Pixel/DPI Sniffing
- **Locations**:
  - `Shared\Resources\DocumentImageFormats.cs`: `ContentTypeForExtension` (`L10-L22`), `ExtensionForContentType` (`L24-L36`), `DetectContentType` (`L38-L65`).
  - `Broiler.Documents.Odt\OdtImageFormats.cs`: `ContentTypeForMediaType` (`L13-L24`), `StatedSize` (`L33-L95`).
  - `Broiler.Documents.Docx\DocxImages.cs`: `ResolveContentType` (`L614-L622`).
- **What is Identical vs. Different**:
  - Both codecs already share `DocumentImageFormats.DetectContentType` and `ContentTypeForExtension`. `OdtImageFormats.ContentTypeForMediaType` (`L13-L24`) normalizes legacy manifest MIME aliases (`image/jpg`, `image/pjpeg`, `image/x-png`, `image/x-ms-bmp`, `image/x-icon`, `image/vnd.microsoft.icon`, `image/svg+xml`); folding `"image/pjpeg"` into `DocumentImageFormats` lets all codecs share a single canonicalizer.
  - **DPI-Stated Physical Size vs. 96-DPI Pixel Size**: `OdtImageFormats.StatedSize` (`OdtImageFormats.cs:L33-L95`) parses JPEG (`0xFFD8`, JFIF `APP0` density units `1`=dpi / `2`=dpcm, `SOF0..SOF15` excluding `0xC4`/`0xC8`/`0xCC`) and PNG (`IHDR` pixel dimensions + `pHYs` unit `1` pixels-per-meter `* 0.0254`) to compute `pixels * 72.0 / dpi`. Crucially, **`StatedSize` returns `null` when the file header states no physical DPI**, because ODT uses it specifically for unstated bitmap-fill tile sizes (`OdtReader.cs:L2378-L2381`) where LibreOffice only honors embedded DPI. By contrast, fallback display sizing in `DocxReader.cs:L1978`, `DocxWriter.cs:L1637`, and `OdtWriter.cs:L1507` uses `InlineImage.TryGetDisplaySize` (in `Broiler.Documents.Core`), which converts raw pixel dimensions at 96 DPI. If other codecs (HTML/RTF/PDF/XLSX/ODS) sniff PNG/JPEG/GIF/BMP/TIFF/WebP pixel dimensions or DPI, keep **raw `(int WidthPx, int HeightPx)` sniffing** separate from **optional `(double DpiX, double DpiY)?` sniffing** so callers don't conflate unstated DPI with 96 DPI.

#### Candidate 2.3b — Misplaced Shared Vector Rasterizers (`SvgRasterizer.cs` & `SvmRasterizer.cs`)
- **Locations**:
  - `Broiler.Documents.Odt\Resources\SvgRasterizer.cs` (`L1-L1000`, `namespace Broiler.Documents.Resources`).
  - `Broiler.Documents.Odt\Resources\SvmRasterizer.cs` (`L1-L768`, `namespace Broiler.Documents.Resources`).
  - `Shared\Resources\EmfRasterizer.cs` & `Shared\Resources\WmfRasterizer.cs` (`namespace Broiler.Documents.Resources`).
  - Callers: `OdtImages.cs:L492-L498, L544-L579` (rasterizes SVM, WMF, EMF, and SVG) vs `DocxImages.cs:L557-L568` (rasterizes only EMF and WMF!).
- **Consolidation Opportunity & Feature Gap**:
  - Both `SvgRasterizer.cs` and `SvmRasterizer.cs` are **already in `namespace Broiler.Documents.Resources`**, have zero dependency on any `Broiler.Documents.Odt` type, and `SvmRasterizer` directly calls internal helpers of `Shared\Resources\EmfRasterizer` (`EmfRasterizer.TextDraw`, `Blit`, `DecodeDib`, `Composite`, `DrawText`, `CompositeLayer`, `EncodePng` at `SvmRasterizer.cs:L39, L48, L181, L221, L352, L424, L457, L532, L535`).
  - Moving `SvgRasterizer.cs` and `SvmRasterizer.cs` from `Broiler.Documents.Odt\Resources\` to `Shared\Resources\` allows **DOCX** (`DocxImages.ReadPart`, `DocxImages.cs:L557-L568` — modern Word 2016+/365 embeds `word/media/*.svg` and `asvg:svgBlip`), **XLSX**, **ODS** (which embeds both SVG and StarView `VCLMTF` SVM metafiles!), and **HTML** to share them immediately.

#### Candidate 2.3c — Duplicate Managed PNG Encoder & CRC32 (`EncodePng`)
- **Locations**:
  - `Broiler.Documents.Docx\DocxVmlPath.cs`: `EncodePng(BBitmap bitmap)` (`L251-L290`) and `UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)` (`L292-L301`), called by `DocxVmlPath.cs:L218`, `DocxChartBars.cs:L290`, and `DocxChartPreview.cs:L120, L265, L357, L476`.
  - `Shared\Resources\EmfRasterizer.cs`: `Crc(uint crc, ReadOnlySpan<byte> bytes)` (`L905-L914`) and `EncodePng(BBitmap bitmap)` (`L916-L954`), called by `OdtChartPreview.cs:L259`, `SvgRasterizer.cs:L154, L201`, and `SvmRasterizer.cs:L535`.
- **What is Identical**:
  - **100% identical algorithm and output**: 8-byte PNG signature, 13-byte `IHDR` (8-bit RGBA color type 6), `ZLibStream(..., CompressionLevel.Fastest)` writing filter byte `0` + RGBA scanlines, `IDAT`, `IEND`, and bitwise IEEE 802.3 CRC32 (`0xedb88320u`).
  - Delete `DocxVmlPath.EncodePng` / `UpdateCrc` (`DocxVmlPath.cs:L251-L301`) and route all DOCX callers to `EmfRasterizer.EncodePng` (or extract `Shared\Resources\PngEncoder.Encode(BBitmap)`).

#### Candidate 2.3d — `DocumentConversionContextBuilder` & `DocumentResourceGate` Patterns
- **Locations**:
  - Context initialization: `DocxReader.cs:L60`, `DocxWriter.cs:L35`, `OdtReader.cs:L65, L145`, `OdtWriter.cs:L43`.
  - Reader admission: `DocxImages.cs`: `Admit` (`L46-L59`), `AdmitGeneratedImage` (`L61-L68`), `_chartBytes` check (`L32, L170-L173`) vs `OdtImages.cs`: `Admit` (`L241-L261`), `ReadChart` (`L206-L218`), `RasterizeMetafile` (`L555-L566`).
  - Writer byte-transfer & image part deduplication: `DocxWriter.cs`: `AddPicture` (`L1610-L1645`), `BuildShapeRun` (`L1866-L1881`), `BuildShapeFill` (`L2049-L2082`), `GetImagePart` (`L2938-L2957`) vs `OdtWriter.cs`: `BuildShapeFrame` (`L212-L228`), `AddPicture` (`L1478-L1515`), `WriteFill` (`L2136-L2143`), `GetPicturePart` (`L3062-L3078`).
- **What is Identical**:
  - Reader gate check (`DocumentResourceGate.TryAdmit` with `DocumentResourceProvenance.ReadFromSource` and `DocumentResourceOperations.ExtractToModel`, emitting `"<codec>.image.denied"`).
  - Writer gate check (`DocumentResourceGate.TryTakeEncodedBytes` with `DocumentResourceOperations.ByteTransfer`), `DefaultImagePoints = 72.0` fallback when `!image.TryGetDisplaySize(...)`, and `Dictionary<InlineImage, ...>(ReferenceEqualityComparer.Instance)` deduplication naming files `"image" + index + "." + DocumentImageFormats.ExtensionForContentType(contentType)`.
- **Important Semantic Discrepancy Uncovered**:
  - `DocxImageLoader` tracks cumulative generated PNG bytes across the whole document (`_generatedImageBytes + bytes.Length > _context.Limits.MaxDocumentBytes` in `DocxImages.cs:L63-L66`, and `_chartBytes + png.Length > _context.Limits.MaxDocumentBytes` in `L170-L173`) so small vector/VML/chart XML inputs cannot amplify into unbounded raster memory.
  - **`OdtImageLoader` (`OdtImages.cs:L206-L218, L555-L566`) does NOT track cumulative generated PNG bytes** — it only runs per-resource `Admit(...)`! Consolidating a shared `GeneratedImageBudget` helper will close this resource-amplification gap in ODT (and other codecs).

---

### 2.4 Chart Previews (`DocxChartPreview` / `DocxChartBars` vs `OdtChartPreview`)

- **Locations**:
  - `Broiler.Documents.Docx\DocxChartBars.cs`: `RenderBars` (`L47-L291`), `LayoutBars` (`L463-L553`), `TextWidth` (`L667-L674`).
  - `Broiler.Documents.Docx\DocxChartPreview.cs`: `Render` (`L31-L121`), `RenderArea` (`L123-L266`), `RenderPie` (`L268-L358`), `RenderStackedBars` (`L360-L477`), `ReadValues` (`L483-L499`), `SeriesColor` (`L506-L534`), `AutoScale` (`L578-L608`).
  - `Broiler.Documents.Odt\OdtChartPreview.cs`: `Render` (`L45-L260`), `Scale` (`L267-L308`), `TextWidth` (`L383-L399`), `ReadSeries` & range parser (`L402-L483`).
- **Intra-DOCX Duplication**:
  - `DocxChartPreview.Render` (`DocxChartPreview.cs:L32-L39`) delegates clustered bar/column charts to `RenderBars` (`DocxChartBars.cs:L47-L291`), **then retains an older 80-line clustered-column renderer (`DocxChartPreview.cs:L42-L120`)** as a fallback! Both require `<= 16` series, `<= 256` categories, non-log axes, and finite values `<= 1e100`; `L42-L120` only triggers in edge cases rejected by `RenderBars` (such as `maxMin` reversed orientation, which `L42-L120` draws upside-down anyway!).
  - Furthermore, `DocxChartPreview.cs:L51-L69` and `L145-L161` duplicate `ReadValues` (`L483-L499`) inline.
- **Cross-Codec Shared Math (Candidate for `Shared\Charts` Primitives)**:
  - Raster supersampling formula `double scale = Math.Min(2, 1024 / Math.Max(width, height));` is **identical** in 5 places (`DocxChartBars.cs:L166`, `DocxChartPreview.cs:L81, L213, L288, L426`, `OdtChartPreview.cs:L139`).
  - 1-2-5 nice-interval step calculation (`DocxChartPreview.AutoScale` at `L578-L608` vs `OdtChartPreview.Scale` at `L267-L308`) and clustered bar slot/gap/overlap positioning (`DocxChartBars.cs:L186-L190` vs `OdtChartPreview.cs:L188-L195`).
  - Also note: `DocxChartPreview` + `DocxChartBars` read DrawingML `<c:chartSpace>`, which is **the exact chart XML format of XLSX**, while `OdtChartPreview` reads ODF `<office:chart>` + `<table:table>` A1 cell ranges (`local-table.$B$2:.$B$5`, `OdtChartPreview.cs:L453-L483`), which is **the exact chart XML format of ODS**!
- **Format-Specific Semantic Differences (Do NOT conflate OOXML and ODF chart rules!)**:
  1. **Auto-Axis Zero Floor & Headroom**: OOXML 2D `AutoScale` (`DocxChartPreview.cs:L585-L593`) adds `1/20` headroom (`expand: true` for 2D, `false` for 3D) and lifts the axis minimum above zero when `minimum >= 5/6 * maximum`. ODF `OdtChartPreview.Scale` (`OdtChartPreview.cs:L129-L135, L267-L308`) always clamps `dataMinimum <= 0 <= dataMaximum` unless explicit axis min/max attributes override it, and adds **no** 5% headroom.
  2. **Default Palette & Gap Width**: OOXML defaults to the 6 Office theme accents (`accent1..6`, darkened 60% / lightened 80%+20% on cycle, `DocxChartPreview.cs:L17-L21, L506-L522`) and `gapWidth = 150%`. ODF defaults to LibreOffice's 12-color chart palette (`#004586`, `#ff420e`, `#ffd320`, ..., `OdtChartPreview.cs:L37-L43`), `gap-width = 100%` (`L188`), and draws outer tick marks (`TickLength = 150 / 2540 * 72 pt`, `L218-L238`).
  3. **Plot Geometry & Font Width Heuristics**: OOXML charts lack saved plot pixel coordinates when `c:manualLayout` is absent, so `DocxChartBars.LayoutBars` (`L463-L553`) estimates title/legend/tick label boxes using Calibri/Carlito character-class widths (`L667-L674`); ODF charts read LibreOffice's saved `<chartooo:coordinate-region>` (`OdtChartPreview.cs:L82-L126`) and use a 95-entry Liberation Sans/Arial ASCII advance table (`SansWidths`, `L25-L35, L383-L399`).

---

### 2.5 Document Builders (`DocxDocumentBuilder` vs `OdtDocumentBuilder`) & Flow Assembly

- **Locations**:
  - `Broiler.Documents.Docx\DocxDocumentBuilder.cs` (`L1-L967`) & `DocxImages.cs`: `IDocxImageDiagnostics` (`L720-L723`).
  - `Broiler.Documents.Odt\OdtDocumentBuilder.cs` (`L1-L524`) & `OdtImages.cs`: `IOdtImageDiagnostics` (`L687-L690`).
- **What is Identical / Directly Shareable**:
  - **`IDocxImageDiagnostics` (`DocxImages.cs:L720-L723`) vs `IOdtImageDiagnostics` (`OdtImages.cs:L687-L690`)**: **100% identical single-method interface** (`void AddDiagnosticOnce(string code, string message);`), implemented by `DocxDocumentBuilder` (`L10`), `OdtDocumentBuilder` (`L9`), `DocxWriteContext` (`DocxWriter.cs:L2965`), and `OdtWriteContext` (`OdtWriter.cs:L3084`). Can be replaced by a single shared `IDocumentDiagnosticSink`.
  - **Adjacent Run Segment Coalescing & Paragraph Building**: `Segment(string Text, InlineStyle Style)` merging consecutive equal-`InlineStyle` runs (`DocxDocumentBuilder.cs:L502-L514, L966` vs `OdtDocumentBuilder.cs:L255-L262, L510`) and converting segments into `StringBuilder` + `List<StyleRun>` (`DocxDocumentBuilder.cs:L757-L781` vs `OdtDocumentBuilder.cs:L294-L309`).
  - **Nested Table Sink Stack**: `PushTableSink` / `PopTableSink` / `AddTable` / `NoteTable` (`DocxDocumentBuilder.cs:L87-L129` vs `OdtDocumentBuilder.cs:L29-L48`).
  - **Unsupported Element Counting & Summary Diagnostic**: `AddUnsupportedBlock` + `ReportReadSummary` (`DocxDocumentBuilder.cs:L136-L167` vs `OdtDocumentBuilder.cs:L54-L90`).
- **Subtle Behavioral Discrepancies Between the Two Builders**:
  - **`MaxRunLength` Enforcement**: `DocxDocumentBuilder.AppendCore` (`L494-L500`) truncates each individual `Append` call to `Limits.MaxRunLength`, whereas `OdtDocumentBuilder.AppendRaw` (`L240-L253`) caps the **entire open paragraph's cumulative `_length`** at `Limits.MaxRunLength`!
  - **`AddDiagnosticOnce` Scope**: `DocxDocumentBuilder` accepts a shared `HashSet<string>? reported` (`L22, L45, L957-L964`) passed across body, header/footer, and note builders (`DocxReader.cs:L62, L796, L900`), whereas `OdtDocumentBuilder` allocates a fresh private `_diagnosticOnce` (`OdtDocumentBuilder.cs:L14`) per builder instance (so nested header/footer/note `OdtDocumentBuilder`s at `OdtReader.cs:L656, L4032` can repeat the same `"odt.*"` diagnostic code per flow).
- **Format-Specific Flow Semantics (Keep Separate!)**:
  - **Whitespace Collapsing**: DOCX handles whitespace per `<w:t xml:space="preserve">` (`DocxValueReader.RunText`, `DocxValueReader.cs:L25-L43`) plus Word compat <= 14 trailing cell-space trimming (`TrimCellParagraphEnd`, `DocxDocumentBuilder.cs:L818-L847`). ODT requires a cross-span XML whitespace state machine (`_pendingSpace`, `_pendingSpaceStyle`, `_afterObject` in `OdtDocumentBuilder.cs:L146-L231, L267-L273`).
  - **Contextual Spacing Asymmetry**: In `DocxDocumentBuilder.ApplyContextualSpacing` (`L719-L731`), when two same-style paragraphs meet, the first drops `SpacingAfter` if **the first** is contextual and the second drops `SpacingBefore` if **the second** is contextual. In `OdtDocumentBuilder.Build` (`L344-L364`), `before.Contextual` zeroes `paragraphs[index - 1].SpacingAfter`, while `paragraphs[index].SpacingBefore` is zeroed only when `before.Contextual && current.Contextual` (`fo:margin-top`/`bottom` ul-space rule).
  - **Paragraph Splitting / Joining / Suspension**: DOCX splits open paragraphs on inline `w:br` page/column breaks (`DocxDocumentBuilder.cs:L525-L676`), joins paragraphs across multi-paragraph field codes (`JoinsFieldCodeParagraph`, `L688-L703`), and holds `REF` field runs until field end (`CarryReferenceResult`, `L884-L921`). ODT suspends and resumes `OpenParagraph` state (`Suspend`/`Resume`, `OdtDocumentBuilder.cs:L106-L126`) to splice out-of-line `<text:changed-region>` deletion blocks mid-paragraph (`OdtReader.cs:L3828-L3927`).

---

### 2.6 Metadata Reading & Writing (`DocxMetadata` vs `OdtMetadata`)

- **Locations**:
  - `Broiler.Documents.Docx\DocxMetadata.cs` (`L1-L155`) & `DocxWriter.cs:L2912-L2920`.
  - `Broiler.Documents.Odt\OdtMetadata.cs` (`L1-L320`) & `OdtWriter.cs:L92-L97`.
- **What is Identical / Shareable**:
  - Both already share `DocumentMetadata`, `DocumentTimestamp.TryParse`, `DocumentTimestamp.ToW3cdtf`, and `DocumentMetadataReport.Describe`.
  - XML micro-helpers `Text(parent, name)`, `Add(root, name, value)`, and `Date(...)` with `DocumentTimestamp.TryParse` + warning diagnostic (`DocxMetadata.cs:L111, L128-L154` vs `OdtMetadata.cs:L275-L303`) are identical.
  - **Codec-Family Reuse**: `DocxMetadata` (`docProps/core.xml` + `docProps/app.xml`) is **100% OPC-generic and shareable with XLSX**; `OdtMetadata`'s `meta.xml` `Read`/`Build`/`UnsupportedFields`/`NarrowedFields` (`OdtMetadata.cs:L204-L319`) is **ODF-generic and shareable with ODS**.
- **Format-Specific Semantic Differences (OPC vs. ODF)**:
  - **`dc:creator` vs `meta:initial-creator` (`Authors`)**: In OPC (`DocxMetadata.cs:L55-L58, L88`), `dc:creator` holds **all authors** joined by `"; "` (split on `;` or `,` on read -> `NarrowedFields` is always empty). In ODF (`OdtMetadata.cs:L209-L216, L242, L264-L266`), `dc:creator` means the *last modifier* (ignored on read!), while **`meta:initial-creator` holds a single initial author** — so `OdtMetadata` reports `DocumentMetadataField.Authors` in `NarrowedFields` whenever `metadata.Authors.Count > 1`!
  - **Dates & Keywords**: OPC uses `dcterms:created` + `dcterms:modified` (requiring `xsi:type="dcterms:W3CDTF"`, `DocxMetadata.cs:L92-L109`) and a single delimited `cp:keywords` element (`L56, L90`); ODF uses `meta:creation-date` + `dc:date` (no `xsi:type`) and **repeating** `<meta:keyword>` elements (`OdtMetadata.cs:L211-L214, L244-L246`).
  - **Producer / Generator**: `DocxMetadata.BuildApp` (`L113-L126`) omits `docProps/app.xml` when `Producer` is empty; `OdtMetadata.Build` (`L238`) always writes `<meta:generator>` defaulting to `"Broiler.Documents.Odt"`, and `OdtMetadata.ReadGenerator` (`L49-L181`) parses LibreOffice/OpenOffice build strings for ODT layout-compatibility flags (`CollapsesEmptyTrailingFooterParagraph`, `LibreOfficeBefore`).

---

### 2.7 Units, Colors, Hex Parsing, Gradients, Borders, and Path/Formula Parsers

#### Candidate 2.7a — CSS / Physical Length Unit Parsers (5 Implementations, 1 Intra-DOCX Duplicate)
- **Locations**:
  1. `Broiler.Documents.Docx\DocxValueReader.cs`: `TryReadMeasure` (`L94-L133`) — `pt` (`1`), `pc`/`pi` (`12`), `in` (`72`), `cm` (`72/2.54`), `mm` (`72/25.4`).
  2. `Broiler.Documents.Docx\DocxVml.cs`: `TryLength` (`L264-L293`) + `ReadStyle` (`L224-L238`) — `pt`/bare (`1`), `in` (`72`), `cm` (`72/2.54`), `mm` (`72/25.4`), `pc` (`12`), `px` (`72/96`).
  3. **Intra-DOCX Duplicate**: `Broiler.Documents.Docx\DocxImages.cs`: `ReadVmlStyleExtent` (`L648-L670`) + `CssLengthToPoints` (`L676-L701`) — duplicates `DocxVml.ReadStyle` and `DocxVml.TryLength`! (`DocxImages` can immediately call `DocxVml.ReadStyle` + `DocxVml.TryLength` with `> 0` validation).
  4. `Broiler.Documents.Odt\OdtUnits.cs`: `TryParseLength` (`L25-L62`) — `pt`, `in`, `cm`, `mm`, `pc`, `px`, clamped to `[-20000, 20000]`.
  5. `Broiler.Documents.Odt\Resources\SvgRasterizer.cs`: `Length` (`L645-L663`) — `px`/bare (`1`), `pt` (`96/72`), `in` (`96`), `cm` (`96/2.54`), `mm` (`96/25.4`), `pc` (`16`).
- **Semantic Differences to Preserve in Any Shared Helper**:
  - **Unitless numbers**: In `DocxValueReader.TryReadMeasure`, bare numbers are divided by caller-supplied `unitsPerPoint` (`20` twips, `2` half-pts, `12700` EMU) and reject `px`. In VML (`DocxVml.TryLength`), bare numbers mean **points** (except `TryStrokeWeight` at `L244-L262`, where bare numbers mean CSS pixels = `0.75pt`!). In ODF (`OdtUnits.TryParseLength`), bare numbers are **rejected** (`false`, so unitless `line-height` / `%` values aren't misread as points). In SVG (`SvgRasterizer.Length`), bare numbers mean **user-space CSS pixels** (`1 px = 0.75 pt`). A shared `PhysicalUnitParser` taking `(ReadOnlySpan<char> text, double? unitlessFactorInPoints, bool allowPx)` handles all 5 cleanly.

#### Candidate 2.7b — Hex & Named Color Parsers (6 Implementations, 2 Intra-Codec Duplicates)
- **Locations**:
  1. `DocxValueReader.TryParseHexColor` (`DocxValueReader.cs:L45-L58`) — 6-digit `RRGGBB` without `#` (rejecting `"auto"`).
  2. **Intra-DOCX Duplicate**: `DocxReader.WithPageBorder` (`DocxReader.cs:L551-L556`) — inline 6-digit hex parser (can call `DocxValueReader.TryParseHexColor`).
  3. `DocxVml.TryColor` (`DocxVml.cs:L193-L219, L295-L313`) — strips VML palette suffix (`"#4f81bd [3204]"`), parses `#rgb`/`#rrggbb`, plus 16 HTML4 named colors.
  4. `OdtUnits.TryParseColor` (`OdtUnits.cs:L91-L106`) — 7-char `#rrggbb`.
  5. **Intra-ODT Duplicate**: `OdtChartPreview.Color` (`OdtChartPreview.cs:L503-L507`) — duplicates `OdtUnits.TryParseColor`!
  6. `SvgRasterizer.ParseColor` (`SvgRasterizer.cs:L512-L543`) — `#rgb`, `#rrggbb`, `rgb(r,g,b)` / `rgb(r%,g%,b%)`, `currentColor`, and `BColor.TryGetNamedColor` (which already exists on `BColor`!).
  7. `DocxDrawingColor` (`DocxDrawingColor.cs:L1-L419`) & `DocxWordColor` (`DocxWordColor.cs:L1-L46`):
     - `DocxDrawingColor` is **100% DrawingML** and reusable with **XLSX** (themes, charts, shapes).
     - **Semantic Difference**: DrawingML `TryPreset` (`DocxDrawingColor.cs:L271-L418`) uses OOXML `ST_PresetColorVal` camelCase abbreviations (`dkBlue`, `ltGray`, `medPurple`, `dkGoldenrod`) which do **not** match CSS/SVG `BColor.TryGetNamedColor` names (`darkblue`, `lightgray`, `mediumpurple`, `darkgoldenrod`), and DrawingML `tint`/`shade` transforms (`DocxDrawingColor.cs:L138-L162`) operate in **gamma-2.3 linear RGB**, whereas WordprocessingML `w:themeTint`/`w:themeShade` (`DocxDrawingColor.ApplyWordLuminance`, `L200-L220`, called by `DocxWordColor.cs:L21`) operate in **sRGB HLS luminance**!

#### Candidate 2.7c — Gradient Angle & Border Shorthand Helpers
- **Gradient Angles**:
  - `OdtGradientAngle.ToModel` / `FromModel` (`OdtGradientAngle.cs:L46-L60`), `DocxVml.ReadFill` (`DocxVml.cs:L123-L124`), and `DocxWriter.BuildBackground` (`DocxWriter.cs:L405`) all use the identical self-inverse formula `((90 - angle) % 360 + 360) % 360`.
  - **Semantic Caveat**: In VML (`DocxVml.cs:L122-L150`), a **negative** `angle` additionally reverses the primary/secondary (`color` vs `color2`) stop endpoints unless explicit `colors="..."` stops are given; ODF `draw:angle` does not reverse stops on negative angles.
- **Border Parsing**:
  - `OdtTableReader` (`ReadCellBorders`/`ReadBorderEdge`/`TryParseStyle`, `OdtTableReader.cs:L509-L566`) and `OdtReader` (`ReadParagraphBorderEdge`, `OdtReader.cs:L3029-L3060`) parse CSS border shorthand (`0.5pt solid #000000` — tokenizing length, line style, `#rrggbb`). Notice **intra-ODT duplication** between `OdtTableReader.ReadBorderEdge` (`L533-L553`) and `OdtReader.ReadParagraphBorderEdge` (`L3029-L3060`)! Extracting an ODF/CSS border-shorthand parser consolidates both in ODT and is reusable in **ODS** and **HTML**. (DOCX borders in `DocxTableReader.ReadBorderEdge` `L916-L951` and `DocxWriter.BuildBorderEdge` `L874-L898` use OOXML attributes `w:val`, `w:sz` in 1/8 pt, `w:color`/`w:themeColor` — shareable with **XLSX** to the extent border styles overlap).

#### Candidate 2.7d — Path & Formula Parsers (3 Distinct Domain Languages — Do NOT Merge!)
- **Locations**:
  1. `DocxVmlPath.cs` (`L30-L453`) — VML `v:formulas` (`sum`, `prod`, `mid`, `atan2`, `cosatan2`, `sin`, `cos` in `1/65536` degrees; `@n` guides, `#n` adjustments) + VML `path` commands (`m`, `l`, `r`, `c`, `v`, `wa`, `wr`, `at`, `ar`, `qx`, `qy`, `x`, `e`, `nf`, `ns`, Office `ha..hi`, omitted zero args `,`) -> rasterized to PNG.
  2. `OdtCustomShapePath.cs` (`L50-L352`) — ODF `draw:equation` infix recursive-descent parser (`+`, `-`, `*`, `/`, trig in radians, `?fN`, `$n`, `logwidth`/`logheight`) + `draw:enhanced-path` straight-segment subset (`M`, `L`, `Z`, `N`) -> returns vector `OutlinePaths` on `DocumentShape`.
  3. `SvgRasterizer.cs` (`L727-L999`) — SVG 1.1 path grammar (`M/m`, `L/l`, `H/h`, `V/v`, `C/c`, `S/s`, `Q/q`, `T/t`, endpoint-to-center `A/a` elliptical arcs, `Z/z`) -> flattened contours for scanline fill/stroke.
  4. `DocxPresetGeometry.cs` (`L12-L145`) — Hardcoded DrawingML `a:prstGeom` formulas (`1/100000` fractions, `1/60000` degree `a:avLst` guides) -> vector `OutlinePaths` (reusable with **XLSX** shapes).
- **Assessment**: Despite superficial similarity (all parse single-letter commands and numbers), their grammars, coordinate spaces, implicit-repeat rules, angle units (`1/65536°` vs radians vs degrees vs `1/60000°`), and outputs (PNG vs normalized `OutlinePaths` vs pixel contours) are completely distinct. Keep separate (except moving `SvgRasterizer` as a whole to `Shared\Resources`).

---

### 2.8 Revisions, Fields, Numbering, Styles, and Table Readers

#### 2.8a Revisions (`DocxRevisions` / `DocxWriter` vs `OdtRevisions` / `OdtReader` / `OdtWriter`)
- **Locations**:
  - DOCX: `DocxRevisions.cs` (`L21-L101`), `DocxReader.cs:L1501-L1522, L1741-L1747`, `DocxWriter.cs:L948-L1011, L1414-L1420`.
  - ODT: `OdtRevisions.cs` (`L16-L146`), `OdtReadContext.cs:L101-L125`, `OdtReader.cs:L3783-L4002`, `OdtWriter.cs:L904-L1046`.
- **Semantic Differences**:
  - **Inline Wrappers vs. Out-of-Line Regions**: OOXML wraps changed runs inline (`<w:ins>`, `<w:del>` with `<w:delText>`, `<w:moveTo>`, `<w:moveFrom>`, `<w:rPrChange>`, `<w:pPrChange>`) and preserves `Moved` (`DocxRevisions.cs:L36-L37`, `DocxWriter.cs:L990-L996`). ODF stores `<text:tracked-changes>` at the start of `<office:text>` (`OdtRevisions.ReadRegions`, `OdtRevisions.cs:L40-L83`), marks insertions/format-changes with paired empty milestones `<text:change-start>` / `<text:change-end>`, and stores deleted blocks out-of-line inside `<text:deletion>`, leaving only a point `<text:change/>` in the paragraph (`OdtReader.ReadDeletion`, `OdtReader.cs:L3828-L3927`; `OdtWriter.BuildDeletedParagraphs`, `OdtWriter.cs:L915-L931, L998-L1046`). Moreover, ODF running headers/footers live in `styles.xml` outside `content.xml` and cannot reference `text:tracked-changes`, so `OdtWriter` drops deletions in running bands (`OdtWriter.cs:L917-L926`).
  - Only ISO-8601 UTC date parsing/formatting (`DateTimeOffset.TryParse(..., AssumeUniversal)` and `"yyyy-MM-dd'T'HH:mm:ss'Z'"`) is identical across both.

#### 2.8b Fields & Form Controls (`DocxFields` / `DocxDocumentVariables` vs `OdtReader` / Writers)
- **Locations**:
  - DOCX: `DocxFields.cs` (`L39-L473`), `DocxDocumentVariables.cs` (`L14-L134`), `DocxActiveX.cs` (`L16-L211`), `DocxReader.cs:L1579-L1715`, `DocxWriter.cs:L1210-L1250`.
  - ODT: `OdtReader.cs:L1755-L1808` (`<form:*>` controls), `L3535-L3660` (`<text:page-number>`, `<text:page-count>`, `<text:chapter>`, variables), `L3688-L3775` (`DateFieldText`, `FixedTimeText`, `ReadFormFieldmark`), `OdtWriter.cs:L1099-L1122`.
- **Shared Conventions & Cross-Codec Asymmetries Found**:
  - **Check Box Rendering**: Both `DocxActiveX.cs:L25` + `DocxReader.cs:L1609` and `OdtReader.cs:L1790-L1792, L3765` render form check boxes identically as `"☒"` / `"☐"` with `FontFamily = "DejaVu Sans"`.
  - **Field Export Asymmetry**:
    - `DocxWriter.AddRun` (`DocxWriter.cs:L1210-L1250`) writes both `StyleReferenceField` (`STYLEREF`) and `PageField` (`PAGE`, `NUMPAGES`, `SECTIONPAGES`), emitting `"docx.page-field"` if `page.Adjust != 0`.
    - `OdtWriter.AddRun` (`OdtWriter.cs:L1099-L1122`) writes `PageField` (`text:page-number` with `text:page-adjust`, `text:page-count`), **but silently drops `PageFieldKind.SectionPageCount` and `StyleReferenceField` (`<text:chapter>`) to plain saved text without a diagnostic**!

#### 2.8c Numbering (`DocxNumbering` / `DocxWriter` vs `OdtStyles` / `OdtWriter`) — Writer Asymmetry Found!
- **Locations**:
  - DOCX: `DocxNumbering.cs`: `NumberFormat` (`L190-L216`), `CustomNumberFormat` (`L285-L291`), `BulletText` (`L315-L339`); `DocxWriter.cs`: `NumberFormat` (`L2603-L2628`).
  - ODT: `OdtStyles.cs`: `NumberFormat` (`L290-L340`); `OdtWriter.cs`: `NumberFormat` (`L1898-L1923`).
- **Intra-ODT Reader/Writer Asymmetry**:
  - `OdtStyles.NumberFormat` (`OdtStyles.cs:L290-L340`) maps ~40 ODF / LibreOffice `style:num-format` strings into `ListNumberFormat` (`DecimalZero`, `DecimalZero3..5`, `CardinalText`, `OrdinalText`, `Ordinal`, `ArabicAlpha`, `ArabicAbjad`, `HebrewAlphabetic`, `HebrewNumber`, `Chicago`, CJK/Korean/Circled formats, etc.).
  - **However, `OdtWriter.NumberFormat` (`OdtWriter.cs:L1898-L1923`) only writes 7 of them** (`None`, `LowerLetter`, `UpperLetter`, `LowerRoman`, `UpperRoman`, `OldHungarian`, `Decimal`), emitting a `"odt.list.format"` warning on `DecimalZero` and silently degrading ~15 other `ListNumberFormat` enum values that ODF natively supports (and that `OdtStyles.NumberFormat` already reads!) to `"1"`! Meanwhile `DocxWriter.NumberFormat` (`DocxWriter.cs:L2603-L2628`) writes 21 `ListNumberFormat` values. `OdtWriter.NumberFormat` should mirror `OdtStyles.NumberFormat`.
  - Also note: `DocxNumbering.BulletText` (`DocxNumbering.cs:L315-L339`) maps Symbol/Wingdings PUA code points (`U+F000..U+F0FF`) to Unicode bullets; if RTF or PPTX/XLSX codecs encounter Symbol/Wingdings PUA characters, that mapping belongs in `Shared\Text`.

#### 2.8d Styles (`DocxStyles` vs `OdtStyles`) & Hyperlink Validation
- **Locations**: `DocxStyles.cs` (`L560-L612`) vs `OdtStyles.cs` (`L1037-L1114`).
- **Comparison**:
  - Both already share `DocumentLinkTarget.IsAllowed(href)` for hyperlink validation across all 4 reader/writer paths (`DocxReader.cs:L4248`, `DocxWriter.cs:L1268`, `OdtReader.cs:L4600`, `OdtWriter.cs:L1206`).
  - Both style resolvers implement the same cycle/depth-guarded parent-chain memoization (`HashSet<string> visited`, `limits.MaxGroupDepth`, `_chainCache`), while keeping format-specific semantics separate: DOCX interleaves `w:tblStyle` conditional properties between `w:docDefaults` and paragraph styles (`DocxStyles.cs:L240-L320`), whereas ODT resolves `(family, name)` pairs across `styles.xml` + `content.xml` and synthesizes LibreOffice Writer's built-in pool styles (`Heading`, `Caption`, `Index`, `Footnote`, etc., `OdtStyles.cs:L129-L225`).

#### 2.8e Table Readers & Writers (`DocxTableReader` vs `OdtTableReader`)
- **Locations**:
  - DOCX: `DocxTableReader.cs` (`L1-L1003`), `DocxTableConditions.cs` (`L1-L183`), `DocxWriter.cs:L534-L872`.
  - ODT: `OdtTableReader.cs` (`L1-L595`), `OdtDataStyles.cs` (`L1-L621`), `OdtWriter.cs:L601-L820`.
- **Shared Model Assembly vs. Format-Specific Semantics**:
  - **Shared Pattern**: Both flatten cell paragraphs into the parent flow's linear paragraph list while pushing a nested `List<DocumentTable>` sink (`DocxTableReader.cs:L161-L165` vs `OdtTableReader.cs:L80-L106`), and both suppress the structural empty paragraph immediately following a nested table (`DocxDocumentBuilder.HideEmptyParagraphAfterNestedTable` at `DocxDocumentBuilder.cs:L300-L311` vs `OdtTableReader.WithoutClosingParagraphAfterTable` at `OdtTableReader.cs:L204-L216`).
  - **Opposite Row-Merge XML Models**: DOCX uses `<w:vMerge w:val="restart"/>` + continuation cells resolved in a post-pass (`DocxTableReader.ResolveRowSpans`, `L608-L660`; synthesized on export in `DocxWriter.cs:L622-L632`), whereas ODT declares `table:number-rows-spanned` up front on the origin cell and emits `<table:covered-table-cell/>` placeholders (`OdtTableReader.cs:L54-L75`; `OdtWriter.cs:L660-L676`).
  - **Default Cell Padding**: DOCX defaults unstated left/right cell padding to `DocumentTable.DefaultCellPadding` (`5.4 pt` = `108 dxa`, `DocxTableReader.cs:L428-L433`), whereas ODT defaults unstated cell padding to `0 pt` (`OdtTableReader.cs:L472-L485`).
  - **ODF <-> ODS Sharing Opportunity**: `OdtTableReader` + `OdtDataStyles` (`OdtDataStyles.cs:L1-L621`, formatting `office:value-type` `"float"`, `"currency"`, `"percentage"`, `"date"`, `"boolean"` via `number:*-style` and `style:map` conditional rules) implement ODF `<table:table>` value formatting that is **directly applicable to `Broiler.Documents.Ods`**!

---

## 3. Prioritized Consolidation Summary

1. **Immediate Zero-Risk Deduplications (`Shared\`)**:
   - Move `SvgRasterizer.cs` and `SvmRasterizer.cs` from `Broiler.Documents.Odt\Resources\` -> `Shared\Resources\` (already in `namespace Broiler.Documents.Resources`), enabling SVG in DOCX/XLSX/ODS/HTML and SVM in ODS.
   - Delete `DocxVmlPath.EncodePng` + `UpdateCrc` (`DocxVmlPath.cs:L251-L301`) and call `EmfRasterizer.EncodePng` (`Shared\Resources\EmfRasterizer.cs:L916-L954`).
   - Replace `DocxImageLoader.ReadEntryBytes` (`DocxImages.cs:L587-L606`) with `DocumentPackage.ReadEntryBytes` (`DocumentPackage.cs:L13-L32`).
   - Move deterministic ZIP writer helpers (`ZipTimestamp`, `AddXmlEntry`, `AddDeflatedEntry`, `AddStoredEntry`) into `Shared\Packaging\DocumentPackage.cs`.
   - Extract bounded `DocumentInput.ReadAllBytes` (`DocxDocumentCodec.cs:L88-L111` / `OdtDocumentCodec.cs:L191-L214`), `ZipPrefixScanner` (`InspectZipPrefix` binary loop), `XmlCharacterFilter` (`XmlText`), and `IDocumentDiagnosticSink` (`IDocxImageDiagnostics` / `IOdtImageDiagnostics`) into `Shared`.
2. **Intra-Codec Cleanups & Bug/Gap Fixes Uncovered**:
   - **DOCX**: Replace `DocxImages.ReadVmlStyleExtent`/`CssLengthToPoints` (`DocxImages.cs:L648-L701`) with `DocxVml.ReadStyle`/`TryLength`; replace inline hex parse in `DocxReader.cs:L551-L556` with `DocxValueReader.TryParseHexColor`; retire redundant fallback bar chart renderer (`DocxChartPreview.cs:L42-L120`) and inline `ReadValues` copies (`L51-L69, L145-L161`).
   - **ODT**: Replace `OdtChartPreview.Color` (`OdtChartPreview.cs:L503-L507`) with `OdtUnits.TryParseColor`; unify `OdtTableReader.ReadBorderEdge` (`L533-L553`) and `OdtReader.ReadParagraphBorderEdge` (`L3029-L3060`); add cumulative generated-PNG byte ceiling tracking to `OdtImageLoader` (matching `DocxImageLoader._generatedImageBytes`/`_chartBytes`); expand `OdtWriter.NumberFormat` (`OdtWriter.cs:L1898-L1923`) to match `OdtStyles.NumberFormat` (`OdtStyles.cs:L290-L340`).
3. **Codec-Family Module Sharing (OPC: DOCX+XLSX; ODF: ODT+ODS)**:
   - **OPC (`Shared\Opc` or `Shared\OpenXml`)**: `DocxPackage` (`.rels`, path normalization), `DocxStrict`, `DocxMetadata`, `DocxDrawingColor`, `DocxPresetGeometry`, and OOXML `<c:chartSpace>` preview rendering.
   - **ODF (`Shared\Odf`)**: `OdtPackage` (`manifest.xml`, encryption check), `OdtFlatDocument`, `OdtNamespaces`, `OdtMetadata` (`meta.xml`), `OdtUnits`, `OdtDataStyles`, and ODF `<office:chart>` preview rendering.