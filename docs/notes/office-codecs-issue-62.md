# Office issue #62 (Broiler.Documents.Codecs): run 31

Run 31 (commit `fb2c846`, references `office-references-v4`, LibreOffice
24.2.7.2) ranked 30 samples. Every one of them has an earlier note. I
reproduced the ranked samples this round changes on Windows with the office
runner at 144 dpi against the archive's references and fonts; the local
score of `tdf165047_contextualSpacingTopMargin.docx` is the issue's, 818.64.
Later LibreOffice output is from a local LibreOffice 26.8.3.1. Upstream
history was read from the LibreOffice core mirror on GitHub
(`gh search commits`, and `gh api` reads of a test file on each release
branch).

So this round went back over the earlier verdicts that were left open
without a policy reason, for one that could now be settled. Three of the
issue 249 DOCX pagination rows said the reference shows a LibreOffice defect
fixed after 24.2 but were left unlisted because the fixing commits could not
be looked up from that session. The mirror answers that, and one of the
three is ranked here (rank 30).

| Rank | Sample | Earlier verdict | Outcome |
| --- | --- | --- | --- |
| 1 | `rtfexport/data/tdf49073.rtf` | Needs an East Asian font in the model (`office-codecs-issue-54.md`). | Unchanged. |
| 2, 25 | `layout/data/tdf123163-1.docx`, `fdo43573-2-min.docx` | The magazine's column and frame drift (`office-issue-249-docx-images-shapes.md`). | Unchanged. |
| 3 | `odfimport/data/draw-object-link.fodt` | Not fixed, by policy (ADR 0004). | Unchanged. |
| 4, 15 | `layout/data/tdf107209-vert-rtl.fodt`, `tdf107209-vert-ltr.fodt` | Vertical pages, a missing layout feature. | Unchanged. |
| 5 | `rtfimport/data/tdf59699.rtf` | Not fixed, by policy (ADR 0004). | Unchanged. |
| 6, 7, 9 | `odfexport/data/fdo58949.docx`, `2_MathType3.docx`, `ooxmlimport/data/tdf119200.docx` | Declined: the reference soffice has no Math module. | Unchanged. |
| 8, 14 | `ooxmlexport/data/tdf119809.docx`, `tdf90789.docx` | Not fixed (`office-codecs-issue-57.md`). | Unchanged. |
| 30 | `ooxmlexport/data/tdf165047_contextualSpacingTopMargin.docx` | broilerdoc draws the fixed layout; the row was left unlisted (`office-issue-249-docx-pagination.md`). | **Listed as a reference defect**, with its sibling `tdf165047_consolidatedTopMargin.docx`, whose fixed layout broilerdoc now draws too (below). |

The other ranked samples stand where the notes the issue links left them:

| Rank | Sample | Earlier verdict |
| --- | --- | --- |
| 10 | `ooxmlexport/data/tdf104115.docx` | LibreOffice 24.2 imports a VML arc's `wr` path as nothing; not a rule to follow. |
| 11 | `htmlimport/data/tdf155011.html` | A radio-button form control inside nested tables. |
| 12 | `layout/data/tdf170477.docx` | Square-wrapped pictures in cells and a floating table in a row. |
| 13 | `uiwriter/data/tdf34957.odt` | Table keep-with-next pagination. |
| 16 | `ooxmlexport/data/n830205.docx` | Tracked numbering changes, a revisions feature. |
| 17 | `ooxmlexport/data/tdf162746.docx` | LibreOffice lays the table out about zero wide; no release fixes it. |
| 18 | `uiwriter/data/tdf157131.docx` | An SVG without a size, and a footer's floating table. |
| 19 | `layout/data/tdf116501.odt` | A picture anchored in a row left hanging past the page. |
| 20 | `uiwriter/data/tdf130685.odt` | List labels of tracked deletions. |
| 21 | `ooxmlexport/data/fdo76979.docx` | Vertical (`btLr`) text in a header frame. |
| 22 | `uiwriter/data/tdf134227.docx` | A table wrapped beside a floating table. |
| 23 | `layout/data/tdf127235.odt` | A malformed input: a frame whose picture is missing. |
| 24 | `uiwriter/data/tdf134021.docx` | Horizontal cell borders given room in the rows; declined for now. |
| 26 | `uiwriter/data/tdf104649.docx` | Arabic shaping. |
| 27 | `layout/data/tdf167326.fodt` | Shapes in a hidden section or table. |
| 28 | `ooxmlexport/data/testWordArtWithinDraingtool.docx` | A header page number in a `w:framePr` frame. |
| 29 | `ooxmlexport/data/test_segfault_while_save.docx` | Drift through long tables; looked at side by side only. |

