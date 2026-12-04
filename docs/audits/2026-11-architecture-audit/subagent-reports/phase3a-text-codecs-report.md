# Phase 3A Text Codecs Audit

This work unit covers the 35 runtime C# files under `Broiler.Documents.Html`, `Broiler.Documents.Markdown`, and `Broiler.Documents.Rtf`. The inventory was reconciled with `rg --files`; the table records the actual source ranges inspected. Project files, Core types, and tests are supporting evidence.

## Progress

Source coverage is complete. The live inventory contains 35 files and 13,658 lines. HTML accounts for 8 files and 3,590 lines, Markdown for 6 files and 1,180 lines, and RTF for 21 files and 8,888 lines. Every inventory path matched exactly one inspected ledger row of the same line count. No rows remain pending.

## Runtime file coverage

| Runtime file | Lines at inventory | Inspected ranges | Inspection evidence |
|---|---:|---|---|
| `src/Broiler.Documents.Html/HtmlCss.cs` | 388 | 1–388 | Declaration delimiter, nested block and formatter behavior checked against stylesheet/page consumers. |
| `src/Broiler.Documents.Html/HtmlDocumentCodec.cs` | 144 | 1–144 | Probe prefix variants, stream limits, read/write validation and codec entry points traced. |
| `src/Broiler.Documents.Html/HtmlPage.cs` | 345 | 1–345 | Page rule selection, named/absolute dimensions, first rule policy and margin expansion inspected. |
| `src/Broiler.Documents.Html/HtmlPageBackground.cs` | 108 | 1–108 | Image source resolution, raw byte checks, resource admission and tiling geometry inspected. |
| `src/Broiler.Documents.Html/HtmlReader.cs` | 1651 | 1–1651 | Parse and model walk, notes/running content, table flattening, CSS, links, resource admission and paragraph builder inspected. |
| `src/Broiler.Documents.Html/HtmlReadOptions.cs` | 12 | 1–12 | Host image resolver and inherited policy/limits examined. |
| `src/Broiler.Documents.Html/HtmlStyleSheet.cs` | 261 | 1–261 | Selector assignment, ancestor matching, cascade application and scanner helpers inspected. |
| `src/Broiler.Documents.Html/HtmlWriter.cs` | 681 | 1–681 | DOM construction, revision/list/table conversion, note serialization, image display/permissions and CSS escaping inspected. |
| `src/Broiler.Documents.Markdown/MarkdownDocumentBuilder.cs` | 53 | 1–53 | Paragraph/run truncation, insertion and diagnostic deduplication inspected. |
| `src/Broiler.Documents.Markdown/MarkdownDocumentCodec.cs` | 136 | 1–136 | Probe confidence, bounded stream read and accepted option types inspected. |
| `src/Broiler.Documents.Markdown/MarkdownInlineParser.cs` | 290 | 1–290 | Style delimiters, links, note resolution, data URI admission and shorthand branches inspected. |
| `src/Broiler.Documents.Markdown/MarkdownReader.cs` | 344 | 1–344 | Block pass, footnote prepass, fenced code, line joining and UTF-8 decoding inspected. |
| `src/Broiler.Documents.Markdown/MarkdownSegment.cs` | 5 | 1–5 | Segment value type inspected at reader/writer boundary. |
| `src/Broiler.Documents.Markdown/MarkdownWriter.cs` | 352 | 1–352 | Deterministic output, escaping, metadata and style losses, notes and image destination format inspected. |
| `src/Broiler.Documents.Rtf/RtfCodePage.cs` | 94 | 1–94 | Read both global caches, charset/suffix callers, single-byte maps and double-byte classifiers. |
| `src/Broiler.Documents.Rtf/RtfColorTable.cs` | 22 | 1–22 | Ordered auto and bounds-safe color indexing inspected against reader consumers. |
| `src/Broiler.Documents.Rtf/RtfDateTime.cs` | 50 | 1–50 | Inspected packed revision timestamp field ranges and UTC conversion. |
| `src/Broiler.Documents.Rtf/RtfDestination.cs` | 96 | 1–96 | Read destination enum and matched it to worker routing. |
| `src/Broiler.Documents.Rtf/RtfDocumentCodec.cs` | 95 | 1–95 | Read prefix matching, typed options, bounded read, write and public tokenization forwarding. |
| `src/Broiler.Documents.Rtf/RtfFontTable.cs` | 72 | 1–72 | Read index lookups, fallback family and code-page precedence. |
| `src/Broiler.Documents.Rtf/RtfFrame.cs` | 93 | 1–93 | Read all position/reference enums and the frame presence predicate. |
| `src/Broiler.Documents.Rtf/RtfLegacyDrawing.cs` | 113 | 1–113 | Read shape property collection, points and absolute geometry conversion. |
| `src/Broiler.Documents.Rtf/RtfLists.cs` | 780 | 1–780 | Read legacy and modern list destinations, cached marker parsing, NFC mappings, Unicode fallback, level overrides, label lengths, and placeholder construction. |
| `src/Broiler.Documents.Rtf/RtfOptions.cs` | 52 | 1–52 | Read specialized defaults and compared with stream/request entry points. |
| `src/Broiler.Documents.Rtf/RtfPageBorders.cs` | 183 | 1–183 | Read page side state, shared border transfer and inset calculation. |
| `src/Broiler.Documents.Rtf/RtfReader.cs` | 4077 | 1–4077 | Read in seven contiguous ranges through EOF, including token routing, fields, notes, code pages, geometry, resources, limits and accumulators. |
| `src/Broiler.Documents.Rtf/RtfShapeGroups.cs` | 244 | 1–244 | Read token-tree traversal, ignored destinations, grouped frame/rotation transformations, z-ordering, numeric bounds, and fallback preservation. |
| `src/Broiler.Documents.Rtf/RtfStyleSheet.cs` | 409 | 1–409 | Read resource and Writer-default resolution, explicit-style reset masks, recursive paragraph/character parent traversal and cycle protection, and final model formatting. |
| `src/Broiler.Documents.Rtf/RtfTableBuilder.cs` | 677 | 1–677 | Read row-state lifetime, floating table and row properties, shared border handling, grid edge arithmetic, horizontal and vertical merges, and model-cell construction. |
| `src/Broiler.Documents.Rtf/RtfToken.cs` | 73 | 1–73 | Read token factories, binary ownership representation and formatting. |
| `src/Broiler.Documents.Rtf/RtfTokenizer.cs` | 221 | 1–221 | Read raw byte loop, depth/document/binary caps, chunked text, signed parameter saturation, hex recovery, and buffer-to-token conversion. |
| `src/Broiler.Documents.Rtf/RtfTokenizeResult.cs` | 30 | 1–30 | Read token list and diagnostic snapshot ownership. |
| `src/Broiler.Documents.Rtf/RtfTokenType.cs` | 26 | 1–26 | Read full lexer/semantic token kind contract. |
| `src/Broiler.Documents.Rtf/RtfWriteLists.cs` | 188 | 1–188 | Read flow-scoped list IDs and restarts, character style IDs, list table registration, native marker checks, and template encoding. |
| `src/Broiler.Documents.Rtf/RtfWriter.cs` | 1293 | 1–1293 | Read write entry and buffers, resource collecting and flow boundaries, table and shape layout, list and note emission, styled field/link/text handling, PNG/JPEG transfer, Unicode escaping, and final serialization. |

