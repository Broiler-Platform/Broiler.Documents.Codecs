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
| `.ods`, `.ots` extension, or media type `application/vnd.oasis.opendocument.spreadsheet`, `application/vnd.oasis.opendocument.spreadsheet-template`, and ZIP prefix contains an uncompressed `mimetype` entry with value `application/vnd.oasis.opendocument.spreadsheet` | Certain |
| The same hint with valid ZIP magic (`PK\x03\x04`) | High |
| ZIP magic (`PK\x03\x04`) and uncompressed `mimetype` entry for ODS without hint | High |
| Extension or media type hint alone without matching prefix bytes | Low |
| No hint and no ZIP magic | No match |

## Reading

ODF part 2 §3.3 has the `mimetype` file stored first in the ZIP archive,
uncompressed (`CompressionLevel.NoCompression`). The reader checks:

1. `mimetype`: a valid OASIS spreadsheet MIME type.
2. `META-INF/manifest.xml`: part paths and content types.
3. `content.xml`: the document body and its `<office:spreadsheet>` element.
4. `styles.xml`: shared styles and formatting definitions.

Repeated rows and columns are expanded within bounds, since packages often
state e.g. `table:number-rows-repeated="1048500"` on empty trailing rows and
unbounded expansion would be an out-of-memory denial of service:

- Empty repeats longer than ten rows retain at most one row before trimming
  trailing padding. Other row repeats expand to at most 256 rows per run.
- Cell repeats expand to at most 1,024 cells per run.
- Across the workbook, row and cell expansion each use
  `DocumentLimits.MaxParagraphCount` as a ceiling. Exceeding either produces a
  partial read with `ods.limit.grid-expansion`.

| ODS | Model |
|---|---|
| Each `<table:table>` sheet | A `DocumentTable` in the `RichTextDocument`; `table:name` is `DocumentTable.Name` and `SpreadsheetWorksheet.Name` |
| Explicit column and row styles | Column widths and row heights |
| Cell styles | Solid RGB fills and data styles, as format codes (below) |
| `string` cell | `office:string-value` or nested `<text:p>` elements |
| `float` / `currency` / `percentage` cell | `office:value` |
| `boolean` cell | `office:boolean-value` |
| `date` cell | `office:date-value` |
| `time` cell | `office:time-value`, as a number of days |
| Cell values | Typed, in `TableCell.Value` (`CellValue`); number formats in `TableCell.NumberFormat` |
| `table:formula` | `TableCell.Formula`, the OpenFormula prefixes (`of:=...` or `:=...`) normalized to standard formula syntax |
| `table:number-columns-spanned`, `table:number-rows-spanned` | Cell spans; the `<table:covered-table-cell>` elements after them are skipped or spanned accordingly |

`OdsReadResult` carries both the `RichTextDocument` and the typed
`SpreadsheetWorkbook`.

## Writing

The writer produces an OASIS OpenDocument Spreadsheet package:

- `mimetype`: first in the ZIP archive, uncompressed (`NoCompression`),
  containing `application/vnd.oasis.opendocument.spreadsheet`.
- `META-INF/manifest.xml`: declares the root, `content.xml`, and `styles.xml`.
- `styles.xml`: the package styles part. The writer places deduplicated cell, data and dimension styles in `content.xml` as automatic styles.
- `content.xml`: `<office:spreadsheet>`, `<table:table>`,
  `<table:table-column>`, `<table:table-row>`, and typed `<table:table-cell>`
  elements, with formulas in OpenFormula syntax (`of:=...`). The writer brackets
  same-sheet references in simple arithmetic and carries typed caches, including
  explicit empty strings.

`OdsNumberStyles` turns a data style into a format code and a code into data
styles; what it reads it can write. It covers fixed, scientific and fraction
numbers, grouping, optional decimals, thousands scaling, percentages, currency
symbols with their language (`#,##0.00 [$€-407]`), dates, times and elapsed
times, textual months and days with their language (`[$-407]dddd, d. mmmm yyyy`),
literal text, the eight named colors, and `style:map` sections with their
conditions. A date in automatic order takes its locale's built-in format from
`OdfLocale`, which the ODT reader shares; one that names no locale keeps the
order it states, so the code does not depend on the machine.

A code carries no separators, so a number style's language is not kept. Quarters,
weeks, eras, other calendars, text embedded in a number, `decimal-replacement`
text, padding (`_`, `*`) and digit placeholders of `?` outside a fraction have no
mapping. Unsupported formats report a warning and retain the cell value.

Dates normalize to the model's Excel-compatible serial and use Calc's default
date base on export. The writer adjusts dates before March 1900. A serial on
Excel's fictitious leap day retains its numeric value with an omitted-format
warning. Solid fills are written as opaque RGB. The reader recognizes directly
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
| `ods.limit.group-depth` | Nested row/column groups or header/footer inline elements exceeded `DocumentLimits.MaxGroupDepth`; deeper elements were omitted. |