## tdf#165047: the space above at the top of a page

Both samples have a first paragraph with 50 points below it and a section
break that starts a page. The paragraph that opens page 2 has 60 points
above it (`tdf165047_consolidatedTopMargin.docx`), or is of the first
paragraph's style with `w:contextualSpacing` and 100 points above
(`tdf165047_contextualSpacingTopMargin.docx`). LibreOffice 24.2 keeps the
whole space above at the top of page 2: the text starts 60 and 100 points
below the top margin, and each sample takes 3 pages.

Word keeps the space above at a page top that a section or a page break
opens, but less the space below the paragraph before it, even though that
space was left on the page before; and none at all between two paragraphs
of the same style with contextual spacing. LibreOffice does the same since:

- `9a8eb2dc17435d290f482070dd5f20f538b5b68b`, "tdf#165047 sw mso-compat
  layout: always consolidate top margin" (master, 2025-04-03), backported to
  libreoffice-25-2 as `395c4f07a61bf607f3283d7a75be93c95a3571d7`;
- `74f67cd1c3ef1bb38bf3de6b3a888d9c94227957`, "tdf#165047 sw mso-compat
  layout: always honour contextualSpacing", backported as
  `be07e6e8bef7f594494a866e36e972a379aa0513`.

The backports are not in `libreoffice-25.2.2.2` and are in
`libreoffice-25.2.3.1`, so the fix was first released in 25.2.3. The tests
(`ooxmlexport22.cxx`, `testTdf165047_consolidatedTopMargin` and
`testTdf165047_contextualSpacingTopMargin`) are on libreoffice-25-2 and not
on libreoffice-24-8. They expect 2 pages. LibreOffice 26.8.3.1 draws 2
pages for both, page 2's text 10 points below the top margin for the first
(60 less 50) and on it for the second.

The rule (`lcl_PartiallyCollapseUpper` in `SwFlowFrame::CalcUpperSpace`)
applies where Writer keeps a paragraph's space above at the top of a page
or column (`HasParaSpaceAtPages`), to a body paragraph outside tables and
frames, in a document laid out to match Word (its `TabOverMargin` or
`TabOverSpacing` setting). The paragraph before is the previous one not
hidden. After a table the space above is kept whole. Three follow-ups,
all first released in 25.2.4 or 25.2.6, shape it:

- tdf#166503 (`e43929ce`, backport `8be81fda`, 25.2.4): no consolidation
  where Writer's `AddParaTableSpacing` (`PARA_SPACE_MAX`) is on, that is,
  where the space between two paragraphs adds up rather than collapsing.
  The first corpus run found this the hard way: `multiplePageStyles.fodt`
  (`TabOverMargin` and `AddParaTableSpacing` both on) is drawn the same by
  24.2 and 26.8, and consolidating moved its page 3.
- tdf#166510 (`5ff1fd13`, backport `23e28e35`, 25.2.4), narrowed by
  tdf#167657 (`71c924f6`, 25.2.6) to sections that start a page: an empty
  section-mark paragraph, which the import drops, hands its space below to
  the paragraph before it, so the next page consolidates with the mark's
  space below and not with that paragraph's own.
  `tdf166510_sectPr_bottomSpacing.docx`'s "Page 1" has 200 points below
  it, its mark none, and "Page 2" keeps all of its 200 points above.
- tdf#166544 (`5c7b3f5d`, backport `a993c784`, 25.2.4): in compatibility
  mode 14, a page break that opens its paragraph keeps the space above only
  where it is the paragraph's first run, and the end of a field counts as a
  run. `tdf166544_noTopMargin_fields.docx`'s hyperlink, begun on page 1,
  ends after the break, so "Page 2" starts on the top margin.

broilerdoc already drew `tdf165047_contextualSpacingTopMargin.docx` as the
fixed LibreOffice does, so it ranked against the defective reference.
`tdf165047_consolidatedTopMargin.docx` passed only because broilerdoc kept
the whole space above, as 24.2 does. The change makes broilerdoc follow the
fixed rules:

- Broiler.Documents (`DocumentStyleDefaults.ConsolidatesSpaceAboveAtPageTop`,
  branch `fix/consolidate-space-above-at-page-top`): where the flag is set
  and paragraph spacing collapses (`CollapsesParagraphSpacing`), the space a
  paragraph keeps at the top of a page or column is less the space below the
  paragraph placed before it, unless that was a table. A wholly hidden
  paragraph is passed over, as the layout already does.
