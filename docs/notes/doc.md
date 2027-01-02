# DOC preview scope

**Status:** Read and write previews available in the CLI and through the
desktop Writer preview settings.
[Routing and result rules](../adr/0018-legacy-office-read-preview.md)
[Fixture plan](../guides/legacy-office-fixtures.md)
[Standards and claims register](../ip/doc.md)

## Export

The export preview writes Word 97 binary DOC (FIB `0x00C1`) with Unicode body
text, direct character and paragraph formatting, a single horizontal page
geometry, page breaks, simple rectangular tables of up to 16 columns (a blank row
of a sheet gets empty cells), supported single-level lists and cached hyperlinks to
approved targets. Output uses the shared compound-file writer and a deterministic
piece table.

Nested or merged tables, multiple sections, headers and footers, notes,
drawings, embedded objects, active fields and tracked revisions cause
preflight rejection. Advanced styling and document metadata can be omitted
with warnings. The host can require approval before publishing such output.
[Word Binary File Format](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/)

| Export diagnostic | Result |
| --- | --- |
| `doc.write.content`, `doc.write.sections`, `doc.write.table`, `doc.write.list`, `doc.write.link` | Unsupported content or structure rejects export before publication. |
| `doc.write.character-style`, `doc.write.paragraph-style`, `doc.write.table-style`, `doc.write.table-hidden` (hidden text of a sheet was written as well) | The supported document is generated with omissions and requires host review. |
| `doc.write.geometry` | An unsupported page structure rejects export. Advanced visual settings can produce a partial result. Use the diagnostic severity and result status. |

