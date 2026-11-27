# Legacy Office preview fixtures

The matrices below define the initial M1–M4 evidence. The [XLS scope](../notes/xls.md),
[DOC scope](../notes/doc.md) and [routing decision](../adr/0018-legacy-office-read-preview.md)
set the expected outcomes. The two pilot files were generated and reopened
locally to verify the oracle workflow and detection premise.

## Provenance and comparison

| Fixture kind | Producer and export filter | What to record |
|---|---|---|
| Authored binary structure | Repository test generator and its source revision. The generator emits the bytes directly. | Case ID, recipe, version markers, SHA-256 of the generated input, expected route, read status and normalized assertions. Given the same generator revision and parameters, the digest repeats. |
| Independently generated Office document | Headless LibreOffice Writer or Calc, using the exact legacy filter under an isolated profile. | Tool version/build, reference image identity where applicable, input recipe and digest, input filter when forced, export filter, output digest and observed binary versions. Record diagnostic codes and semantic or layout assertions separately from the bytes. |
| Other producer or externally supplied document | Write down the producing application, build and save filter when known. An approved entry is needed for any third-party fixture admitted to the corpus. | Source, licence and approved use, input SHA-256, format markers, expected behavior and reviewer record. Keep observations made on locally authored files separate from redistributed samples. |

Build structural fixtures independently of the two codecs and their eventual
writers. Regenerate the independently produced corpus from project-authored
recipes and the pinned reference environment. Digest the exact files used in a
run. A deliberately changed generator or tool build creates a new reference
observation. Keep any opaque office output in transient test output or the
existing approved reference-artifact path. Default unit tests run offline.
Use the existing external corpus manifest for any approved third-party input.
[Corpus guide](corpus-suite.md)
[External corpus manifest](../../tests/corpus/external-sources.json)
[Office tool register](../../tests/office/tools/manifest.json)
[Office references](office-conformance.md)

## Compound file and routing cases

| Case | Initial recipe | Expected evidence |
|---|---|---|
| CFB-01 | Valid version 3 and 4 layouts, with known root streams in regular and mini storage and an empty stream. Include sizes just below and at the mini-stream cutoff. | Bounded reads return exact bytes and lengths. Empty streams remain distinct from missing streams. |
| CFB-02 | A valid root directory beyond 4096 bytes in both layouts; include an additional directory sector and a valid extended DIFAT. | Prefix-only legacy probes remain inconclusive. Opt-in classification resolves the root identity under budget. The reader follows the full directory and correctly finds the named root streams. |
| CFB-03 | XLS whose nested storage contains `WordDocument`, DOC whose nested storage contains `Workbook`, and a compound file with only nested candidates. | Route the first two by the root payload. Reject the nested-only file as unsupported. |
| CFB-04 | Duplicate root identity names, competing XLS/DOC identities, an unrelated valid CFB, and an encrypted OOXML wrapper. | Diagnostics distinguish malformed, ambiguous, unrelated and encrypted-package outcomes. A filename or registration order cannot choose a codec for these inputs. |
| CFB-05 | Truncated header or sector, invalid or inconsistent declared chain, and broken directory references. | Both direct reads and classification fail cleanly within budget. A later valid read with the same codec instance behaves normally. |
| CFB-06 | Inputs one below, at and above configured document and classifier bounds; cancellation before reading and during a multi-sector traversal. | Correct limit or cancellation outcome, no published data, and sync/async consistency. |
| CFB-07 | Same XLS and DOC bytes with correct, swapped and absent hints, through a seekable stream, replayable memory and a non-seekable stream; repeat with reversed codec registration order and one codec omitted. | Correct automatic route wherever classifier is composed; explicit wrong format rejects. Uncomposed selection produces its capability diagnostic. Existing non-CFB routing stays available for renamed OOXML, RTF and text. |

## XLS cases

