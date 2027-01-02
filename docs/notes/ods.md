# ODS Conformance

`Broiler.Documents.Ods` reads OASIS OpenDocument Spreadsheet packages (`.ods`,
`.ots`) and flat single-file XML spreadsheets (`.fods` under `<office:document>`),
and writes `.ods` packages through the `DocumentCodec` contract, with no DOM, UI,
OS, or third-party dependencies. Spreadsheets project through the rich-text model's
tables ([ADR 0016](../adr/0016-spreadsheet-formats-through-the-rich-text-model.md));
`Broiler.Documents.Model.Spreadsheets` adds a typed `SpreadsheetWorkbook`
projected both ways to and from `RichTextDocument`. Rights are in the
[ODS IP Register](../ip/ods.md).

## Probe

| Input evidence | Confidence |
|---|---|
| ZIP prefix with a `mimetype` entry holding `application/vnd.oasis.opendocument.spreadsheet` | Certain |
| The same with the template type, or with another type | High, or no match even with a hint |
| No `mimetype` entry in the prefix, and a manifest that states a type for `/` | High for the two spreadsheet types, otherwise no match |
| `content.xml` and `META-INF/manifest.xml` entries, and no type in the prefix | Medium; High with the hint |
| The hint (`.ods` or `.ots`, or the media type) with ZIP magic (`PK\x03\x04`) only | High |
| The hint without matching prefix bytes | Low |
| No hint, and ZIP magic alone or none | No match |