[Shared write contract](legacy-office.md#writer)

## File versions

Admit CFB major 3 or 4 with a root `WordDocument` and a valid unencrypted
Word binary FIB. Read the effective version from `nFibNew` when present,
otherwise use `FibBase.nFib`. Check the structure sizes against that effective
version. Select `0Table` or `1Table` using the FIB even when both are present.
[Word FIB](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/9aeaa2e7-4a45-468e-ab13-3f6193eb9394)
[Table streams](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/44f62054-d911-4989-946c-a42100c26a15)

| Effective version | Format generation | Preview outcome |
|---|---|---|
| `0x00C1` | Word 97 | Admit for validation. |
| `0x00D9` | Word 2000 | Admit for validation. |
| `0x0101` | Word 2002 | Admit for validation. |
| `0x010C` | Word 2003 | Admit for validation. |
| Word 6/95, `0x0112` and other unlisted versions | Older, later or unknown Word binary | Reject as unsupported when the family is identifiable. |
| `fEncrypted` set, including XOR obfuscation signaled by `fObfuscated` | Protected Word binary | Reject before interpreting text or other content. |
| `fDot` or `fGlsy` set | Template or glossary | Reject before projection. |
| Word document with misleading suffix or MIME type | Ordinary admitted payload behind a conflicting hint | Use the resolved family automatically. Explicit XLS read rejects the mismatch. |

The preview registers `.doc` and `application/msword`. A later producer is
eligible when its saved payload meets the admitted version and feature rules.
The LibreOffice pilot uses an admitted FIB. Read-only recommendation and write
reservation allow content import, with a diagnostic for the edit restriction.
[Version-specific document properties](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/841b5f72-487e-4fe7-8657-ec90d5af8750)
[FIB flags](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/26fb6c06-4e5c-4778-ab4e-edbf26a545bb)

## Feature matrix

| Feature | Projection and limit | Result when encountered |
|---|---|---|
| Body pieces and controls | Map the main story in character-position order through the CLX piece table. Decode UTF-16 and MS-DOC compressed characters using their specified mapping. Preserve paragraph boundaries, tabs and representable line/page breaks. Isolate non-body stories even when their pieces share stream storage. | `Success`. Reject unreadable selected tables, missing required CLX, invalid body piece ranges or untrusted story extents. |
| Character runs and paragraphs | Resolve paragraph and character styles plus direct overrides for common font family, size, emphasis, foreground color, alignment, spacing, indents and tab stops. Carry verified heading levels. | `Success`. An independently skippable visual property yields a warning. |
| Body lists | Map standard bullets and decimal, alphabetic or Roman sequences where level, start and restart map to the common model. Retain paragraph text and report unrepresentable numbering. | `Success` for admitted definitions. `Partial` if list structure or meaningful numbering is omitted. |
| Simple tables | Preserve body cell content, row and cell order, grid widths, cell margins and horizontal merges with empty continuation cells. For unsupported topology, flatten within verified table/cell boundaries and preserve readable cell text. | `Success` for admitted grids. `Partial` for readable text with table structure lost. `Rejected` if control corruption prevents safe extraction. |
| Page geometry and breaks | Preserve first-section paper size, orientation, margins, and explicit body page breaks. Later section layout, columns and advanced page rules stay out of this projection. | `Success` for the admitted subset. Warn for cosmetic geometry omissions; use `Partial` when an unsupported section breaks materially changes organization or omits content. |
| Fields and hyperlinks | Keep a field's saved display result and suppress instructions. Preserve safe hyperlink targets through the existing link policy when identified. Leave field evaluation and resource resolution disabled. | `Success` for saved text retained as documented; warn for a stripped link or inert unmodeled field behavior. Use `Partial` for missing material display content. |
| Running content and other stories | Exclude headers, footers, footnotes, endnotes, comments and text-box bodies from the first preview. Report nonempty omitted stories and keep their text out of the main document body. | `Partial` for substantive story loss. |
| Tracked changes | Preserve ordinary body text. Keep a verified final view where revision ranges can be interpreted safely, omitting revision metadata and deleted text. | `Partial` when change history is discarded. `Rejected` when revision ambiguity makes the body projection unreliable. |
| Pictures, drawings and objects | Skip static pictures, drawings, linked objects and embedded objects with an omission diagnostic. Remove their anchors from the text projection when the range is recognized. Skip macro storage as inert data. | `Partial` for substantive pictures, drawings or embedded content. `Success` with a warning for inert macro storage alone. |
| Property sets and optional formatting | Strip compound-file property sets. Continue past optional formatting only when its byte boundary and visual scope are verified. Omit bounded semantic content with a diagnostic if the main body can still be read faithfully. | `Success` with a warning for cosmetic loss or stripped metadata. `Partial` for bounded semantic loss. `Rejected` for untrusted structure, broken required pointers or exhausted budgets. |

The release gate checks DOCX and ODT conversion and focused pagination for the
admitted properties. Legacy export has its own milestone.
[Text retrieval](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/01d5d8c4-cf9c-4ef9-80fd-439e763cfe01)
[Formatting](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/fdd9ab7e-a3cb-4014-ab9b-b507ddfd23d2)

## Diagnostics

| Code | Meaning |
|---|---|
| `doc.structure.malformed` | A required DOC structure or pointer could not be trusted. |
| `doc.protection.unsupported`, `doc.kind.unsupported` | Protection, a template or a glossary prevents import. |
| `doc.stories.omitted`, `doc.objects.omitted` | The preview omitted another story, picture, drawing or object. |
| `doc.tables.omitted`, `doc.lists.omitted` | Readable text survived an omitted grid or list representation. |
| `doc.revisions.omitted`, `doc.fields.result` | The projection discarded revision history or a field had no saved display value. |
| `doc.links.omitted`, `doc.fields.inert` | The reader stripped a hyperlink target or retained the saved display as plain content. |
| `doc.metadata.omitted`, `doc.macros.omitted`, `doc.formatting.*` | The reader stripped metadata, ignored macro storage or omitted a visual property. |

Container and limit diagnostics use the shared codes. The CLI reports them
through `probe --json` and rejected reads. [Shared diagnostics](legacy-office.md#classification-and-host-selection)