| Case | Initial recipe | Expected evidence |
|---|---|---|
| XLS-01 | Two ordinary sheets, one empty sheet, sparse rows/cells, shared and inline records, plain text beginning with an equals sign, and a styled blank. Supply narrow and wide shared strings with a continuation boundary. | Exact sheet order/names, projected table identities, addresses and text, including blank versus absent. Modern conversion keeps the literal text as text. |
| XLS-02 | NUMBER, RK, MULRK, BOOLERR, BLANK and MULBLANK plus supported row/column sizes, merged cells, alignment, colors and borders. | Cell types, values, dimensions and merged roots agree between typed and table projections. Focused authored BOOLERR cases prove Boolean and error behavior independently of office export choices. |
| XLS-03 | Calendar formats and time-only formats in 1900 and 1904 workbooks; include serials 59, 60 and 61 in the 1900 case, 1904 serial zero and fractional values. | Calendar serial zero from a 1904 workbook becomes 1462. In the 1900 system, 59 and 61 retain their dates and 60 stays numeric with a diagnostic. Time-only values retain their fraction. |
| XLS-04 | Basic arithmetic with relative and absolute same-sheet references, cached numeric/string/Boolean/error/empty results, plus absent and unsupported formula caches. Include unsupported shared, array and external expressions. | Supported formulas and cached types survive. Cache-only or missing-cache rows are `Partial`. No evaluation, link resolution or accidental formula promotion. |
| XLS-05 | Hidden and very hidden sheets, hidden rows and columns, chart/macro/dialog sheets and an inert VBA marker beside ordinary data. | Omit unprojected sheets with `Partial`; preserve hidden row/column state where supported. A workbook with no admitted worksheet is rejected. |
| XLS-06 | Older BIFF in a container or raw, BIFF8 template marker, protected globals, a malformed worksheet with verified boundaries, and a file with damaged globals. | Unsupported/protected variants reject. A bounded damaged sheet can be skipped only when a known-good sheet survives. Damaged globals reject. |
| XLS-07 | Independently produced Calc workbook with typed data and several sheets. Convert the XLS input to reference XLSX and ODS using the pinned oracle. | Compare cells by sheet and address, types where independently verified, stable display values, merges and omissions. Compare model semantics rather than print pixels. |

## DOC cases

| Case | Initial recipe | Expected evidence |
|---|---|---|
| DOC-01 | One fixture for each admitted effective FIB version. Exercise `nFibNew`, both table selectors, and a file where both table streams are present with distinguishable contents. | The effective version is used and only the selected table controls the body. |
| DOC-02 | Mixed compressed and UTF-16 pieces, including a compressed punctuation mapping, physically separated pieces, non-body text and paragraph, tab and break controls. | Exact Unicode and control boundaries in the main story, no leakage from other stories, and correct omission status. |
| DOC-03 | Character and paragraph style inheritance and direct overrides, a standard bullet and a restarted numbered list, a simple table with a verified merge, page geometry and an explicit page break. | Expected runs, paragraph styles, numbering, cell topology and page geometry survive DOCX and ODT projection. Representative layout compares under pinned fonts. |
| DOC-04 | Cached field display, an admitted hyperlink, an unadmitted link, and omitted header, note, comment and text-box stories. | Instructions and unadmitted links stay inert. Saved display is preserved. Nonempty omitted stories yield `Partial` without their text appearing in the body. |
| DOC-05 | Authored tracked edits with a known final view, static drawing and object markers, metadata and inert macro storage. | Deleted text and skipped payloads are excluded. Expected loss diagnostics and `Partial` status accompany substantive omissions. |
| DOC-06 | Older and later FIBs, template and glossary flags, encrypted/obfuscated variants, absent selected table, and broken CLX or story ranges. | Reject with the appropriate unsupported, protected or malformed outcome. Later reads remain isolated. |
| DOC-07 | Independently produced Writer document with marked formatting, list and table content, and a known page break. Include project-authored Microsoft Word samples where an appropriate producer is available. | Compare body text, ordered structure and admitted layout properties against independent text and rendered output. Record the actual effective FIB for each producer. |

For a partial case, check direct diagnostic/status output separately from the
host. CLI publication requires explicit approval, and the Writer retains the
open document when approval is declined. Assert common diagnostics for
cancellation and document size limits. For format-specific diagnostics assert
their stable identifiers once the implementation defines them.

## Pilot records

