# XLSX Conformance

`Broiler.Documents.Xlsx` reads and writes Open XML SpreadsheetML workbooks
(ISO/IEC 29500 / ECMA-376) through the `DocumentCodec` contract, with no DOM,
UI, OS, or third-party package dependencies. Why spreadsheets project through
the rich-text model rather than a standalone one is
[ADR 0016](../adr/0016-spreadsheet-formats-through-the-rich-text-model.md);
`Broiler.Documents.Model.Spreadsheets` adds a typed `SpreadsheetWorkbook`
converted both ways to and from `RichTextDocument`. Rights are in the
[XLSX IP Register](../ip/xlsx.md).

## Probe

| Input evidence | Confidence |
|---|---|
| `.xlsx`, `.xlsm`, `.xltx` extension, or media type `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`, `application/vnd.ms-excel.sheet.macroEnabled.12`, or `application/vnd.openxmlformats-officedocument.spreadsheetml.template`, and ZIP prefix contains `[Content_Types].xml` with SpreadsheetML content | Certain |
| The same hint with valid ZIP magic (`PK\x03\x04`) | High |
| ZIP magic (`PK\x03\x04`) and `[Content_Types].xml` declaring SpreadsheetML workbook content type without hint | High |
| Extension or media type hint alone without matching prefix bytes | Low |
| No hint and no ZIP magic | No match |

## Reading

The reader walks the Open Packaging Conventions (OPC) package:

1. `_rels/.rels`: the primary office document relationship target (typically
   `xl/workbook.xml`).
2. `xl/workbook.xml`: sheet definitions
   (`<sheet name="..." sheetId="..." r:id="..."/>`).
3. `xl/_rels/workbook.xml.rels`: sheet relationship IDs resolved to worksheet
   parts (`xl/worksheets/sheet{N}.xml`), the shared strings part
   (`xl/sharedStrings.xml`), and the styles part (`xl/styles.xml`).

`xl/sharedStrings.xml` becomes an indexed string table, its memory bounded by
`DocumentLimits.MaxTextLength`: simple strings (`<si><t>...</t></si>`),
preserved whitespace (`xml:space="preserve"`), and rich text runs
(`<si><r><t>...</t></r>...</si>`) concatenated into one string.

`xl/styles.xml` supplies cell formatting:

- Number formats (`<numFmts>`): built-in codes (such as the standard date/time
  formats 14-22) and custom date/time formats are recognised so serial numeric
  dates convert to ISO-8601 strings.
- Cell formats (`<cellXfs>`): by the zero-based index a cell's `s` attribute
  names.
- Fill colours (`<fills>`): solid pattern fills with explicit ARGB colours become
  cell shading background colours.

Each worksheet (`xl/worksheets/sheet{N}.xml`) becomes a `DocumentTable`:

