# Legacy Office compound files

`Broiler.Documents.LegacyOffice` provides the shared reader and content
classifier for the XLS and DOC previews. The codec projects own workbook and
document semantics. Hosts compose selection explicitly through the existing
catalog. [Design decision](../adr/0018-legacy-office-read-preview.md)
[Source evidence](../ip/legacy-office-sources.md)

## Writer

The common CFB v3 writer orders root entries deterministically and allocates
regular and mini streams, including FAT and DIFAT sectors, within a 64 MiB
output budget. The DOC and XLS codecs finish preflight and package generation
before touching the destination. Atomic writes require a staged request.
Generation failure or cancellation before publication reports `NotStarted`.
Publication failure after a stream write may report `PartialDestination`.
Hosts that stage to a temporary file report `Committed` after replacement.
[MS-CFB](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/)

Use the result status, destination state, diagnostic code and severity for
programmatic decisions. The message is display text. A codec may return
`Partial` with `Committed` for a complete file in the requested stream.
The CLI and Writer Save As can hold that staged file for review before
publishing it. At the CLI, declining a partial export maps to
`legacy-office.write.approval-required` and `NotStarted` for the actual
destination.

## Reader

The reader accepts CFB major versions 3 and 4. It builds an allocation index
from the header, DIFAT, FAT, directory and MiniFAT. It walks storage trees
iteratively and verifies the lengths, endpoints and sector ownership of
reachable streams before exposing any bytes. The directory index uses
case-insensitive root-stream lookup and keeps nested storage separate. It
distinguishes missing streams from present, empty streams. Version 3 lengths
use their low 32 bits for compatibility with older writers. Version 4 lengths
use the full 64-bit field. [MS-CFB directory entries](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-cfb/b37413bb-f3ef-4adc-b18e-29bddd62c26e)

A codec opens a validated container with `OpenForRead` or `OpenForReadAsync`
and reads named streams by offset into caller-owned buffers. The returned byte
count respects each stream's length. The reader performs no stream-content
allocation from unopened streams on a seekable input. The shared input ceiling, a 65,536-entry
directory ceiling, and allocation-table size checks bound the structural work.
The reader honors cancellation during buffering, sector reads and traversal.
It borrows a seekable document at its current position and restores that
position at disposal. For non-seekable input it makes one bounded in-memory
copy. Existing caller-supplied spooling can be used through `DocumentInput`.

The DOCX ActiveX compatibility reader searches all directory entries by stream
name. The new reader resolves streams in their actual storage. A DOCX test
records the existing behavior for nested `contents`, so the ActiveX path
retains its current reader. [Characterization test](../../src/tests/Broiler.Documents.Docx.Tests/DocxActiveXTests.cs)

## Classification and host selection

| Input evidence | Verdict |
|---|---|
| Root `Workbook` and BIFF8 workbook-global BOF | XLS. A companion `Book` stream from a dual-save workbook leaves this identity intact. |
| Root `Book` or `Workbook` with an identifiable BIFF5/7 global header | XLS with `UnsupportedVersion`. |
| Root `WordDocument` and a valid Word binary FIB | DOC. The effective version comes from the extension if present, or the FIB base otherwise. A base version with a matching offset count covers the LibreOffice export that omits the extension. |
| Independently identified Word version outside the preview range | DOC with `UnsupportedVersion`. |
| Root `EncryptionInfo` and `EncryptedPackage` | Encrypted Office package. A second root family identity makes the result ambiguous. |
| No signature, unrelated compound file, invalid root evidence or two competing identities | Distinct status for catalog fallback, unsupported compound file, malformed input and ambiguity. |

For inspection, a host calls
`LegacyOfficeClassifier.Classify` or `ClassifyAsync` and resolves the result
with `SelectCodec`. The selected codec still validates identity during its
explicit read. A null match plus a diagnostic is terminal. A null match
without a diagnostic delegates to the existing catalog. The classifier
charges its reads against the tighter of the document ceiling and 16 MiB,
including repeats. A host can classify and read the same seekable input or
materialize a non-seekable compound file once and reuse that snapshot.
Classification alone can consume a non-seekable CFB input. Asynchronous
classification supports async snapshot buffering and uses bounded synchronous
sector reads for inspection. [Detection contract](../adr/0018-legacy-office-read-preview.md#detection-and-routing)

Hosts can call `ReadIfCompoundFile(catalog, request)` for a combined
classification and read. A null return delegates to the regular catalog.
The method inspects seekable inputs in place and captures forward-only
compound files once within the configured limit. The caller owns the input
and decides whether to accept a `Partial` result. The packages can be
installed independently. An application importing only DOC or only XLS adds
the corresponding codec and gets the shared reader as a dependency.

```csharp
using Broiler.Documents;
using Broiler.Documents.Doc;
using Broiler.Documents.LegacyOffice;

DocumentCodecCatalog catalog = new([new DocDocumentCodec()]);
using DocumentInput input = DocumentInput.FromStream(stream);
var request = new DocumentReadRequest(input);
DocumentCodecSelection selection =
    LegacyOfficeClassifier.ReadIfCompoundFile(catalog, request)
    ?? catalog.SelectAndRead(input, request.Options, request.Hints);
```

Codec prefix probes establish a match only when the bounded prefix contains
the directory and allocation metadata needed to prove a single family. They
ignore misleading extensions and MIME types. The classifier recognizes DOC
with a protected FIB base and leaves import-time password and template policy
to the codecs, along with the rest of payload parsing. The CLI uses the
classifier for automatic loads and `probe`. [CLI usage](../guides/cli.md#legacy-office-previews)

| Diagnostic | Meaning |
|---|---|
| `legacy-office.version.unsupported` | The identified version falls outside the preview. |
| `legacy-office.container.unsupported` | The compound-file version or contents fall outside the legacy Office reader. |
| `legacy-office.package.encrypted` | The root contains an encrypted Office package. |
| `legacy-office.container.ambiguous` | Valid root identities compete. |
| `legacy-office.container.malformed` | The container or a candidate header is structurally invalid. |
| `legacy-office.format.mismatch` | An explicit legacy read chose a different family or received another format. |
| `document.input.too-large` | A file size, inspection byte, allocation table or directory budget was exceeded. |
| `document.operation.cancelled` | The request was cancelled. |
| `document.input.unreadable` | The input could not be read. |
| `document.capability.not-composed` | The host lacks a readable codec for the identified family. |

The focused tests construct both sector layouts, regular and mini streams,
extended DIFAT and bounded invalid structures. They also check seekable
position restoration, replayed input, cancellation and catalog routing through
the shared identity layer. The out-of-process LibreOffice pilots exercise real
XLS and DOC containers whose root directories sit beyond the default prefix.
[Fixture cases and pilot records](../guides/legacy-office-fixtures.md)
