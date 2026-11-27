# ADR 0018. Legacy Office read previews

**Status:** Implementation decision for the read previews  
**Date:** 2026-11-26

The [XLS](../notes/xls.md) and [DOC](../notes/doc.md) matrices define the preview
contracts. The [fixture plan](../guides/legacy-office-fixtures.md) specifies the
evidence needed to expose each capability. Rights, source and wording decisions
remain in the [XLS](../ip/xls.md) and [DOC](../ip/doc.md) registers.

## Scope and result policy

The two previews admit version 3 and 4 Compound File Binary (CFB) containers
with an unencrypted BIFF8 workbook or an unencrypted Word 97–2003-format
document. The format reader verifies the payload version and feature matrix.
An exporter, a producer name and a filename can each accompany multiple
payload versions. Classify the bytes in front of the reader.

| Status | Rule | Host behavior |
|---|---|---|
| `Success` | The admitted model projection is complete. Recognized cosmetic omissions, inert executable content and stripped metadata may carry warnings. | Open or convert normally and surface diagnostics. |
| `Partial` | A usable projection exists, and a material omission has a known boundary. Examples include a skipped sheet, a formula whose cached value survives, or an omitted header story. | Show the omissions. Obtain explicit approval before replacing the open document or publishing a conversion, including to stdout. |
| `Rejected` | The source is ambiguous, unsupported, protected, incomplete in a required structure, or over a budget. No validated projection can be offered under the preview contract. | Preserve the current document and destination. Return the appropriate read failure and structured diagnostics. |

