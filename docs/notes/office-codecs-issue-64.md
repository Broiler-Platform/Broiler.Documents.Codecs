# Office issue #64 (Broiler.Documents.Codecs): run 32

Run 32 (commit `0dd41e2`, references `office-references-v4`, LibreOffice
24.2.7.2) ranked 30 samples. I reproduced all 30 on Windows with the office
runner at 144 dpi against the archive's references and fonts; the local
scores match the issue's to within 0.2 (916.40 against 916.34 for the first).
Later LibreOffice output is from a local LibreOffice 26.8.3.1, and one
question was settled with local LibreOffice 24.2.7.2, 25.2.7.2, 25.8.7.3 and
26.2.7.3 builds.

Every ranked sample had an earlier note. This round went back over all thirty
and took the verdicts that were left open without a policy reason. Ten
samples are fixed or, for one, listed as a reference defect; one is moved from 50.9 % to 79.4 % and its page count now
matches; two get a correct rule that the score does not show yet.

| Rank | Sample | Cause | Outcome |
| --- | --- | --- | --- |
| 12 | `layout/data/tdf170477.docx` | The two nested floating tables lost their position because they are offset from the margin; and a row with a minimum height that did not fit moved whole where Writer splits it. | **Fixed** (DOCX reader, Broiler.Documents). Text and pixel pass. |
| 13 | `uiwriter/data/tdf34957.odt` | A keep-with-next table longer than a page was moved whole to the next page. Since tdf#34957 Writer only moves a kept table while it is in one piece. | **Fixed** (Broiler.Documents, ODT reader switch). |
| 20 | `uiwriter/data/tdf130685.odt` | A paragraph joined across a tracked deletion took the wrong paragraph's formatting, list label included. | **Fixed** (ODT reader). Text and pixel pass. |
| 21 | `ooxmlexport/data/fdo76979.docx` | A header `w:framePr` frame with no `vAnchor` stayed a header paragraph; Writer anchors it to the margin and turns its text by the paragraph's `w:textDirection`. | **Fixed** (DOCX reader). |
| 22 | `uiwriter/data/tdf134227.docx` | A table right after a floating table: Writer parts them with an empty paragraph and stands the table beside the float where it fits. | **Fixed** (DOCX reader, Broiler.Documents). |
| 27 | `layout/data/tdf167326.fodt` | Not a hidden section: the shape states no colours, and Writer then draws its drawing defaults (`#729FCF` fill, `#3465A4` line). | **Fixed** (ODT reader). |
| 28 | `ooxmlexport/data/testWordArtWithinDraingtool.docx` | Inline VML WordArt (shape type 172, slant up) was read as plain text lines. | **Fixed** (DOCX reader, Broiler.Documents). |
| 30 | `uiwriter/data/FrameInHiddenSection.fodt` | Writer gives every empty `text:section` one empty paragraph. | **Fixed** (ODT reader). |
| 11 | `htmlimport/data/tdf155011.html` | The HTML reader skipped form controls; and LibreOffice 24.2 drew the page 1 cm low because a document opening in a nested table lost the HTML page style, tdf#145689, fixed in 26.2. | **Controls and cell padding fixed** (HTML reader); **listed as a reference defect** (below). |
| 19 | `layout/data/tdf116501.odt` | A picture anchored in a cell, not following the text flow, stays on the page with its bottom at the page edge while its paragraph's text goes on to the next. | **Improved**, 50.9 % → 79.4 %, 3 pages → 2 (Broiler.Documents, ODT reader). The rest is row heights and split-row borders on page 2. |
| 18 | `uiwriter/data/tdf157131.docx` | The footer's text-anchored floating table was stacked into the footer's flow, 30 pt too high. | **Rule fixed** (Broiler.Documents), 20.2 % → 25.5 %. Page 1 is dominated by an SVG holding text with no size, which broilerdoc draws from its PNG fallback; SVG text is a feature of its own. |
| 26 | `uiwriter/data/tdf104649.docx` | Persian text was drawn a character at a time, in isolated forms and in reading order from the left. | **Drawing fixed** (Broiler.Graphics). The score barely moves (51.5 % → 51.8 %): the page breaks drift, LibreOffice setting 21 contents entries on a page where broilerdoc sets 20. |
| 6, 7, 9 | `odfexport/data/fdo58949.docx`, `2_MathType3.docx`, `ooxmlimport/data/tdf119200.docx` | The v4 references were made without LibreOffice's Math module, so the equations are blank. The reference workflow installs `libreoffice-math` since then. | Resolved by the next reference set. broilerdoc's equation previews read their Cyrillic and Symbol text as Latin-1 (`ÍÂÂ` for `НВВ`); **fixed** (metafile text decoding). |