- The readers set the flag: DOCX always (every compatibility mode is one of
  the two settings), RTF always (its import sets `TabOverMargin`), ODT where
  `TabOverMargin` or `TabOverSpacing` is on.
- The DOCX reader gives the paragraph before a dropped section mark whose
  section starts a page the mark's space below
  (`DocxDocumentBuilder.SetLastParagraphSpacingAfter`), and a field end read
  after a leading page break, before any text, stops the break keeping the
  space above (`DocxDocumentBuilder.EndField`).

With it, page 2 of `tdf165047_consolidatedTopMargin.docx` starts 86 px down
at 72 dpi, against 88 px for LibreOffice 26.8 and 133 px before.

Two rows are added to `tests/office/extras-reference-defects.json`, both
pixel only, fixed in 25.2:

- `tdf165047-page-top-space-consolidated`: both tdf165047 samples and
  `tdf153964_topMarginAfterBreak14.docx`. The last has four page and column
  starts after paragraphs with space below them; 24.2 draws 7 pages, 26.8
  draws 5, and broilerdoc's pages now match 26.8's line for line. Its
  upstream test checks the paragraphs' top margins, which the fix leaves as
  they were, so the row cites the tdf165047 tests and 26.8's output.
- `tdf166544-field-end-before-page-break-text`:
  `tdf166544_noTopMargin_fields.docx`, whose page 2 text now starts at 76 px
  at 72 dpi as in 26.8 (101 px in 24.2 and before).

## Verification

"Before" is Codecs at `fb2c846` built against the published
Broiler.Documents `0.1.0-preview.41`, the commit the Documents branch starts
from; "after" is this branch built against a local pack of the Documents
branch.

- Every DOCX, RTF, ODT and FODT sample of the corpus (3,835) rendered at
  36 dpi before and after the layout change, page images compared: 12
  changed. After the tdf#166503 gate and the two DOCX reader rules, every
  DOCX sample (1,807) again: 9 changed, all among those 12.
- The office runner on the 12 against the run's references and the defects
  file of `fb2c846`: of 36 checks, the pixel checks of the three listed
  samples that passed against 24.2 fail (`tdf165047_consolidatedTopMargin`,
  `tdf153964_topMarginAfterBreak14`, `tdf166544_noTopMargin_fields`, each
  now drawn as 26.8 draws it), `tdf157131.docx` goes from 20.55 % to 20.23 %
  (failing before and after), and nothing else changes.
- With this branch's defects file, the 12 and the ranked
  `tdf165047_contextualSpacingTopMargin.docx`: 31 of 35 checks pass, 4 are
  skipped as reference defects, and the 4 failures are the ones that
  failed before, at the same scores (`tdf153964_firstIndentAfterBreak14`,
  `tdf153964_numberingAfterBreak14`, `tdf170602_exportContext`,
  `tdf157131`).
- Broiler.Documents' 1,408 tests; Codecs' DOCX (1,284), RTF (851), ODT
  (906), CLI (445), Office (146) and Codecs (81) tests; and the in-repo
  corpus suite (4,858 checks) pass.

## The other two issue 249 rows

- `ooxmlexport/data/tdf148057_columnBreak.docx` (tdf#148057): the fix,
  `bc511e9b7f33ff2b5e2b5e16debc550af73c3ada` ("tdf#148057 writerfilter:
  overwrite BreakType::None", master 2025-08-20), is on libreoffice-26-2 and
  not on libreoffice-25-8, so it was first released in 26.2. But its message
  says LibreOffice still cannot split the paragraph at the break, and 26.8
  draws the whole paragraph, "Schedule 1 x" included, on page 2. broilerdoc
  splits it as Word does, so it matches neither reference. Not listed: the
  row would hide a difference from the fixed LibreOffice too.
- `layout/data/tdf171708.docx`, `floattable-footer-object.docx`,
  `floattable-footer-object-nofit.docx` (tdf#171708): the fixes
  (`9b3f4c90ecc11c59ac67c8c2aa831ec01a267fb8`,
  `2f194066ca1f9f376c05cfa16c1dafcaeb0db3a8`,
  `0b151e25c8e155ebc9700cef2c089502a17376b1`, master 2026-08-18) are on no
  release branch yet, libreoffice-26-8 included. Not listed until a release
  has them.
