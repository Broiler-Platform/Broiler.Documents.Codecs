# Office issue #54 (Broiler.Documents.Codecs): tdf49073.rtf, tdf123163-1.docx, tdf143384_tableInFoot_negativeMargins.docx

Run 28 (commit `c94bb84`, references `office-references-v4`, LibreOffice
24.2.7.2) ranked these three samples highest. They were all ranked in earlier
rounds. I reproduced each one on Windows with the office runner at 144 dpi
against the archive's references and fonts (`--references-dir`,
`--accept-reference-mismatch`, `--font-dir fonts/0`, `--font-set
office-fonts-2`). The local scores matched the issue's: 916.34, 915.07 and
911.94. I read Writer's own model of a sample from a local LibreOffice
26.8.3.1 (`--convert-to fodt`) and its PDF text geometry with PyMuPDF.

| Sample | Cause | Outcome |
| --- | --- | --- |
| `ooxmlexport/data/tdf143384_tableInFoot_negativeMargins.docx` | Issue 249 recorded "broilerdoc's body lines are taller". The lines are not taller: the glyphs are bigger. The pinned PDF draws every run at 7.5 pt, where the document states 13 pt. The `Normal` style has `w:position w:val="2"`. In a style, LibreOffice cannot measure a raise against the size a run ends up with, so it reads the position as the automatic superscript at 58% (`DomainMapper`, `LN_EG_RPrBase_position`, tdf#99602): 13 × 0.58 = 7.5. The FODT export shows `style:text-position="super 58%"` on Standard. The "1.5 Spacing" style's `w:position w:val="0"` is skipped as no value, so it inherits the superscript too. broilerdoc read the position as a one-point raise at 13 pt. The centred title broke onto a second line, and the body ran onto page 2. Once that is fixed, the pinned PDF still has a blank second page. That is tdf#166652, below. | **Fixed: score 911.94 → 703.96.** Page one now matches the pinned PDF's (similarity 0% → 84.8%), and the document is one page, as LibreOffice 26.8 lays it out. A style's position follows LibreOffice 24.2's `DomainMapper`. In a character, table or list-level style, and as a raise in a paragraph style, it is the automatic superscript or subscript. A paragraph style's lowering stays a distance (tdf#140668, `para-style-char-position.docx`). In `w:docDefaults` it is ignored (tdf#140572). The page count is now listed as a reference defect, so the sample leaves the ranking. |
| `rtfexport/data/tdf49073.rtf` | As in issues 232–249 (see `office-issue-242-rtf-html.md`). The CJK runs ask for an East Asian font (`\dbch\af6`, Liberation Serif), whose `.notdef` has no outline, so the pinned page is blank. The model has no East Asian font, so broilerdoc draws the text in the Latin font's fallback and Broiler.Graphics draws its `?` glyph. Ruby (`rtf.field.ruby`) is not modelled either. | **Not fixed.** `InlineStyle` in Broiler.Documents.Model 0.1.0-preview.39 still has a single `FontFamily`. The fix needs an East Asian family in the model (Broiler.Documents), read from `\dbch\af`, `w:eastAsia` and `style:font-name-asian`, then a per-script font choice in layout and painting. Issue 242 showed that a painter-only shortcut breaks `fdo77996.rtf`. Score unchanged (916.40 locally). |
| `layout/data/tdf123163-1.docx` | The thirty-one-section magazine of earlier rounds (`office-issue-182.md`, `office-issue-234-docx-layout.md`). The page count matches (16 against 16). The worst page, 14, shows the column and frame drift that starts on page one. | **Not fixed.** Nothing new found. The open items are still the unequal columns, the page-relative VML geometry and the wrap polygons listed in the earlier notes. 18% locally, as in the issue. |

## tdf#166652: the blank second page

LibreOffice 24.2's test for this sample said "Ideally this would be 1,
matching Word" and asserted two pages. The second page arrived with the
tdf#158999 fix (`ae974a9928`, January 2024). The body ends in empty
paragraphs with 75% proportional line spacing. Writer laid out an empty
paragraph through its `FormatEmpty` shortcut, which uses the font height
without the spacing, so the body overflowed. "tdf#166652: do not use
FormatEmpty for proportional spacing < 100%" (master `9ab2578b3a`, 2025-05-20,
cherry-picked to libreoffice-25-2 as `786fbd5afa`) names this test in its
message and changes it to assert one page. It is in the libreoffice-25-2,
25-8 and 26-2 branches. LibreOffice 26.8.3.1 exports one page here.

`tests/office/extras-reference-defects.json` lists it as
`tdf166652-empty-paragraph-proportional-spacing` (pixel, fixed in 25.2). The
text check still runs and passes.

## The rule, and Word

Word draws a style's `w:position` as a distance at the run's full size, so
here Word draws 13-point text raised by a point. broilerdoc now draws
LibreOffice's reading instead, because LibreOffice is the reference. Two
LibreOffice tests pin it: `testTdf99602_charStyleSubscript` (a character
style's position is `DFLT_ESC_AUTO_SUB` at `DFLT_ESC_PROP`) and
`testTdf140572_docDefault_superscript`. The 24.2 code is in
`writerfilter/source/dmapper/DomainMapper.cxx`. A run's own `w:position` is
unchanged: it is a distance at full size, which is also LibreOffice's deferred
reading (`processDeferredCharacterProperties`, escapement height 100).

## Verification

- `DocxBaselineTests` (Docx.Tests) covers these cases:
  - A paragraph style's raise and a character style's raise or lowering read
    as the automatic superscript or subscript at 58%.
  - A paragraph style's lowering stays a distance under the run's own size.
    The existing test had put tdf140668's lowering in a character style. It
    now uses a paragraph style, as the sample does.
  - A style's `0` keeps what it inherits.
  - A position in `w:docDefaults` is ignored.
  - A run's own position is a distance.
- All 24 `sw/qa/extras` DOCX samples whose styles or numbering state a
  non-zero `w:position` were run before and after through the office runner,
  with the reference-defect list of `c94bb84` for both. Only the target sample
  changed (0% → 84.77%); the other 23 keep their results. A first version
  that also made a paragraph style's lowering the automatic subscript failed
  `tdf140668.docx` (pass → 75.7%; LibreOffice draws its Ethiopic text at
  11 pt), which is how the 24.2 exception was found.
- The solution's tests pass.