## Findings

### P3A-TEXT-001 — HTML and Markdown roundtrips turn automatic notes into fixed labels

**Confirmed by source, medium.** Both readers construct `DocumentNote` with a label in `CustomMark`. Both writers derive citation labels with `NoteNumberer`, which returns `CustomMark` without incrementing automatic numbering. Subsequent edits cannot renumber those notes normally. The formats also demote endnotes to footnotes as a documented limitation. The existing Markdown test asserts a fixed mark of `"1"` for an imported numeric label. Preserve note identity and automatic labels wherever private roundtrip markup can distinguish them, and verify `CustomMark` and renumbering after an edit. Gemini's CLI comparison blind spot means equal CLI comparison results cannot verify these properties. [HTML reader](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L302) · [Markdown reader](../../../../src/Broiler.Documents.Markdown/MarkdownReader.cs#L216) · [Markdown test](../../../../src/tests/Broiler.Documents.Markdown.Tests/MarkdownReaderTests.cs#L151) · [Numberer](../../../../../Broiler.Documents/src/Broiler.Documents.Model/DocumentNote.cs#L257) · [Gemini report](rtf-html-markdown-cli-report.md#candidate-6-footnote--endnote-numbering--round-trip-bugs-html-markdown-rtf-cli-vs-core-documentnote--notenumberer)


### P3A-TEXT-002 — Markdown footnote extraction removes literal lines from fenced code

