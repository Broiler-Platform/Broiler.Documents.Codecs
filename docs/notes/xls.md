# XLS preview

`Broiler.Documents.Xls` implements the BIFF8 import subset below. Its
`XlsReadResult` carries the typed workbook and the same named tables used by
existing sheet selection. A rejected result carries diagnostics and a null
workbook. The CLI composes the read preview and supports `--sheet` by name
or zero-based index. Desktop Writer verification is tracked under
[M4](../roadmap.md#m4-read-previews-integration-and-release-checks).
[CLI usage](../guides/cli.md#legacy-office-previews)
[Routing and result rules](../adr/0018-legacy-office-read-preview.md)
[Fixture plan](../guides/legacy-office-fixtures.md)
[Standards and claims register](../ip/xls.md)

## Export

The preview writes BIFF8 workbooks with up to 255 ordinary worksheets.
Each sheet is limited to 65,536 rows and 256 columns. Export preserves
supported typed values, common cell styles and number formats, row heights,
column widths and merged ranges. Text beginning with an equals sign remains
text when the model has no formula. Dates use the Excel 1900 calendar.
Exports preserve the worksheet's outline summary row and column directions.
For left-to-right sheets the column summary bit follows the direction
observed in Microsoft Excel and LibreOffice. Both applications use a set
bit for summaries on the right.

The formula subset includes scalar arithmetic, literals and same-sheet cell
references. Unsupported formulas with a saved value export that value and
report an omission. Formulas without a usable saved value, invalid sheet names,
out-of-range cells, overlapping merges and embedded body resources fail
preflight. Advanced styles, workbook annotations, print headers and footers,
and document metadata can be omitted with warnings.

| Export diagnostic | Result |
| --- | --- |
| `xls.write.formula` | The formula is omitted and its saved value is exported. |
| `xls.write.formula-cache` | The formula lacks a usable saved value. Export is rejected. |
| `xls.write.grid`, `xls.write.string`, `xls.write.sheet-name`, `xls.write.date` | The workbook exceeds a format constraint. Export is rejected. |
| `xls.write.cell-style`, `xls.write.cell-annotations`, `xls.write.sheet-view`, `xls.write.print-layout` | The workbook is generated with omissions and requires host review. |

[Shared write contract](legacy-office.md#writer)

## File versions

| Input | Preview outcome |
|---|---|
| CFB major 3 or 4 with a root `Workbook` and BIFF8 workbook globals | Admit for validation. At least one visible ordinary worksheet is required. |
| BIFF2 through BIFF5/7, including older `Book` streams and raw BIFF files | Reject as an unsupported version when identified. Raw streams are outside automatic legacy routing. |
| BIFF8 with a `FilePass` record | Reject encrypted or obfuscated input before reading protected workbook data. Write-reservation or sheet protection alone allows import of the saved content and carries no permissions into conversions. |
| Workbook with the BIFF `Template` record | Reject as an unsupported template. The preview registers `.xls` and `application/vnd.ms-excel`; it offers no separate template format. |
| Workbook whose suffix or MIME label differs | Use the resolved family in automatic selection. An explicit DOC read rejects the mismatch. |
| Encrypted OOXML package, XLSB, HTML/CSV with an `.xls` extension, or unrelated CFB | Outside the XLS codec. Apply the routing ADR to recognize any other composed input format. |

The target payload is Excel 97–2003 BIFF8. A BIFF8 file exported by a later
Excel version or another producer is eligible under the same byte-level
contract. Workbook protection, date rendering and unsupported lost features
affect outcomes separately from the producer name.
[BOF](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/4d6a3d1e-d7c5-405f-bbae-d01e9cb79366)
[Globals Substream](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/ca4c1748-8729-4a93-abb9-4602b3a01fb1)

## Feature matrix

The result carries a `SpreadsheetWorkbook` and its projection through
`RichTextDocument` for existing table and `--sheet` consumers. The matrix
uses the most severe outcome for the file. A successful row may carry a
warning where stated. The workbook model can carry hidden rows and columns. A
column that is 0 wide is a hidden one of the usual width, as [from an XLSX](xlsx.md).
The worksheet has no visibility field, so hidden sheets stay out of both the
typed result and the table projection.

| Feature | Projection and limit | Result when encountered |
|---|---|---|
| Visible ordinary worksheets | Preserve validated workbook order and names in the typed workbook and named tables. An empty worksheet retains its identity. CLI indexes count projected sheets in their preserved order. | `Success`. Zero admitted worksheets yields `Rejected`. |
| Hidden or very hidden worksheets and non-worksheet substreams | Exclude hidden sheets from both projections. Skip chart, macro, dialog and VBA module sheets. Check the worksheet/dialog flag in addition to the bundle type. Report omissions by count or index. | `Partial` with at least one usable worksheet. `Rejected` otherwise. |
| Text and shared strings | Decode BIFF8 Unicode strings, including compressed Unicode and valid `SST` continuations. Flatten formatting runs and phonetic markup with a warning where present. Preserve blank strings, line breaks and formula-looking literal strings in typed cells. | `Success`. A damaged shared string table that makes required values unreliable yields `Rejected`. |
| Number, Boolean, error and blank records | Preserve type and coordinate. Cover NUMBER, RK, MULRK, BOOLERR and BLANK/MULBLANK. Keep styled blanks distinct from omitted cells. Conflicting duplicate cells make the worksheet corrupt. | `Success` for modeled values. `Partial` for `#NULL!`, which retains its spelling as text. |
| Number formats and dates | Preserve supported format codes and numeric values. Normalize calendar-bearing 1904 serials to the model's Excel-compatible 1900 basis (1904 serial zero becomes 1462). Keep time-only fractions and elapsed-time values on their own scale. For the fictitious 1900 serial-60 day, retain the numeric serial and format with a diagnostic, without constructing a real date. Keep raw values for unrecognized formats. | `Success` with a warning for unrecognized formats or serial 60. |
| Sheet dimensions, merges and common static styles | Keep validated row heights, column widths, hidden row/column state, merge spans, a single cell font, solid fill, common alignment and side borders. Ignore stale dimension hints when actual records are authoritative. Preserve value and coordinate if a style is safely skipped. | `Success` with a warning for cosmetic loss. A structurally invalid merge that makes cell occupancy uncertain is corruption of its worksheet. |
| Formula with an admitted expression and saved result | Preserve the saved typed result and the supported expression mapped from BIFF tokens. Admit finite numeric and Boolean literals, same-sheet relative or absolute A1 cell references, grouping and basic arithmetic when the equivalent model expression and reference semantics are verified. Explicit empty results remain distinguishable from absent caches. | `Success`. The codec performs no recalculation. |
| Unsupported formula or unavailable saved result | Preserve a verified cache even if shared, array, external or unsupported token forms prevent expression translation. Preserve a supported expression with an unavailable cache as an empty cached value plus a diagnostic. Never fabricate a value or promote text beginning with `=` to a formula. | `Partial` for expression or saved-result loss. |
| Charts, shapes, images, comments, links, names, validations and external data | Keep ordinary cell data. Discard drawing, comment and interactive semantics, names, validation rules and live connections. No link or URI is fetched. | `Partial` for omitted substantive objects, comments or workbook behavior. `Success` with a warning for purely visual rules whose cell data survives. |
| VBA and embedded objects | Skip payloads. Diagnostic severity reflects their omission; the codec never executes a macro, loads an object or carries any payload bytes into another format. | `Success` with a warning for inert VBA alone. `Partial` if an embedded object's user content is omitted. |
| Workbook metadata and print behavior | Strip compound-file property sets. Report omitted settings and print controls. A header or footer with substantive literal text is reported as running-content loss. A header or footer with just stock fields and styling is a print-settings warning. | `Success` with a warning for stripped metadata or print settings. `Partial` for omitted literal running content. |
| Damaged worksheet with a known start and end | Skip the sheet only if globals and independent worksheet boundaries are valid and at least one other validated worksheet survives. | `Partial`. Reject malformed globals, untrusted bounds, missing required shared structures or exhaustion of a configured budget. |

The worksheet's real records and merge ranges determine the row extent. The
reader inserts empty positional rows so table consumers retain original cell
addresses, and keeps absent columns sparse. Column widths count in digits of the
workbook's first font, as [in an XLSX](xlsx.md#column-widths). `DEFCOLWIDTH`
leaves the margin out, so its usual 8 means 64 pixels. The reader bounds the
workbook by the caller limits and its own caps on records, worksheets, style
tables, decoded text, projected rows and cells, and merged slots. Limits and
cancellation stop the entire import. A missing required shared string table or
untrusted sheet offset also rejects the workbook.

The expression subset accepts same-sheet A1 references, finite numbers,
Boolean literals, parentheses and arithmetic. The reader preserves saved
results for shared, array and external expressions without translating their
tokens. Formula text and saved result are independent. An explicitly blank
string is typed text, and an absent saved value is empty.

XLSX and ODS conversions use the rich-text projection. Tests verify sparse
addresses, worksheet names, merges, literal strings beginning with `=`, and
numeric, Boolean, error, text and empty formula caches. XLSX preserves the
fictitious 1900 leap-day serial and date format. ODS retains its numeric value
and diagnoses omission of the impossible date style. Other destination format
limitations continue to use the destination codec's diagnostics.

## Diagnostics

| Code | Event |
|---|---|
| `xls.workbook.malformed` | Workbook globals, strings, or independent sheet bounds are invalid. |
| `xls.sst.missing` | A cell requires a shared string table and the workbook has none. |
| `xls.protected` | The workbook is encrypted or obfuscated. |
| `xls.template` | The workbook carries a template record. |
| `xls.sheet.none` | No usable visible worksheet remains. |
| `xls.sheet.corrupt` | Records within a bounded sheet are malformed. |
| `xls.sheet.omitted` | A hidden or non-worksheet sheet was omitted. |
| `xls.sheet.name-normalized` | The workbook model trimmed a worksheet name. |
| `xls.cell.error-unsupported` | An error spelling was preserved as text because the model has no equivalent typed error. |
| `xls.string.formatting` | Character formatting or phonetic guides in a cell string were flattened. |
| `xls.style.omitted` | A style property was flattened or omitted. |
| `xls.number-format.omitted` | A number format could not be represented or displayed. |
| `xls.date.serial-60` | The fictitious 1900 leap day is retained as a number. |
| `xls.formula.unsupported` | A formula outside the expression subset is reduced to its saved result when available. |
| `xls.formula.cache-missing` | A formula has no usable saved result. |
| `xls.content.omitted` | Substantive objects, cell links or comments, defined names, or interactive worksheet behavior were omitted. |
| `xls.macro.omitted` | VBA project data was skipped. |
| `xls.print.omitted` | Worksheet print settings or stock header or footer controls were omitted. |
| `xls.print.running-content` | Substantive header or footer text was omitted. |
| `document.metadata.dropped` | Compound-file property sets were omitted. |

Input identity failures use the [shared classifier diagnostics](legacy-office.md#classification-and-host-selection).
Limit, cancellation, I/O and option failures use the shared document codes.
[Workbook model examples](xlsx.md) [ODS mapping](ods.md)
[Date1904](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/4a5e900a-0eb0-4355-8fc1-81aab8f46e8b)
[Excel date systems](https://support.microsoft.com/en-us/excel/date-systems-in-excel)