The `mimetype` entry should be first and stored, but tools that repack a package
deflate it, move it, or write its size only in a data descriptor after it, and
LibreOffice opens the result. The probe reads all of these from the prefix, with
at most 128 bytes of a label and 16 KiB of a manifest inflated. It follows a data
descriptor only where that has its signature and states the distance to it. An
ODT is told apart [the same way](odt.md#probe-policy). In LibreOffice's test data
`tdf129940.ods` has a deflated label, and `tdf170292.ods` and
`too-many-cols-rows.ods` have it after `content.xml`.

## Reading

The reader does not look at the `mimetype` entry, which is the probe's. It reads:

1. `META-INF/manifest.xml`: part paths, content types and encryption.
2. `content.xml`: the document body and its `<office:spreadsheet>` element.
3. `styles.xml`: shared styles and formatting definitions.

Repeated rows and columns are expanded within bounds, since packages often
state e.g. `table:number-rows-repeated="1048500"` on empty trailing rows and
unbounded expansion would be an out-of-memory denial of service:

- Empty repeats longer than ten rows retain at most one row before trimming
  trailing padding. Other row repeats expand to at most 256 rows per run.
  The document's table gets the others back where something follows them, as
  rows without cells and [with the same ceilings as in an XLSX](xlsx.md#blank-rows).
- Cell repeats expand to at most 1,024 cells per run.
- Across the workbook, row and cell expansion each use
  `DocumentLimits.MaxParagraphCount` as a ceiling. Exceeding either produces a
  partial read with `ods.limit.grid-expansion`.

| ODS | Model |
|---|---|
| Each `<table:table>` sheet | A `DocumentTable` in the `RichTextDocument`; `table:name` is `DocumentTable.Name` and `SpreadsheetWorksheet.Name` |
| Explicit column and row styles | Column widths and row heights |
| `table:visibility="collapse"` or `"filter"` on a column or row | A hidden column or row, which `broilerdoc` [does not draw](../roadmap.md#spreadsheet-formats). A group with `table:display="false"` is not enough, as in Calc |
| Cell styles | Solid RGB fills and data-style references for fixed-decimal numbers, grouping, percentages and prefix currency symbols |
| `string` cell | `office:string-value` or nested `<text:p>` elements |
| `float` / `currency` / `percentage` cell | `office:value` |
| `boolean` cell | `office:boolean-value` |
| `date` cell | `office:date-value` |
| A cell that shows an error | That error, and the text that shows it (see [Errors](#errors)) |
| Cell values | Typed, in `TableCell.Value` (`CellValue`); number formats in `TableCell.NumberFormat` |
| The page style of a sheet (`style:master-page-name`) | The page of the sheet, with its header and footer (see [Page setup](#page-setup)) |
| A column that states no width, or that the table does not declare | The 64 points Calc gives it |
| `table:formula` | `TableCell.Formula`, the OpenFormula prefixes (`of:=...` or `:=...`) normalized to standard formula syntax |
| `table:number-columns-spanned`, `table:number-rows-spanned` | Cell spans; the `<table:covered-table-cell>` elements after them are skipped or spanned accordingly |

`OdsReadResult` carries both the `RichTextDocument` and the typed
`SpreadsheetWorkbook`.

### Errors

ODF has no type for the error a formula comes to. LibreOffice states an empty text and
marks the cell (`calcext:value-type="error"`). OpenOffice and old versions of
LibreOffice state the number 0. So the reader goes by what the cell shows:

- A name is the error it names, in every language LibreOffice has: `#REF!`, `#BEZUG!`,
  `#REF !`.
- A code is the error LibreOffice writes for it into an XLSX: `Err:502` is `#VALUE!`,
  `Err:523` is `#N/A`. The word before the number has a form in each language too.
- A marked cell that shows anything else is the error its `office:string-value` names, as
  this writer states it, or `#N/A`.

The text stays as it was shown, and an ODS gets it back. A cell that is not marked only
counts as an error if it states 0, or a text that it does not show. An error stands on
the right, like a number, unless its style says otherwise.

An error that was entered, not calculated, gets a formula that names it (`of:=#N/A`), as
LibreOffice does it. Without one, LibreOffice takes it for a text. The reader turns such
a formula back into an entered error.

### Page setup

A sheet's table style names a page style (`style:master-page-name`), or it is the one called
`Default`. Its paper, margins, header and footer become the page of the sheet, in the model
as for an [XLSX](xlsx.md#page-setup), whose headers have the same three areas and fields.

- Calc's header starts at the top margin, and its band, which the layout states, stands
  between that and the cells. A band with `fo:min-height` grows with the header. One with
  `svg:height` does not, which LibreOffice writes for an XLSX whose header is too tall.
- Paper the layout leaves out is the model's own A4, and is left out again on writing.
- Headers of the left pages are those of the even ones.
- Calc saves `00/00/0000` and `???` for the date and the file in a header. They are read as
  fields, like those of an XLSX.

The print scale is left out (`ods.page.scale`), and so are print ranges.

## Writing

The writer produces an OASIS OpenDocument Spreadsheet package:

- `mimetype`: first in the ZIP archive, uncompressed (`NoCompression`),
  containing `application/vnd.oasis.opendocument.spreadsheet`.
- `META-INF/manifest.xml`: declares the root, `content.xml`, and `styles.xml`.
- `styles.xml`: the package styles part. It holds the default cell style with the document's font and size, where they are not Calc's own 10 point Liberation Sans. The writer places deduplicated cell, data and dimension styles in `content.xml` as automatic styles.
- `content.xml`: `<office:spreadsheet>`, `<table:table>`,
  `<table:table-column>`, `<table:table-row>`, and typed `<table:table-cell>`
  elements, with formulas in OpenFormula syntax (`of:=...`). The writer brackets
  same-sheet references in simple arithmetic and carries typed caches, including
  explicit empty strings. A row without cells gets a bare `<table:table-cell/>`, since
  ODF wants one in every row, and the reader leaves it out again.
- Page styles: a master page and its layout for every different page, in `styles.xml`. The
  first sheet's is called `Default`, which Calc uses where a table names none. Where a sheet
  states no page it says only that there is no header and no footer. Without it, Calc would
  print the name of the sheet and the number of the page.

The number format subset covers codes such as `0.00`, `#,##0.00`, `0.0%` and
`$#,##0.00`. Supported dates (`yyyy-mm-dd`, `dd.mm.yyyy`, `mm/dd/yyyy`) normalize
input dates to the model's Excel-compatible serial and use Calc's default date
base on export. The writer adjusts dates before March 1900. A serial on Excel's
fictitious leap day retains its numeric value with an omitted-format warning.
Other date formats, custom literals and conditional sections require
additional mappings. Unsupported formats report a warning and retain the cell
value. Solid fills are written as opaque RGB. The reader recognizes directly
referenced styles from either package XML part.

Cell styles also carry common horizontal and vertical alignment, font family,
size, foreground color, bold, italic, underline, strikethrough and four side
borders. Export sets the alignment source for explicit non-left alignment.
The codec projects a single font per cell through the shared table model.

## Diagnostics

| Diagnostic Code | Meaning |
|---|---|
| `ods.corrupt` | The ZIP archive is malformed or damaged. |
| `ods.missing-content` | `content.xml` was not found in the package. |
| `ods.content` | `content.xml` has invalid XML or empty root. |
| `ods.missing-spreadsheet` | `content.xml` contains no `office:spreadsheet` element. |
| `ods.styles` | The optional styles XML could not be read. |
| `ods.number-format` | A cell number format was omitted because it could not be translated. |
| `ods.text.control` | A control character that XML cannot represent was dropped. |
| `ods.limit.grid-expansion` | Workbook row or cell expansion reached `DocumentLimits.MaxParagraphCount`; remaining rows or cells were omitted. |
| `ods.page.scale` | A sheet is printed smaller or larger than it is, or made to fit its pages. The model has no room for that, so the sheet is drawn at its full size and saved without the setting. |
| `ods.header.content` | On writing: a picture, a drawing or a note in a header or footer was left out. |
| `ods.limit.blank-rows` | More blank rows stand above something in the workbook than are kept. Some were left out, so what comes after them stands higher in the document than in the file. |
| `ods.limit.group-depth` | Nested row/column groups or header/footer inline elements exceeded `DocumentLimits.MaxGroupDepth`; deeper elements were omitted. |
