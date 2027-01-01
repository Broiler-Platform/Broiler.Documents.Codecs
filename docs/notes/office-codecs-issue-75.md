# Office re-save issue #75 (Broiler.Documents.Codecs): run 32

Run 32 of the re-save suite (commit `c947a0d`) read each of LibreOffice's 3,918
`sw/qa/extras` samples, saved it in its own format and compared the two, as
normalized models and as pages: 3,785 passed, 121 failed, 12 were skipped. A
local run of the same commit on Ubuntu 24.04 fails the same 121 samples, so
every cause below was found and checked locally.

Nearly all were content the reader keeps and the writer left out. The model
comparison does not look at most of it, so it showed only in the pages: 99
samples were render differences with an equal model. Nothing in the comparison
or its 80 % threshold was changed.

## Causes

### ODT

| What was lost | Samples |
| --- | --- |
| Page styles: one master page was written for the whole document. Each is now written with its next style, page number, bands, text grid, line register and full-precision sizes. | `pagestyle_background_*`, `ooo321_stylepagenumber`, `tdf132149_*`, `tdf118702`, `tdf92521`, `font_used_in_header_only`, and `abi10076` and `tdf160976_headerFooter*`, whose dropped pages made the report itself invalid |
| The formatting of paragraph marks, which sets the height of empty paragraphs. | many of the one-page drifts |
| Tracked deletions over tables, by several authors, or ending in a list. `OdtWriter.Deletions.cs` writes one region per change. | `tdf130680`, `tdf130685`, `tdf132944`, `tdf157663_redlineMove`, `fdo66304-1` |
| Layout settings, shapes anchored in lists, text frame margins. | assorted |
| A picture whose frame states no size: ODF cannot say "its own size", so the reader now records the size it is drawn at. | `tdf148897` |

### DOCX

| What was lost | Samples |
| --- | --- |
| Section starts: `w:type` describes the section it closes, and was written one section off. | the section samples |
| Page breaks and headers: a break's effect on the space below it, a break between two tables, and header types a first section never had. | `tdf153964_topMarginAfterBreak14`, `fdo75431`, `tdf81345` |
| `w:docDefaults`, compatibility switches, line numbering and drop caps (`DocxWriter.Layout.cs`). | `tdf105035_framePrC` among others |
| Wrap outlines and clearance, and the angle of turned pictures. | `tdf123163-1` |
| Turned boxes, stretched WordArt and page backgrounds with a picture or gradient, now written as VML (`DocxWriter.Vml.cs`). | `pictureWatermark`, `watermark-shapetype`, `tdf126533_*` |
| A cell ending in a nested table gained a paragraph. The format requires one, so it is written marked and not read back as content. | `tdf153891` |

### RTF

| What was lost | Samples |
| --- | --- |
| A `\page` before a paragraph that only anchors shapes waits for text; `\pagebb` is written there. | `n818997`, `n818997B` |
| Paragraph mark formatting: blank lines came back in `\plain`'s 12 points. | `tdf158978` |
| Shapes in headers and footers. | `fdo45183` |
| The original bytes of a picture RTF has no word for. The PNG stands in `\shppict` and the original in `\nonshppict`, which this reader prefers. | `tdf77349`, `fdo58933`, `n192129` |

### Not codec faults

- `math-malformed_xml.docx`, `tdf165348_broken_package.docx` and
  `threadedException.fodt` are not well-formed XML, and LibreOffice 24.2
  refuses them too. They are pinned in
  `tests/office/resave-known-rejections.json` by hash and exit code, so they
  count as skipped; reading one, or failing another way, still fails the run.
- `FDO77715.docx`, `tdf104649.docx`, `tdf146955.odt` and `tdf170672.docx` are
  longer than the 40 pages compared, and a truncated comparison is a failure.
  `--resave` now compares up to 400 pages. `tdf146955.odt` (367 pages) also had
  a real fault, fixed above.

## `settings.xml` was ignored by LibreOffice

The suite reads files back with this repository's own reader, so it cannot see
a file other programs misread. Opening re-saved ODTs in LibreOffice 24.2
showed one: `fdo66304-1.odt` ran to 31 pages instead of 2, its hidden changes
showing. The writer named the set `ooo:configuration-settings` without
declaring `xmlns:ooo`, and LibreOffice skips such a set. It is declared now.
LibreOffice also reads a flag that is missing as the behaviour of the version
before that flag, so the writer states the current value of those it does not
keep (`CurrentLayoutFlags`). On eleven samples the page counts then match, and
the summed page difference falls from 2.45 to 0.25.

## Verification

- The unit tests of every codec, the CLI and the office harness pass.
- The whole suite, run locally on the final code at 144 dpi with up to 400
  pages: 3,903 passed, 0 failed, 15 skipped. Of the 121 samples, 118 pass and
  the three malformed ones are skipped; no other sample changed for the worse.
- The corpus suite passes all 4,858 checks with its baseline unchanged.

## Default fonts between formats

Text that states no font or size has its document's, or the fallback of the
format it came from (Calibri from a DOCX, Liberation Sans from an ODS). A format
with another fallback has that font stated, so the text keeps it. In the format it
came from nothing is stated, and the text comes back stating nothing.

At first the default was left out in both cases, because a stated font comes back
as the text's own and the corpus suite counts that as a change. Text then changed
font without a word, which the [cross-format re-saves](office-resave-cross-format.md)
found. Its baseline rows say so now.

## Limits

- An ODT floating picture that carries text still loses the text, and an
  insertion mark on a paragraph's end is not written. No sample in the issue
  depends on either.
- `tdf158978.rtf` re-saved takes two pages in LibreOffice and the original one.
  It did before this work too; the suite's own rendering has one page for both.
