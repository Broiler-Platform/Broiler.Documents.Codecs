# DOC IP, licensing and standards register

**Register version:** 1.0  
**Updated:** 2026-11-27  
**Owner:** Broiler.Documents maintainers  
**Approval authority:** Maik Ratzmer, project reviewer  
**Governance:** [ADR 0013](../adr/0013-standards-ip-provenance-and-claims-beyond-pdf.md)

This register records engineering evidence for the proposed DOC previews.
Every row is pending the project reviewer's decision. The project makes no
legal or freedom-to-operate determination in this record.
[Preview scope](../notes/doc.md)

| ID | Technology and exact scope | Evidence and assessment | Disposition |
|---|---|---|---|
| DOC-IP-001 | Unencrypted Word 97–2003 binary document import for the admitted stories and semantic mappings | Microsoft's OSP lists MS-DOC by name. Assess the pinned revision and admitted implementation against the promise's identified-version and necessary-claims limits, including its defensive-termination condition. Its promised scope covers Microsoft-owned or Microsoft-controlled patent claims for required portions described in detail. Third-party rights remain outside that scope. [OSP](https://learn.microsoft.com/en-us/openspecs/dev_center/ms-devcentlp/1c24c7c8-28b0-4ce1-a47d-95fe1ff504bc) | **Pending.** Reviewer disposition for the recorded scope. |
| DOC-IP-002 | Shared CFB v3/v4 reads and encrypted OOXML wrapper identification | Apply CFB-SRC-001 and CFB-SRC-002. CFB-SRC-003 characterizes the existing DOCX helper. The DOC row covers the shared dependency as distributed with DOC. [Shared evidence](legacy-office-sources.md) | **Pending.** Review the applicable source terms, revision scope and delivered implementation. |
| DOC-SRC-001 | Stream selection, version and template/protection flags, text and piece tables | [MS-DOC revision 12.5, 2026-02-17](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/) §§2.1.1–2.1.3, 2.4.1, 2.5.1–2.5.2 and 2.9.73 (FcCompressed). Source documentation includes implementation-use terms in its IP rights notice. Distinct compressed-character values derive from §2.9.73. M1 uses FIB markers and count fields for identification, and historical header identifiers only to reject identifiable pre-97 variants. [Word 6/95 format record](https://www.nationalarchives.gov.uk/pronom/fmt/39) | **Pending.** Review the identity fields and record compressed-character mappings, flags and other normative data as implemented. |
| DOC-SRC-002 | Formatting pages, property modifiers, styles and bounded content projections | [MS-DOC revision 12.5](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/) §§1.3.3, 2.4.6, 2.6 and 2.7.1. M3 uses [PapxFkp](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/34aaeaf3-9578-41af-a3f5-c12f6f66bf1b), [style inheritance](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/9258b41c-ff0a-4c96-a3a9-610664dabbeb), [LVL](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/da06b036-d4e8-4dcf-8759-f157b26c5aaf), [LFOLVL](https://learn.microsoft.com/en-us/openspecs/office_file_formats/MS-DOC/2555c6ec-604b-48fd-8484-a2fdbb95b42c), [TDefTableOperand](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/de06ec41-a0ac-4046-9096-cdfaa0091ad9), [TCGRF](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/11bf5b1c-943f-421d-bbf3-39088cd1b8dd), [section properties](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/46c3ec54-53ff-4c0a-b0d6-07ad15d2546e) and [field marker values](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/8c330591-82ed-4693-b439-6afa43225e2e). Hyperlinks use the existing model link policy. | **Pending.** Reviewer disposition for the implemented constructs and source tables. Drawing decoders, object decoding, other stories and cryptography require feature-specific evidence. |
| DOC-SRC-003 | Structural cases and independently built document fixtures | Authored compound files cover the four FIB variants. A separate LibreOffice run verifies the imported model, the two modern outputs and their pagination. [Fixture verification and digests](../guides/legacy-office-fixtures.md#doc-import-verification) [Tool register](../../tests/office/tools/manifest.json) [External corpus manifest](../../tests/corpus/external-sources.json) | **Pending.** Final fixture evidence and disposition stay specific to the material used. |
| DOC-IP-003 | Package description, labels and capability claims | The guards check preview wording and the shared dependency. The CLI lists both preview operations. Writer uses the proposed labels for opt-in Open and Save As. [Operation review](../guides/legacy-office-fixtures.md#m6-stable-release-review) | **Pending.** Reviewer disposition for public read and write claims independently. |
| DOC-SRC-004 | Word 97 export subset and deterministic CFB packaging | M5 emits FIB `0x00C1`, Unicode pieces, direct formatting, a single section, simple tables, lists and cached hyperlinks. Sources include [MS-DOC](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/), [StdfBase](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/df0f4654-071d-442f-8563-752d7e0285ef) and [MS-CFB](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/). [Export verification](../guides/legacy-office-fixtures.md#m5-export-verification) | **Pending.** Reviewer disposition for the export subset and public wording. |

## Proposed wording

| Context | Wording for an enabled preview |
|---|---|
| Format list and import | DOC |
| Open filter | DOC Document (*.doc) |
| Save As filter | DOC Document (*.doc) |
| Package description and help | Read preview and write preview for unencrypted DOC binary documents in the documented subsets. |

The read and write claims remain separate reviewer decisions.
[Format register rules](README.md#rules-every-format-follows)
