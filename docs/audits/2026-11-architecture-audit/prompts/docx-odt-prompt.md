# Phase 1 Research Task Brief — DOCX & ODT Codecs

```text
The following is a <SYSTEM_MESSAGE> not actually sent by the user. It is provided by the system as important information to pay attention to.

<SYSTEM_MESSAGE>
[Message] timestamp=2026-11-27T16:17:14Z sender=b6bea282-a158-4328-9b42-07685e65fa35 priority=MESSAGE_PRIORITY_HIGH content=You are assisting with Phase 1 (Cross-Codec Architecture Analysis) of the Broiler.Documents audit. Do NOT modify any files.

Your assigned scope is ALL 58 C# source files in:
1. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Docx` (36 `.cs` files)
2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Odt` (22 `.cs` files, including `Resources\SvgRasterizer.cs` and `Resources\SvmRasterizer.cs`)

Also read `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Packaging\DocumentPackage.cs` and `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Resources\DocumentImageFormats.cs` for context on what is already shared.

Execution rules:
- You MUST read EVERY SINGLE `.cs` file in both directories completely (for files >800 lines such as `DocxReader.cs`, `DocxWriter.cs`, `OdtReader.cs`, `OdtStyles.cs`, `OdtWriter.cs`, `SvgRasterizer.cs`, read all line ranges until the end of the file). Do not skip any file.
- Batch your `read_file` calls in parallel (e.g. 10-15 reads per turn) to work efficiently.

Identify and report in detail:
1. **Explicit File Inventory**: List all 58 files with exact line counts read and a brief 1-line role description.
2. **Cross-Codec & Intra-Codec Duplication / Consolidation Candidates** (between DOCX and ODT, internally within DOCX or ODT, or potentially shared with XLSX/ODS/HTML/RTF/PDF):
   - Codec entry-point boilerplate (`Probe`, `Read`, `Write`, `Read(DocumentReadRequest)`, `Write(DocumentWriteRequest)`, options validation, byte ceiling / `DocumentInput` handling, `StatusFrom` / destination state handling)
   - ZIP package reading/writing, OPC `.rels` / `[Content_Types].xml`, ODF `mimetype` / `META-INF/manifest.xml` / flat XML
   - Image handling: intrinsic pixel dimension sniffing (PNG, JPEG, GIF, BMP, TIFF, WebP headers), EMF/WMF/SVG/SVM rasterization, PNG encoding (`EncodePng` / CRC32), `DocumentConversionContextBuilder` / `DocumentResourceGate` patterns
   - Chart previews (`DocxChartPreview` / `DocxChartBars` vs `OdtChartPreview`)
   - Document builders (`DocxDocumentBuilder` vs `OdtDocumentBuilder`), paragraph/run/list/table/note/section assembly
   - Metadata reading/writing (`DocxMetadata` vs `OdtMetadata`, `DocumentMetadataReport`)
   - Units, colors, hex parsing, border/shading/gradient/path parsing (`OdtUnits`, `DocxValueReader`, `DocxDrawingColor`, `DocxWordColor`, `DocxVmlPath` vs `OdtCustomShapePath` vs `SvgRasterizer` path parser)
   - Revisions, fields, numbering, styles, table readers

For EVERY candidate, provide:
- Exact file paths, class/method names, and exact line numbers (e.g., `DocxImages.cs:L120-L185`).
- Concrete description of what is identical vs. where format-specific semantics differ (never assume similar-looking code is semantically interchangeable — highlight differences explicitly!).
</SYSTEM_MESSAGE>
```n