| SpreadsheetML | Model |
|---|---|
| The sheet's name in `workbook.xml` | `DocumentTable.Name` and `SpreadsheetWorksheet.Name` |
| `<cols><col min="..." max="..." width="..." customWidth="1"/></cols>` and `sheetFormatPr` | The width of every used column (see [Column widths](#column-widths)) |
| `<col hidden="1"/>` or `width="0"` | A hidden column (`SpreadsheetColumn.Hidden` in `DocumentTable.Columns`). One that is 0 wide gets the usual width, as in LibreOffice, since an ODS has no width of 0. Excel shows neither. LibreOffice 24.2 shows a column with `width="0"` alone. `broilerdoc` [draws none of them](../roadmap.md#spreadsheet-formats) |
| `<row r="..." ht="..." customHeight="1"/>` | Row heights |
| `<row hidden="1">` | A hidden row (`TableRow.IsHidden`), which `broilerdoc` does not draw either |
| `r="B4"` | Cell position, from A1 notation |
| `t="s"` | Shared string, by index |
| `t="inlineStr"` | Inline string from `<is><t>` |
| `t="b"` | Boolean (`1` true, `0` false) |
| `t="e"` | Error (e.g. `#REF!`, `#VALUE!`, `#DIV/0!`). `#NULL!`, for which the model has no name, is one without a name, and an unknown one is `#N/A`, as in LibreOffice |
| `t="str"` | Cached string result of a formula |
| No type / numeric | IEEE 754 floating-point or integer; a serial date with a date number format becomes an ISO-8601 date |
| `t="d"` | A date, a time, both or a duration in ISO 8601, as the serial number it stands for. Excel writes these into Strict workbooks, other programs into any |
| Cell values | Typed, in `TableCell.Value` (`CellValue`); number formats in `TableCell.NumberFormat` |
| `<f>` | `TableCell.Formula` and `SpreadsheetCell.Formula` |
| `<mergeCells><mergeCell ref="A1:C2"/>` | `ColumnSpan` and `RowSpan` on the anchor cell |
| `<pageSetup>`, `<pageMargins>`, `<headerFooter>` | The page of the sheet, with its header and footer (see [Page setup](#page-setup)) |

`XlsxReadResult` carries both the `RichTextDocument` and the typed
`SpreadsheetWorkbook`.

### Strict workbooks

ISO/IEC 29500 Strict packages are read (`xlsx.strict`); writing always produces
Transitional. Strict is the same SpreadsheetML under `http://purl.oclc.org/ooxml/`
namespaces, and Excel saves it as "Strict Open XML Spreadsheet". The names are mapped
to the Transitional ones as each part loads (`OpcStrict`, shared with the
[DOCX reader](docx.md)), so nothing else in the reader knows of them. Before, it found
no sheet and returned an empty workbook as a success.

### Blank rows

Excel writes no `<row>` for a blank one. The `SpreadsheetWorkbook` has none either,
since each of its rows knows its number. A `DocumentTable` has only the order of its
rows, so there `SpreadsheetBlankRows` adds the blank ones, without cells, up to the
last row that holds something. Left out, they let everything below move up, in the
document and in every file written from it, while formulas kept pointing at the old
cells.

Such a row states no height, since the file gives it none, and every writer would
keep one as a height somebody chose. `broilerdoc` draws it
[as high as a line](../roadmap.md#spreadsheet-formats). With `sheetFormatPr`'s
`zeroHeight` it is hidden.

Some files hold something in the last of 1,048,576 rows. A workbook gets at most
65,536 blank rows, or `DocumentLimits.MaxParagraphCount` if that is lower, and no more
than 16,777,216 cells of them over the columns in use, since a CSV writes a separator
for each. A gap that takes more is left closed, and the read is partial, with
`xlsx.limit.blank-rows`.

### Column widths

An XLSX counts a width in digits of the workbook's standard font, and Excel turns that into
whole pixels at 96 dots per inch.

- **The digit** has 7 pixels with Calibri 11 and Arial 10, 8 with Arial 11 and 6 with Times
  New Roman 10. The widths in Excel's own files show it: they are whole pixels divided by this
  number. For other fonts it is worked out from how wide their digits are, where that is known,
  and as for Calibri where it is not.
- **A column without a width** gets the sheet's (`defaultColWidth`). Most sheets state none
  either. Excel then makes room for 8 digits, or `baseColWidth`, and 5 pixels more, and rounds
  up to a multiple of 8: 64 pixels, or 48 points, and 80 pixels where a German version has
  written a `baseColWidth` of 10.
- **Only columns in use** get one. The model has no place for the width of the rest, so
  another program gives them its own.

### Page setup

The page of the first sheet is the document's (`RichTextDocument.PageGeometry` and
`RunningContent`). Where another sheet has a different one, or another header, each gets a
`DocumentSection` of its own.

- **Paper and margins.** The paper numbers have the sizes LibreOffice 24.2 uses. Without a
  number it is the first, Letter, as the standard says. The cells start at the top margin,
  however tall the header above them is, as in Excel (`FixedHeaderHeight`).
- **Nothing stated.** A sheet without any of the three elements gets the model's own page
  (`PageGeometry.A4`), and is saved without one. So does the paper of a sheet that states
  margins only. Which paper is used then is up to the program that prints it.
- **Headers and footers** have three areas. One alone becomes a paragraph for each line,
  aligned as the area is, and several share their lines at a centred and a right tab. First
  and even pages can have their own. Font, size, bold, italic, underline, strikethrough and
  colour are read, raised and lowered text is plain.
- **Fields.** Page number and page count are fields in the model. The sheet's name is text,
  and becomes the field again where a line consists of it. The model has no field for the
  date, the time, the file and its folder. They are read as the text Excel shows for them
  while one edits a header (`&[Date]`, `&[Time]`, `&[File]`, `&[Path]`), and saved as the
  field. `broilerdoc` fills them in where it draws a page or converts to a format other than
  XLSX and ODS.

Left out are the print scale (`xlsx.page.scale`), pictures in headers
(`xlsx.header.content`), print areas, the order of the pages and the number of the first.

## Writing

The writer produces an OPC XLSX package:

- `[Content_Types].xml`: content types for the workbook, worksheet, styles, and
  shared strings parts.
- `_rels/.rels`: the package root relationship to `xl/workbook.xml`.
- `xl/workbook.xml`: sheets with unique names and sheet IDs.
- `xl/_rels/workbook.xml.rels`: the workbook's links to each worksheet part,
  `styles.xml`, and `sharedStrings.xml`.
- `xl/styles.xml`: base styles, default font and borders, plus deduplicated custom number formats and solid ARGB fills. Worksheets reference the combined cell styles, including on empty cells. A cell without a font gets the document's, or 11 point Calibri where the document names none.
- `xl/sharedStrings.xml`: text strings across all sheets, deduplicated.
- `xl/worksheets/sheet{N}.xml`: sheet dimensions, column widths, rows, cells
  (coordinates, types, values, and formulas), and merge cells. Typed formula
  caches carry their value type, including Boolean, error, and empty strings.
  A formula with an empty model value has no saved cache. An error gets a name
  the format knows, the nearest one where the model's or an ODS's has no equal.
  The page follows from the document's, for a text document too: `pageMargins`, `pageSetup`
  and `headerFooter`, with paper that has no number stated by its size. A used column of 48
  points has no `<col>`, as Excel gives it that width by itself.

## Diagnostics

| Diagnostic Code | Meaning |
|---|---|
| `xlsx.corrupt` | The ZIP archive or package structure is malformed. |
| `xlsx.missing-workbook` | The package contains no workbook relationship or `xl/workbook.xml` part. |
| `xlsx.missing-sheet` | A worksheet declared in `workbook.xml` had an unresolved relationship or missing package part and was skipped. |
| `xlsx.xml` | The workbook XML part is invalid or empty. |
| `xlsx.sst` | Shared strings XML table is invalid or empty. |
| `xlsx.styles` | Styles XML part contains malformed XML. |
| `xlsx.sheet` | A worksheet XML part is malformed or invalid. |
| `xlsx.rels` | A relationships XML part is malformed or invalid. |
| `xlsx.formula.shared` | A shared formula follower cell referenced a missing master definition; its cached value was retained. |
| `xlsx.text.control` | A control character that XML cannot represent was dropped. |
| `xlsx.strict` | For information: the package used Strict namespaces, read as their Transitional equivalents. The read is not partial for it. |
| `xlsx.page.scale` | A sheet is printed smaller or larger than it is, or made to fit its pages. The model has no room for that, so the sheet is drawn at its full size and saved without the setting. |
| `xlsx.header.content` | A picture in a header or footer was left out, or on writing anything that is no text. |
| `xlsx.header.length` | A header or footer had more than the 255 characters Excel takes. It was written without its formatting, and cut where that was not enough. |
| `xlsx.limit.blank-rows` | More blank rows stand above something in the workbook than are kept. Some were left out, so what comes after them stands higher in the document than in the file. |