Cancellation and exhausted operation budgets reject the operation. The preview
recovers independent units only where the format matrix names a safe boundary.
A diagnostic identifies the category and may carry a bounded offset, index or
coordinate. Keep source contents, stream names supplied by the file, metadata
values, paths and credentials outside diagnostic text. Combine shared
`DocumentLimits` with tighter format budgets and apply the stricter applicable
limit. Keep sync and async semantics aligned. Use the existing metadata,
link and resource policies wherever a matrix admits those features.
[Codec and resource contracts](../notes/architecture.md#codec-contract)

## Ownership

Use one small, managed `Broiler.Documents.LegacyOffice` assembly and package in
the Codecs repository. It owns CFB directory and stream reading and the shared
content classifier. Keep container types internal. The XLS and DOC codecs use
that reader through assembly-internal access granted explicitly to those two
assemblies. Public API review covers the narrow host classifier and its
outcomes before packaging. XLS owns BIFF semantics and DOC owns Word binary
semantics. Hosts reference the classifier through explicit composition, and a
consumer adding one codec gets only that codec and its shared dependency.

Source-linking the container code is viable for two readers with no common
composition entry point. Here it would compile separate copies into the
readers and leave the CLI and the independently packaged Writer without a
single classifier. A shared package keeps one parser and allows both hosts to
make the same decision. The private DOCX ActiveX helper searches all directory entries. The shared
reader resolves streams by storage, so DOCX keeps its existing compatibility
path. [Shared reader notes](../notes/legacy-office.md#reader)

## Detection and routing

The current `DocumentProbeRequest` supplies a prefix only. Its default budget
is 4 KiB and catalog ties favor registration order. A version 4 CFB's first
data sector starts at byte 4096. A version 3 file can also place its directory
or the deciding streams past that prefix. Prefix-only probing plus an explicit
format option works for direct readers but would require manual selection for
ordinary files in the CLI and Writer. A global input-aware catalog contract
would change every host's selection path. The preview uses an opt-in classifier
at host composition and retains the existing Core API.
[Compound File Header](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/05060311-bfce-4b12-874d-71fd4ce63aea)

1. **Prefix-only callers.** The two codecs inspect at most `MaxProbeBytes`.
   Report a family match only when the available bytes prove the classification
   rules below, including exclusion of conflicting root streams. An incomplete
   prefix, the CFB signature alone, and filename or media-type hints all yield
   no legacy match. The explicit reader validates the input independently.
2. **CLI and Writer.** For automatic selection, peek for the eight-byte CFB
   signature within the caller's prefix limit. Route an identified CFB through
   the classifier before invoking the regular catalog. For other inputs use
   the existing catalog. If the caller's prefix budget cannot hold the
   signature, the explicit format path remains available. The CLI's `probe`
   command reports the same classification as its automatic load path.
3. **Bounded inspection.** The classifier resolves CFB metadata and the small
   identifying portion of each candidate stream. It may inspect up to
   `min(MaxDocumentBytes, 16 MiB)` of physical bytes per classification,
   charging repeated reads, and at most 65,536 directory entries. Actual
   file size and the CFB sector size bound valid sector IDs. Count each visited
   sector and directory entry and stop repeated visits to a chain or tree node.
   Check cancellation before I/O and throughout traversal. Exhausting a bound
   returns a limit outcome and never falls back to hint-only selection.
4. **Input reuse.** Inspect seekable `DocumentInput` in place under its
   `MaxDocumentBytes` ceiling. An opt-in caller with a non-seekable CFB may
   materialize once within `MaxDocumentBytes` and pass a single replayable
   snapshot to classification and read. The existing spool policy is also
   available to hosts that already supply one. On the seekable path the
   selected codec revalidates identity and the structures it consumes.

| Validated evidence | Automatic selection | Explicit `xls` or `doc` read |
|---|---|---|
| Root `Workbook` begins with a BIFF8 workbook-globals BOF (version `0x0600`, workbook substream `0x0005`) | XLS | XLS rechecks the evidence. DOC rejects the mismatch. |
| Root `WordDocument` starts with a valid Word binary FIB base (`wIdent` `0xA5EC`) | DOC | DOC validates the complete FIB, payload version and selected table. XLS rejects the mismatch. |
| An identifiable older `Book`/BIFF or earlier Word variant, or a recognized family with a later version outside the matrix | Classify as the appropriate family when the header proves it. Reject unsupported version. | Return unsupported version for the matching family. |
| Recognized family with password encryption, obfuscation or template markers | Route to its reader. Reject the protected input or template before projecting content. | Same result. |
| Two competing family identities at the root, including a root encrypted-package identity alongside a legacy identity | Reject as ambiguous. | Reject as ambiguous. |
| Root `EncryptionInfo` and `EncryptedPackage` together, with no competing identity | Reject as an encrypted Office package outside these previews. | Same result. |
| Directory and header valid, with no supported root identity | Report an unsupported compound file. A nested `Workbook` or `WordDocument` cannot establish identity. | Reject the mismatch. |
| CFB has duplicate root family entries, damaged identification structures or a candidate stream with an invalid header | Reject as malformed. | Same result. |
| Recognized family whose codec is absent from this host | Report `document.capability.not-composed`. | Use the host's normal missing-format behavior. |
| Input has a different file signature, including ZIP, plain text, HTML or RTF | Use the regular catalog. | Reject the mismatch. |

The BIFF8 `Workbook` is authoritative in dual-save files containing a companion
`Book` stream. Word version identification accepts a direct FIB base version
with the matching structure size when the extension is absent. A LibreOffice
pilot exercised that form. [Pilot records](../guides/legacy-office-fixtures.md#pilot-records)

A recognized payload wins over misleading extensions and media types in
automatic selection. The explicit selection is binding and a mismatch stops
the read. A filename or MIME hint may appear in a UI explanation of the
mismatch and carries no weight in identification.
[Workbook stream](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/f682f4b0-8c6b-444e-83f8-52d156f1e8ba)
[BIFF BOF](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/4d6a3d1e-d7c5-405f-bbae-d01e9cb79366)
[Word FIB base](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-doc/26fb6c06-4e5c-4778-ab4e-edbf26a545bb)
[Encrypted package stream](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-offcrypto/b60c8b35-2db2-4409-8710-59d88a793f83)
