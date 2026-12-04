# Phase 3A PDF Filters and Security Audit

This work unit covers the 13 runtime C# files and 3,400 source lines in the PDF filters and security directories. Supporting sources and tests are outside the ledger.

## Progress

Source coverage is complete. Every live inventory path matched one ledger row with the full inclusive line range.

## Runtime file coverage

| Runtime file | Lines at inventory | Inspected ranges | Inspection evidence |
|---|---:|---|---|
| `src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs` | 329 | 1–329 | Read all four built-in filter decoders, output-limit and malformed-data branches, fallback and cancellation handling. |
| `src/Broiler.Documents.Pdf/Filters/IPdfStreamFilter.cs` | 232 | 1–232 | Read extension contract, absolute and ratio ceiling arithmetic, parameter types and result envelope. |
| `src/Broiler.Documents.Pdf/Filters/LzwDecodeFilter.cs` | 237 | 1–237 | Read width transitions, clear/end codes, prefix-table expansion and cancellation/budget checks. |
| `src/Broiler.Documents.Pdf/Filters/PdfFilterNames.cs` | 84 | 1–84 | Read canonical aliases, known filter and image-stage classification and diagnostic mapping. |
| `src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs` | 393 | 1–393 | Read filter lookup, metadata and array alignment, stage ceilings, optional nested parameters, predictor routing and byte charging. |
| `src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs` | 262 | 1–262 | Read row-size validation and TIFF/PNG reverse paths, packed sample arithmetic, stride and row-filter reconstruction. |
| `src/Broiler.Documents.Pdf/Security/IPdfRecipientDecryptor.cs` | 64 | 1–64 | Read the public CMS composition contract, refusal behavior and resource/cancellation envelope. |
| `src/Broiler.Documents.Pdf/Security/PdfDecryptor.cs` | 397 | 1–397 | Read object traversal, stream/string key selection, crypt filter removal, metadata compatibility and legacy cipher processing. |
| `src/Broiler.Documents.Pdf/Security/PdfPasswordEncoding.cs` | 196 | 1–196 | Read legacy encoding candidate order, shared tables, normalization, truncation and deduplication. |
| `src/Broiler.Documents.Pdf/Security/PdfPublicKeySecurityHandler.cs` | 294 | 1–294 | Read certificate filter selection and usability, recipient ordering and attempt limits, permission interpretation, and digest derivation. |
| `src/Broiler.Documents.Pdf/Security/PdfSecurity.cs` | 574 | 1–574 | Read security handler dispatch, revision and key validation, authentication order, permission policy, crypt-filter routing and diagnostics. |
| `src/Broiler.Documents.Pdf/Security/PdfStandardSecurityHandler.cs` | 286 | 1–286 | Read revision 2–4 password verification and key derivation, revision 6 verification and AES/hash loop, permission-record validation and allocations. |
| `src/Broiler.Documents.Pdf/Security/Rc4.cs` | 52 | 1–52 | Read bounded key scheduling, per-call permutation and byte transform; traced legacy read-only usage. |

## Findings

### P3A-PDF-FILT-001 — Revision 6 permission handling trusts an unverified permission field

