# Office issue #64 (Broiler.Documents.Codecs): run 32

Run 32 compares broilerdoc with LibreOffice 24.2.7.2 reference renders. The
work was reproduced on Windows with the office runner at 144 dpi, the
archive's references and fonts, and local LibreOffice builds 24.2.7.2,
25.2.7.2, 25.8.7.3, 26.2.7.3 and 26.8.3.1.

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
