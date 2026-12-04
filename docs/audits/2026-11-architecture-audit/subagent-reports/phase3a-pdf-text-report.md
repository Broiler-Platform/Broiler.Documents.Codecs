# Phase 3A PDF Text Audit

This PDF work unit reviews the 22 runtime C# files under `src/Broiler.Documents.Pdf/Text`. Supporting callers and tests are outside the file count.

## Progress

Source coverage is complete. The inventory contains 22 files and 10,684 lines. Each path has one ledger row recording the inclusive line range of the completed inspection.

## Runtime file coverage

| Runtime file | Lines at inventory | Inspected ranges | Inspection evidence |
|---|---:|---|---|
| `src/Broiler.Documents.Pdf/Text/PdfCMap.cs` | 345 | 1–345 | Read codespace selection, byte-to-code keying, range/single resolution, inherited maps, and CMap entry accounting. |
| `src/Broiler.Documents.Pdf/Text/PdfColorProfile.cs` | 120 | 1–120 | Read ICC composition contract, immutable transform and byte/cancellation expectations. |
| `src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs` | 3058 | 1–3058 | Read through EOF, including state and content operators, glyph and ActualText handling, forms, inline scanning, paths, image projection, masks, ICC, pixel samples and placement. |
| `src/Broiler.Documents.Pdf/Text/PdfEncodings.cs` | 408 | 1–408 | Read all single-byte tables and algorithmic glyph-name conversion including surrogate handling and shared tables. |
| `src/Broiler.Documents.Pdf/Text/PdfFont.cs` | 817 | 1–817 | Read Unicode/glyph mapping precedence and code segmentation, font descriptor and composed program paths, composite widths, flags and resource limits. |
| `src/Broiler.Documents.Pdf/Text/PdfFontMetrics.cs` | 230 | 1–230 | Read Base14 identifiers, aliases, logical font selection, metric API and deterministic approximate width tables. |
| `src/Broiler.Documents.Pdf/Text/PdfFontProgram.cs` | 156 | 1–156 | Read font program map ownership, optional glyph names and composed-reader budget/cancellation API. |
| `src/Broiler.Documents.Pdf/Text/PdfFontServiceMetricsAdapter.cs` | 108 | 1–108 | Read provider selection at per-face and global levels and Base14 face mapping. |
| `src/Broiler.Documents.Pdf/Text/PdfImageSamples.cs` | 324 | 1–324 | Read packed samples and row alignment, byte counts, Gray/RGB/ICC/indexed loops, alpha keys and sample conversions. |
| `src/Broiler.Documents.Pdf/Text/PdfLigatures.cs` | 63 | 1–63 | Read extraction normalization, short-circuit and seven explicit compatibility ligature mappings. |
| `src/Broiler.Documents.Pdf/Text/PdfLinkRegion.cs` | 226 | 1–226 | Read annotation classification, optional layer decisions, URI policy admission and page-rotation geometry. |
| `src/Broiler.Documents.Pdf/Text/PdfMatrix.cs` | 71 | 1–71 | Read affine concatenation, coordinate projection, norm, finite validation and value equality. |
| `src/Broiler.Documents.Pdf/Text/PdfModelProjector.cs` | 763 | 1–763 | Read line-to-paragraph heuristics, list confirmation, final immutable paragraph construction, and image and paragraph budget paths. |
| `src/Broiler.Documents.Pdf/Text/PdfPaintedFills.cs` | 207 | 1–207 | Read fill paint ordering, text bounds matching, table/page exclusions and bare-paper coverage. |
| `src/Broiler.Documents.Pdf/Text/PdfPaintedMark.cs` | 53 | 1–53 | Read conservative clip assumptions and draw-order overlap representation. |
| `src/Broiler.Documents.Pdf/Text/PdfPlacedImage.cs` | 59 | 1–59 | Read admitted versus interpreted image ownership and placement coordinates. |
| `src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs` | 1069 | 1–1069 | Read physical/tagged ordering, frame grouping, histogram column inference, text geometry, style merging, and link projection. |
| `src/Broiler.Documents.Pdf/Text/PdfTableGrid.cs` | 1482 | 1–1482 | Read grid recognition and cap paths, band matching, connected regions, nesting, inferred grid construction, rectangular merges, shade and border extraction. |
| `src/Broiler.Documents.Pdf/Text/PdfTableProjector.cs` | 448 | 1–448 | Read grid buckets, nested/merged span output, tagged ordering, image placement and cell paragraph limits. |
| `src/Broiler.Documents.Pdf/Text/PdfTextDecorations.cs` | 246 | 1–246 | Read baseline window optimization, lattice exclusions and rule-to-run geometry and coverage thresholds. |
| `src/Broiler.Documents.Pdf/Text/PdfTextFragment.cs` | 306 | 1–306 | Read projected and local run boxes, turned-frame clones, clipping, marked content and interpretation flags. |
| `src/Broiler.Documents.Pdf/Text/PdfTextFrame.cs` | 125 | 1–125 | Read frame construction, mirror/rotation conventions, coordinate and degree roundtrips. |