Both observations use LibreOffice `26.2.6.3`, build
`8221e31b3ac356a1623c672912a3d2b492f7e3d1` on Windows. Use headless conversion
with a separate scratch profile. Filter names follow the published table.
[LibreOffice conversion filters](https://help.libreoffice.org/latest/en-US/text/shared/guide/convertfilters.html)

| Case | Source and filters | Source SHA-256 | Generated binary SHA-256 | Observed evidence |
|---|---|---|---|---|
| LO-W | UTF-8 `html` value from the `plain-paragraphs` office corpus seed, with no appended newline. Export `doc:MS Word 97`. Reopen and export `txt:Text (encoded):UTF8`. | `3cefc43713f9244fc135e80d75df094ca546cc8ad9c3eeca0cced883fb8244c9` | `ce42a96b3ad2756a5c3095c32ccb990ffb78f7a61b1266d751d58fbcb1c56a97` | 10,752 bytes, CFB v3, directory at 9728, effective FIB `0x0101`. Reopened text matches all three seed paragraphs. |
| LO-X | Flat ODF recipe below. Force `OpenDocument Spreadsheet Flat XML`; export `xls:MS Excel 97`. Reopen and export `xlsx:Calc MS Excel 2007 XML`. | `31bbc7282df1096c834f2d4df92dc156dd4896d6a7572b1cf7bd40d0fe351d55` | `316274c7690b73f985f11eb8184b4d5467293015be0653bf3f1da79959204326` | 6,144 bytes, CFB v3, directory at 5120, BIFF `0x0600`. Reopen retains sheet order, text including `café Ω`, and numeric values 42 and 1 in the comparison XLSX. |

The binary hashes describe the generated pilot files used for these observations.
Both root directories are beyond the 4096-byte catalog prefix. The DOC seed is
tracked in the [office corpus manifest](../../tests/office/office-corpus.json).
Save the following XLS seed as UTF-8 without a BOM, with LF line endings and a
final LF. The independently generated XLSX is a comparison output and its
numeric cell representation is separate from the authored BIFF Boolean tests.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.spreadsheet">
<office:body><office:spreadsheet>
<table:table table:name="Summary"><table:table-row>
<table:table-cell office:value-type="string"><text:p>Legacy workbook</text:p></table:table-cell>
<table:table-cell office:value-type="float" office:value="42"><text:p>42</text:p></table:table-cell>
<table:table-cell office:value-type="boolean" office:boolean-value="true"><text:p>TRUE</text:p></table:table-cell>
</table:table-row></table:table>
<table:table table:name="Data"><table:table-row><table:table-cell office:value-type="string"><text:p>café Ω</text:p></table:table-cell></table:table-row></table:table>
</office:spreadsheet></office:body>
</office:document>
```

## XLS import verification

The [XLS test project](../../src/tests/Broiler.Documents.Xls.Tests/XlsCodecTests.cs)
checks the XLS cases using an independently authored BIFF8 generator. It also
runs the CLI's table extraction over the imported model and reads back the
XLSX and ODS conversions.

A second local Calc run added the OpenFormula namespace to the LO-X source,
set Summary D1 to `of:=[.B1]+2`, and added a row with `Ωabc` repeated 4,500 times
in A2 and the literal string `=SUM(A1)` in B2. Calc exported it with
`xls:MS Excel 97`. LibreOffice's reference XLSX, the Broiler XLSX, and a
LibreOffice XLSX resave of the Broiler ODS agreed on sheet order, the formula and
its saved value 44, the 18,000-character continuation text, and the literal cell.
The inputs reported omitted localized footer text and property sets.

## DOC import verification

The [DOC tests](../../src/tests/Broiler.Documents.Doc.Tests/DocCodecTests.cs)
generate their Word records and compound files independently of the reader.
They cover the four effective FIB versions and both table stream selections,
mixed noncontiguous text pieces, excluded stories, style inheritance, tab stops,
final-view revisions, field caches, links, numbering, merged cells, page
geometry, pagination and DOCX and ODT read-back.

The independent samples were generated by LibreOffice Writer 26.2.6.3
(build `8221e31b3ac356a1623c672912a3d2b492f7e3d1`) on Windows, using isolated
profiles and the `doc:MS Word 97` export filter. The first two recipes are
the exact `html` strings in the [office corpus](../../tests/office/office-corpus.json).
Each input was saved as UTF-8 without a BOM or trailing newline. The producer
wrote `0x0101` directly in `FibBase.nFib`. The other three effective versions
are covered by authored binary fixtures.

| Sample | Input SHA-256 | DOC SHA-256 |
|---|---|---|
| plain-paragraphs | `3cefc43713f9244fc135e80d75df094ca546cc8ad9c3eeCA0CCED883FB8244C9` | `ce42a96b3ad2756a5c3095c32ccb990ffb78f7a61b1266d751d58fbcb1c56a97` |
| inline-formatting | `8bdf44cb6a951022539b41031275179973d1e91fd995da8f16919c0225ae9daa` | `8135a671102266cec57374c4ca8e03028d6d2711334b46ce0cfe58d2bd2c69ac` |
| rich | `908cff46c55737d05ed39a738abc557b94b1946039181edbb917a29f196254a1` | `11811987f437b347d1187a7d030c142b863f714eaae0b17dacb25f6c44bebcb4` |

In the rich fixture, both conversions preserved the heading, emphasis,
safe link display text, labels 4 and 5, bullet, four table cell texts and the
manual page break. The DOC import warned for stripped property sets and
unmodeled visual properties. The DOCX writer returned `Success`. The ODT
writer returned `Partial` with `odt.list.indent`.

Writer's PDF exports of the source DOC and both converted files used two
landscape A4 pages. The prose used embedded Liberation Sans and Liberation
Serif. The heading, centered paragraph and page-two text matched positions
within 0.01 pt. Table text remained on one line per cell. The first cell's
text moved 0.90 pt vertically in both conversions, and the first ordered
item moved 2.45 pt horizontally in the ODT conversion. The source used a
SymbolMT bullet. The conversions used the Unicode bullet glyph.

Save this rich fixture as a single line for reproduction.

```html
<html><head><meta charset="utf-8"><style>@page {size:landscape; margin:54pt} body {font:12pt 'Liberation Serif';} h1 {font-family:'Liberation Sans'}</style></head><body><h1>Heading</h1><p style="text-align:center;margin-bottom:18pt">Alpha <b>bold</b> <i>italic</i> <u>underline</u> <s>strike</s> <a href="https://example.org/a">link</a><br>second line</p><ol start="4"><li>First</li><li>Second</li></ol><ul><li>Bullet</li></ul><table style="width:300pt"><tr><td>A1</td><td>B1</td></tr><tr><td>A2</td><td>B2</td></tr></table><p style="page-break-before:always">Next page</p></body></html>
```

## M4 release verification

The corpus suite runs the CLI over authored DOC and XLS files, including a
version 4 CFB workbook and misleading extensions. Checks cover explicit and
automatic reads, stdin, dump, sheet routing, rendering, modern conversions,
read-only destinations, and partial approval. The office suite regenerates
its inputs and reference outputs in the pinned image and logs the input and
output digests. [Office runner](office-conformance.md#legacy-office-previews)

Windows and Ubuntu each passed 5,219 unit tests with 3 skips and 4,855
executed corpus checks. Each platform passed all 16 independent office
checks. The local Windows run used LibreOffice 26.2.6.3. The Ubuntu run
used 24.2.7.2 and the Liberation font package.

Windows and Ubuntu 24.04.4 Release test runs measured in-memory reads on
.NET 10.0.15.
Values below are medians from five reads after a warm-up. Timings exclude
fixture generation and I/O. Allocations count managed bytes allocated on the
calling thread, including the projected model. These are measurements for
these fixtures.

| Fixture | Input bytes | Windows time | Windows allocated | Linux time | Linux allocated |
|---|---:|---:|---:|---:|---:|
| DOC, 10 paragraphs | 10,752 | 0.14 ms | 34,032 B | 0.21 ms | 34,032 B |
| DOC, 25,000 paragraphs | 1,870,336 | 79.21 ms | 65,588,080 B | 100.61 ms | 65,588,088 B |
| XLS, 10 rows and 2 columns | 3,072 | 0.11 ms | 89,048 B | 0.08 ms | 89,048 B |
| XLS, 6,000 rows and 2 columns | 309,760 | 66.77 ms | 32,721,456 B | 62.75 ms | 32,721,776 B |

The package check verifies library, XML documentation and symbol artifacts.
Separate empty-cache consumer projects restore DOC and XLS independently
using the local preview directory and NuGet.org for dependencies.

```powershell
./eng/pack.ps1 -Output artifacts
./eng/verify-feed.ps1 -Only Broiler.Documents.Doc
./eng/verify-feed.ps1 -Only Broiler.Documents.Xls
```

The desktop Writer checkout enables the Open filters for verification when
`BroilerLegacyOfficePreviewVersion` names a version on the configured feed.
The host reviews partial imports before replacing the document. Modern
Save As stays available. The desktop smoke runs reopened DOCX and ODT saved
from independently produced DOC and XLS files on Windows and Linux. The
Writer review tests also verified preservation of the open document on
rejection and when a partial import was declined. Default host enablement
follows release review. [Milestone](../roadmap.md#m4-read-previews-integration-and-release-checks)

## M5 export verification

Run the legacy office suite with current Release builds of the CLI and office
runner. The runner creates DOCX, ODT, XLSX and ODS references, exports them to
DOC or XLS, and reopens the binary files through LibreOffice. It compares DOC
body and table structure, lists, links, geometry and pagination, and XLS sheet
names, typed values, formulas and literal text beginning with an equals sign.
The fixtures and generated binary documents stay in the temporary workspace.

```powershell
dotnet run --project src/tests/Broiler.Documents.Office -c Release --no-build -- --legacy --report test-results/legacy-office.json
```

LibreOffice 26.2.6.3 passed all 30 checks on Windows. Word and Excel 16.0
build 20625 also opened both export fixtures for their respective formats
without repair and confirmed the supported document and workbook content.
The unit tests exercise deterministic outputs, normalized rereads, BIFF
string continuations, compound-file allocation and destination state.
The Windows verification run passed 5,228 unit tests and 4,858 corpus
checks. It also verified isolated restores of the DOC and XLS packages.

To offer the formats in desktop Writer Save As, use an export-capable
`BroilerLegacyOfficePreviewVersion` and set `BroilerDocWritePreview=true`
or `BroilerXlsWritePreview=true` for the format being verified. Save As
reuses Writer's staged replacement and review dialog for reported omissions.
Both desktop heads built with the export flags enabled. A headless Writer
smoke check saved and reopened both formats and accepted the XLS review
before publishing the result.
[Milestone](../roadmap.md#m5-legacy-export-previews)

## M6 stable release review

Review snapshot, 2026-11-27. Promotion is tracked by operation. The DOC and
XLS registers still require the project reviewer's source and wording
decisions. The local candidate retains preview wording in the packages and
CLI guides, with opt-in Open and Save As in Writer.

| Operation | Candidate contract | Release decision |
| --- | --- | --- |
| DOC read | `DocDocumentCodec` returns a `DocumentReadResult` for the documented effective Word 97–2003 versions. Material omissions use diagnostics and a partial projection. | Pending [DOC read review](../ip/doc.md). |
| DOC write | `DocDocumentCodec` writes the documented Word 97 subset and returns the shared write result. | Pending [DOC export review](../ip/doc.md). |
| XLS read | `XlsDocumentCodec.Read(Stream, ...)` returns `XlsReadResult` with a typed workbook when usable. Request-based calls can inspect the same result as `DocumentReadResult`. | Pending [XLS read review](../ip/xls.md). |
| XLS write | `XlsDocumentCodec` writes the documented BIFF8 subset. A formula reduced to its saved value produces a partial result. | Pending [XLS export review](../ip/xls.md). |

Hosts use `LegacyOfficeClassifier` for automatic CFB routing. The codec
descriptors, sync and async entry points, result types and diagnostic codes
are unchanged from the export preview. The review documents the programmatic
status and destination-state contract and retains the existing CLI and Writer
labels. [DOC limits](../notes/doc.md) [XLS limits](../notes/xls.md)
[Shared result contract](../notes/legacy-office.md#writer)

The feedback review searched the Codecs issue and pull request trackers and
organization-wide issue titles and legacy Office terms. It found no
DOC/XLS-specific consumer report that changes the preview scope. Keep older
variants, encryption and higher-fidelity features deferred until a concrete
use case is available. [Codecs issue tracker](https://github.com/Broiler-Platform/Broiler.Documents.Codecs/issues)

The release tests check bounded failure at each sector boundary of generated
DOC and XLS exports and verify that the same codec still reads valid input
afterward. Allocation ceilings exercise the ordinary ten-row or
ten-paragraph fixtures and the larger 6,000-row XLS and 25,000-paragraph DOC
fixtures. They use five warmed in-memory samples. Elapsed times are
observations because hardware and load vary.

| Operation | Ordinary median allocation | Ordinary ceiling | Large median allocation | Large ceiling |
| --- | ---: | ---: | ---: | ---: |
| DOC read | 35,944 B | 256 KiB | 65,589,920 B | 96 MiB |
| DOC write | 74,768 B | 512 KiB | 73,418,952 B | 128 MiB |
| XLS read | 91,264 B | 256 KiB | 32,723,688 B | 64 MiB |
| XLS write | 64,080 B | 512 KiB | 18,391,944 B | 96 MiB |

On Windows, 5,230 unit tests, 4,858 corpus checks and all 30 LibreOffice
checks passed. Word and Excel build 20625 opened their generated export
fixtures without repair. Local packages at `0.1.0-preview.1006` passed
isolated DOC and XLS restores against the local dependency feed. A clean
consumer exercised the packaged APIs, and Writer's headless Save As smoke
check reopened both generated formats.

The local LibreOffice run covers both directions. The
[digest-pinned Linux office workflow](../../.github/workflows/office-conformance.yml)
also runs the legacy matrix. Record its candidate result before promotion.
The local WSL installations could not mount their virtual disks, so the
Windows result does not supply that Linux evidence.

Once those decisions and checks are recorded, update only the approved
operation's package, CLI and Writer wording and verify the candidate
packages from a clean consumer. The current
[publish workflow](../../.github/workflows/publish.yml) resolves preview
versions. A non-prerelease publication needs a release version path as well
as approval for the operations it advertises.
