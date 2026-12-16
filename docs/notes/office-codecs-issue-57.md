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
covered. It then went back over the earlier verdicts of the other ranked
samples for one left open without a policy reason, and fixed
`tdf119800.docx` (rank 30; below) and `tdf149546.docx` (rank 17; below).
Rank 7, `tdf136929_framesOfParagraph.odt`,
passed after issue 214 and failed again here, so it was checked as a
possible regression; it was a page-style bug in the ODT reader (below).

| Rank | Sample | Cause | Outcome |
| --- | --- | --- | --- |
| 25 | `layout/data/tdf170846_1.docx` (and `tdf170846_2.docx`, unranked) | A floating table hangs from a paragraph near the foot of page 1, and its first row does not fit there. LibreOffice 24.2 handles this wrongly, and tdf#170846 fixed it in 26.2 (below). broilerdoc did neither the old nor the fixed thing. | **Fixed in Broiler.Documents, and listed as a reference defect.** |
| 9 | `ooxmlexport/data/tdf119809.docx` | An ActiveX combo box (`w:object` > `w:control`, class `{8BD21D30-…}`) with a WMF preview. broilerdoc draws the preview. LibreOffice never draws an ActiveX control's preview; it imports the control as a form control and draws that. For a combo box, its PDF draws a 0.2 pt black frame and then a white fill over the whole box, so the page rasterises blank. 24.2 and 26.8 write the same content stream. `activex_textbox.docx` passes because LibreOffice's text box looks like its preview. | **Not fixed.** Matching it means drawing each control class as LibreOffice does instead of the preview. Only one corpus sample has a combo box. |
| 15 | `ooxmlexport/data/tdf90789.docx` | A paragraph with `w:framePr` holds a VML text box filled `#0094d3`. broilerdoc draws the blue box on page 2. LibreOffice 24.2 and 26.8 both draw nothing there. 26.8's FODT export still has the shape, as a page-relative `draw:custom-shape` with `style:run-through="background"`, beside the frame the paragraph became. | **Not fixed.** Why Writer does not draw a shape it keeps in its model was not traced. Without the rule, a fix would only fit this sample. |
| 30 | `ooxmlexport/data/tdf119800.docx` | A text box holding a table, anchored in an empty paragraph whose mark is hidden (`w:pPr/w:rPr/w:vanish`). Writer hides the paragraph and every object anchored in it. broilerdoc collapsed the paragraph only when nothing was anchored in it, so it drew the table and wrapped "Para3" beside it. `office-issue-249-docx-pixel.md` had left it "Not fixed". | **Fixed in Broiler.Documents** (below). |
| 7 | `ooxmlexport/data/tdf136929_framesOfParagraph.odt` (and `tdf145998_unnecessaryPageStyles.odt`, unranked) | The closing empty paragraph names the "First Page" master page again, after the document opened on it. LibreOffice starts that page as a first page, which has no footer, so page 5 is blank. broilerdoc drew the "Standard" footer that follows a first page. | **Fixed in the ODT reader** (below). |
| 17 | `ooxmlexport/data/tdf149546.docx` (and `AnchorId.docx`, `128197_compat15.docx`, unranked) | An inline drawing (`wp:inline`) that shares its line with tabs or text: the footer's two tabs and then a group of a triangle and a text box. LibreOffice sets the group against the right tab stop and grows the footer up the page to hold it. broilerdoc drew it at the column's left edge, below the footer's line and off the page. `office-issue-249-docx-headers.md` had left "inline groups placed in their line". | **Fixed in Broiler.Documents and the DOCX reader** (below). |

## tdf149546: an inline drawing that shares its line

`tdf149546.docx`'s footer paragraph is two tabs and then an inline group
(`wp:inline`, 128.1 x 89.4 pt, with a `wp:effectExtent` of 1.5, 1.5, 0.9
and 2.1 pt) of a triangle and a text box. The Footer style has a centre
stop at 4536 twips and a right stop at 9072. LibreOffice 24.2 sets the
group as a character after the tabs: its box, effect extent included, ends
on the right stop (the triangle starts at 395.4 pt, the text box ends at
523.5 pt), and the footer grows up the page to hold the line, so the group
ends 2.1 pt above the footer's foot. broilerdoc read the group as floating
shapes at an offset of nought, so it drew them at the column's left edge,
hanging from the footer's one line and partly off the page.

The model had no way to say where in a line a shape stands. An inline shape
that was all its paragraph held was handled by reserving the line for it
(`ReserveDiagramBlock`), but one beside text or tabs was not. The fix has
two parts:

