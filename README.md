# Broiler.Documents.Codecs

[![CI](https://github.com/Broiler-Platform/Broiler.Documents.Codecs/actions/workflows/ci.yml/badge.svg)](https://github.com/Broiler-Platform/Broiler.Documents.Codecs/actions/workflows/ci.yml)
[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](https://github.com/Broiler-Platform/Broiler.Documents.Codecs/blob/main/LICENSE)

`Broiler.Documents.Codecs` holds Broiler's format-dependent document codecs and
the `broilerdoc` command-line tool, built over the format-independent core
packages from [Broiler.Documents](https://github.com/Broiler-Platform/Broiler.Documents).

> **Preview release.** `0.1.0-preview.N` packages are previews. Public
> APIs and behaviour are not frozen and may change before `1.0`. The codecs parse
> untrusted input — RTF control words, Open XML and OpenDocument packages, HTML,
> CSV records, and PDF object graphs — and must be treated as security-sensitive.

## Installation

Add a package per format you actually read or write — none is pulled in
automatically, and there is no meta-package:

```bash
dotnet add package Broiler.Documents.Rtf --prerelease
```

## Packages

Thirteen preview codec packages and one shared infrastructure package are
built. All target `net10.0`, ship XML
documentation and a `.snupkg` symbol package, and are built deterministically
with SourceLink.

| Package | Role |
| --- | --- |
| `Broiler.Documents.Rtf` | RTF reader/writer for the documented first-release subset. |
| `Broiler.Documents.Docx` | DOCX reader/writer for a safe Open XML WordprocessingML subset. |
| `Broiler.Documents.Doc` | Read and write previews for unencrypted DOC binary documents. |
| `Broiler.Documents.Odt` | ODT reader/writer for a safe OASIS OpenDocument text subset. |
| `Broiler.Documents.Html` | HTML document/fragment codec over `Broiler.Dom` and `Broiler.Dom.Html`. |
| `Broiler.Documents.Markdown` | Markdown codec for a safe CommonMark-oriented subset. |
| `Broiler.Documents.Csv` | CSV/TSV codec: reads delimited values into a table in the model and writes tables back out. |
| `Broiler.Documents.Xlsx` | XLSX codec: reads and writes Open XML SpreadsheetML workbooks into and from the model. |
| `Broiler.Documents.Xls` | Read and write previews for unencrypted BIFF8 XLS workbooks. |
| `Broiler.Documents.Ods` | ODS codec: reads and writes OASIS OpenDocument spreadsheets into and from the model. |
| `Broiler.Documents.Pdf` | Preview PDF codec for logical text import and deterministic PDF 1.7 writing, plus `PdfRasterPageWriter`. |
| `Broiler.Documents.Pdf.Fonts` | Optional PDF font-program reader over `Broiler.Graphics`. |
| `Broiler.Documents.Pdf.Images` | Optional PDF image filters and ICC colour-profile reader over the managed `Broiler.Media` image codecs. |
| `Broiler.Documents.LegacyOffice` | Shared compound-file reader, writer and content classifier for legacy Office integration. |

### Dependency direction

All format codecs consume `Broiler.Documents` and `Broiler.Documents.Model` as
versioned NuGet packages pinned in `Directory.Packages.props`:

```text
Broiler.Documents.Rtf / Docx / Odt / Markdown / Csv / Xlsx / Ods / Pdf
  -> Broiler.Documents, Broiler.Documents.Model
Broiler.Documents.Html
  -> Broiler.Documents, Broiler.Documents.Model, Broiler.Dom, Broiler.Dom.Html
Broiler.Documents.Pdf.Fonts
  -> Broiler.Documents.Pdf, Broiler.Graphics
Broiler.Documents.Pdf.Images
  -> Broiler.Documents.Pdf, Broiler.Media.Image.Managed, Broiler.Graphics
Broiler.Documents.Xls / Doc
  -> Broiler.Documents, Broiler.Documents.Model, Broiler.Documents.LegacyOffice
Broiler.Documents.LegacyOffice
  -> Broiler.Documents
```

## Command line & conformance suites

`src/Broiler.Documents.Cli` (`broilerdoc`) composes the codecs and core
`Broiler.Documents.Pagination` / `Broiler.Documents.FormatCodes` packages to
create, edit, convert, render, and compare documents. It is held at
`IsPackable=false`.

- `src/tests/Broiler.Documents.Corpus`: runs round-trip checks over `broilerdoc`
  against `tests/corpus/corpus-baseline.json`.
- `src/tests/Broiler.Documents.Office`: nightly/dispatchable LibreOffice
  conformance runner against `tests/office/office-baseline.json`.

## Building, testing, and packaging

```bash
dotnet build Broiler.Documents.Codecs.slnx -c Release
```

If developing against an unpublished local `Broiler.Documents` Core checkout in
`../Broiler.Documents`, pack Core first (`pwsh -File ../Broiler.Documents/eng/pack.ps1 -Version 0.1.0-preview.36`)
and restore Codecs against it:

```powershell
pwsh -File ./eng/restore-local.ps1
dotnet build Broiler.Documents.Codecs.slnx -c Release --no-restore
```

For an unpublished Media dependency, pack the version pinned in
`Directory.Packages.props` from the Media checkout and pass its package directory
to `pwsh -File ./eng/restore-local.ps1 -MediaArtifacts ../Broiler.Media/artifacts`.
Pass `-CoreArtifacts` as well when testing with unpublished Core packages.

Run unit tests, the corpus suite, and package verification:

```powershell
pwsh -File ./eng/run-tests.ps1 -Configuration Release
dotnet run --project src/tests/Broiler.Documents.Corpus -c Release --no-build
pwsh -File ./eng/pack.ps1
```

## License

Broiler.Documents.Codecs is licensed under the [Apache License 2.0](https://github.com/Broiler-Platform/Broiler.Documents.Codecs/blob/main/LICENSE).
