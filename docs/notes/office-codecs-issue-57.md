# Office issue #57 (Broiler.Documents.Codecs): run 29

Run 29 (commit `6fb006a`, references `office-references-v4`, LibreOffice
24.2.7.2) ranked 30 samples. I reproduced all 30 on Windows with the office
runner at 144 dpi against the archive's references and fonts
(`--references-dir`, `--accept-reference-mismatch`, `--font-dir fonts/0`,
`--font-set office-fonts-2`). The local scores match the issue's to within 0.2
(916.40 against 916.34 for the first). I read later LibreOffice output from a
local LibreOffice 26.8.3.1 and PDF geometry with PyMuPDF.

The first five were all ranked in earlier rounds and still stand where those
rounds left them:

| Rank | Sample | Earlier verdict |
| --- | --- | --- |
| 1 | `rtfexport/data/tdf49073.rtf` | Needs an East Asian font in the model (`office-codecs-issue-54.md`). |
| 2 | `layout/data/tdf123163-1.docx` | The 31-section magazine's column and frame drift (`office-codecs-issue-54.md`). |
| 3 | `odfimport/data/draw-object-link.fodt` | An object linked to a TEST-NET address. Not fixed, by policy (ADR 0004; `office-issue-249-odt-images.md`). |
| 4 | `layout/data/tdf107209-vert-rtl.fodt` | Vertical right-to-left pages, a missing layout feature (`office-issue-242-odt-layout.md`). |
| 5 | `rtfimport/data/tdf59699.rtf` | A picture LibreOffice loads from beside the RTF. Not fixed, by policy (ADR 0004; `office-issue-249-rtf-layout.md`). |

So this round looked at the three ranked samples that no earlier note
covered.

| Rank | Sample | Cause | Outcome |
| --- | --- | --- | --- |
| 25 | `layout/data/tdf170846_1.docx` (and `tdf170846_2.docx`, unranked) | A floating table hangs from a paragraph near the foot of page 1, and its first row does not fit there. LibreOffice 24.2 handles this wrongly, and tdf#170846 fixed it in 26.2 (below). broilerdoc did neither the old nor the fixed thing. | **Fixed in Broiler.Documents, and listed as a reference defect.** |
| 9 | `ooxmlexport/data/tdf119809.docx` | An ActiveX combo box (`w:object` > `w:control`, class `{8BD21D30-…}`) with a WMF preview. broilerdoc draws the preview. LibreOffice never draws an ActiveX control's preview; it imports the control as a form control and draws that. For a combo box, its PDF draws a 0.2 pt black frame and then a white fill over the whole box, so the page rasterises blank. 24.2 and 26.8 write the same content stream. `activex_textbox.docx` passes because LibreOffice's text box looks like its preview. | **Not fixed.** Matching it means drawing each control class as LibreOffice does instead of the preview. Only one corpus sample has a combo box. |
| 15 | `ooxmlexport/data/tdf90789.docx` | A paragraph with `w:framePr` holds a VML text box filled `#0094d3`. broilerdoc draws the blue box on page 2. LibreOffice 24.2 and 26.8 both draw nothing there. 26.8's FODT export still has the shape, as a page-relative `draw:custom-shape` with `style:run-through="background"`, beside the frame the paragraph became. | **Not fixed.** Why Writer does not draw a shape it keeps in its model was not traced. Without the rule, a fix would only fit this sample. |

## tdf#170846: a floating table whose first row does not fit

`tdf170846_1.docx` anchors a three-row floating table (`w:tblpPr`,
`vertAnchor="text"`) after 25 empty paragraphs. The text of its first row fits
at the foot of page 1, but the row's 84.8 pt minimum height
(`w:trHeight w:val="1696"`) does not. `tdf170846_2.docx` is the same case
with a first row of paragraphs that keep with the next and keep their lines,
so the row is one piece that does not fit.

The upstream tests (`layout6.cxx`, `testTdf170846_1` and `_2`) pin the fixed
layout: no table on page 1, the whole table on page 2. The fix is
"tdf#170846: Use InsertMovedFwdFrame to move floating table forward" (master
`52172dbd3e`, 2026-02-18). It was cherry-picked to libreoffice-26-2 as
`4c53ed2874` and first released in 26.2.2. It moves the frame forward
together with its anchor paragraph. LibreOffice 24.2 did not:

- `tdf170846_1`: the pinned PDF draws the first row at the foot of page 1
  and loses rows A2 and A3. Page 2 holds only "end".
- `tdf170846_2`: the pinned PDF leaves the frame at its anchor, cut off at
  the foot of page 1.

LibreOffice 26.8.3.1 draws page 1 blank for both. Page 2 has the table at the
top and the text after it below.

broilerdoc split `tdf170846_1`'s first row at the foot of page 1, because a
floating table's first row could always be cut short of its minimum height.
For `tdf170846_2` it had copied 24.2's clipping on purpose (issue 234; the
docx note's "Floating table rows fused by keeps at the page foot"). Both
followed the defect, which the reference-defect policy says not to do.

The fix is in Broiler.Documents (`DocumentLayout.PlaceFloating`, branch
`fix/floating-table-first-row-moves`), because floating tables are paginated
there:

- A floating table's first row is cut short of its minimum height, or with a
  cell left empty, only where moving it would not help: at the top of the
  page, or when the row is taller than a page. Inline tables already follow
  this rule.
- Otherwise the whole table goes to the next page. A table anchored to the
  text takes the flow with it, so the text after it continues below the
  table, as Writer moves the anchor paragraph.
- The clipping copied from 24.2 (`RowBox.Clipped`) is removed.

With that change, `tdf170846_1`'s page 2 matches 26.8's: the ink box is
71,73–201,239 px at 72 dpi against 26.8's 71,73–201,242. `tdf170846_2` has
the same structure as 26.8's. Its first table is about 9 pt shorter, a
separate row-height difference.

Both samples are now listed in `tests/office/extras-reference-defects.json`
as `tdf170846-floating-table-moves-forward` (pixel, fixed in 26.2). The text
checks still run and pass: LibreOffice's text export leaves the frames out.

## Verification

- Broiler.Documents: new and updated `DocumentLayoutFloatingContinuationTests`.
  A first row fused by keeps, and a first row whose minimum height does not
  fit, each move the whole table, and the text after it, to page 2. A first
  row taller than a page still splits at its anchor. The two move tests fail
  without the change. The solution's 1,397 tests pass.
- Office runner, before and after, on all 111 corpus samples that can carry a
  floating table: 88 DOCX with `w:tblpPr` and 23 ODT with a frame holding
  only a table. No RTF sample positions a table. "Before" is Codecs built
  against the published Broiler.Documents `0.1.0-preview.40` (the commit the
  branch starts from); "after" is a local pack of the branch. Only the two
  tdf170846 samples changed. Against the defective 24.2 reference,
  `tdf170846_1` went from 0% to 68.2% and `tdf170846_2` from 58.7% to 0%,
  which is why they are listed as a reference defect.
- Codecs takes the change when its Broiler.Documents pins move to a release
  that has it. Until then, the reference-defect row alone takes both samples
  out of the ranking.