**Confirmed in the Release CLI, medium.** `Read` extracts footnotes before tracking fenced code, and skips those line indices before examining `inFence`. A fenced block with the literal line `[^n]: exact code` dumps empty and exits 0. Recognize definitions only in eligible block contexts and check that literal code survives. [Read pipeline](../../../../src/Broiler.Documents.Markdown/MarkdownReader.cs#L28) · [Definition prepass](../../../../src/Broiler.Documents.Markdown/MarkdownReader.cs#L157)


### P3A-TEXT-003 — HTML footnote heuristics absorb unrelated body text

**Confirmed in the Release CLI, high for silent prose loss.** `FindCandidateCitations` collects ordinary superscripts. `ExtractFootnotes` treats subsequent elements as note content when the first paragraph after a rule resembles a note label. `A` with superscript `2`, a rule, and paragraphs `2 Apples` and `Conclusion` imports as `A2` in the body text projection and exits 0. The semantic scan also marks any class containing `footnote` as a container, including `footnote-ref` citation anchors. Match associated references and definitions and verify body and note content separately. [Extraction](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L257) · [Candidate scan](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L404) · [Body walk](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L498)


### P3A-TEXT-004 — HTML whitespace boundary trimming removes nonbreaking spaces

**Confirmed in the Release CLI, medium.** `NormalizeText` applies the CSS whitespace set, then `AppendText` applies Unicode `TrimStart` and `char.IsWhiteSpace` at run boundaries. `<p>&nbsp;Title</p>` dumps as `Title`. Use the HTML whitespace set at both stages and verify U+00A0 at paragraph and DOM node boundaries. [Boundary trim](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1495) · [Whitespace set](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1620) · [Existing entity tests](../../../../src/tests/Broiler.Documents.Html.Tests/HtmlEntityDecodingTests.cs)


### P3A-TEXT-005 — HTML export makes automatic image axes explicit

**Confirmed in Phase 2.5, medium.** `HtmlWriter.CreateImageElement` serializes both axes from `TryGetDisplaySize` and `HtmlReader.TryParseImageDimensions` reads these declarations as stated dimensions. The phase assessment measured `40.5 × 24 pt` with `54 × 32 px` embedded. Preserve each stated axis on export and leave the automatic axes to HTML/CSS. [Writer](../../../../src/Broiler.Documents.Html/HtmlWriter.cs#L483) · [Reader](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1345) · [Phase 2.5 assessment](../handover-verification.md#final-assessment-of-markdown-image-roundtrips)


### P3A-TEXT-006 — Markdown heading parsing drops terminal hash characters

**Confirmed in the Release CLI, medium.** `TryParseHeading` removes every terminal `#` after trimming, and `# C#` dumps as `C`. Separate a closing marker sequence from attached literal text. [Heading parser](../../../../src/Broiler.Documents.Markdown/MarkdownReader.cs#L259)


### P3A-TEXT-007 — HTML percentage image sizes are based on the default page

**Confirmed by source, medium.** `TryParseImageDimensions` always computes its percentage base from A4, even though `Read` can set a different page from the same document. An image whose width is described as a percentage of the page text area receives the same model size under a narrower or wider `@page`. Resolve the actual geometry before import, define the containing-block scope, and verify differing page widths and margins. [HTML root](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L121) · [Percentage base](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1345)


### P3A-TEXT-008 — RTF coordinate arithmetic can wrap before point conversion

**Confirmed arithmetic defect by source, medium.** `BuildPageGeometry` adds margins and gutter as signed `int` values before dividing by `20d`. `RtfTableBuilder.BuildGrid` likewise subtracts two signed endpoints before widening, so individually accepted increasing endpoints can yield a negative column width. The tokenizer clamps the parameter magnitude to `int.MaxValue`, so an input control word cannot reach the `Math.Abs(int.MinValue)` exception. Widen before combining coordinates and check supported geometry after conversion. [Tokenizer parameter bound](../../../../src/Broiler.Documents.Rtf/RtfTokenizer.cs#L144) · [Page assembly](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L2407) · [Grid widths](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L490)


### P3A-TEXT-009 — RTF does not return the metadata collected from its info group

**Confirmed by source, medium.** `Worker.HandleControlWord` and `HandleText` collect title, author and subject, which `ResolveFieldFallback` can use for visible fields. `Worker.Run` returns the document and resource context without metadata. The writer currently reports all stated metadata as unsupported. Check Unicode dispatch for the info destinations when wiring the read result, then verify structured metadata and fallback field text independently. [Result](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L573) · [Info handling](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L1020) · [Field consumer](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L3617) · [Writer](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L48) · [Handover](../handover-verification.md#4-outstanding-findings-and-validation-limits)


### P3A-TEXT-010 — RTF bitmap source sizes are omitted

**Confirmed in Phase 2.5, medium compatibility risk.** `RtfWriter.WritePicture` emits display goals when it can resolve the display size and omits the bitmap's source pixel controls. `RtfReader.ReadPicture` checks data signatures and uses goals and scale for display. The Phase 2.5 independent LibreOffice checks show different physical sizes when goals are omitted. Supply the required pixel fields from the supported resources and verify Word and LibreOffice before updating the corpus record. [RTF writer](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L1143) · [RTF reader](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L2651) · [Phase 2.5 assessment](../handover-verification.md#final-assessment-of-markdown-image-roundtrips)


### P3A-TEXT-011 — HTML and Markdown can allocate image data before enforcing the binary budget

**Confirmed ordering, medium memory risk.** Both inline image reads call `DataUriParser.TryParse` before comparing the result to `MaxBinBytes`. HTML background handling follows the same order. The parser allocates its output with `Convert.FromBase64String` or `Encoding.UTF8.GetBytes` and takes no limit. The document byte budget bounds the source, while a narrower binary budget cannot avoid the allocation. Apply a decoded-size bound before allocating the payload. [Markdown inline parser](../../../../src/Broiler.Documents.Markdown/MarkdownInlineParser.cs#L88) · [HTML inline read](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1278) · [Background read](../../../../src/Broiler.Documents.Html/HtmlPageBackground.cs#L43) · [Shared parser](../../../../src/Shared/Resources/DataUriParser.cs)


### P3A-TEXT-012 — RTF retains unsupported code-page lookups for the process lifetime

**Confirmed source retention, medium memory risk.** `RtfCodePage.TableFor` stores the result of `BuildTable` in a static dictionary, including unsupported positive keys with null values. `Worker.HandleBodyControlWord` takes a numeric code page from the input, and read paths call `TableFor`. The dictionary is thread-safe and has unrestricted key cardinality across documents. Keep supported tables, bound negative-result caching, and verify many ordinary unsupported lookups without exceeding a fixed cache budget. [Cache](../../../../src/Broiler.Documents.Rtf/RtfCodePage.cs#L20) · [Insertion](../../../../src/Broiler.Documents.Rtf/RtfCodePage.cs#L55) · [Input path](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L1383)


### P3A-TEXT-013 — HTML stylesheet block matching duplicates the shared brace scan

**Improvement, low.** `HtmlStyleSheet.EndOfBlock` and `HtmlCss.EndOfBlock` use the same unquoted brace scan. Route both callers through the same implementation when improving its quote/escape handling. Protect common stylesheet declarations and the existing nested `@page` cases. [Stylesheet scan](../../../../src/Broiler.Documents.Html/HtmlStyleSheet.cs#L145) · [Shared scan](../../../../src/Broiler.Documents.Html/HtmlCss.cs#L326)

### P3A-TEXT-014 — RTF style inheritance repeatedly traverses unbounded parent chains

**Confirmed algorithm, high potential reliability risk.** `Worker` resolves the stylesheet at group close. `RtfStyleSheet.ResolveInheritance` starts a fresh recursive traversal for each style, and the chains are formed by style IDs across sibling groups. A visited set stops cycles within each traversal. Acyclic chains can still make call depth proportional to style count and total traversal quadratic. The token group's nesting cap does not limit that relationship. Use an iterative resolution pass with reusable resolved state and explicit cycle behavior. Compare inheritance order, Writer defaults, and style resets before and after. [Worker call](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L751) · [ResolveInheritance](../../../../src/Broiler.Documents.Rtf/RtfStyleSheet.cs#L190) · [Paragraph recursion](../../../../src/Broiler.Documents.Rtf/RtfStyleSheet.cs#L279) · [Character recursion](../../../../src/Broiler.Documents.Rtf/RtfStyleSheet.cs#L329)

### P3A-TEXT-015 — RTF vertical merges stop at two rows in the model

**Confirmed by source, medium.** `RtfTableBuilder.Finish` increments the first same-column cell above each continuation. For a three-row merge, the first continuation increments the origin to two and the second increments the first continuation. Pagination draws the origin's cell across its stored span and omits continuation cell boxes. Existing RTF coverage verifies a two-row merge. Track each active origin across consecutive rows and verify a three-row merge, neighboring independent merges, and malformed continuations. [Merge resolution](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L395) · [Two-row test](../../../../src/tests/Broiler.Documents.Rtf.Tests/RtfTableTests.cs#L230) · [Pagination](../../../../../Broiler.Documents/src/Broiler.Documents.Pagination/DocumentLayout.cs#L2949)

### P3A-TEXT-016 — RTF floating table state leaks into later tables

**Confirmed by source, medium.** The reader allocates one `RtfTableBuilder` per worker. `Finish` clears rows and paragraph indices but leaves the floating flag, anchors, coordinates, alignment, distances, and overlap. The next `trowd` resets row and cell properties only. An ordinary table after a separately terminated floating table inherits its position. Reset floating state at the end of a table while preserving position across rows of the same table. The existing positioned-table case reads a single table. [Builder lifetime](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L392) · [Table finish caller](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L3348) · [Row reset](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L90) · [Position construction](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L445) · [Existing test](../../../../src/tests/Broiler.Documents.Rtf.Tests/RtfTableTests.cs#L193)

### P3A-TEXT-017 — RTF export approximates CSS alphabetic lists with decimal

**Confirmed by source, medium fidelity loss.** HTML import maps the CSS alphabetic styles to `LowerAlphabetic` and `UpperAlphabetic`. The model renders those with a different algorithm from `LowerLetter` and `UpperLetter`. `RtfWriteLists` emits decimal for the alphabetic variants and reports `rtf.list.export`. Reassess native representation in Word and LibreOffice after the first 26 items before changing the mapping. [HTML mapping](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L590) · [Model formats](../../../../../Broiler.Documents/src/Broiler.Documents.Model/ListNumberer.cs#L251) · [RTF mapping](../../../../src/Broiler.Documents.Rtf/RtfWriteLists.cs#L156) · [Gemini analysis](rtf-html-markdown-cli-report.md#candidate-5-rtf-internal--cross-codec-overlaps)

### P3A-TEXT-018 — RTF writing repeatedly scans shape anchors and column widths

**Confirmed algorithm, medium potential performance impact.** `Write` and `WriteTable` scan the complete shape collection at every paragraph. Table output also recalculates a prefix of the same column widths for each emitted boundary. The writer retains a full `StringBuilder`, serialized string, and ASCII byte array at the destination handoff. Profile shapes, wide tables, and image-heavy output independently. Evaluate an ordered anchor lookup and per-table prefix widths if their cost is material, and measure peak memory before changing the serialization path. [Body shape search](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L153) · [Table shape search](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L643) · [Column prefix](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L688) · [Output buffering](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L163)

### P3A-TEXT-019 — Text run limits are applied before aggregation or bypassed

**Confirmed by source, medium.** The shared limit defines a maximum on a single text run. HTML truncates each normalized node and then concatenates adjacent equal-style nodes. RTF splits text at the lexer limit and recombines same-style tokens in `Worker.AppendBody`. Markdown's main builder checks segment sizes, while `BuildNoteParagraph` inserts full segments independently. Enforce the limit at construction of each final model run. Cover element boundaries, adjacent RTF text tokens, notes, and retained paragraph text. [Limit contract](../../../../../Broiler.Documents/src/Broiler.Documents/DocumentLimits.cs#L43) · [HTML append](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1495) · [HTML join](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L1594) · [RTF token split](../../../../src/Broiler.Documents.Rtf/RtfTokenizer.cs#L94) · [RTF join](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L3500) · [Markdown notes](../../../../src/Broiler.Documents.Markdown/MarkdownReader.cs#L224)

### P3A-TEXT-020 — Legacy RTF list labels use a narrower decoder than body and modern lists

**Confirmed decoder difference, medium compatibility risk.** `ReadParagraphNumbering` passes the active document code page into `ReadNumberingText`. The latter decodes each byte independently and hardcodes a fallback length of one after Unicode controls. `ReadLevelText` handles DBCS sequences and local Unicode fallback counts. The body reader already tracks active Unicode fallback length. Verify imported prefix and suffix text for legacy DBCS list labels and nondefault fallback lengths before consolidating decoders. [Legacy caller](../../../../src/Broiler.Documents.Rtf/RtfReader.cs#L477) · [Legacy decoder](../../../../src/Broiler.Documents.Rtf/RtfLists.cs#L284) · [Modern decoder](../../../../src/Broiler.Documents.Rtf/RtfLists.cs#L563) · [Gemini analysis](rtf-html-markdown-cli-report.md#candidate-5-rtf-internal--cross-codec-overlaps)

### P3A-TEXT-021 — RTF table border kinds are lost on same-format roundtrip

**Confirmed by source, medium fidelity loss.** `RtfWriter.WriteCellBorder` emits dashed, dotted, and double controls and uses the model's written width. The shared read helper stores a drawn flag, color and a width capped at 75 twips. `RtfTableBuilder.Border.ToTableBorder` constructs a solid model value. Preserve supported model kinds or report approximation. Verify each emitted kind and width clamping against the existing table- and page-border behavior. [Writer](../../../../src/Broiler.Documents.Rtf/RtfWriter.cs#L667) · [Shared border call](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L233) · [Model materialization](../../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs#L541) · [Gemini analysis](rtf-html-markdown-cli-report.md#candidate-5-rtf-internal--cross-codec-overlaps)

### P3A-TEXT-022 — HTML DOM walks have no codec-level depth budget

**Potential reliability risk, high impact if the dependency admits deep trees.** `HtmlReader.Read` checks the byte size and delegates DOM construction to `HtmlDocumentParser`. The note and body walks use recursive descent without an explicit `MaxGroupDepth` check. The dependency's available source uses a heap-based open-element stack and exposes no configurable depth option in this call. The depth admitted by the compiled package and its interaction with auxiliary DOM traversals remain unmeasured. Verify the dependency version and a bounded traversal strategy or enforce a configurable limit before descending. [HTML entry](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L28) · [Text walk](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L181) · [Note walk](../../../../src/Broiler.Documents.Html/HtmlReader.cs#L427) · [DOM dependency](../../../../src/Broiler.Documents.Html/Broiler.Documents.Html.csproj#L17) · [Available DOM source](../../../../../Broiler.DOM/Broiler.Dom.Html/HtmlDocumentParser.cs#L364)

## Handover reconciliation

- The recovered Gemini text report includes the CLI and uses the Phase 1 inventory. The current Phase 3A work unit scopes HTML, Markdown and RTF to their live runtime files. Shared linked sources and CLI were used as evidence where relevant.
- The shared `DataUriParser` and linked WMF rasterizer are present. RTF reader delegates line spacing and style application to `RtfStyleSheet`, and table border parsing delegates to `RtfPageBorders`. The inherited concerns over binary allocation, border fidelity, and list decoding remain in P3A-TEXT-011, P3A-TEXT-020 and P3A-TEXT-021.
- Phase 2.5's HTML result remains a declared-size fidelity regression. RTF's display-goal decision remains open pending broader compatibility verification. The source-pixel omission is independently visible in the writer. The inherited corpus and golden records remain intact. [Gemini report](rtf-html-markdown-cli-report.md) · [Phase 2.5](../handover-verification.md#final-assessment-of-markdown-image-roundtrips)

## Verification and priority

The existing Release assemblies ran directly through xUnit and returned exit code 0. HTML passed 254 tests, Markdown 61, and RTF 834, for 1,149 total with zero errors, failures, skips, or tests left unrun. The existing Release CLI independently reproduced P3A-TEXT-002, P3A-TEXT-003, P3A-TEXT-004 and P3A-TEXT-006 using temporary inputs. This source audit uses those built artifacts and does not establish fresh Release build, complete subsystem regression, or cross-application compatibility results. [HTML suite](../../../../src/tests/Broiler.Documents.Html.Tests/Broiler.Documents.Html.Tests.csproj) · [Markdown suite](../../../../src/tests/Broiler.Documents.Markdown.Tests/Broiler.Documents.Markdown.Tests.csproj) · [RTF suite](../../../../src/tests/Broiler.Documents.Rtf.Tests/Broiler.Documents.Rtf.Tests.csproj)

1. Prioritize confirmed silent prose loss in P3A-TEXT-003 and reliability exposure in P3A-TEXT-014. Validate the HTML depth dependency in P3A-TEXT-022 before assigning a confirmed impact.
2. Correct literal text, note semantics, table merge and positioning state, configured limit enforcement, and geometry arithmetic. Tie each remediation to a targeted test of the model or diagnostics.
3. Verify cross-application image sizing, native list representation, and RTF border compatibility before changing golden expectations. Keep measurable writer performance work and parser refactoring behind correctness changes.



