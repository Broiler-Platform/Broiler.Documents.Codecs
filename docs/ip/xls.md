# XLS IP, licensing and standards register

**Register version:** 1.0  
**Updated:** 2026-11-27  
**Owner:** Broiler.Documents maintainers  
**Approval authority:** Maik Ratzmer, project reviewer  
**Governance:** [ADR 0013](../adr/0013-standards-ip-provenance-and-claims-beyond-pdf.md)

This register records engineering evidence for the proposed XLS previews.
Every row is pending the project reviewer's decision. The project makes no
legal or freedom-to-operate determination in this record.
[Preview scope](../notes/xls.md)

| ID | Technology and exact scope | Evidence and assessment | Disposition |
|---|---|---|---|
| XLS-IP-001 | Unencrypted BIFF8 workbook import for the admitted worksheets and semantic mappings | Microsoft's OSP lists MS-XLS by name. Assess the pinned revision and admitted implementation against the promise's identified-version and necessary-claims limits, including its defensive-termination condition. Its promised scope covers Microsoft-owned or Microsoft-controlled patent claims for required portions described in detail. Third-party rights remain outside that scope. [OSP](https://learn.microsoft.com/en-us/openspecs/dev_center/ms-devcentlp/1c24c7c8-28b0-4ce1-a47d-95fe1ff504bc) | **Pending.** Reviewer disposition for the recorded scope. |
| XLS-IP-002 | Shared CFB v3/v4 reads and encrypted OOXML wrapper identification | Apply CFB-SRC-001 and CFB-SRC-002. CFB-SRC-003 characterizes the existing DOCX helper. The XLS row covers the shared dependency as distributed with XLS. [Shared evidence](legacy-office-sources.md) | **Pending.** Review the applicable source terms, revision scope and delivered implementation. |
| XLS-SRC-001 | BIFF8 stream, version and subtype recognition | [MS-XLS revision 12.2, 2025-08-19](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/) §§2.1.3–2.1.4, 2.1.7.20, 2.4.21 (BOF), 2.4.28 (BoundSheet8), 2.4.117 (FilePass), 2.4.323 (Template) and 2.4.351 (WsBool). Source documentation includes implementation-use terms in its IP rights notice. M1 uses the workbook-global BOF identifiers and dimensions for recognition. It recognizes the predecessor global header using the historical BIFF documentation. [Apache OpenOffice spreadsheet format notes, §5.8](https://www.openoffice.org/sc/excelfileformat.pdf) | **Pending.** Review the identity markers and record any later decoder sources as implemented. |
| XLS-SRC-002 | Typed-cell projection, number formats, dates, saved formula values and expression subset | [MS-XLS revision 12.2](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/) §§2.4.58 (Continue), 2.4.77 (Date1904), 2.4.127 (Formula), 2.4.168 (MergeCells), 2.4.265 (SST) and §2.5 (structures). M2 uses §§2.4.20, 2.4.24, 2.4.126, 2.4.148–149, 2.4.174–175, 2.4.180, 2.4.220–221, 2.4.268, 2.4.353 and §§2.5.133, 2.5.198 and 2.5.217 for cells, formatting and admitted formula tokens. The older standalone formatting run record uses the documented BIFF8 layout in §5.89 of the historical spreadsheet notes. The indexed palette is reused from repository-owned XLSX code. [XLSX model precedent](../notes/xlsx.md) | **Pending.** Review the recorded subset and its normative constants. Chart, VBA, encryption and embedded object identification use BIFF record or storage markers. An empty drawing root is recognized using [MS-ODRAW revision 12.4, 2025-08-19](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-odraw/) §§2.2.13–16, 2.2.39–40 and 2.2.49. Payload decoding for those features requires its own evidence. |
| XLS-SRC-003 | Structural cases and independently built workbook fixtures | Use authored recipes and the registered LibreOffice tool as an out-of-process oracle. Record generator/version, filters, bytes digests and expected observations per fixture. Use a separate approved corpus manifest entry for each third-party document. [Fixture plan](../guides/legacy-office-fixtures.md) [Tool register](../../tests/office/tools/manifest.json) [External corpus manifest](../../tests/corpus/external-sources.json) | **Pending.** Final fixture evidence and disposition stay specific to the material used. |
| XLS-IP-003 | Package description, labels and capability claims | The guards check preview wording and the shared dependency. The CLI lists both preview operations. Writer uses the proposed labels for opt-in Open and Save As. [Operation review](../guides/legacy-office-fixtures.md#m6-stable-release-review) | **Pending.** Reviewer disposition for public read and write claims independently. |
| XLS-SRC-004 | BIFF8 export subset and deterministic CFB packaging | M5 emits worksheet globals, shared strings and continuations, typed cells, dimensions, merges, common styles and bounded arithmetic formula tokens with saved results. See [MS-XLS](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/), [MS-CFB](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/) and [export verification](../guides/legacy-office-fixtures.md#m5-export-verification). | **Pending.** Reviewer disposition for the export subset and public wording. |

## Proposed wording

| Context | Wording for an enabled preview |
|---|---|
| Format list and import | XLS |
| Open filter | XLS Workbook (*.xls) |
| Save As filter | XLS Workbook (*.xls) |
| Package description and help | Read preview and write preview for unencrypted BIFF8 XLS workbooks in the documented subsets. |

The read and write claims remain separate reviewer decisions.
[Format register rules](README.md#rules-every-format-follows)
