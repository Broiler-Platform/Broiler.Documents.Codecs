# Phase 1 Research Task Brief — PDF Subsystem

```text
The following is a <SYSTEM_MESSAGE> not actually sent by the user. It is provided by the system as important information to pay attention to.

<SYSTEM_MESSAGE>
[Message] timestamp=2026-11-27T16:17:17Z sender=b6bea282-a158-4328-9b42-07685e65fa35 priority=MESSAGE_PRIORITY_HIGH content=You are assisting with Phase 1 (Cross-Codec Architecture Analysis) of the Broiler.Documents audit. Do NOT modify any files.

Your assigned scope is ALL 76 C# source files in the PDF subsystem:
1. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf` (63 `.cs` files across root, `Filters\`, `Security\`, `Structure\`, `Syntax\`, `Text\`, `Writing\`)
2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf.Fonts` (3 `.cs` files)
3. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Pdf.Images` (10 `.cs` files)

Also read `D:\Broiler\Broiler.Documents\src\Broiler.Documents.Model\Fonts\FontMetadataReader.cs` (389 lines) and `D:\Broiler\Broiler.Documents.Codecs\src\Shared\Text\Windows1252.cs` (106 lines) to check for font-parsing and encoding overlap!

Execution rules:
- You MUST read EVERY SINGLE `.cs` file across all 3 PDF projects completely (76 files total; for files >800 lines like `PdfFeatureTally.cs`, `PdfReader.cs`, `PdfObjectStore.cs`, `PdfContentInterpreter.cs`, `PdfReadingOrder.cs`, `PdfTableGrid.cs`, `PdfPageLayout.cs`, `PdfWriter.cs`, read all line ranges to EOF). Do not skip any file.
- Batch `read_file` calls in parallel (12-18 files per turn) so you finish in ~6 turns cleanly.

Identify and report in detail:
1. **Explicit File Inventory**: List all 76 files with exact line counts read and a 1-line role description.
2. **Cross-Codec & Intra-Codec Duplication / Consolidation Candidates**:
   - Overlaps with `Broiler.Documents` Core or `src/Shared`:
     - `XmpMetadata.cs` / `PdfMetadataReader.cs` vs `DocumentPackage.LoadXml`, `DocumentTimestamp` (W3C-DTF parsing!), `DocumentMetadata`, `DocumentMetadataReport`
     - `PdfEncodings.cs`, `PdfWinAnsiEncoder.cs`, `PdfPasswordEncoding.cs` vs `src/Shared/Text/Windows1252.cs`
     - `Broiler.Documents.Pdf.Fonts\GraphicsFontProgramReader.cs` / `PdfFont.cs` / `PdfFontProgram.cs` / `PdfFontMetrics.cs` vs `Broiler.Documents.Model\Fonts\FontMetadataReader.cs` and `Broiler.Graphics`
     - `PdfPageLayout.cs` / `PdfWriter.cs` / `PdfRasterPageWriter.cs` vs `Broiler.Documents.Pagination` (`DocumentLayout`, `DocumentPaginator`, `DisplayListBridge`) and `EmfRasterizer.EncodePng` / ZLib / image dimension / JPEG sniffing
     - `PdfTableGrid.cs` / `PdfTableProjector.cs` vs `Broiler.Documents.Model\Tables\TableTopologyMap.cs`
     - `PdfUriPolicy.cs` vs `DocumentLinkTarget.cs` (note intentional policy differences!)
   - Internal duplication within `Pdf`, `Pdf.Fonts`, and `Pdf.Images`:
     - Stream/buffer bounded reading, deflate/zlib/flate, hex/ASCII85, big-endian/little-endian binary helpers, filter parameter reading (`JpegStreamFilter`, `JpxStreamFilter`, `CcittFaxStreamFilter`, `Jbig2StreamFilter`, `BuiltInFilters`, `PdfFilterPipeline`)
     - Color conversion / sRGB / ICC math, matrix math (`PdfMatrix`), ligature / Unicode mapping tables

Remember `Broiler.Documents.Pdf.csproj` has strict dependency guards (`PdfDeliveryGuardTests`: references ONLY `Broiler.Documents` and `Broiler.Documents.Model`, no `Broiler.Graphics` or `Broiler.Media`), though `Compile Include="..\Shared\..."` of pure BCL/Model helpers is worth evaluating carefully against guard tests!
For EVERY candidate, provide exact file paths, class/method names, exact line numbers, and semantic differences.
</SYSTEM_MESSAGE>
```n