**Confirmed policy gap by source, high.** After successful password authentication, `OpenStandard` derives user grants from the standalone permission field. A valid sealed permissions record narrows the grant on disagreement, but the missing or invalid record branch retains the unverified grant. `PdfReader.ReadCore` then uses the result to decide whether extraction is permitted. Require validated permissions for restricted access or adopt a conservative compatibility rule. Verify valid, absent, and invalid sealed records for both owner and user reads. The existing tampering test covers disagreement between two available records. [Permission decision](../../../../src/Broiler.Documents.Pdf/Security/PdfSecurity.cs#L207) · [Permissions block reader](../../../../src/Broiler.Documents.Pdf/Security/PdfStandardSecurityHandler.cs#L210) · [Extraction gate](../../../../src/Broiler.Documents.Pdf/PdfReader.cs#L105) · [Existing disagreement test](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfDecryptionTests.cs#L222)

### P3A-PDF-FILT-002 — Filter byte ceilings can be stale after nested parameter decoding

**Confirmed by source, high potential reliability impact.** `DecodeCore` computes the remaining ceiling before `ToParameters` recursively decodes stream-valued parameters. That nested decode spends the shared budget. The outer stage still receives the earlier, larger ceiling and may allocate output before the final charge rejects it. Recalculate stage headroom after typed parameter materialization. Verify nested input, small remaining headroom, and cancellation without changing successful parameter alignment. [Stage setup](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L171) · [Nested decode](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L360) · [Shared budget contract](../../../adr/0009-pdf-security-resources-and-privacy.md#decision)

### P3A-PDF-FILT-003 — Invalid filter entries are silently omitted and can shift DecodeParms

**Confirmed by source, medium.** `ReadFilterNames` skips non-name entries in the filter array. `ReadDecodeParms` retains the original parameter positions. Remaining filters can receive the wrong stage parameters, and a malformed filter value can be treated as a raw stream. The same pipeline reads xref, object, content and image streams. Validate stage shape before processing and keep one parameter position per declared filter. Verify malformed and well-formed chain behavior through structural and content reads. [Filter names](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L290) · [Parameter positions](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L318) · [Structural caller](../../../../src/Broiler.Documents.Pdf/Structure/PdfObjectStore.cs#L457)

### P3A-PDF-FILT-004 — PNG prediction computes packed-pixel stride using truncating division

**Confirmed by source, medium image fidelity.** `TryReverse` rounds total row bits up to bytes and rounds bits per pixel down for the left-neighbor offset. For supported packed component combinations above eight bits that do not fill whole bytes, Sub, Average, and Paeth therefore read the wrong previous byte. Round the byte offset consistently and verify packed multi-component rows with a reference vector. The existing PNG tests exercise three components at eight bits each. [Stride](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L66) · [Neighbor reads](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L209) · [Existing tests](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfPredictorTests.cs#L68)

### P3A-PDF-FILT-005 — Predictor validation accepts incomplete rows and undefined selectors

**Confirmed by source, medium.** TIFF prediction clones the entire array and processes only whole rows, leaving a partial tail predicted. PNG prediction silently drops a partial final row and sends any selector at or above 10 to the PNG path. This contradicts the method's whole-row validation contract and documented supported selector set. Define and report malformed row recovery consistently and verify partial TIFF and PNG rows, unknown selectors, exact rows, and empty input. [Dispatch](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L27) · [TIFF rows](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L111) · [PNG rows](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L179)

### P3A-PDF-FILT-006 — Raw streams bypass aggregate decoded-byte charging

**Confirmed accounting discrepancy, medium potential resource impact.** When no filter is named, `DecodeCore` returns raw data without checking the remaining decoded-byte ceiling or charging the stream. `PdfObjectStore` still bounds raw input and individual streams. Repeated decoding or use of unfiltered streams is outside the contract that the decoded ceiling covers all streams. Define ownership and whether repeated consumption requires a new charge, then test equivalent raw and filtered documents at a small budget. [Pipeline](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L122) · [Stream loading cap](../../../../src/Broiler.Documents.Pdf/Structure/PdfObjectStore.cs#L1088) · [Limit contract](../../../../src/Broiler.Documents.Pdf/PdfLimits.cs#L93)

### P3A-PDF-FILT-007 — ASCIIHex can refuse an output that fits its ceiling

**Confirmed by source, low compatibility impact.** The decoder uses the length of the entire encoded input plus a bias to decide whether to proceed. Terminators, whitespace and unused trailing bytes are counted as though they contributed hex digits. A valid stream can be refused under a tight byte ceiling despite its decoded output fitting. Perform validated counting or check capacity as decoded bytes are appended. Cover exact-budget output, a padded final nibble and normal whitespace. [Precheck and decoding](../../../../src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs#L134) · [Existing terminator test](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfFilterTests.cs#L82)

### P3A-PDF-FILT-008 — ASCII85 final partial-group padding omits the overflow check

**Confirmed by source, low malformed-input fidelity.** The main digit accumulation rejects a group that exceeds 32 bits. The final partial group adds its padding in unchecked `uint` arithmetic and can wrap to an apparently successful decoded value. The terminator scan also stops at the tilde without validating its closing marker. Apply equivalent validation to the final group and distinguish supported compatibility tolerances from malformed-data recovery. [Full group check](../../../../src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs#L209) · [Partial group](../../../../src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs#L246)

### P3A-PDF-FILT-009 — Cancellation is absent inside several bounded decode and authentication loops

**Confirmed by source, medium responsiveness risk.** The pipeline checks cancellation before a stage, and Flate and LZW poll inside their main loops. ASCII hex, ASCII85, RunLength and TIFF/PNG predictor loops perform their whole stage without polling. Revision 6 authentication charges work for each round but does not check cancellation inside that loop. Add measured checkpoints at coarse intervals before expensive work and preserve existing cancelled-result semantics. [Built-in filters](../../../../src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs#L148) · [Predictor loops](../../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs#L115) · [Authentication loop](../../../../src/Broiler.Documents.Pdf/Security/PdfStandardSecurityHandler.cs#L232) · [Reader cancellation result](../../../../src/Broiler.Documents.Pdf/PdfReader.cs#L55)

### P3A-PDF-FILT-010 — AESV2 key validation omits embedded and explicitly selected crypt filters

**Confirmed by source, medium reliability.** Standard-handler key-length selection checks default string and stream filters for AESV2, while the same file key is installed for other named filters and the embedded-file filter. Inconsistent encryption dictionaries can therefore reach the runtime AES provider with an invalid key size. The reader catches limit and cancellation exceptions and has no cryptographic exception boundary here. Validate key compatibility for all usable crypt filters before opening and surface malformed object failures through normal diagnostics. [Standard filter binding](../../../../src/Broiler.Documents.Pdf/Security/PdfSecurity.cs#L234) · [Length choice](../../../../src/Broiler.Documents.Pdf/Security/PdfSecurity.cs#L375) · [AES call](../../../../src/Broiler.Documents.Pdf/Security/PdfDecryptor.cs#L362) · [Reader boundary](../../../../src/Broiler.Documents.Pdf/PdfReader.cs#L45)

### P3A-PDF-FILT-011 — Filter extension failures escape the PDF read boundary

**Confirmed boundary gap, medium potential reliability impact.** `DecodeCore` invokes a composed filter without an exception boundary. The public composition accepts caller-supplied filters and the main reader handles limit and cancellation exceptions only. A decoder that throws an ordinary parsing exception can abort a read without a structured result, unlike the composed recipient, profile and font readers. Define the fault boundary for extension decoders and verify ordinary exception handling while preserving cancellation and fatal exceptions. [Decode call](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L192) · [Public composition](../../../../src/Broiler.Documents.Pdf/PdfCodecServices.cs#L142) · [Reader boundary](../../../../src/Broiler.Documents.Pdf/PdfReader.cs#L45) · [Recipient boundary](../../../../src/Broiler.Documents.Pdf/Security/PdfPublicKeySecurityHandler.cs#L229)

### P3A-PDF-FILT-012 — Unknown filter names appear verbatim in diagnostics

**Confirmed by source, low privacy impact.** `DecodeCore` interpolates the entire document-provided name of an unknown filter in the failure it returns. The PDF ADR calls for content-free diagnostics by default. Use an allowlisted construct description for known filters and a fixed description for unknown values. Verify the emitted diagnostic has the stable code without untrusted label text. [Diagnostic construction](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L138) · [ADR](../../../adr/0009-pdf-security-resources-and-privacy.md#decision)

## Verification and priorities

The live inventory matched 13 unique ledger paths covering 3,400 source lines. Filters comprise 6 files and 1,537 lines. Security comprises 7 files and 1,863 lines. The existing Release PDF assembly ran through xUnit and passed all 788 tests with zero errors, failures, skips, or tests left unrun. Findings are supported by source inspection and caller tracing. A fresh build, independent producer interoperability, and allocation and cancellation measurements remain unverified. Public-key interoperability in particular relies on the existing self-generated CMS fixtures. [PDF tests](../../../../src/tests/Broiler.Documents.Pdf.Tests/Broiler.Documents.Pdf.Tests.csproj) · [Certificate tests](../../../../src/tests/Broiler.Documents.Pdf.Tests/PdfPublicKeyDecryptionTests.cs#L39)

Prioritize the permissions decision and nested decode budget. Then address malformed filter and predictor handling, key validation, cancellation, and extension isolation. Preserve the documented compatibility decisions for legacy password encodings and approved filter families.

Phase 2 already consolidated filter name extraction, packed sample reads, sample-byte calculation and crypt filter key-length normalization. The current pipeline and certificate caller use those shared implementations. The sample-byte caller bounds dimensions, components and bit depth before its calculation. The remaining findings concern the callers' policies and validation. [Phase 1 PDF report](pdf-subsystem-report.md) · [Shared sample count](../../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs#L238) · [Shared key length](../../../../src/Broiler.Documents.Pdf/Security/PdfSecurity.cs#L408)