- Broiler.Documents (`DocumentShape.CharacterSlot`,
  Broiler-Platform/Broiler.Documents#266): a slot is an offset in the
  paragraph's text and the size of the box the shape takes there. The layout
  sets a box of that size in the line at the offset, a picture that draws
  nothing, so tabs, alignment and line breaking move it as they move a
  picture and the line grows to hold it. The shape is drawn from the box's
  corner. The paragraph's text is unchanged, so writers and the text the
  document reads as do not see the box.
- The DOCX reader (`DocxReader.InlineSlot`, branch
  `fix/docx-inline-shape-slot`): a `wp:inline` shape or group that shares its
  paragraph with text, tabs or another object, outside table cells and
  diagrams, gets a slot at the paragraph's text so far. The slot is the
  extent plus the effect extent, and each member of a group is placed from
  the slot's corner, the effect extent in. A shape alone in its paragraph
  keeps the reserved line.

Verification: the office runner, before and after, on the 16 corpus DOCX
samples with an inline shape that shares its paragraph. "Before" is Codecs
built against the published Broiler.Documents `0.1.0-preview.40`, the commit
the Documents branch starts from; "after" is the reader change built against
a local pack of that branch. Of 47 checks, three changed and none got worse:
`tdf149546.docx` 21.02% to a pass, `AnchorId.docx` (a text box after "Test
AnchorId") 58.95% to a pass, and `128197_compat15.docx` (a rule after text
that wraps) 68.11% to 74.75%. `tdf152983-1-min.docx` and `tdf134227.docx`
still fail for causes of their own. Broiler.Documents' 1,400 tests and the
Codecs DOCX (1,279) and CLI (445) tests pass. The reader change waits for a
Broiler.Documents release that has the slot.

## tdf136929: a second start on the same master page

`tdf136929_framesOfParagraph.odt` opens on "First Page", which has no
footer and is followed by "Standard", which has one. Its last paragraph,
empty, names "First Page" again (`style:master-page-name` on `P7`).
LibreOffice 24.2 starts a new page there as a first page, so its page 5 is
blank. broilerdoc drew page 5 with "Setting up LibreOffice | 5", the
Standard footer, and the page compared blank against inked.

The model was right: the reader opened a section at the last paragraph,
and its page-style sequence starts with First Page. The layout reads two
sections holding the *same* `PageStyleSequence` instance as one run of
pages, the text sections under one master page, and advances the sequence
across the break instead of restarting it (`DocumentLayout.ContinuesPageStyles`).
The reader cached one sequence per master page and handed the same instance
to every paragraph that named it. So the second First Page start continued
the first one's sequence and took its second page style, Standard.

The fix is in `OdtReader` (`SequenceFor`): each master-page start gets a
sequence of its own, and the cache only saves building the chain again.
Text sections inside one start still share that start's sequence, so they
still continue it. `tdf145998_unnecessaryPageStyles.odt` has the same shape
(two paragraphs name First Page, three name Standard) and passes too.

Verification: `OdtMasterPageRestartLayoutTests` lays out a First / Standard /
First document and expects footers "", "footer", "". It fails without the
change. The office runner, before and after, on all 228 corpus ODT/FODT
samples whose content names a master page: of 682 checks only the two pixel
checks changed, `tdf136929_framesOfParagraph` from 0% to a pass and
`tdf145998_unnecessaryPageStyles` from 67.63% to a pass. The ODT tests
(903) and CLI tests (445) pass.

## tdf119800: objects anchored in a wholly hidden paragraph

The anchor paragraph has no text, and its mark is hidden. The text box's own
run is not hidden. Writer anchors a `wp:anchor` at a character position,
which is not a character, so the paragraph holds only hidden text and
`SwTextFrame::IsHiddenNow` hides it. `SwTextFrame::HideAndShowObjects` then
moves every object anchored in a hidden paragraph to the invisible layer,
where it is neither drawn nor wrapped around. LibreOffice 24.2's reference
and 26.8 both draw "Para1" and "Para3" one line apart (72.0 and 94.5 pt
from the top) and nothing else. The upstream test (`ooxmlexport20.cxx`,
`testTdf119800`) is about the model: the shape must not be exported hidden.
It stays shown in the model, and what hides it is the paragraph it hangs
from.

broilerdoc already took no room for a paragraph whose mark and text are all
hidden (issue 168), but kept it whenever an object was anchored in it. The
fix is in Broiler.Documents (`DocumentLayout.HiddenWithAnchor`,
Broiler-Platform/Broiler.Documents#265). An object anchored in such a
paragraph, other than one set as a character or one anchored to a page, is
left out of the layout, and the paragraph then takes no room. An object set
as a character is a character of the paragraph in Writer, and the model
does not mark it hidden, so a paragraph holding one keeps its objects. Cell
layout follows the same rule.

Verification: the office runner, before and after, on the 71 corpus samples
that combine hidden text with an anchored object (36 DOCX with `w:vanish`,
31 ODT/FODT with hidden or conditional text, 4 RTF with `\v`). "Before" is
Codecs built against the published Broiler.Documents `0.1.0-preview.40`, the
commit the branch starts from; "after" is a local pack of the branch. Of
205 checks, only `tdf119800.docx`'s pixel check changed, from 33.63% to a
pass. Codecs takes the change when its Broiler.Documents pins move to a
release that has it.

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
