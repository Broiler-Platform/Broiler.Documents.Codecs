# Phase 1 Research Task Brief — LegacyOffice & Binary Codecs

```text
The following is a <SYSTEM_MESSAGE> not actually sent by the user. It is provided by the system as important information to pay attention to.

<SYSTEM_MESSAGE>
[Message] timestamp=2026-11-27T16:17:16Z sender=b6bea282-a158-4328-9b42-07685e65fa35 priority=MESSAGE_PRIORITY_HIGH content=You are assisting with Phase 1 (Cross-Codec Architecture Analysis) of the Broiler.Documents audit. Do NOT modify any files.

Your assigned scope is ALL 14 C# source files in LegacyOffice and DOC, plus cross-checking against the 11 XLS files for binary/CFB/legacy-Office overlap:
1. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.LegacyOffice` (6 `.cs` files)
2. `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Doc` (8 `.cs` files)
3. Cross-check `D:\Broiler\Broiler.Documents.Codecs\src\Broiler.Documents.Xls` (11 `.cs` files) specifically for shared binary / CompoundFile / LegacyWrite / string / unit / color / codec boilerplate patterns with `LegacyOffice` and `Doc`.

Execution rules:
- You MUST read EVERY SINGLE `.cs` file in `LegacyOffice`, `Doc`, and `Xls` completely (all 25 files are <= 500 lines, so you can read them in 2 parallel batches!). Do not skip any file.

Identify and report in detail:
1. **Explicit File Inventory**: List all 14 files in `LegacyOffice` and `Doc` (plus confirm the 11 `Xls` files cross-checked) with exact line counts and 1-line role summary.
2. **Cross-Codec & Intra-Codec Duplication / Consolidation Candidates**:
   - `DocDocumentCodec` vs `XlsDocumentCodec` (`Probe`, `Read`, `Write`, `CompoundFileSource`, `LegacyOfficeClassifier`, `LegacyWrite`, encrypted/unsupported format rejection diagnostics, stream/request handling)
   - Binary reading/writing primitives (`BinaryPrimitives`, cursor/span bounds checking in `BiffCursor` vs `DocReader`/`DocFormatting`/`DocStyles`/`DocTables` vs `CompoundFile`/`CompoundFileWriter`)
   - Character encoding: Windows-1252 / ANSI vs UTF-16LE compressed/uncompressed string decoding and encoding across `Doc` and `Xls` (and `Windows1252.cs`)
   - Twips / points / half-points / COLORREF / ICO palette conversions in `Doc` vs `Rtf` / `Xls` / `EmfRasterizer`
   - Any logic in `Doc` or `Xls` that belongs in `Broiler.Documents.LegacyOffice` vs `src/Shared` vs staying format-specific.

For EVERY candidate, provide exact file paths, class/method names, exact line numbers, and explicit analysis of semantic differences.
</SYSTEM_MESSAGE>
```n