# Shared legacy Office source evidence

**Recorded:** 2026-11-26

The XLS and DOC registers cite this evidence independently. The project
reviewer records any disposition in the consuming format's register.

| ID | Source and pinned revision | Clauses and use |
|---|---|---|
| CFB-SRC-001 | [MS-CFB, revision 13.0, 2026-10-26](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/53989ce4-7b05-4f8d-829b-d08d6148375b) | §§2.1–2.6, including §2.5 for DIFAT and §2.6.3 for stream sizes. Read the header, sector addressing and allocation, directory tree and stream lengths. Keep CFB container versions 3 and 4 distinct from the specification revision. |
| CFB-SRC-002 | [MS-OFFCRYPTO, revision 14.0, 2026-02-17](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-offcrypto/) | §§2.3.4.4–2.3.4.5 for encrypted OOXML wrapper identification by root streams. Detection only. |
| CFB-SRC-003 | [Existing DOCX ActiveX helper](../../src/Broiler.Documents.Docx/DocxActiveX.cs) and [its tests](../../src/tests/Broiler.Documents.Docx.Tests/DocxActiveXTests.cs) | Characterize the existing caller if it moves to the shared reader. The new general CFB reader derives from CFB-SRC-001. |

## Applicable terms

The Microsoft publication pages include copyright terms for using the
documentation to develop implementations and separate patent language. The
Open Specification Promise lists MS-CFB and MS-OFFCRYPTO by name. Its
scope is limited to the identified specifications and necessary
Microsoft-owned or Microsoft-controlled claims for required portions described
in detail. It includes a defensive-termination term and leaves third-party
rights outside the promise. Each consuming format's pending evidence row
covers review of the pinned revision and actual use.
[Microsoft Open Specification Promise](https://learn.microsoft.com/en-us/openspecs/dev_center/ms-devcentlp/1c24c7c8-28b0-4ce1-a47d-95fe1ff504bc)

M1 authored the shared reader from CFB-SRC-001 and used CFB-SRC-002
for wrapper identification. The deterministic fixtures were authored in code.
The two pilot documents came from repository-authored recipes exported by
LibreOffice under an isolated profile. [Fixture evidence](../guides/legacy-office-fixtures.md)

Use source IDs and clause citations in implementation changes. Record any
normative data that needs transcription before making claims that rely on it.
The repository keeps the materials it authors and records permissions separately
for external artifacts. [Format register rules](README.md#rules-every-format-follows)