The others stand where the earlier notes left them: `tdf49073.rtf` (an East
Asian font in the model), `tdf123163-1.docx` and `fdo43573-2-min.docx` (the
magazine's drift), `draw-object-link.fodt` and `tdf59699.rtf` (ADR 0004),
`tdf107209-vert-rtl.fodt` and `tdf107209-vert-ltr.fodt` (vertical pages),
`tdf119809.docx` (an ActiveX combo box LibreOffice's PDF draws blank),
`tdf104115.docx` (26.8 also draws the VML arc as nothing), `tdf90789.docx`,
`n830205.docx`, `tdf162746.docx`, `tdf127235.odt` (a malformed frame; its
upstream test only loads it), `tdf134021.docx` and
`test_segfault_while_save.docx`. LibreOffice 26.8 draws `tdf104115`,
`testWordArtWithinDraingtool`, `fdo76979`, `tdf134227` and `tdf127235` as 24.2
does, so none of those is a reference defect.

## Metafile text in the font's character set

An `EXTTEXTOUTA` string is bytes; GDI reads them in the code page of the
selected font's `lfCharSet`. The equation previews of `fdo58949.docx` set
their Cyrillic names in a `RUSSIAN_CHARSET` (204) Times New Roman and their
operators in Symbol (`SYMBOL_CHARSET`, 2). The EMF rasterizer read every
string as Latin-1. It now decodes by the charset's Windows code page, and text
in Symbol is recoded to the characters its slots draw (`SymbolFontText`) and
set in the serif face, as the layout draws a Symbol run. A local LibreOffice
with the Math module draws `fdo58949.docx` from the converted formula, so
the sample is not expected to pass until the references are remade; the
text no longer reads as mojibake either way. The 182 corpus samples with a
WMF, EMF or SVM picture score the same before and after.

## tdf104649: complex text drawn in a host font

`BImageRenderer` drew a run without a carried face a character at a time.
Broiler.Graphics already had a shaper (`ComplexTextShaper`: Arabic joining
forms and bidi reordering) for runs with a carried face. A cursive or
right-to-left run whose characters the host face holds now goes through it,
and `BTextMeasurer` measures it the same way; joiners and directional marks
steer the forms and draw nothing (before, a ZWNJ or RLM was a bar). Codecs
pins Broiler.Graphics directly, so it takes the change with its next
Graphics pin. The 35 corpus samples with right-to-left text keep their
outcomes.

Measuring shaped text in the layout too (`PaginationFontAdapter`) is right in
principle, but it moved `tdf104649`'s page breaks without fixing the 20-of-21
entry drift and scored worse (22.8 %), so it is left for the line-height
work.

## tdf170477: the optional rule left out

LibreOffice also gives up a row split that would leave a nested floating
table's first piece past the page (Table8 moves whole to page 5). A
commit for it exists (`Pagination: keep a floating table in a cell with the
text before it`), but broilerdoc's text runs about 1.5 pt lower than
LibreOffice's from page 2 on (the blank line after a trailing `w:br`), so with
it Table4 moves whole again and the sample's pixel check fails (74.5 %). It is
held back until that drift is understood.

## tdf155011

`htmlimport/data/tdf155011.html` (rank 11) is a radio button inside a form,
three tables deep. broilerdoc drew nothing, because the HTML reader skipped
every `input`. The rendered control was also about 30 pt lower in the
reference than in broilerdoc.

**Drawn now.** The HTML reader draws a radio button or check box inside a
form the way Writer's PDF export does. It is a black 0.6 pt outline on white
in the control's top-left corner: a circle 8.4 pt across or a square 8.5 pt
across, in a 9.9 pt box on the baseline. Cell padding now follows Writer's
minimum (MIN_BORDER_DIST, 1.4 pt). The reference shows text 1.4 pt in per
table level.

**The vertical offset is a reference defect, tdf#145689.**

- Writer's layout takes a page's style from the innermost table that holds
  the page's first paragraph (`SwPageFrame::FindPageDesc` calls
  `FindTabFrame`).
- LibreOffice 24.2's HTML import gives the HTML page style (1 cm top margin)
  to the opening table only.
- So a document that opens in a nested table falls back to the default page
  style (2 cm margins) and is drawn 1 cm lower.

Measured with soffice and `--infilter="HTML (StarWriter)"`, the cut-down
`<table><tr><td><table><tr><td>Z` sets Z at baseline 70.7 pt in 24.2.7.2,
25.2.7.2 and 25.8.7.3. One table alone sets it at 40.95 pt. In 26.2.7.3 and
26.8.3.1 the nested Z is at 42.35 pt, which is the 1.4 pt padding.

24.2's flat ODT export of the nested cut-down names the page style on the
outer table only. 26.2's names it on both tables. 26.8 renders 24.2's export
with the same offset, so the change is in the import, not the layout.

- Fix: 'tdf#145689 sw: transfer breaks to table-in-table', commit
  `6ef29b80c973d197f2ffeb05f0ace78369893fe7` (master 2025-09-17, gerrit
  191050). It copies the page style and break of a table to a table inserted
  at the start of its first cell (`SwDoc::InsertTable`,
  `SwNodes::TextToTable`).
- The GitHub compare API puts the commit in `libreoffice-26.2.0.1` and not in
  `libreoffice-25.8.7.3`, so the first release with the fix is 26.2.
- Upstream test: `sw/qa/extras/htmlimport/htmlimport.cxx testTdf155011`. The
  fix adds the assertion that this sample's page style is `HTML`.

In the office-references-v4 PDF, the circle's top is at 62.3 pt. In 26.2.7.3
and 26.8.3.1 it is at 32.6 pt. The text export is the same either way.

The sample is listed in `tests/office/extras-reference-defects.json`
(`tdf145689-nested-table-page-style`, pixel only). The reader does not copy
24.2's page fallback.

## Verification

"Before" is Codecs at `00715d0` built against the published packages
(Broiler.Documents `0.1.0-preview.42`, Broiler.Graphics `0.1.0-preview.20`);
"after" is both Codecs branches built against local packs of the
Broiler.Documents and Broiler.Graphics branches.

- The whole corpus (3,907 samples) against the run's references: 20 checks
  go from failing to passing, none from passing to failing. Of the samples
  still failing, `tdf116501.odt` (50.9 → 79.4 %), `tdf134685.docx` (57.7 →
  78.3 %), `WordArt.docx` (57.0 → 66.7 %) and `tdf157131.docx` (20.2 → 25.5 %)
  improve, and `tdf97090.docx` falls from 78.4 to 77.0 %: its two floating
  tables now stand as LibreOffice's do, but the text above them already sat
  24 pt low and the empty paragraph between them adds a line to that drift.
- Newly passing besides the ranked samples: `center_fly_warichu_tab.fodt`,
  `underline-in-wrap-area.fodt`, `tdf107776.fodt` (shape defaults),
  `table-in-section-split-loop.fodt`, `tdf123054.docx` (row splits),
  `tdf167526.docx`, `tdf167540.docx`, `floating-tables-anchor.docx`,
  `floattable-anchorpos.docx`, `n816593.docx` (tables beside floats).
- Run without the defects row, `tdf155011.html`'s pixel check still fails;
  with it, it is skipped as tdf#145689.
- Each fix was also scored on the corpus samples carrying its feature, and
  the unit tests of every project touched pass.
- The full-corpus runs predate the HTML change; it was scored on the 37
  corpus HTML samples instead: no outcome changes besides `tdf155011.html`,
  `table_border_1px.html` improves (still passing) and `tdf118579.html`,
  already failing, falls from 61.4 to 59.7 % (its reference confirms the
  1.4 pt padding).

## What lands when

- This branch, against the published packages: the metafile charset, the
  empty-section paragraph, the header frame anchor and text direction, the
  ODT shape defaults, the joins across deletions, the HTML controls and
  padding, and the tdf155011 defects row. `FrameInHiddenSection.fodt`,
  `fdo76979.docx`, `tdf167326.fodt` and `tdf130685.odt` pass with it alone.
- Broiler.Documents, `Pagination` rules: kept tables longer than a page,
  tables beside a floating table, cell objects left behind, inline WordArt,
  row splits past a minimum height, and floating tables in headers and
  footers. The matching reader changes (`tdf34957`, `tdf134227`,
  `tdf116501`, the WordArt box, nested floating tables in cells) wait on a
  Codecs branch for the Broiler.Documents release that has them.
- Broiler.Graphics: complex-text shaping in host fonts, taken with the next
  Graphics pin.