## Findings

### P3A-PDF-TEXT-001 — ToUnicode lookups discard source code length

**Confirmed by source, medium fidelity.** `PdfFont.Decode` computes a code width, then sends only the numeric value to `PdfCMap.TryMap`. The CMap also stores single and range keys without byte lengths. Distinct differently sized character codes of equal numeric value therefore share a mapping even when the codespaces identified them separately. Retain byte width at construction and lookup. Verify mixed-width character extraction while retaining one- and two-byte behavior. [Font decode](../../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs#L125) · [Map lookup](../../../../src/Broiler.Documents.Pdf/Text/PdfCMap.cs#L61) · [Map construction](../../../../src/Broiler.Documents.Pdf/Text/PdfCMap.cs#L231)

### P3A-PDF-TEXT-002 — Type 0 font geometry and glyph recovery equate character codes, CIDs, and glyph IDs

**Confirmed by source, medium fidelity.** `PdfFont.LoadType0` takes CID widths from the descendant but `Decode` looks them up by original character code. `PdfCMap.Parse` does not map the CID operators of an encoding CMap. Recovered font-program text is accepted whenever it exists, including nonidentity or unknown encodings, and no CID-to-GID mapping is applied. Width and fallback text can both be wrong. Separate the source-code, CID, and glyph-ID lookups, and decline fallbacks without a reliable identity or mapping. The existing extraction fixture uses Identity-H and a ToUnicode map. [Loading and widths](../../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs#L279) · [Code and glyph lookup](../../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs#L125) · [CMap operators](../../../../src/Broiler.Documents.Pdf/Text/PdfCMap.cs#L156) · [Existing fixture](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfTextExtractionTests.cs#L268)

### P3A-PDF-TEXT-003 — ToUnicode range lookup cost is outside the work budget

**Confirmed algorithm, high potential reliability impact.** `PdfCMap.TryMap` scans the ordered range list for every glyph that misses the single map. CMap parsing charges entries and the interpreter charges operators and extracted characters. Neither charge tracks the work of repeated unsuccessful range probes. Index ranges while retaining lookup precedence and charge lookup work where it remains input dependent. Verify cancellation and range-map throughput with ordinary representative documents. [Range scan](../../../../src/Broiler.Documents.Pdf/Text/PdfCMap.cs#L61) · [Glyph caller](../../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs#L148) · [Text loop](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L663) · [Budget methods](../../../../src/Broiler.Documents.Pdf/PdfWorkBudget.cs#L56)

### P3A-PDF-TEXT-004 — A partially provisioned font service suppresses approximate-metrics reporting

**Confirmed by source, low diagnostic fidelity.** `PdfFontServiceMetricsAdapter.IsApproximate` reports false whenever any family is mapped, while each advance/ascent/descent call may use fallback for its specific face. `PdfWriter.Build` reads the flag before it lays out the document. A service with one provisioned face can therefore use approximate widths for other faces without the documented diagnostic. Reflect per-operation fallback usage or define a conservative provider capability and verify a mixed font document. [Adapter](../../../../src/Broiler.Documents.Pdf/Text/PdfFontServiceMetricsAdapter.cs#L32) · [Writer](../../../../src/Broiler.Documents.Pdf/Writing/PdfWriter.cs#L136)

### P3A-PDF-TEXT-005 — Embedded font maps can retain externally mutable state

**Confirmed ownership gap, low reliability risk.** `PdfFontProgramMap.Freeze` reuses a supplied `ReadOnlyDictionary` instance. That wrapper can expose changes to its backing dictionary, and `PdfFont.ResolveGlyphText` retains the resulting view. A public composed reader can return a wrapper over its own dictionary. Take a defensive snapshot unless ownership is established, and verify that changes to caller-owned maps cannot alter a constructed font map. [Map ownership](../../../../src/Broiler.Documents.Pdf/Text/PdfFontProgram.cs#L47) · [Extraction retention](../../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs#L675)

### P3A-PDF-TEXT-006 — PDF paragraph limits are scoped to each projection and bypassed for empty table cells

**Confirmed by source, medium resource and contract impact.** The reader passes `MaxParagraphCount` anew for each page and running-content batch, and appends mapped page breaks directly to the document list. `PdfTableProjector.AddTable` inserts a placeholder paragraph for every empty cell without checking its remaining allowance. The model's shared setting describes a maximum per document. Carry one document-level allowance through page, image, and table projection and preserve valid table ranges when it runs out. Verify boundaries across multiple pages and empty cells. [Reader projection](../../../../src/Broiler.Documents.Pdf/PdfReader.cs#L279) · [Empty-cell insertion](../../../../src/Broiler.Documents.Pdf/Text/PdfTableProjector.cs#L402) · [Shared contract](../../../../../Broiler.Documents/src/Broiler.Documents/DocumentLimits.cs#L47)

### P3A-PDF-TEXT-007 — PDF paragraph projection repeatedly copies the growing paragraph

**Confirmed algorithm, medium potential performance impact.** `PdfModelProjector.Build` calls immutable `InsertText` for every nonempty span. The shared paragraph implementation rebuilds text and run coverage on each insertion. Work and transient allocation rise with the length and fragmentation of the paragraph. Evaluate a single text-and-run assembly after measuring long, highly styled documents and verify identical run coverage. [Projection](../../../../src/Broiler.Documents.Pdf/Text/PdfModelProjector.cs#L638) · [Core insertion](../../../../../Broiler.Documents/src/Broiler.Documents.Model/RichTextParagraph.cs#L120)

### P3A-PDF-TEXT-008 — ActualText is taken once per flush and can leak across page boundaries

**Confirmed by source, high fidelity.** `BeginMarkedContent` places the replacement in a single field. Every `FlushRun` uses the same field without consuming it, so one marked sequence spanning two explicit text runs can emit the replacement twice. A nested `EMC` clears the field for its enclosing sequence. An unclosed sequence can also leave the field set for the next page because `Run` clears the other marked-content state. The character budget charges the underlying glyph strings and never charges the replacement at emission. Give replacement text scoped ownership, emit it once and charge it, and reset at page boundaries. The existing test encloses one show operation. [Group entry](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L854) · [Flush](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L776) · [Page reset](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L252) · [Existing test](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfTextExtractionTests.cs#L367)

### P3A-PDF-TEXT-009 — Adjacent PDF glyphs inherit the first run's changed style

**Confirmed by source, medium fidelity.** The fill color and render mode operators change state without flushing. `AppendGlyph` starts a new run only when direction, baseline, or spacing changes. A sequential colored span or rendering-mode change at the same position therefore shares the first run's recorded state, including its visibility diagnostic and background decisions. Compare the text properties consumed by `FlushRun` at run boundaries. Verify adjacent glyphs with independent colors, render modes, and clips. [Color and text state](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L363) · [Continuation](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L686) · [Recorded style](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L795)

### P3A-PDF-TEXT-010 — PDF graphics stack recovery can pop a retained outer frame

**Confirmed by source, medium reliability.** At the graphics-state depth ceiling, `q` skips its push silently. The corresponding `Q` still pops a stored entry, changing the enclosing scope. Form interpretation also shares the stack and marked-content state with its caller while restoring only the graphics state and text matrices after interpretation. An unbalanced form can therefore consume or retain the caller's stack entries. Report the exhausted depth as a structured limit outcome and isolate form-local stack ownership during recovery. [Stack dispatch](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L347) · [Form save and restore](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L1013)

### P3A-PDF-TEXT-011 — Inline image scanning can resume PDF syntax at the wrong byte

**Confirmed scanner limitation, medium compatibility risk.** `SkipInlineImage` finds `ID` as two consecutive bytes even inside a parameter token. It then picks the first delimited `EI` without consulting a trustworthy payload boundary. A content stream containing those byte sequences in normal names or sampled data can resume token interpretation at an unrelated location. Tokenize the parameter dictionary, constrain the payload scan by size or filter where available, and retain bounded recovery when the stream ends early. [Scan](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L1080) · [Parameter parser](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L1454) · [Existing basic case](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfTextExtractionTests.cs#L442)

### P3A-PDF-TEXT-012 — PDF table merge expansion can overwrite an earlier cell's covered positions

**Confirmed by source, medium structural impact.** `PdfTableGrid.Merge` checks `taken` only when choosing the next anchor, then extends right and down without checking occupancy. A later horizontal span can enter a column already covered by an earlier vertical span and replace its anchor. The projector assumes a single coherent `AnchorAt` result per position. Require each proposed rectangle to claim only free positions and guard the ambiguous partial-rule case. The same grid also assigns an exact internal boundary to the first matching band, although `CellAt` documents the band below and to the right. Confirm edge and corner cases without changing the overall geometric tolerance. [Table merge](../../../../src/Broiler.Documents.Pdf/Text/PdfTableGrid.cs#L1299) · [Band selection](../../../../src/Broiler.Documents.Pdf/Text/PdfTableGrid.cs#L387) · [Projector consumer](../../../../src/Broiler.Documents.Pdf/Text/PdfTableProjector.cs#L355)

### P3A-PDF-TEXT-013 — An omitted PDF image can exhaust the shared decoded-byte allowance

**Confirmed by source, medium reliability.** `Project` catches a decoded-byte limit exception and declines the image. `PdfWorkBudget.ChargeDecodedBytes` increments the shared counter before checking the limit. After a failed charge, later page or form content can still fail on its next regular decode. Optional image work also contributes to the shared work counter. Use an atomic reservation or a bounded optional-work allowance so a declined projection leaves content budget available. Verify a small read budget and later independent text after an omitted image. [Image projection](../../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs#L2022) · [Budget mutation](../../../../src/Broiler.Documents.Pdf/PdfWorkBudget.cs#L65) · [Filter continuation](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L171)

### P3A-PDF-TEXT-014 — Link projection operates on complete text fragments

**Confirmed granularity, medium compatibility risk.** `PdfAnnotationReader` admits the URI and retains the annotation rectangle, then `PdfReadingOrder.StyleFor` tests only the fragment midpoint. A link covering one part of a continuous text fragment can be omitted or attached to every character in that fragment. Preserve narrower geometry where the annotation covers only part of a run and verify links over part of a text show operation and rotated pages. URI admission remains in the existing policy. [Annotation projection](../../../../src/Broiler.Documents.Pdf/Text/PdfLinkRegion.cs#L194) · [Midpoint match](../../../../src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs#L1038)

### P3A-PDF-TEXT-015 — PDF line assembly repeatedly concatenates equal-style spans

**Confirmed algorithm, medium potential allocation impact.** `PdfReadingOrder.Merge` creates a new string from the growing merged span on every equal-style fragment, before the paragraph-level copies in P3A-PDF-TEXT-007. Tagged items that are merged on one line also recheck the cumulative fragment list. Measure highly fragmented pages and incremental tagged content, then combine consecutive spans in one pass while retaining style equality and reading order. [Span merge](../../../../src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs#L1019) · [Declared-order merge](../../../../src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs#L389)

## Verification and priorities

The existing Release PDF test assembly passed 788 tests via direct xUnit, with zero errors, failures, skips, or tests left unrun. Source traces covered the normal reader, writer, shared model, filter pipeline, and resource limits. New findings are verified by source. A fresh build, external viewer compatibility, and measured allocation/cancellation impact remain outside this result. [PDF test project](../../../../src/tests/Broiler.Documents.Pdf.Tests/Broiler.Documents.Pdf.Tests.csproj)

Prioritize ActualText scope and CMap work accounting, followed by paragraph and image budget enforcement. Address the text, font, and table fidelity defects with cases that inspect the resulting model and diagnostics. Measure the projection and assembly costs before changing their algorithms.

The Phase 2.5 namespace fix resolves the tally's call to `PdfImageSamples.SampleBytes`. The shared helper, its projection caller and the tally path were inspected in this work unit. The Phase 1 report's embedded font-reader distinction remains relevant to its composition boundary. [Phase 2.5](../handover-verification.md#phase-25-build-stabilization) · [PDF Phase 1 report](pdf-subsystem-report.md) · [Tally caller](../../../../src/Broiler.Documents.Pdf/PdfFeatureTally.cs#L1429)


