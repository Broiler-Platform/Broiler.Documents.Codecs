# Cross-format re-saves: the first complete run

What `office-resave-cross.yml` finds, from running every conversion of its nightly
set over the complete corpus (LibreOffice `54dd3de`, `sw/qa/extras` and
`sc/qa/unit/data`) before the workflow was added. The codecs are those of commit
`9e3ac90`, where every document survives a re-save in its own format. The
[guide](../guides/office-conformance.md#cross-format-re-save-conformance) says what a
conversion is held to. The lists in `tests/office/resave-cross/` began as this run's;
[what was fixed since](#fixed-since) is at the end.

| Conversion | Documents | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| ODT to DOCX | 1,492 | 1,148 (77%) | 340 | 4 |
| DOCX to ODT | 1,809 | 1,423 (79%) | 376 | 10 |
| ODT to RTF | 1,492 | 419 (28%) | 1,069 | 4 |
| RTF to ODT | 557 | 273 (49%) | 284 | 0 |
| DOCX to RTF | 1,809 | 1,215 (67%) | 588 | 6 |
| RTF to DOCX | 557 | 293 (53%) | 264 | 0 |
| ODT to XLSX | 1,492 | 1,293 (87%) | 195 | 4 |
| DOCX to XLSX | 1,809 | 1,521 (84%) | 282 | 6 |
| ODT to ODS | 1,492 | 1,299 (87%) | 189 | 4 |
| DOCX to ODS | 1,809 | 1,543 (86%) | 260 | 6 |
| XLSX to ODS | 364 | 209 (57%) | 155 | 0 |
| ODS to XLSX | 891 | 86 (10%) | 803 | 2 |
| XLSX to ODT | 364 | 243 (67%) | 121 | 0 |
| XLSX to DOCX | 364 | 234 (64%) | 130 | 0 |
| ODS to ODT | 891 | 370 (42%) | 516 | 5 |
| ODS to DOCX | 891 | 129 (15%) | 760 | 2 |

Of 18,083 conversions none crashed or hung, and all 45 crash-regression inputs ended
in a documented exit. Four wrote a part above this repository's own XML limit, which
its reader then refused: `ods/tdf154005.ods` as DOCX and as ODT, and
`ods/tdf168979.ods` and `xlsx/column-style-autofilter.xlsx` as DOCX.

A failure is a document with at least one difference, often a small one. The
sections below are ordered by what a loss costs the reader, not by how many
documents it touches.

## The document says something else

The result looks right and is not. The writers warn about none of it.

| What happens | Example | Conversions | Where |
| --- | --- | --- | --- |
| Text in a table cell that could be read as a number becomes one. Decimal commas are taken for thousands separators, and leading zeros and identifiers are lost | `2,345` is written as 2345, `007` as 7, `160E30` as 1.6E+32 | Text to XLSX and ODS: 24 DOCX, 11 ODT files as XLSX | `SpreadsheetWorkbook.FromRichTextDocument` in Core (`Broiler.Documents.Model`) types a cell that states no value of its own, as no text format's reader does. It keeps one that is stated, so `SpreadsheetDocumentProjection` here could state the text |
| Text deleted by a tracked change, and hidden text, come back as ordinary text | Offer: ~~our secret price is 100~~ see annex | Text to XLSX and ODS: 60 DOCX files as XLSX, 80 ODT files as XLSX | The same two |
| The space before a tracked change is read as part of the change, so once a replaced word is accepted it runs into the one before | the ~~old~~ new price ends as "thenew price" | Whatever is read from an ODT. Only DOCX to ODT shows it, in 13 files, because the original was read by another codec | `OdtDocumentBuilder.AppendCore` marks the space, which is still pending, with the change that comes after it |
| **Fixed since.** Cells after a gap in a row move left | `D1` lands in column B | Sheets to DOCX (577 ODS and 99 XLSX files) and RTF | `DocxWriter.BuildTable` writes `w:gridBefore` and `w:gridAfter` and nothing for a gap between two cells; `RtfWriter` has the same gap. `OdtWriter` fills it |
| **Fixed since.** Blank rows close up: those an XLSX leaves out, and a run of more than ten in an ODS. The suite could not see it: both sides are read by the same reader | The value of `A5` lands in `A3`, and `=A1+A5` still says `A5` | Sheets to everything, their own format included: 124 of 360 XLSX and 58 of 889 ODS files | `XlsxReader` gives each row its number, and `SpreadsheetWorkbook.ToRichTextDocument` in Core sets them one after another |
| **Fixed since.** Results that are errors disappear | `#DIV/0!`, `Err:502` | ODS to XLSX: 422 files | `OdsReader` takes the empty `office:string-value` that LibreOffice states beside the displayed error for the cell's text |
| Formulas that refer to another sheet keep OpenDocument's notation, which is no formula in an XLSX | `SUM([Two.A1:.A2])` | ODS to XLSX. The suite cannot see it: the XLSX reader here accepts it | `OdsReader.OpenFormulaRefRegex` translates references within a sheet only |

## Something is missing

| What happens | Conversions | Where |
| --- | --- | --- |
| **Fixed since.** The font and size of text that states none. An RTF in Arial, 12 points, becomes a DOCX that names neither, and opens in the program's own | 515 ODS, 261 RTF, 77 DOCX files as ODT; 255 RTF, 499 ODS, 176 ODT files as DOCX; 550 ODS files as XLSX | `OdtWriter.BuildDefaultStyle` and `DocxWriter.BuildDocumentDefaults` leave a document's default out where text relies on it, since stated it would come back as the text's own. Saved in its own format the reader fills it in again; in another it fills in that format's |
| Pictures and notes are dropped, and the cell keeps the character U+FFFC that stood for them. The CSV writer reports both, the XLSX and ODS writers neither | Text to XLSX and ODS: 201 DOCX files as XLSX, 115 ODT files as XLSX | `SpreadsheetDocumentProjection` |
| Number formats: `$13,333.33` becomes `13333.3333333333`, `12/08/08` becomes `2008-12-08` | ODS to XLSX | |
| Pages change size or turn, partly reported as `docx.section.page-sequence` and `odt.section.page` | ODT to DOCX: 8 documents, 8 with a warning; DOCX to ODT: 20 documents, 4 with a warning | |
| List items move left: the usual 36 points of an RTF list become 18 | RTF to ODT: 20 files | `RtfReader` states no exact indent for a multiple of 18 points, and `OdtWriter` puts such an item where a level stands by default |
| The space between the text and a header or footer that needs more room than its band: the text of the DOCX runs on into it, by 14 points in `tdf146491.odt` | ODT to DOCX | `DocxWriter` does not write `PageGeometry.HeaderSpacing` and `FooterSpacing`, which a DOCX can state only as a larger margin |
| **Fixed since.** The page setup of a sheet: paper, orientation, margins, header and footer | ODS to XLSX: 281 files with another page size or number of pages. From an XLSX the suite cannot see it: the original is read without it, too | `XlsxReader` and `XlsxWriter` know neither `pageSetup` nor `pageMargins` |
| The left alignment of a number or an error, which Excel sets to the right or in the middle by itself | ODS to XLSX: 17 files | `XlsxWriter` does not state it. It would have to tell it from a number that is on the left only because nothing else was said, as in a CSV |
| Tracked moves become plain insertions and deletions | DOCX to ODT | The ODT codec does not know them |
| Vertical alignment of table cells | To RTF: 80 DOCX and 30 ODT files | `RtfWriter` and `RtfReader` know no `\clvertalc` |

Some documents fail by their pages alone: 74 ODTs as DOCX, 57 DOCX files as ODT, and 118 in the other
conversions that compare pages. Their models are equal, and the pages show what
the model comparison does not look at: the size of a page, its background, or where
an object stands.

## One cause, many documents

Each of these is a single cause behind much of a conversion's list, and a good
place to start. *Alone* counts the documents with no other difference reported, which
should pass once it is fixed.

| Difference | Conversion | Documents | Alone | Cause |
| --- | --- | ---: | ---: | --- |
| The default font and size (fixed since) | ODS to ODT | 515 | 507 | Left out by every writer but RTF's. The XLSX one puts Calibri, 11 points, in its place |
|  | RTF to ODT | 261 | 238 |  |
|  | RTF to DOCX | 255 | 237 |  |
|  | ODS to DOCX | 499 | 177 |  |
|  | ODT to DOCX | 176 | 163 |  |
|  | DOCX to ODT | 77 | 61 |  |
|  | ODS to XLSX | 550 | 142 |  |
| Widow and orphan control (fixed since) | ODT to RTF | 961 | 804 | `\widctlpar` is neither written nor read |
|  | DOCX to RTF | 370 | 310 |  |
| Column widths a sheet leaves to the default (fixed since) | XLSX to ODT | 116 | 113 | `XlsxReader` leaves them unstated, so the new file does too, and there such a column is wider than the 48 points of an XLSX. As ODT it was the comparison, which took the zeros a grid ends with for widths |
|  | XLSX to ODS | 118 | 106 |  |
| Names of character styles | DOCX to ODT | 143 | 122 | The ODT codec does not know them |
| A note's reference is superscript by formatting, not by being a note | ODT to DOCX | 55 | 29 | `DocxWriter` raises the reference, as Word does, and `DocxReader` takes that for formatting of its own |
|  | RTF to DOCX | 9 | 1 |  |

## What the comparison does not look at

`roundtrip` compares text, paragraph and character formatting, tables, notes and
pictures. The rest of the model shows only in the pages, if at all. A survey of the
same documents, with the two models compared directly, counts what else is lost:

| Lost | Documents |
| --- | --- |
| The language of text | 1,165 DOCX and 874 ODT files as RTF, 26 DOCX files as ODT |
| Heading levels | 165 DOCX and 169 ODT files as RTF |
| Words in headers and footers | 30 of the 223 DOCX files that have any, as ODT. 8 of them lose all. `n780843.docx` keeps its hidden footer and loses the one that is shown |
| Right-to-left direction of paragraphs | 20 DOCX files as ODT, 20 as RTF |
| The widow control a DOCX has by default (`w:pPrDefault`) | 1,223 as ODT, 1,269 as RTF (fixed since for RTF). The layout here does not apply it to body text yet either |

The RTF codec knows neither headings nor languages, and neither it nor the ODT codec
knows right-to-left paragraphs. Comparing all of this belongs in `roundtrip` itself,
for every suite that runs it.

No nightly saves Calc's samples in their own format either. Over the cells that hold
something, 12 of 887 ODS files and 48 of 364 XLSX files change, 18 of the latter only
in how many digits the same number is written with.

## How the lists were made

With `broilerdoc-office --resave --resave-from <from> --resave-to <to>` on Ubuntu
24.04 at the workflow's defaults (144 dpi, 80%, 400 pages) and DejaVu Sans as the
host face, the one the workflow makes sure of. A hosted runner may still disagree
about a page close to the threshold. Such a document shows up as a new failure once;
commit the lists of that run if it does.

## Fixed since

**The default font and size**, 2027-01-01. DOCX, ODT, XLSX and ODS now state what the
text of a document falls back to, wherever the new file would fall back to something
else. 1,528 conversions came off the lists and none was added. Four of them are of
workbooks that name no font anywhere, which no longer counts as a loss:

| Conversion | Failed in the first run | Now |
| --- | ---: | ---: |
| ODS to ODT | 516 | 9 |
| RTF to DOCX | 264 | 25 |
| RTF to ODT | 284 | 46 |
| ODS to DOCX | 760 | 583 |
| ODT to DOCX | 340 | 177 |
| ODS to XLSX | 803 | 663 |
| DOCX to ODT | 376 | 316 |
| XLSX to ODT | 121 | 119 |
| XLSX to DOCX | 130 | 128 |

LibreOffice 24.2, asked to draw samples of those files as DOCX and ODT, set 84% to 99%
of their text in the font and size of the original. Before, that was 12% or less,
except for RTF as ODT, whose Times New Roman looks like Writer's own font there.

A sheet lost its font in ODS as well, its own format: 64 of 889 files. No nightly run
saves Calc's samples in their own format, so nobody saw it.

**Widow and orphan control in RTF**, 2027-01-01. The codec reads and writes
`\widctlpar`, `\nowidctlpar` and, for the document, `\widowctrl`. 1,117 conversions
came off the two lists and none was added to them:

| Conversion | Failed in the first run | Now |
| --- | ---: | ---: |
| ODT to RTF | 1,069 | 263 |
| DOCX to RTF | 588 | 277 |

All 1,701 DOCX files that keep two lines by default still do as RTF. LibreOffice 24.2
read the same lines in every paragraph of 160 out of 167 samples as it did in the
originals. In the other seven our file states them, but LibreOffice drops all
formatting of a note's last paragraph, among other things.

Word states the control on nearly every paragraph of an RTF, which the layout here
cannot take everywhere. What `broilerdoc` does about that is in the
[roadmap](../roadmap.md), under the widow and orphan default. It changed the list of
ODT to DOCX by two documents. `tdf135581.odt` passes now. `tdf146491.odt` does not
any more: its columns used to be wrong in the same way on both sides, which hid
that a DOCX loses the space above a footer.

**Cells in their columns**, 2027-01-01. DOCX and RTF get a cell for every column a row
leaves empty, and for those a merge covers, so nothing after them moves. An ODT with
merged cells no longer gains a paragraph for each of them either. 717 conversions came
off the lists and none was added:

| Conversion | Failed in the first run | Before | Now |
| --- | ---: | ---: | ---: |
| ODS to DOCX | 760 | 583 | 10 |
| XLSX to DOCX | 130 | 128 | 7 |
| ODT to DOCX | 340 | 177 | 164 |
| ODT to RTF | 1,069 | 263 | 255 |
| DOCX to RTF | 588 | 277 | 275 |

LibreOffice 24.2 read a sixth of Calc's samples both as they are and as our DOCX and
RTF. Every value stood in its own column in 165 of 175 files, in either format.
Before, that was 75 as DOCX and 64 as RTF. In the other ten it is mostly which values
there are that differs: LibreOffice hides zeros, or spills the results of an array.

Sheets as RTF are not in the nightly set. They had the same fault, and more of it: the
first value of a row always stood in the first column.

**Blank rows of a sheet**, 2027-01-01. The table of a sheet gets a row for every blank
one, whether an XLSX leaves it out or an ODS has it in a long repeat. So each value
stays in its row, and formulas find it there ([how](xlsx.md#blank-rows)).

Held against the XML of the originals, 124 of 360 XLSX and 58 of 889 ODS files used to
come back with something in a cell that had been empty, in their own format too. Now
two do. Both have something more than a million rows down, which is beyond the ceiling,
and the reader says so. LibreOffice 24.2 sees the same. It opened 175 of those files as
they were and after a re-save, and found every value in its cell in 141 as XLSX and 143
as ODS. Before, that was one file. Most of the others are pivot tables, which it lays
out anew when it opens the original.

No list could show this, since every comparison reads both files with the same reader.
The suite now [checks it in the files themselves](../guides/office-conformance.md#where-the-cells-of-a-sheet-stand).
With the readers as they were, 69 documents that passed would fail.

The lists lose 123 documents and gain none:

| Conversion | Failed in the first run | Before | Now |
| --- | ---: | ---: | ---: |
| XLSX to ODT | 121 | 119 | 4 |
| ODS to ODT | 516 | 9 | 3 |
| XLSX to ODS | 155 | 155 | 153 |

Only the two of XLSX to ODS are due to this. The others have passed since the change
before it, which stopped counting the zeros a grid ends with as widths, but these
conversions were not run again then.

**Strict workbooks, and times**, 2027-01-01. A workbook saved as "Strict Open XML
Spreadsheet" was read as empty, and nothing said so. It is read now
([how](xlsx.md#strict-workbooks)). Calc's samples have three of them, and LibreOffice
24.2 shows all their 67 filled cells the same after a re-save as XLSX. To see more than
three, every ordinary sample got a strict twin under the other names: all 352 read
exactly like their originals. Cells that state a date as such, as Strict has them in
place of serial numbers, are read too.

Here as well, no list could show it, since two empty workbooks are the same. A sheet of
which nothing is left [fails now](../guides/office-conformance.md#where-the-cells-of-a-sheet-stand).
In ODS that still happens to three: the two samples taken for an ODT, and the second
sheet of `ods/tdf167636.ods`, which comes after the reader's limit. It reports all three.

Times were shown too early where the number behind them is a hair too low, which a third
of all quarter-hours are: 01:00 came out as 00:59. That is 1,927 cells in nine of Calc's
689 XLSX and XLS samples. The numbers themselves were right.

**Errors in an ODS**, 2027-01-01. A cell that shows `#DIV/0!` or `Err:502` was empty in
the XLSX until a program calculated the sheet again. In a file from OpenOffice, which
states the number 0 beside the error, it was that 0. Now the error arrives, under the
nearest name the format has ([how](ods.md#errors)). 68 conversions came off the lists and
none was added:

| Conversion | Failed in the first run | Before | Now |
| --- | ---: | ---: | ---: |
| ODS to XLSX | 803 | 663 | 596 |
| ODT to ODS | 189 | 189 | 188 |

In 26 more the content is right now and only the pages differ. The XLSX codec knows no
page setup, so an A3 page becomes an A4 one, and other margins leave room for other
columns. 281 documents of this conversion come out with another page size or number of
pages, 45 of them with nothing else wrong.

Calc's samples have 426 files in which LibreOffice marked an error, in 7,180 cells. 7,177
of them are errors in our XLSX now, and the other three show nothing. Before, 425 of the
files lost every one. In the XLSX that LibreOffice 24.2 writes, 6,673 have the same name.
The others it calculates anew, mostly because it does not know a function yet.

Three more faults of this kind came to light. An error that was entered into an XLSX was a
text for LibreOffice in our ODS. `#NULL!`, for which the model has no name, was saved as
`#ERROR!`, which no XLSX has, and the XLS writer refused the whole file.

Since an XLSX has no `Err:502`, the comparison takes the same error under another name for
equal with `--allow-rounding`. Another error, or none, is still a difference.

**The page setup of sheets**, 2027-01-02. Paper, orientation, margins, header and footer are
read from an XLSX and written into an XLSX and an ODS, for each sheet on its own
([how](xlsx.md#page-setup)). Before, an A3 landscape workbook was drawn as two upright A4
pages, and the setup was gone from the file after a re-save, in the same format too, with
nothing said about it. 53 conversions came off the lists and none was added:

| Conversion | Failed in the first run | Before | Now |
| --- | ---: | ---: | ---: |
| ODS to XLSX | 803 | 596 | 566 |
| XLSX to ODS | 155 | 153 | 130 |

Of the 281 documents that came out of ODS to XLSX with another page size or number of pages,
51 are left, all with the same paper. An XLSX counts column widths in whole pixels, so a
column that just fitted on a page may not any more.

Two of the 53 came out with fewer pages for another reason: `broilerdoc` drew the empty rows
after the end of a sheet, where they stated a height. `tdf170298.xlsx` had 112 pages, and 6
as an ODS. A spreadsheet program does not print such rows, and now they are not drawn.

The suite reads both files with the same readers, so LibreOffice 24.2 had to judge as well.
It read 180 XLSX and 178 ODS samples as they were and after a re-save. The paper, the
margins and the header of every sheet were the same in all 158 workbooks it could compare as
XLSX, and in 147 of 153 as ODS. Four of the other six state no page at all. Of the ODS files,
171 were the same in either format. Four of the other seven name no page style, and Calc
prints its own header on those.

Drawn here, all 159 workbooks that LibreOffice could print have their first page in the same
size. Before it was 128. In 127 the size of every page agrees, before in 98. Eight of the
others would agree if their columns without a width were as wide as Excel's. The rest differ
for many reasons, among them the print scale, print areas, drawings and pivot tables.

**Columns without a width of their own**, 2027-01-02. Most sheets leave the width of some or
all columns to the program, and `XlsxReader` left it open as well. Such a column was 72 points
wide where it was drawn and Calc's 64 in an ODS, and one that stood before a column with a
width even got that one's. Now it has the 48 points, or 64 pixels, that Excel works out for it
([how](xlsx.md#column-widths)). 112 conversions came off the lists and none was added:

| Conversion | Failed in the first run | Before | Now |
| --- | ---: | ---: | ---: |
| XLSX to ODS | 155 | 130 | 19 |
| XLSX to DOCX | 7 | 7 | 6 |

The suite does not see what it did to a DOCX. Without widths LibreOffice makes the table so
wide that it leaves the page: of 67 workbooks saved as DOCX, 34 lost text there, and 12 of
them all of it. Now it is 10 and none. Six of those sheets are wider than the page, and in
the others the fixed height of a row cuts off text that wraps, as it did before.

Stated widths were wrong as well where the workbook's standard font is not Calibri 11 or
Arial 10. They count in digits of that font, and the reader took those of Arial 11, for
example, for 7 pixels instead of 8. The XLS reader took 7 for every font, and gave a column
without a width 42 points. `OdsReader` gave one 72 instead of Calc's 64.

LibreOffice 24.2 read 180 XLSX samples as they were and after a re-save. A column differed by
more than 8% in 38 workbooks saved as XLSX, and does in 14 now. Saved as ODS it was 66, and is
13. Nearly all of those are set in a font that LibreOffice has to replace here. Of the 159
workbooks it could print, 133 have the same pages when they are drawn here, before it was 127.

**Hidden columns and rows**, 2027-01-02. `broilerdoc` drew them, on both sides of a comparison, so
nothing failed for it. They are [left out now](../roadmap.md#spreadsheet-formats).
`tdf100034.xlsx` came off the list of XLSX to ODS: two of its hidden columns are 0 wide, which
an ODS cannot say, and came back at the usual width. The XLSX reader gives them that width
itself now. The other conversions with sheets match their lists.

LibreOffice 24.2 had to judge here too. 14 of Calc's XLSX and ODS samples hide columns, and 38
hide rows, most of them with a filter. In `tdf160368.ods` the 15 pages and every word on them
are LibreOffice's now, where there were 17 pages and 62 words too many. Of the 38, 22 have
LibreOffice's pages and words, before it was 4. What is left in the others has other causes,
such as the print scale, charts and text that Calc cuts off.
