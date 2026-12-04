# Phase 1 Research Task Brief — RTF, HTML, Markdown & CLI

```text
The following is a <SYSTEM_MESSAGE> not actually sent by the user. It is provided by the system as important information to pay attention to.

<SYSTEM_MESSAGE>
[Message] timestamp=2026-11-27T16:17:19Z sender=b6bea282-a158-4328-9b42-07685e65fa35 priority=MESSAGE_PRIORITY_HIGH content=You are assisting with Phase 1 (Cross-Codec Architecture Analysis) of the Broiler.Documents audit. Do NOT modify any files.

Your assigned scope is ALL 72 C# source files in RTF, HTML, Markdown, and CLI:
1. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Rtf` (21 `.cs` files)
2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Html` (10 `.cs` files)
3. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Markdown` (7 `.cs` files)
4. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Cli` (34 `.cs` files across root, `Commands\`, `Comparison\`, `Composition\`, `Documents\`, `Infrastructure\`, `Rendering\`)

Also read `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Resources\DocumentImageFormats.cs` and `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Text\Windows1252.cs` for context.

Execution rules:
- You MUST read EVERY SINGLE `.cs` file across all 4 projects completely (for files >800 lines such as `RtfReader.cs`, `RtfWriter.cs`, `HtmlReader.cs`, `DocumentComparison.cs`, `TableIntrospection.cs`, read all line ranges to EOF). Do not skip any file.
- Batch `read_file` calls in parallel (12-16 per turn) to work efficiently.

Identify and report in detail:
1. **Explicit File Inventory**: List all 72 files with exact line counts read and a 1-line role description.
2. **Cross-Codec & Intra-Codec Duplication / Consolidation Candidates**:
   - Exact/near-exact duplicates: e.g. `Html\DataUriParser.cs` vs `Markdown\DataUriParser.cs`!
   - Image handling across RTF, HTML, Markdown, and CLI (`HtmlImagePixels.cs`, `RtfReader` picture/blip reading & dimension sniffing, `RtfWriter` picture emission, `HtmlWriter` / `MarkdownWriter` base64 data URI emission, `Cli\Documents\PictureEncoding.cs`, `DocumentImageFormats` usage vs re-invented MIME/signature tables!)
   - Codec entry-point boilerplate (`RtfDocumentCodec`, `HtmlDocumentCodec`, `MarkdownDocumentCodec`, `ConfiguredCsvCodec`, `ReadOnlyCodec`: `Probe`, UTF-8 BOM skipping / prefix whitespace skipping, `Read`, `Write`, stream materialization / byte limits, options validation, `DocumentMetadataReport`)
   - CSS / Color / Unit / Length parsing (`HtmlCss.cs`, `HtmlStyleSheet.cs`, `HtmlPage.cs`, `HtmlPageBackground.cs` — hex colors, named colors, `rgb()`, `pt`/`px`/`in`/`cm`/`mm`/`em`/`%` conversions)
   - RTF internal or cross-codec overlaps: twip <-> point conversions, Windows-1252 / code page tables (`RtfCodePage.cs` vs `Windows1252.cs`), `RtfDateTime` vs `DocumentMetadata`, `RtfLists` / `RtfWriteLists`, `RtfTableBuilder`, `RtfShapeGroups` / `RtfLegacyDrawing`
   - Note/footnote/endnote numbering or rendering in `HtmlWriter` / `MarkdownWriter` / `RtfWriter` vs Core `DocumentNote` / `NoteNumberer`
   - Anything in `Broiler.Documents.Cli` (`DocumentIo.cs`, `PictureEncoding.cs`, `TableExtraction.cs`, `TableIntrospection.cs`, `FontResolution.cs`, `PageSetup.cs`, `ReadOnlyCodec.cs`) that duplicates Core/Codec functionality or belongs in Core/`src/Shared`.

For EVERY candidate, provide exact file paths, class/method names, exact line numbers, and explicit semantic differences!
</SYSTEM_MESSAGE>
```n