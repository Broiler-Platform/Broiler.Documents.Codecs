# Phase 3A runtime source inventory

Snapshot from 28 November 2026. Codecs base commit `aafb4a7166ab5fd6d7c0106064b9c1f0224f5607`,
with the existing Phase 2 and 2.5 worktree changes. Hashes cover exact source bytes.
A file is complete when its work-unit report records full inspected line ranges and evidence.
The inventory tracks one row per physical runtime source file, including source-linked helpers.

## Shared codec source (18)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Shared/Packaging/BoundedStreamReader.cs](../../../src/Shared/Packaging/BoundedStreamReader.cs) | 88 | `840457faa2596097da12f8568812d9a801c35d8778d5423d48f9cdab6e7a1544` |
| [src/Shared/Packaging/DocumentPackage.cs](../../../src/Shared/Packaging/DocumentPackage.cs) | 266 | `0fb0c716b8ef2c8604680e5c82796caef612c84948930ead4fa427bbf7e2002b` |
| [src/Shared/Packaging/OdfPackage.cs](../../../src/Shared/Packaging/OdfPackage.cs) | 548 | `6b48cd5dc76b843f74caac427135fb4f5ec8581f34101441d984551f0b984031` |
| [src/Shared/Packaging/OpcPackage.cs](../../../src/Shared/Packaging/OpcPackage.cs) | 188 | `aa2ae751bf26b26f186a151a606dd092713003059ca60d4bdc1130aee676a245` |
| [src/Shared/Packaging/ZipPrefixScanner.cs](../../../src/Shared/Packaging/ZipPrefixScanner.cs) | 138 | `75d73e5ed8ec781c868c3a4b66b93c7ff7e618bfef78e8ab373b1183f123c5a3` |
| [src/Shared/Resources/DataUriParser.cs](../../../src/Shared/Resources/DataUriParser.cs) | 130 | `b31d48354fda8871ff71fca94fd9a57022406e5d6016772700b140d003bf5c4e` |
| [src/Shared/Resources/DocumentImageFormats.cs](../../../src/Shared/Resources/DocumentImageFormats.cs) | 285 | `0c0dd30c179dacab4ee8d3e1658790ff23cdb6203a117ead915a7bac464e151f` |
| [src/Shared/Resources/EmfRasterizer.cs](../../../src/Shared/Resources/EmfRasterizer.cs) | 955 | `0b612109e9bba4d4ec8cdc815a1784fc8aa637c069cfeb033b2e59bd48adc3db` |
| [src/Shared/Resources/SvgRasterizer.cs](../../../src/Shared/Resources/SvgRasterizer.cs) | 1,000 | `d9d07de3da2ec5de8bc7854a43dfbf3fa04f33d8331acdb6aba3547548b7f0f2` |
| [src/Shared/Resources/SvmRasterizer.cs](../../../src/Shared/Resources/SvmRasterizer.cs) | 768 | `063e24ab66acf2b1ccac14a4a1c0732b113c961a7d17cab190ae9e4650de3bdd` |
| [src/Shared/Resources/WmfRasterizer.cs](../../../src/Shared/Resources/WmfRasterizer.cs) | 481 | `b9e3372ce2009508c1c89f4922d51d1825da9df9ceed97140e8e74474992a143` |
| [src/Shared/Spreadsheets/SpreadsheetColumnWidth.cs](../../../src/Shared/Spreadsheets/SpreadsheetColumnWidth.cs) | 30 | `01338bb3e4978748ae90d45faf5d29b1e7e8121e6c66ab7bcf910c7a69fb538e` |
| [src/Shared/Spreadsheets/SpreadsheetHyperlinks.cs](../../../src/Shared/Spreadsheets/SpreadsheetHyperlinks.cs) | 97 | `2aecb07e5926f7723c48211d013b3a84973114e2507f77ea8313af360ef1e5b3` |
| [src/Shared/Spreadsheets/SpreadsheetIndexedPalette.cs](../../../src/Shared/Spreadsheets/SpreadsheetIndexedPalette.cs) | 19 | `f79b85c1ee668cd603486b9227ddf4f3a599acd971ec13fa7c29c60145c6be53` |
| [src/Shared/Spreadsheets/SpreadsheetNumberFormats.cs](../../../src/Shared/Spreadsheets/SpreadsheetNumberFormats.cs) | 124 | `9697b42cbca35ad6eaf9ad344ffec92e710520f5863d4c854969fd5c4a04903b` |
| [src/Shared/Text/MediaTypeHeader.cs](../../../src/Shared/Text/MediaTypeHeader.cs) | 80 | `2471c48322bac1bab5b3ff1f803e6172a30425b41b06d46d9095287955d84e15` |
| [src/Shared/Text/TextPrefixScanner.cs](../../../src/Shared/Text/TextPrefixScanner.cs) | 18 | `90defb8ceb5e958e5a70f86e2b3c6f8d063577482b0e2fde3f906a179afc2104` |
| [src/Shared/Text/Windows1252.cs](../../../src/Shared/Text/Windows1252.cs) | 151 | `968dade0702663c8f4c3134a6a76cc0a4a2931c5ba880059cf95475cf8716615` |

## PDF, fonts and images (79)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Pdf.Fonts/CffGlyphNames.cs](../../../src/Broiler.Documents.Pdf.Fonts/CffGlyphNames.cs) | 413 | `fd6888996d57c3c43680b8844736aa637939380057c7d85efa0854e4c161cc99` |
| [src/Broiler.Documents.Pdf.Fonts/CffStandardStrings.cs](../../../src/Broiler.Documents.Pdf.Fonts/CffStandardStrings.cs) | 96 | `2ca2ca514e13309a7d0394f079448ed4d95e0bf7d27eb96e325eb4e08b3e0cff` |
| [src/Broiler.Documents.Pdf.Fonts/GraphicsFontProgramReader.cs](../../../src/Broiler.Documents.Pdf.Fonts/GraphicsFontProgramReader.cs) | 253 | `79ce8a616856bfcbe4aa679caf491abc82fa77e3604af4ebdd4bd7e98c8d3449` |
| [src/Broiler.Documents.Pdf.Images/CcittFaxStreamFilter.cs](../../../src/Broiler.Documents.Pdf.Images/CcittFaxStreamFilter.cs) | 88 | `0227b0a32208e8e050faccc206b2c5f14f4a7906f6bc03e8e2fe450e817a0e5a` |
| [src/Broiler.Documents.Pdf.Images/IccColorProfileReader.cs](../../../src/Broiler.Documents.Pdf.Images/IccColorProfileReader.cs) | 67 | `ae8eccd522a0b45fd20928e93dcb36820d949e5d9d7a96fde7d87350f708ac84` |
| [src/Broiler.Documents.Pdf.Images/IccCurve.cs](../../../src/Broiler.Documents.Pdf.Images/IccCurve.cs) | 191 | `386b4742b40a985142243396b7bc6f37f9c1e55663ab70d71afcf47982ee1431` |
| [src/Broiler.Documents.Pdf.Images/IccLut.cs](../../../src/Broiler.Documents.Pdf.Images/IccLut.cs) | 400 | `1f633ab932b78bd7571865dd39ec6a2dd88a859f03f9b6065caf3eb574647f69` |
| [src/Broiler.Documents.Pdf.Images/IccProfile.cs](../../../src/Broiler.Documents.Pdf.Images/IccProfile.cs) | 221 | `3762f22181a56809d8e5e4e0a2978bcf0cc538023f4b6ed96b0986b744a81199` |
| [src/Broiler.Documents.Pdf.Images/IccSrgb.cs](../../../src/Broiler.Documents.Pdf.Images/IccSrgb.cs) | 141 | `c22221a8aaaa3d043ef8d6b934614eabe8084a8bd19e9aa8ab4a7eb4f1e02ee7` |
| [src/Broiler.Documents.Pdf.Images/IccTransform.cs](../../../src/Broiler.Documents.Pdf.Images/IccTransform.cs) | 229 | `294a70ed52152f82fb0ac8db2e22ebf9b69d3caf344a9abd1930aa3512fbc7f1` |
| [src/Broiler.Documents.Pdf.Images/Jbig2StreamFilter.cs](../../../src/Broiler.Documents.Pdf.Images/Jbig2StreamFilter.cs) | 67 | `19f51247db48b7ab618ec992ccfc79130017ca848e899d5ff34d6f322de72ad7` |
| [src/Broiler.Documents.Pdf.Images/JpegStreamFilter.cs](../../../src/Broiler.Documents.Pdf.Images/JpegStreamFilter.cs) | 304 | `e6f98886901f77b28627cedc7c76deea86e6445a42b2cfda86a0227f6a0d1b7a` |
| [src/Broiler.Documents.Pdf.Images/JpxStreamFilter.cs](../../../src/Broiler.Documents.Pdf.Images/JpxStreamFilter.cs) | 101 | `e68aeaba49fdc15bd147b6c6cdbdcbe83cdd688f061025f73e22e06d4664264c` |
| [src/Broiler.Documents.Pdf.Images/PdfImageFilterGuard.cs](../../../src/Broiler.Documents.Pdf.Images/PdfImageFilterGuard.cs) | 19 | `b3b614dea15e0cd84e8474b0c30bcc2a6c15f99201803559bc6e22328a441519` |
| [src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs](../../../src/Broiler.Documents.Pdf/Filters/BuiltInFilters.cs) | 329 | `c85cbe91eafb6a2ea5233faee4d30074ac0215fdd917d44c46b2b31e0602e702` |
| [src/Broiler.Documents.Pdf/Filters/IPdfStreamFilter.cs](../../../src/Broiler.Documents.Pdf/Filters/IPdfStreamFilter.cs) | 232 | `f0fd612df2b9a75bb2f81008f95b3c8539e2ce51251a4013d2b44dcd26e4a343` |
| [src/Broiler.Documents.Pdf/Filters/LzwDecodeFilter.cs](../../../src/Broiler.Documents.Pdf/Filters/LzwDecodeFilter.cs) | 237 | `a95b0caf35d52fdaaa0ba0d955145b7b4196db95988483e55c11f38c10c2025c` |
| [src/Broiler.Documents.Pdf/Filters/PdfFilterNames.cs](../../../src/Broiler.Documents.Pdf/Filters/PdfFilterNames.cs) | 84 | `e1ae239905c390e71332b623b367f2e77ed608d644189abd883cc761ce23796c` |
| [src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs](../../../src/Broiler.Documents.Pdf/Filters/PdfFilterPipeline.cs) | 393 | `8acde76aa4dad734692083eccc772c24d602a10783dc395eac932d9ea54d2995` |
| [src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs](../../../src/Broiler.Documents.Pdf/Filters/PdfPredictor.cs) | 262 | `6b43775738c30a8ae7431d56e757f771b6d5c31cebf53a9a76e1f7d73233a9db` |
| [src/Broiler.Documents.Pdf/PdfCodecServices.cs](../../../src/Broiler.Documents.Pdf/PdfCodecServices.cs) | 215 | `b63cd4a1b7903eb51caeeaa662b369502193cd0ff9aaeae1d0fb9ec07d360b9e` |
| [src/Broiler.Documents.Pdf/PdfDecryptionCredentials.cs](../../../src/Broiler.Documents.Pdf/PdfDecryptionCredentials.cs) | 43 | `cc81242eb4b054476edefe811d7c22575394d362e70dc26570757a82e326939e` |
| [src/Broiler.Documents.Pdf/PdfDiagnosticCodes.cs](../../../src/Broiler.Documents.Pdf/PdfDiagnosticCodes.cs) | 423 | `1056746548f6bb8176db025ca943c141f73a3c2808699737ae053d4b3e02fd48` |
| [src/Broiler.Documents.Pdf/PdfDocumentCodec.cs](../../../src/Broiler.Documents.Pdf/PdfDocumentCodec.cs) | 274 | `1416fe1728cd5f5648b18527b59f1ddd6b549548ac975f6f5029893b6f7e7653` |
| [src/Broiler.Documents.Pdf/PdfEncryptionInfo.cs](../../../src/Broiler.Documents.Pdf/PdfEncryptionInfo.cs) | 164 | `1a4281b98ea03f32e1ac239f126bbfe323dc8626959b738428068d2e01b37409` |
| [src/Broiler.Documents.Pdf/PdfFeatureTally.cs](../../../src/Broiler.Documents.Pdf/PdfFeatureTally.cs) | 1,541 | `21205807cd8973dbf963b9d44c6a9db08865734ba7b07a0fdda55bd85fcd87ab` |
| [src/Broiler.Documents.Pdf/PdfLimits.cs](../../../src/Broiler.Documents.Pdf/PdfLimits.cs) | 170 | `401017085af562b9a5f607bab6f7cb4df247f1884f0eb83c229361291ed5c8ad` |
| [src/Broiler.Documents.Pdf/PdfOptions.cs](../../../src/Broiler.Documents.Pdf/PdfOptions.cs) | 242 | `28351b91a532c91944071a03df99c8a4aa2b1d05bc715ff615eed7596c42dc70` |
| [src/Broiler.Documents.Pdf/PdfPageFurniture.cs](../../../src/Broiler.Documents.Pdf/PdfPageFurniture.cs) | 238 | `f2fa9d2814a76b8ee18f22bf69820044b5a3013a48bf24591aa1e5d573a744ee` |
| [src/Broiler.Documents.Pdf/PdfPageGeometryReader.cs](../../../src/Broiler.Documents.Pdf/PdfPageGeometryReader.cs) | 402 | `8b3ae3f709436886a0d1c43b0644b4933d85c945a896d0a1ae814d4e4d887f01` |
| [src/Broiler.Documents.Pdf/PdfReader.cs](../../../src/Broiler.Documents.Pdf/PdfReader.cs) | 1,068 | `793a21d209dd1ef5b2deb891c15ed7b505f1c728837dfef1617db4d0dd66d29d` |
| [src/Broiler.Documents.Pdf/PdfResults.cs](../../../src/Broiler.Documents.Pdf/PdfResults.cs) | 66 | `06715217b87b5427e9ff19a07ade13f9f3ab14a411b4accf0e39737efe0758a8` |
| [src/Broiler.Documents.Pdf/PdfUriPolicy.cs](../../../src/Broiler.Documents.Pdf/PdfUriPolicy.cs) | 161 | `300dc2125051a72f1c346264044c724b780089241addc515ea191858aa85469c` |
| [src/Broiler.Documents.Pdf/PdfWorkBudget.cs](../../../src/Broiler.Documents.Pdf/PdfWorkBudget.cs) | 342 | `6212398bbe1e78233d43308fb464f396be03eaf21d223e6b96c5bb5735d8decf` |
| [src/Broiler.Documents.Pdf/Security/IPdfRecipientDecryptor.cs](../../../src/Broiler.Documents.Pdf/Security/IPdfRecipientDecryptor.cs) | 64 | `baa5b9fb740b5b10db0589171c6abc507770e91e463ce7eb510e5fe444f75c3d` |
| [src/Broiler.Documents.Pdf/Security/PdfDecryptor.cs](../../../src/Broiler.Documents.Pdf/Security/PdfDecryptor.cs) | 397 | `6d243820114881bd33811790a65299c3ba62218e6b4ed2e3a45a805c9c7b7b93` |
| [src/Broiler.Documents.Pdf/Security/PdfPasswordEncoding.cs](../../../src/Broiler.Documents.Pdf/Security/PdfPasswordEncoding.cs) | 196 | `fcdff56f70c071eaf8cb6d90ba21140f7605cd293d3f52edc487ceeff93f8828` |
| [src/Broiler.Documents.Pdf/Security/PdfPublicKeySecurityHandler.cs](../../../src/Broiler.Documents.Pdf/Security/PdfPublicKeySecurityHandler.cs) | 294 | `37e084cea7e3c12eb6a9cfbfc361ddab43f6ede37a523c5579b891f1a2a8a408` |
| [src/Broiler.Documents.Pdf/Security/PdfSecurity.cs](../../../src/Broiler.Documents.Pdf/Security/PdfSecurity.cs) | 574 | `6821c62d73e8d6b0851b79ba83ba01f0ce67d5c5530e50ac5b30b5468555a540` |
| [src/Broiler.Documents.Pdf/Security/PdfStandardSecurityHandler.cs](../../../src/Broiler.Documents.Pdf/Security/PdfStandardSecurityHandler.cs) | 286 | `34cbead2f233feb6584642ebde4d09949191f7de48b5e637310a269f9bb618af` |
| [src/Broiler.Documents.Pdf/Security/Rc4.cs](../../../src/Broiler.Documents.Pdf/Security/Rc4.cs) | 52 | `38866debc74deb33daa1d2b0c7f240f8d13798171d609288e746bf94990f3a15` |
| [src/Broiler.Documents.Pdf/Structure/PdfMetadataReader.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfMetadataReader.cs) | 481 | `629d67c5689f2dc9839211588606360bf2ee5858e76ea45f60c6153237da5699` |
| [src/Broiler.Documents.Pdf/Structure/PdfObjectStore.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfObjectStore.cs) | 1,229 | `9a7c6c76f2b0feaa6f7d7f7ecaf93dcfe55f5f11a3db0b7229a388d18c45d2b7` |
| [src/Broiler.Documents.Pdf/Structure/PdfOptionalContent.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfOptionalContent.cs) | 188 | `629ecd68e550920d1331f9a105880a4a3ca3e0f1cac31d2b0006f27f5dcf587a` |
| [src/Broiler.Documents.Pdf/Structure/PdfPageTree.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfPageTree.cs) | 291 | `fa32e1cc3dc925df17fe2c9cdd252b1c5899c1b4fc09a4c8c67cbb53d84b982f` |
| [src/Broiler.Documents.Pdf/Structure/PdfStructureTree.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfStructureTree.cs) | 291 | `ac16fc30408b81050301867d5458851eec1f5e753cb01a1b019ad560888f6b24` |
| [src/Broiler.Documents.Pdf/Structure/PdfTextString.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfTextString.cs) | 64 | `5a1ec9abac07ef99f48c27991057d12409b3ae69cafdc1f8e8da68a9f6487c9f` |
| [src/Broiler.Documents.Pdf/Structure/PdfVersion.cs](../../../src/Broiler.Documents.Pdf/Structure/PdfVersion.cs) | 157 | `a4d0a4305418d20f90334b28b1c4cb7ade7a2963c86a833e0af83e4b1efb7e84` |
| [src/Broiler.Documents.Pdf/Syntax/PdfLexer.cs](../../../src/Broiler.Documents.Pdf/Syntax/PdfLexer.cs) | 473 | `b8400ce0f43bc1aad07a45fd8f8747db7db78db24073c79f9ae4c5579683aed5` |
| [src/Broiler.Documents.Pdf/Syntax/PdfObject.cs](../../../src/Broiler.Documents.Pdf/Syntax/PdfObject.cs) | 221 | `be4bb8d09b84ee5898d0c93ae4252d155f2e49baf6a7192704d12a0c2954a2fe` |
| [src/Broiler.Documents.Pdf/Syntax/PdfObjectParser.cs](../../../src/Broiler.Documents.Pdf/Syntax/PdfObjectParser.cs) | 327 | `b3d294c0951c69b551f945991ca5a2d9bbbc00ee2d5ff6f33e2273df6b4be681` |
| [src/Broiler.Documents.Pdf/Text/PdfCMap.cs](../../../src/Broiler.Documents.Pdf/Text/PdfCMap.cs) | 345 | `7e58c64ce6ff5b2c4d5349c02c48b38f8ca7f691482a6c5a34cb7ff0a90e9259` |
| [src/Broiler.Documents.Pdf/Text/PdfColorProfile.cs](../../../src/Broiler.Documents.Pdf/Text/PdfColorProfile.cs) | 120 | `bececf21a24062a3a10d49e7df4aafe09253574200812e83b6f6f21a9e3bb735` |
| [src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs](../../../src/Broiler.Documents.Pdf/Text/PdfContentInterpreter.cs) | 3,058 | `951e3fd30d786b6e07bc9f9880131a5f169b9496f869974d581ae8fb9b6525d5` |
| [src/Broiler.Documents.Pdf/Text/PdfEncodings.cs](../../../src/Broiler.Documents.Pdf/Text/PdfEncodings.cs) | 408 | `34dc97bb3824f1d31ddb0786c109a8c505c9f8ad3d4e6b349c51af4ed1db3966` |
| [src/Broiler.Documents.Pdf/Text/PdfFont.cs](../../../src/Broiler.Documents.Pdf/Text/PdfFont.cs) | 817 | `582d64c59e5ebb4f51eb1c7730085ab92516ecd8d3ba54a91da0afeae096f427` |
| [src/Broiler.Documents.Pdf/Text/PdfFontMetrics.cs](../../../src/Broiler.Documents.Pdf/Text/PdfFontMetrics.cs) | 230 | `6167672a14fe9bfc381be9f3da888728ce759255bbf67b14ec8a36ad70950795` |
| [src/Broiler.Documents.Pdf/Text/PdfFontProgram.cs](../../../src/Broiler.Documents.Pdf/Text/PdfFontProgram.cs) | 156 | `93972fd47eec64749ab1c8ef68f189c9c97948acb50d51d78edc7a8afce6ab1e` |
| [src/Broiler.Documents.Pdf/Text/PdfFontServiceMetricsAdapter.cs](../../../src/Broiler.Documents.Pdf/Text/PdfFontServiceMetricsAdapter.cs) | 108 | `09fd5328f8aaebcfc24056bca4b70b8d4bc1acc45d5f4fc4a53bf38d5bb28df6` |
| [src/Broiler.Documents.Pdf/Text/PdfImageSamples.cs](../../../src/Broiler.Documents.Pdf/Text/PdfImageSamples.cs) | 324 | `ff3428bd530570281442a98e991c1ab0427b12582fecf5f716b90db53e1341b5` |
| [src/Broiler.Documents.Pdf/Text/PdfLigatures.cs](../../../src/Broiler.Documents.Pdf/Text/PdfLigatures.cs) | 63 | `b6846f267b7c224d2900d19a03b8296755aaac0070166a07c241e1fce3a98280` |
| [src/Broiler.Documents.Pdf/Text/PdfLinkRegion.cs](../../../src/Broiler.Documents.Pdf/Text/PdfLinkRegion.cs) | 226 | `ce3303fcae0e5c13f13264d5a35000c796692495003155df524e36996d5f1c77` |
| [src/Broiler.Documents.Pdf/Text/PdfMatrix.cs](../../../src/Broiler.Documents.Pdf/Text/PdfMatrix.cs) | 71 | `ca66a5a66987000f7039b828ebfa43bb44d1da8135b31d71b33f12bf3fb8d39b` |
| [src/Broiler.Documents.Pdf/Text/PdfModelProjector.cs](../../../src/Broiler.Documents.Pdf/Text/PdfModelProjector.cs) | 763 | `bd80f1be4d005279f7237738232879696ef60b3856506ce6f880068786c6a453` |
| [src/Broiler.Documents.Pdf/Text/PdfPaintedFills.cs](../../../src/Broiler.Documents.Pdf/Text/PdfPaintedFills.cs) | 207 | `8dc8bf68321e38f5a3d6f9008f357b985ff530377f2c91a6dac89bc1d8dda3f7` |
| [src/Broiler.Documents.Pdf/Text/PdfPaintedMark.cs](../../../src/Broiler.Documents.Pdf/Text/PdfPaintedMark.cs) | 53 | `96a5264dfe9e840d318992abfb4f0926867f9fd164f1712655af43ee586da532` |
| [src/Broiler.Documents.Pdf/Text/PdfPlacedImage.cs](../../../src/Broiler.Documents.Pdf/Text/PdfPlacedImage.cs) | 59 | `3a5e06b8af06bcad31d01e195f8d24cab05985710fea50dc3fc1c4c522df1cc0` |
| [src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs](../../../src/Broiler.Documents.Pdf/Text/PdfReadingOrder.cs) | 1,069 | `728d5471e88977d1945ce10b8dc16ba376e384377c2c3e3fbe632d006fc2304f` |
| [src/Broiler.Documents.Pdf/Text/PdfTableGrid.cs](../../../src/Broiler.Documents.Pdf/Text/PdfTableGrid.cs) | 1,482 | `ca852416edda4968e933986267bf62e3cc2090b5d8d72bd4301af93c6227a413` |
| [src/Broiler.Documents.Pdf/Text/PdfTableProjector.cs](../../../src/Broiler.Documents.Pdf/Text/PdfTableProjector.cs) | 448 | `1718bd0f87556de0e8e11401dac8a0cc943971512d50ad45b5e7d95f4f35ed07` |
| [src/Broiler.Documents.Pdf/Text/PdfTextDecorations.cs](../../../src/Broiler.Documents.Pdf/Text/PdfTextDecorations.cs) | 246 | `8f50bda26b1c75364de3520590d937ada8b2c7ab21127968fdaa00be7be0e114` |
| [src/Broiler.Documents.Pdf/Text/PdfTextFragment.cs](../../../src/Broiler.Documents.Pdf/Text/PdfTextFragment.cs) | 306 | `5f2b33c8c4400ae1eed3251a19ffa3c1057b32465f69c994353b65247e948eff` |
| [src/Broiler.Documents.Pdf/Text/PdfTextFrame.cs](../../../src/Broiler.Documents.Pdf/Text/PdfTextFrame.cs) | 125 | `4ab86e5581476afb69cd6d33c35ddbcc3c879fd429e82f7f97a942cd78883e3e` |
| [src/Broiler.Documents.Pdf/Writing/PdfPageLayout.cs](../../../src/Broiler.Documents.Pdf/Writing/PdfPageLayout.cs) | 2,260 | `1983e5547c7e37e4852ab584048243425623ab965a66a12c99db015741ae1d3b` |
| [src/Broiler.Documents.Pdf/Writing/PdfRasterPageWriter.cs](../../../src/Broiler.Documents.Pdf/Writing/PdfRasterPageWriter.cs) | 264 | `3acd781d0fc42528fff35373e8dcc9b5b1754a85368d778a3387c080955190a8` |
| [src/Broiler.Documents.Pdf/Writing/PdfSyntaxPrimitives.cs](../../../src/Broiler.Documents.Pdf/Writing/PdfSyntaxPrimitives.cs) | 66 | `d67c4380ebfa57f011b1f021f75b73e45f98a05807099d5a368d9d80517fa515` |
| [src/Broiler.Documents.Pdf/Writing/PdfWinAnsiEncoder.cs](../../../src/Broiler.Documents.Pdf/Writing/PdfWinAnsiEncoder.cs) | 68 | `0cf15e7ae514a38c1e820156df9535e94295d159a0c7fd29be9fcf43723edad7` |
| [src/Broiler.Documents.Pdf/Writing/PdfWriter.cs](../../../src/Broiler.Documents.Pdf/Writing/PdfWriter.cs) | 913 | `fd0f772f3ab22a347e30a952db4e548cf67eeb17acb2ef54e682de5f8906a40d` |
| [src/Broiler.Documents.Pdf/XmpMetadata.cs](../../../src/Broiler.Documents.Pdf/XmpMetadata.cs) | 660 | `bbd0cf52a86db1273101563587046547d6b672fcd6542d6f3ae02452c6849d8e` |

## LegacyOffice, DOC and XLS (26)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Doc/DocDocumentCodec.cs](../../../src/Broiler.Documents.Doc/DocDocumentCodec.cs) | 71 | `4aaf9dd6f84d6e464b012ed32b17328f1481e66846715107a06658ef61cd2b2e` |
| [src/Broiler.Documents.Doc/DocFormatting.cs](../../../src/Broiler.Documents.Doc/DocFormatting.cs) | 371 | `bd3e7fe428afcbacd5dba042eb8e4980e1d0d692ca73eb0111293dc8d89c2a7f` |
| [src/Broiler.Documents.Doc/DocProjection.cs](../../../src/Broiler.Documents.Doc/DocProjection.cs) | 326 | `8da449f2a91c2de48d0e7b1d2c9249063d0b5300d6d584f7735d5f02ce7d9302` |
| [src/Broiler.Documents.Doc/DocReader.cs](../../../src/Broiler.Documents.Doc/DocReader.cs) | 252 | `04131ea4b101d7df76c71bad25b1f8b7976636dc614351966c284ff3674604af` |
| [src/Broiler.Documents.Doc/DocStyles.cs](../../../src/Broiler.Documents.Doc/DocStyles.cs) | 252 | `43a07ccb0a2157089fec5219c96908ea6debd104cf678794e30f87e1cb30aff4` |
| [src/Broiler.Documents.Doc/DocTables.cs](../../../src/Broiler.Documents.Doc/DocTables.cs) | 188 | `2a48af313e739e1f45e3a1eaddf493e0248b55e529d78e23f80a52f86662295f` |
| [src/Broiler.Documents.Doc/DocWriter.cs](../../../src/Broiler.Documents.Doc/DocWriter.cs) | 307 | `82471d3295ba46993bc85df59c62e649332cb356d492f210af271ade36f639e1` |
| [src/Broiler.Documents.Doc/DocWriterFormatting.cs](../../../src/Broiler.Documents.Doc/DocWriterFormatting.cs) | 345 | `af36e053a8bfce175c9c2e10e35a39e92efdd2a1638bfb1d6daea47852d873e2` |
| [src/Broiler.Documents.LegacyOffice/CompoundFile.cs](../../../src/Broiler.Documents.LegacyOffice/CompoundFile.cs) | 411 | `fd5b0832a0e03e8c531b13c8b9ca6083d8b94ee0a8481d548745b77a24370900` |
| [src/Broiler.Documents.LegacyOffice/CompoundFileSource.cs](../../../src/Broiler.Documents.LegacyOffice/CompoundFileSource.cs) | 119 | `52d119f9b76eccbf378fb8379b34a6b230f4e8fe34b459b2d39bf1985852de85` |
| [src/Broiler.Documents.LegacyOffice/CompoundFileWriter.cs](../../../src/Broiler.Documents.LegacyOffice/CompoundFileWriter.cs) | 197 | `7c07a6f1f5162cb23c5fa67c9f8f37b8a5f86dfcf1525c49d0d5b3ed3c501ce6` |
| [src/Broiler.Documents.LegacyOffice/LegacyOfficeClassification.cs](../../../src/Broiler.Documents.LegacyOffice/LegacyOfficeClassification.cs) | 117 | `09b7a2d35c81f379ff80902f33eee4a3f35a6635b95739049f8efabc6150af7b` |
| [src/Broiler.Documents.LegacyOffice/LegacyOfficeClassifier.cs](../../../src/Broiler.Documents.LegacyOffice/LegacyOfficeClassifier.cs) | 325 | `5d63ca84f30702dbf3cf90acc19fff85a890b9727dfe9f9ecd560e6b0889e8ab` |
| [src/Broiler.Documents.LegacyOffice/LegacyRead.cs](../../../src/Broiler.Documents.LegacyOffice/LegacyRead.cs) | 101 | `440a724801647af2a97253e91ec34ba1edc77f82ac4c39a0fa41034430329f8f` |
| [src/Broiler.Documents.LegacyOffice/LegacyWrite.cs](../../../src/Broiler.Documents.LegacyOffice/LegacyWrite.cs) | 94 | `ae8ab2b2254740a602be1c9f80532ccc3613d07f04bc102a627e9205e55e2546` |
| [src/Broiler.Documents.Xls/BiffCursor.cs](../../../src/Broiler.Documents.Xls/BiffCursor.cs) | 163 | `0451f61f75f58d25f924464056c25e33f4add12f22348eb24d73a75e3834777f` |
| [src/Broiler.Documents.Xls/BiffFormulaWriter.cs](../../../src/Broiler.Documents.Xls/BiffFormulaWriter.cs) | 151 | `387f4d0ec822fd60814750fa8d4d3ba09ca41cd0646a53ffe1f1005cc7777a81` |
| [src/Broiler.Documents.Xls/BiffStrings.cs](../../../src/Broiler.Documents.Xls/BiffStrings.cs) | 148 | `da175f769d3bdf67a90c80944c109340c025c16f8de9897297b461d71f4564b4` |
| [src/Broiler.Documents.Xls/BiffValues.cs](../../../src/Broiler.Documents.Xls/BiffValues.cs) | 175 | `2a079c3cbeb3e5bbedcebbd48dc6152a21763b1dddd8527d7141782b6500d869` |
| [src/Broiler.Documents.Xls/XlsDiagnostics.cs](../../../src/Broiler.Documents.Xls/XlsDiagnostics.cs) | 21 | `2f1381351b2de6cc527732d5a23e0a9f33921a1415ee6cfa34349cd23df05a14` |
| [src/Broiler.Documents.Xls/XlsDocumentCodec.cs](../../../src/Broiler.Documents.Xls/XlsDocumentCodec.cs) | 65 | `6d76ab28e4e458c4a843253ac0374cf5115279cc2b93684a750faa80547398d3` |
| [src/Broiler.Documents.Xls/XlsReadResult.cs](../../../src/Broiler.Documents.Xls/XlsReadResult.cs) | 19 | `43e17918ddef68a5292ab52de64aa648d1a5264659ac0fbc2425d69fa4cf1145` |
| [src/Broiler.Documents.Xls/XlsSheetReader.cs](../../../src/Broiler.Documents.Xls/XlsSheetReader.cs) | 477 | `52e3cb52aa0a9cf4b2ccd31ae7b234a816b4cf0c4fadd9ff5043361e89b09f48` |
| [src/Broiler.Documents.Xls/XlsStyles.cs](../../../src/Broiler.Documents.Xls/XlsStyles.cs) | 249 | `eb7dc43cf4d38bcb7acf125a157edc2fb9e58e21281da62a150a96cfc28b04f4` |
| [src/Broiler.Documents.Xls/XlsWorkbookReader.cs](../../../src/Broiler.Documents.Xls/XlsWorkbookReader.cs) | 231 | `786e1a236c83fa15fe41e9b79dd55bd66af1ae8cc0226aecda9496da1b64658d` |
| [src/Broiler.Documents.Xls/XlsWriter.cs](../../../src/Broiler.Documents.Xls/XlsWriter.cs) | 510 | `352fff5efc298fe012f54240291000da274d33097be559deb1512f0a49696fb2` |

## DOCX and ODT (56)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Docx/DocxActiveX.cs](../../../src/Broiler.Documents.Docx/DocxActiveX.cs) | 211 | `02ed5c6390663335e6a0d3f5160a48084d0e877052e5d2eb4e85229d436a62ac` |
| [src/Broiler.Documents.Docx/DocxAlternateContent.cs](../../../src/Broiler.Documents.Docx/DocxAlternateContent.cs) | 47 | `ead40259c69e1b79f9113097c6cce58d406806189c600e3e791f6a4e9ba1bb9a` |
| [src/Broiler.Documents.Docx/DocxChartBars.cs](../../../src/Broiler.Documents.Docx/DocxChartBars.cs) | 730 | `26d92653aa2f3e88546c48604b17bd17fde03cd73065d9c41955efc695d08541` |
| [src/Broiler.Documents.Docx/DocxChartPreview.cs](../../../src/Broiler.Documents.Docx/DocxChartPreview.cs) | 616 | `fa1004ffb166aa3ca53ab77f5197c8c6a819b513445af447595f258b021c74f5` |
| [src/Broiler.Documents.Docx/DocxCoreBindings.cs](../../../src/Broiler.Documents.Docx/DocxCoreBindings.cs) | 315 | `237d4ffcecb588d90a73678535cbe798dc164d947579070e2831cfc52fbd17ab` |
| [src/Broiler.Documents.Docx/DocxDiagram.cs](../../../src/Broiler.Documents.Docx/DocxDiagram.cs) | 322 | `effa0b4c42bca1357a9c43604e3a40b85e5e8c6a5caf54549e1e7947bc192e9d` |
| [src/Broiler.Documents.Docx/DocxDocumentBuilder.cs](../../../src/Broiler.Documents.Docx/DocxDocumentBuilder.cs) | 967 | `8ac44a3bf68e7b8a940e069d5f50bdf360359b77d28cbb03f42a64531e0e8ea0` |
| [src/Broiler.Documents.Docx/DocxDocumentCodec.cs](../../../src/Broiler.Documents.Docx/DocxDocumentCodec.cs) | 95 | `6c020d9838c8e656ee029cf0249634983e55dee2e916e89270c2bbd4d363e0e8` |
| [src/Broiler.Documents.Docx/DocxDocumentVariables.cs](../../../src/Broiler.Documents.Docx/DocxDocumentVariables.cs) | 134 | `199d513af37ec5f018b869e65561e1f26da061f4700c3074ff9d7f99638cbf2c` |
| [src/Broiler.Documents.Docx/DocxDrawingColor.cs](../../../src/Broiler.Documents.Docx/DocxDrawingColor.cs) | 419 | `b81033c3122f2f5e6e90ef576ed013d4c282947c0ff8160579534a545004c8dd` |
| [src/Broiler.Documents.Docx/DocxDropCapTracker.cs](../../../src/Broiler.Documents.Docx/DocxDropCapTracker.cs) | 13 | `30741732cbe1c9218cd73079d3a6ee08906ad3a85280002092333526ba8c2dee` |
| [src/Broiler.Documents.Docx/DocxFields.cs](../../../src/Broiler.Documents.Docx/DocxFields.cs) | 473 | `d3ab7f08fbbccc0729638304b2cff33963af43c1ca1175cd45b3d948eaebd885` |
| [src/Broiler.Documents.Docx/DocxFrameAccumulator.cs](../../../src/Broiler.Documents.Docx/DocxFrameAccumulator.cs) | 384 | `f4e2c2dd3bcdd2b0eff62d1ac70d47a04a3f262e2dcab28495b7ed88e254dce2` |
| [src/Broiler.Documents.Docx/DocxImages.cs](../../../src/Broiler.Documents.Docx/DocxImages.cs) | 659 | `3b92b434de668f555a2fd9728a1e71b97dc2eb202c6e91bbfe2c447a488b96e6` |
| [src/Broiler.Documents.Docx/DocxMetadata.cs](../../../src/Broiler.Documents.Docx/DocxMetadata.cs) | 155 | `fde95bea4fb70fdba41c11316b489c3c363a6a9d070a57e073ddec734ff68f3b` |
| [src/Broiler.Documents.Docx/DocxNamespaces.cs](../../../src/Broiler.Documents.Docx/DocxNamespaces.cs) | 77 | `61abd1ad2d36f2fef82ffabb153eb0b2ebe522c2d120af874b513136eb1e0d9f` |
| [src/Broiler.Documents.Docx/DocxNotes.cs](../../../src/Broiler.Documents.Docx/DocxNotes.cs) | 245 | `e5dd0798dffea1e1251a8463a9a09c5b1045a3bad9f1ed004b870365d0424927` |
| [src/Broiler.Documents.Docx/DocxNumbering.cs](../../../src/Broiler.Documents.Docx/DocxNumbering.cs) | 361 | `b3aaffa5d439b4c67d1d3c99e9ecc4f001e78c5f265323e4f612e502dc8ab027` |
| [src/Broiler.Documents.Docx/DocxPackage.cs](../../../src/Broiler.Documents.Docx/DocxPackage.cs) | 78 | `225c5530327ec27cab9957e2b4c4975d5052b85f02ed8151325a6eb260be5c02` |
| [src/Broiler.Documents.Docx/DocxPresetGeometry.cs](../../../src/Broiler.Documents.Docx/DocxPresetGeometry.cs) | 146 | `523c13eece1581d1620f8781e9e8f689eddde0dedb7fa741bf800a343d7a2d9e` |
| [src/Broiler.Documents.Docx/DocxProcessDiagram.cs](../../../src/Broiler.Documents.Docx/DocxProcessDiagram.cs) | 134 | `68633924fa5d4bfc1b56f7856097feb66122e28fe656dc3bcf11a966670ee160` |
| [src/Broiler.Documents.Docx/DocxReadContext.cs](../../../src/Broiler.Documents.Docx/DocxReadContext.cs) | 82 | `a7cadf59f05344f8244eed7e99019a971bc4eda4fc998a735a947763c1d6fedc` |
| [src/Broiler.Documents.Docx/DocxReader.cs](../../../src/Broiler.Documents.Docx/DocxReader.cs) | 4,408 | `c73325aa24ddfaedfa302a6c3ff957a70c079406691ec4f9a4d534b187f05d3b` |
| [src/Broiler.Documents.Docx/DocxRevisions.cs](../../../src/Broiler.Documents.Docx/DocxRevisions.cs) | 101 | `dc7caa01618d908289847f7b3b6f328e070f44b6cc205f9d4ee9052ad28149a1` |
| [src/Broiler.Documents.Docx/DocxSections.cs](../../../src/Broiler.Documents.Docx/DocxSections.cs) | 583 | `190bb4c6271100273bc4a6c1218bc45c3eecd0517b6bde856b5c27dcef1e79fb` |
| [src/Broiler.Documents.Docx/DocxShapeStyle.cs](../../../src/Broiler.Documents.Docx/DocxShapeStyle.cs) | 58 | `d46b3daaed1cd0a635fed99661170f54959b8083d51bf4f0ad9835a0e518f84b` |
| [src/Broiler.Documents.Docx/DocxStrict.cs](../../../src/Broiler.Documents.Docx/DocxStrict.cs) | 142 | `136ce16d6c93f810dc3409a7def36cffe63fda10691fc5aafb17cb54814f17de` |
| [src/Broiler.Documents.Docx/DocxStyles.cs](../../../src/Broiler.Documents.Docx/DocxStyles.cs) | 762 | `285b15f654b2c4fa7728856789f88b1caecf420c79fe46842f8bc72deacda432` |
| [src/Broiler.Documents.Docx/DocxTableConditions.cs](../../../src/Broiler.Documents.Docx/DocxTableConditions.cs) | 183 | `6c04e1f65d92fe5997afc089073f366c75c81a3121bbdc6f270d19e792fac93b` |
| [src/Broiler.Documents.Docx/DocxTableReader.cs](../../../src/Broiler.Documents.Docx/DocxTableReader.cs) | 1,003 | `b3c8e5693147800c599cf399fa08a98f7192d150a9fc4cf2deb9a1bd4061d0f7` |
| [src/Broiler.Documents.Docx/DocxValueReader.cs](../../../src/Broiler.Documents.Docx/DocxValueReader.cs) | 134 | `1d66f0b5b9a3ebda846d9e47e94714dbd99cc79f5dd0df17c10698bdc0a66850` |
| [src/Broiler.Documents.Docx/DocxVml.cs](../../../src/Broiler.Documents.Docx/DocxVml.cs) | 357 | `59ea5a901f8df50022ffeb8ce109cc1657448c8308e5f5e080a4545e3feb015c` |
| [src/Broiler.Documents.Docx/DocxVmlPath.cs](../../../src/Broiler.Documents.Docx/DocxVmlPath.cs) | 400 | `73b303cd4cc58d52c4639a926135c02aaebd05568db058ae800ec86f3f249555` |
| [src/Broiler.Documents.Docx/DocxVmlShapeWalker.cs](../../../src/Broiler.Documents.Docx/DocxVmlShapeWalker.cs) | 303 | `31e2b3088fa0888bd2ebebddd9ad13abb968cb06abf7b6709b1e175906c63f5e` |
| [src/Broiler.Documents.Docx/DocxWordColor.cs](../../../src/Broiler.Documents.Docx/DocxWordColor.cs) | 46 | `a09f9e1db4d9629437e1003c316162306a2eb1821e9cb58de2c243aee23cd49f` |
| [src/Broiler.Documents.Docx/DocxWriter.cs](../../../src/Broiler.Documents.Docx/DocxWriter.cs) | 2,928 | `47d03d8eff8d8ddfbfedad37523f468321a701823de89e70c8d96d13c8721aa7` |
| [src/Broiler.Documents.Odt/OdtChartPreview.cs](../../../src/Broiler.Documents.Odt/OdtChartPreview.cs) | 514 | `2311892ebbbea2bd3934ee3dbaa2f47ceb8148bcc53ede4ac11e77c4d1c6bbf2` |
| [src/Broiler.Documents.Odt/OdtCustomShapePath.cs](../../../src/Broiler.Documents.Odt/OdtCustomShapePath.cs) | 353 | `f57a59d1be8a4fe7fc179905bb6bbc4e4d7771705f257d427239165de03aa8fd` |
| [src/Broiler.Documents.Odt/OdtDataStyles.cs](../../../src/Broiler.Documents.Odt/OdtDataStyles.cs) | 621 | `502845aa4d32f867fde5cc4b232dbf4c5ee4eed212dbe6328f8c2b176ab1f656` |
| [src/Broiler.Documents.Odt/OdtDocumentBuilder.cs](../../../src/Broiler.Documents.Odt/OdtDocumentBuilder.cs) | 524 | `fa40bbb0ce69b4417285ae589efcd15e8cf0f2b7c4c565cc6d2715165a74fde3` |
| [src/Broiler.Documents.Odt/OdtDocumentCodec.cs](../../../src/Broiler.Documents.Odt/OdtDocumentCodec.cs) | 188 | `ec3929dac756dc7a877861f420b5a36bf46cae5d9b6c2b5e747594841af878ee` |
| [src/Broiler.Documents.Odt/OdtFlatDocument.cs](../../../src/Broiler.Documents.Odt/OdtFlatDocument.cs) | 26 | `dd4829949abd73c3b4e3a8b1f7d59ccdcac459f398aa2cafc77defb459eb62e4` |
| [src/Broiler.Documents.Odt/OdtGradientAngle.cs](../../../src/Broiler.Documents.Odt/OdtGradientAngle.cs) | 61 | `042607d18325627fb6d483f7144653edacff22fed041c5b1f6137a78ffa88862` |
| [src/Broiler.Documents.Odt/OdtImageFormats.cs](../../../src/Broiler.Documents.Odt/OdtImageFormats.cs) | 86 | `526fd72e1b71ac88825f63e0b7f70da81bace7222353fa53ce77cf6ff91dd0d7` |
| [src/Broiler.Documents.Odt/OdtImages.cs](../../../src/Broiler.Documents.Odt/OdtImages.cs) | 701 | `8303903833601073e29b9a8fe1b71769c0120232659e18538dcc5ad7f668e1cb` |
| [src/Broiler.Documents.Odt/OdtMetadata.cs](../../../src/Broiler.Documents.Odt/OdtMetadata.cs) | 320 | `e899f723f8634190a65eceb840eb66f0ae9ab7cd7b1a61d637a9a99d2d0a9ec0` |
| [src/Broiler.Documents.Odt/OdtNamespaces.cs](../../../src/Broiler.Documents.Odt/OdtNamespaces.cs) | 122 | `f7e3aae2e4799dea0db523e351869008d90d2f56d0cbe4ce20df66a863e455d1` |
| [src/Broiler.Documents.Odt/OdtPackage.cs](../../../src/Broiler.Documents.Odt/OdtPackage.cs) | 39 | `ccc6345db7eee9c2ddddcd0263a6503adb4e1bd9c5379f13bd74a92dcebac086` |
| [src/Broiler.Documents.Odt/OdtReadContext.cs](../../../src/Broiler.Documents.Odt/OdtReadContext.cs) | 193 | `f490343319c5c6527ce4b825b3911209c765558c8dedefe198e61eb79e3831c9` |
| [src/Broiler.Documents.Odt/OdtReader.cs](../../../src/Broiler.Documents.Odt/OdtReader.cs) | 5,043 | `ae00efb7761f8869a42f2d5c71cb261b1734dafb0d81d87151ad62c69e7a70e5` |
| [src/Broiler.Documents.Odt/OdtReadOptions.cs](../../../src/Broiler.Documents.Odt/OdtReadOptions.cs) | 24 | `86f136c8a69df9820f451fc62f29f2d42bf75a91594759ca7496de54d22e5714` |
| [src/Broiler.Documents.Odt/OdtRevisions.cs](../../../src/Broiler.Documents.Odt/OdtRevisions.cs) | 146 | `06a3d8a7e8df0bd81b3f5f60bc0bb40594abc30bd91e6799cf6bb45cd3a4849b` |
| [src/Broiler.Documents.Odt/OdtStyles.cs](../../../src/Broiler.Documents.Odt/OdtStyles.cs) | 1,456 | `0c3e1285b893ff26cd1d984aafadb4c44c780011ce57e90c3ca0990f854a2562` |
| [src/Broiler.Documents.Odt/OdtTableReader.cs](../../../src/Broiler.Documents.Odt/OdtTableReader.cs) | 561 | `544ed4ad330d88188997e1ca757df861cecdbd7ff06f07238e767e84091201dd` |
| [src/Broiler.Documents.Odt/OdtUnits.cs](../../../src/Broiler.Documents.Odt/OdtUnits.cs) | 109 | `275d7a21439739d442a91e3d33d93221baa869b4c9950a80057256b1773abd27` |
| [src/Broiler.Documents.Odt/OdtWriter.cs](../../../src/Broiler.Documents.Odt/OdtWriter.cs) | 3,032 | `b35c79e62811be9fbdc5604f66f026aea3fad0062682827023218993df43142e` |

## XLSX, ODS and CSV/TSV (34)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Csv/CsvDiagnosticCodes.cs](../../../src/Broiler.Documents.Csv/CsvDiagnosticCodes.cs) | 68 | `1e70495034efef1d9dc406aac720c030572a6d4c2f6c119c5fce39b3e92748a0` |
| [src/Broiler.Documents.Csv/CsvDocumentCodec.cs](../../../src/Broiler.Documents.Csv/CsvDocumentCodec.cs) | 126 | `0327e87b4615b92fef1a603ada407c755bc8149b4c81a9955b13c66e89fafea6` |
| [src/Broiler.Documents.Csv/CsvOptions.cs](../../../src/Broiler.Documents.Csv/CsvOptions.cs) | 140 | `29725d1101c4968dd591be41cc99be7f22cb265d53b0e749f87b6ad3a4d3f45f` |
| [src/Broiler.Documents.Csv/CsvParser.cs](../../../src/Broiler.Documents.Csv/CsvParser.cs) | 142 | `ca58b62876af105b1574c8f3da618a9613bf4fdb66dee93a5a82345dbe83931a` |
| [src/Broiler.Documents.Csv/CsvReader.cs](../../../src/Broiler.Documents.Csv/CsvReader.cs) | 76 | `38c1d56a8a62a01fdd2c0b04381f0d93478834b084ca21fcdb383b884bd2afb5` |
| [src/Broiler.Documents.Csv/CsvReadResult.cs](../../../src/Broiler.Documents.Csv/CsvReadResult.cs) | 39 | `f2703059684515a6085f094bd2e6dc2f67eb39ebeeb5f3f4799814b830ebffd5` |
| [src/Broiler.Documents.Csv/CsvSepDirective.cs](../../../src/Broiler.Documents.Csv/CsvSepDirective.cs) | 49 | `2a2e253ba4fef3d569da608a1b7c0c809e198d0d7dd591bf684d1a298c460e33` |
| [src/Broiler.Documents.Csv/CsvSniffer.cs](../../../src/Broiler.Documents.Csv/CsvSniffer.cs) | 174 | `b140e06a330c0c9e1cfd5db0a58631aa4b8dbfc5e0a7609a731ecbfcb3f3835a` |
| [src/Broiler.Documents.Csv/CsvTextDecoder.cs](../../../src/Broiler.Documents.Csv/CsvTextDecoder.cs) | 179 | `38090190f0921f46671c309d9327be63bfa86b7cfe8be8351fa07fe47d02d653` |
| [src/Broiler.Documents.Csv/CsvWriter.cs](../../../src/Broiler.Documents.Csv/CsvWriter.cs) | 21 | `20f4813de02950afac045d67c8aa8ae152c5ccb99eeca7f8a94f5fd9b19ea28e` |
| [src/Broiler.Documents.Csv/DelimitedShared.cs](../../../src/Broiler.Documents.Csv/DelimitedShared.cs) | 650 | `670094fa5d85f30995b64c1d235ecaf4783efeb42acecf2e0ba30942436bfcd0` |
| [src/Broiler.Documents.Csv/TsvDocumentCodec.cs](../../../src/Broiler.Documents.Csv/TsvDocumentCodec.cs) | 87 | `4a3e9e33ae37424bf8a43a8dc6b3c121238b63427036933e47da0f5efb8b4069` |
| [src/Broiler.Documents.Csv/TsvReader.cs](../../../src/Broiler.Documents.Csv/TsvReader.cs) | 88 | `408fbc2bbbbe8d7b41787326a14e0bf6cbe8311aa9611a08f43b09486b770482` |
| [src/Broiler.Documents.Csv/TsvWriter.cs](../../../src/Broiler.Documents.Csv/TsvWriter.cs) | 21 | `1cf031a74d9ab4c3aea308a864eced3d992c2e173a6e9176ab2a338e9481e2fd` |
| [src/Broiler.Documents.Ods/OdsCellAppearance.cs](../../../src/Broiler.Documents.Ods/OdsCellAppearance.cs) | 110 | `303698dd2c9a26aa0624204c89ef271a58a3473795daef5dad1503a5eec857e7` |
| [src/Broiler.Documents.Ods/OdsCellStyles.cs](../../../src/Broiler.Documents.Ods/OdsCellStyles.cs) | 141 | `b8113d8a4c9ddf71eac89d2f0b3306042915cd87a0af873b02f3d0ddfb2c2e58` |
| [src/Broiler.Documents.Ods/OdsDiagnosticCodes.cs](../../../src/Broiler.Documents.Ods/OdsDiagnosticCodes.cs) | 27 | `621ae31d86f26d7e04d5abe37b662126661d3bd7361a5bd949a3c338f5c484b4` |
| [src/Broiler.Documents.Ods/OdsDocumentCodec.cs](../../../src/Broiler.Documents.Ods/OdsDocumentCodec.cs) | 177 | `438895ca974ed9df5dbc0ab2221a424e27b4999a0c483c792897912b404a5055` |
| [src/Broiler.Documents.Ods/OdsFormula.cs](../../../src/Broiler.Documents.Ods/OdsFormula.cs) | 36 | `81c6a5dd4c67493d2526426fccca10b056ffab2bc60deb43386fd25040ffbd6c` |
| [src/Broiler.Documents.Ods/OdsNamespaces.cs](../../../src/Broiler.Documents.Ods/OdsNamespaces.cs) | 22 | `c50d49be76edd3df0f1caac8e585487e60778b65ca8d0251a2c37006a74d08f9` |
| [src/Broiler.Documents.Ods/OdsNumberStyles.cs](../../../src/Broiler.Documents.Ods/OdsNumberStyles.cs) | 118 | `7f953902775efc92e3cb7c658e870d1e79af8a57327f5087dcf11d93698c7017` |
| [src/Broiler.Documents.Ods/OdsPrintSetup.cs](../../../src/Broiler.Documents.Ods/OdsPrintSetup.cs) | 264 | `3820c8c19eab5a8a9054289e079fa9bced8234b7097373e5844f77b7d327e4fc` |
| [src/Broiler.Documents.Ods/OdsReader.cs](../../../src/Broiler.Documents.Ods/OdsReader.cs) | 1,088 | `8d139feeca4fcef054df750407305225906653ab0d14e77645990810c0d1b589` |
| [src/Broiler.Documents.Ods/OdsReadResult.cs](../../../src/Broiler.Documents.Ods/OdsReadResult.cs) | 26 | `0a10d347f051d169a72b2ec12261adcfa34432304ab00c03992eeafcc72b31d9` |
| [src/Broiler.Documents.Ods/OdsWriter.cs](../../../src/Broiler.Documents.Ods/OdsWriter.cs) | 678 | `98686240eb95b75c0bba2aa32cadd4f2bc1d7a30de26b0b9ccdd2dc4674d7f9c` |
| [src/Broiler.Documents.Ods/OdsWriteStyles.cs](../../../src/Broiler.Documents.Ods/OdsWriteStyles.cs) | 123 | `3a611b906a461c8b1655eba6367099f1006b4a5a946f008c9da34ddb456ab2b3` |
| [src/Broiler.Documents.Xlsx/XlsxCellAppearance.cs](../../../src/Broiler.Documents.Xlsx/XlsxCellAppearance.cs) | 125 | `f8a5c767168fb69338fc3f3cf15e10ca829c99cfe1930813ec14944e4413113e` |
| [src/Broiler.Documents.Xlsx/XlsxColumnWidth.cs](../../../src/Broiler.Documents.Xlsx/XlsxColumnWidth.cs) | 12 | `1fa270390e609c902f24a074e033787688ebb4fada788af71e60640aa97a69ff` |
| [src/Broiler.Documents.Xlsx/XlsxDiagnosticCodes.cs](../../../src/Broiler.Documents.Xlsx/XlsxDiagnosticCodes.cs) | 31 | `ed518d1583e13c526f78d4d96c094ff5eda3a7bddd83ea56a3df7da5a02a123e` |
| [src/Broiler.Documents.Xlsx/XlsxDocumentCodec.cs](../../../src/Broiler.Documents.Xlsx/XlsxDocumentCodec.cs) | 101 | `b482b7d92870ce81563d255f7711ade1ba72d95721c49274b9a12e7fba0077dd` |
| [src/Broiler.Documents.Xlsx/XlsxNamespaces.cs](../../../src/Broiler.Documents.Xlsx/XlsxNamespaces.cs) | 25 | `4e8a2dd936f8b9e675b1adf35db9bed3a9afe57c91039748a72ac1b640e1b1d7` |
| [src/Broiler.Documents.Xlsx/XlsxReader.cs](../../../src/Broiler.Documents.Xlsx/XlsxReader.cs) | 948 | `a01de3f9ea8f199e046e0d559d5cbfb9392819e44122fbb39682890455ad2324` |
| [src/Broiler.Documents.Xlsx/XlsxReadResult.cs](../../../src/Broiler.Documents.Xlsx/XlsxReadResult.cs) | 26 | `1b639653fdffbe71f360967bfa71761cb1f54f35dfe3fc1292448d7e27336686` |
| [src/Broiler.Documents.Xlsx/XlsxWriter.cs](../../../src/Broiler.Documents.Xlsx/XlsxWriter.cs) | 1,056 | `54ef24a1dfcdc58b2b6d66afbf89ea395dcaafba02eb19aac42aa12a26c6728e` |

## RTF, HTML and Markdown (35)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Html/HtmlCss.cs](../../../src/Broiler.Documents.Html/HtmlCss.cs) | 388 | `9b08596490d5d7c466329b384ed6c0985c8d837812ec6a346f2ec91ed13caeba` |
| [src/Broiler.Documents.Html/HtmlDocumentCodec.cs](../../../src/Broiler.Documents.Html/HtmlDocumentCodec.cs) | 144 | `cfc749028ba9b76003fea86d59b5dc874e33746eaa6cb5807128e5d47c46bd0d` |
| [src/Broiler.Documents.Html/HtmlPage.cs](../../../src/Broiler.Documents.Html/HtmlPage.cs) | 345 | `1dd83762446d11512c55f3319a3d8074044e4249e791916637f6ffec6b470dd7` |
| [src/Broiler.Documents.Html/HtmlPageBackground.cs](../../../src/Broiler.Documents.Html/HtmlPageBackground.cs) | 108 | `30912fd64d5fe8120aa6932fe99a9f812632f4a0c043168f2551f0e14a4a8a72` |
| [src/Broiler.Documents.Html/HtmlReader.cs](../../../src/Broiler.Documents.Html/HtmlReader.cs) | 1,651 | `3d82719bd7f0066978bd91efd9dda518a16d6a1bed571caeaa69c172db4ea1f9` |
| [src/Broiler.Documents.Html/HtmlReadOptions.cs](../../../src/Broiler.Documents.Html/HtmlReadOptions.cs) | 12 | `df265e74478d210167d308c6c74b0b49ef83e2709137b8446cd90b2f1986d72a` |
| [src/Broiler.Documents.Html/HtmlStyleSheet.cs](../../../src/Broiler.Documents.Html/HtmlStyleSheet.cs) | 261 | `8287de7edd11a9d458ef47cb2f4af0e7b31ae214df7ae859ead8875182e3e79a` |
| [src/Broiler.Documents.Html/HtmlWriter.cs](../../../src/Broiler.Documents.Html/HtmlWriter.cs) | 681 | `19c9e333711011112bced5a51c5b17440e45b193aee445ef5483b017998cc102` |
| [src/Broiler.Documents.Markdown/MarkdownDocumentBuilder.cs](../../../src/Broiler.Documents.Markdown/MarkdownDocumentBuilder.cs) | 53 | `b62fa8894155bcf826ea7784a8998137ff19ebafa8dac52ebd75e160f7e7f21c` |
| [src/Broiler.Documents.Markdown/MarkdownDocumentCodec.cs](../../../src/Broiler.Documents.Markdown/MarkdownDocumentCodec.cs) | 136 | `f42ca8e8841dece056f59055a8ae66addf9a414ac3333a737421876ddd5c1f66` |
| [src/Broiler.Documents.Markdown/MarkdownInlineParser.cs](../../../src/Broiler.Documents.Markdown/MarkdownInlineParser.cs) | 290 | `67978d75591d84c6c095f48a19ee0b7da44b9506a1d3ff4d2e5ca0f8b667fa46` |
| [src/Broiler.Documents.Markdown/MarkdownReader.cs](../../../src/Broiler.Documents.Markdown/MarkdownReader.cs) | 344 | `f4927d421260b0df7ad4417cd82d3cfa66d831e0b908551bb0b86459f9747f19` |
| [src/Broiler.Documents.Markdown/MarkdownSegment.cs](../../../src/Broiler.Documents.Markdown/MarkdownSegment.cs) | 5 | `bad550ee136a614fcd00e5b97076980947208361d1f263dacf2fc6890d03b68b` |
| [src/Broiler.Documents.Markdown/MarkdownWriter.cs](../../../src/Broiler.Documents.Markdown/MarkdownWriter.cs) | 352 | `5db323137fbbd75ab3493f95c8e4f03c91e983b00cd99535826588e510117af7` |
| [src/Broiler.Documents.Rtf/RtfCodePage.cs](../../../src/Broiler.Documents.Rtf/RtfCodePage.cs) | 94 | `55b82224dad19488e9c774cb740dc0b0ce6961ad4dc32726706eb1e1cc75d1a7` |
| [src/Broiler.Documents.Rtf/RtfColorTable.cs](../../../src/Broiler.Documents.Rtf/RtfColorTable.cs) | 22 | `6a8f043460b4589a985448c0d40e350823cd418f2b2997b435c7627c3abc0bc1` |
| [src/Broiler.Documents.Rtf/RtfDateTime.cs](../../../src/Broiler.Documents.Rtf/RtfDateTime.cs) | 50 | `efe44e769a07b023f6bc599779ae91432511991a49f50c3b0b4c3e88e202c5fe` |
| [src/Broiler.Documents.Rtf/RtfDestination.cs](../../../src/Broiler.Documents.Rtf/RtfDestination.cs) | 96 | `b08ef9b2da22a137784161c57f84d99ed2ef4220aadcdd95053164b5aec3c7eb` |
| [src/Broiler.Documents.Rtf/RtfDocumentCodec.cs](../../../src/Broiler.Documents.Rtf/RtfDocumentCodec.cs) | 95 | `6e14512c3af92c839d1c680f827e6d28c72f0866887593f27dab5519554da287` |
| [src/Broiler.Documents.Rtf/RtfFontTable.cs](../../../src/Broiler.Documents.Rtf/RtfFontTable.cs) | 72 | `a4933a4994446f07995c0add8bba8a61c3a4b502cf16d63e74687b3b480958b0` |
| [src/Broiler.Documents.Rtf/RtfFrame.cs](../../../src/Broiler.Documents.Rtf/RtfFrame.cs) | 93 | `b0941292da03081287273e9a5c9b4764f9225e451a2b33482f103b16d70380b7` |
| [src/Broiler.Documents.Rtf/RtfLegacyDrawing.cs](../../../src/Broiler.Documents.Rtf/RtfLegacyDrawing.cs) | 113 | `36283e97fd0b00e171bbadcacdcfaf22d48e1e5aa11f70a48127ffdaf805b1d3` |
| [src/Broiler.Documents.Rtf/RtfLists.cs](../../../src/Broiler.Documents.Rtf/RtfLists.cs) | 780 | `fbbcf5bf41831cc28bb949aa25ee0de12d6fee2b4428e861e33e3e069352fbbf` |
| [src/Broiler.Documents.Rtf/RtfOptions.cs](../../../src/Broiler.Documents.Rtf/RtfOptions.cs) | 52 | `d763cedb735d6bda2fd1edd390871d5887eba459a679392c7285324bcde6b72b` |
| [src/Broiler.Documents.Rtf/RtfPageBorders.cs](../../../src/Broiler.Documents.Rtf/RtfPageBorders.cs) | 183 | `2eb66c23a78615763903f713bda00ed7a75ee5772ff3d47b32bcff8d397be438` |
| [src/Broiler.Documents.Rtf/RtfReader.cs](../../../src/Broiler.Documents.Rtf/RtfReader.cs) | 4,077 | `62e82e8b52a0a672842cd00cb2419d109a11d1657cd0f0437c2605abdc7d7ba7` |
| [src/Broiler.Documents.Rtf/RtfShapeGroups.cs](../../../src/Broiler.Documents.Rtf/RtfShapeGroups.cs) | 244 | `60d2ccf0f478211d40a7fefa7a8ef6017e3ffd340ecbfda452c9844d638c2b6a` |
| [src/Broiler.Documents.Rtf/RtfStyleSheet.cs](../../../src/Broiler.Documents.Rtf/RtfStyleSheet.cs) | 409 | `5f9205a20113e74d6ae6f6c69128f2108ae959e2c2b0ada388773cd927b706a1` |
| [src/Broiler.Documents.Rtf/RtfTableBuilder.cs](../../../src/Broiler.Documents.Rtf/RtfTableBuilder.cs) | 677 | `b7dd250a4786f524973deba0db1ffe3f395073a2c338b53ce180265adc873f59` |
| [src/Broiler.Documents.Rtf/RtfToken.cs](../../../src/Broiler.Documents.Rtf/RtfToken.cs) | 73 | `3e8e1c27836487b3494b9148f606591adbebeb09922c4191bd7e275df85a2e8d` |
| [src/Broiler.Documents.Rtf/RtfTokenizer.cs](../../../src/Broiler.Documents.Rtf/RtfTokenizer.cs) | 221 | `d80e47863ca32b9b18e2069ef4497a427d7ceb348938ca91d479089981ff431d` |
| [src/Broiler.Documents.Rtf/RtfTokenizeResult.cs](../../../src/Broiler.Documents.Rtf/RtfTokenizeResult.cs) | 30 | `ed6a28ff06043a711fd5d729551853215bce13ebd8c609b3375591d5a4de7ce7` |
| [src/Broiler.Documents.Rtf/RtfTokenType.cs](../../../src/Broiler.Documents.Rtf/RtfTokenType.cs) | 26 | `db7a5579e2dccec53491bfbd80ff5f3914b871d934a5795267a937395ede7684` |
| [src/Broiler.Documents.Rtf/RtfWriteLists.cs](../../../src/Broiler.Documents.Rtf/RtfWriteLists.cs) | 188 | `aa14426f6f303c56720c4d9178f26db23b6afce01bd5489e6f3ea5dcd27ccc44` |
| [src/Broiler.Documents.Rtf/RtfWriter.cs](../../../src/Broiler.Documents.Rtf/RtfWriter.cs) | 1,293 | `0a5616f39281f134e17730b6d92f6cf8606d4e4c561e897a5a6945c2779f3548` |

## CLI and composition (36)

| Runtime source path | Lines | SHA-256 |
|---|---:|---|
| [src/Broiler.Documents.Cli/Commands/CompareCommand.cs](../../../src/Broiler.Documents.Cli/Commands/CompareCommand.cs) | 400 | `7c1d3dc5c482a5d9866fbfab203e940c762c9d81d78cd231504366a41fa6b2e1` |
| [src/Broiler.Documents.Cli/Commands/DocumentCommands.cs](../../../src/Broiler.Documents.Cli/Commands/DocumentCommands.cs) | 773 | `92e77c73ddc7befdac1ff9f6a2ea6695cc761c39b6298c8da80f420374e641a0` |
| [src/Broiler.Documents.Cli/Commands/ExtractCommand.cs](../../../src/Broiler.Documents.Cli/Commands/ExtractCommand.cs) | 224 | `433dcccff604d0d3ad982cc47928db64bc5c7e125ac3f251787bb9adf1333e6c` |
| [src/Broiler.Documents.Cli/Commands/InspectCommands.cs](../../../src/Broiler.Documents.Cli/Commands/InspectCommands.cs) | 299 | `c329f0cea636470f87e0fa589c1215b030013e89c3b05e2c6cb6ce3bbc819ac9` |
| [src/Broiler.Documents.Cli/Commands/RenderCommand.cs](../../../src/Broiler.Documents.Cli/Commands/RenderCommand.cs) | 168 | `7ff49626d6fb760d24559f3bd6bb48b10cf7737bab7903030bdfebfc9f30ea32` |
| [src/Broiler.Documents.Cli/Commands/RoundtripCommand.cs](../../../src/Broiler.Documents.Cli/Commands/RoundtripCommand.cs) | 409 | `44fb1f184b2df1617375ba6e15df49c4796bbe603021c3c712ae2062ff3cc9fe` |
| [src/Broiler.Documents.Cli/Commands/TablesCommand.cs](../../../src/Broiler.Documents.Cli/Commands/TablesCommand.cs) | 207 | `d778f45b46def8de00b91ffeaa3bc05351de1c44ffe7a28880da1590164192d0` |
| [src/Broiler.Documents.Cli/Comparison/DocumentComparison.cs](../../../src/Broiler.Documents.Cli/Comparison/DocumentComparison.cs) | 953 | `bf3014138b0857bee8e0329db5dcb2ccc99c71f4679af627bdeccbdaa011f1a1` |
| [src/Broiler.Documents.Cli/Comparison/ImageComparison.cs](../../../src/Broiler.Documents.Cli/Comparison/ImageComparison.cs) | 288 | `d682e6513a7922782ddbb92c7b8b117852eb1822482c891ca140fb2ef4eaaa9c` |
| [src/Broiler.Documents.Cli/Composition/CodecComposition.cs](../../../src/Broiler.Documents.Cli/Composition/CodecComposition.cs) | 193 | `42fb14af07ad20f1812d7e49969c502f3203912015cff229e6a45cb80416bf9a` |
| [src/Broiler.Documents.Cli/Composition/ConfiguredCsvCodec.cs](../../../src/Broiler.Documents.Cli/Composition/ConfiguredCsvCodec.cs) | 45 | `5e12189af7d24a3a810c6d21d57636bcd94651bbe11561fcb90fcf12a09be8a4` |
| [src/Broiler.Documents.Cli/Composition/DelegatingDocumentCodec.cs](../../../src/Broiler.Documents.Cli/Composition/DelegatingDocumentCodec.cs) | 42 | `4ebd4e0f282b7a5fdc0aebd08eef213ab80e6089fed0cc234a2a4d1d032578a3` |
| [src/Broiler.Documents.Cli/Composition/ReadOnlyCodec.cs](../../../src/Broiler.Documents.Cli/Composition/ReadOnlyCodec.cs) | 49 | `1ec6d1ce3cf01b4f1953dca4f2fba691c341efe6101f403b274b87a729684b4b` |
| [src/Broiler.Documents.Cli/Documents/DocumentIo.cs](../../../src/Broiler.Documents.Cli/Documents/DocumentIo.cs) | 414 | `773c3c672825e5785b5828d33696d989644c95deb1a57a47739ebf1123a812f0` |
| [src/Broiler.Documents.Cli/Documents/DocumentOptions.cs](../../../src/Broiler.Documents.Cli/Documents/DocumentOptions.cs) | 399 | `ea7f51fb59c284672846465322e96b0a76b0863176f81628be19ed5d0c8b8c86` |
| [src/Broiler.Documents.Cli/Documents/DocumentReport.cs](../../../src/Broiler.Documents.Cli/Documents/DocumentReport.cs) | 343 | `3e536bb14999ad4d1d2592457e99ba8a2d774022076fe73050ba61430ba3fdbb` |
| [src/Broiler.Documents.Cli/Documents/EditOperations.cs](../../../src/Broiler.Documents.Cli/Documents/EditOperations.cs) | 815 | `7fe7f15e896fde55ae7982bf4ff04696c73dc5a60615eff9de24a959f40adb7f` |
| [src/Broiler.Documents.Cli/Documents/ModelJson.cs](../../../src/Broiler.Documents.Cli/Documents/ModelJson.cs) | 220 | `4c8c0d1ae96b62392444c7c180fa4d82f35b4a74226fe8942651f28ca2510851` |
| [src/Broiler.Documents.Cli/Documents/PictureEncoding.cs](../../../src/Broiler.Documents.Cli/Documents/PictureEncoding.cs) | 80 | `15e06a85f3342471021e73981e0476b7a40f2afbd1c2e81942b443f80630f001` |
| [src/Broiler.Documents.Cli/Documents/TableBoxGridRenderer.cs](../../../src/Broiler.Documents.Cli/Documents/TableBoxGridRenderer.cs) | 93 | `1eecac5b2e8be292a13f1132ba502e1fe8837ee47738d26d6b2ba65df24790ab` |
| [src/Broiler.Documents.Cli/Documents/TableExtraction.cs](../../../src/Broiler.Documents.Cli/Documents/TableExtraction.cs) | 589 | `26f5f3502dd85e7f23257f3c8aa6540c90bc77cc19bf612ee6375729185130d2` |
| [src/Broiler.Documents.Cli/Documents/TableIntrospection.cs](../../../src/Broiler.Documents.Cli/Documents/TableIntrospection.cs) | 806 | `2e9c48b28eae9d289b04675849983bb118b5ecaafa740ec64c3a381889b79f52` |
| [src/Broiler.Documents.Cli/Infrastructure/ColorText.cs](../../../src/Broiler.Documents.Cli/Infrastructure/ColorText.cs) | 99 | `7f3280ec8eeb9998062961dfd6eb56a839baa732cab2b07a1eff0ba1bcf22069` |
| [src/Broiler.Documents.Cli/Infrastructure/CommandContext.cs](../../../src/Broiler.Documents.Cli/Infrastructure/CommandContext.cs) | 85 | `fb1e1e16d2b063b381f1a9f4646aefe0e38d7f8bcc708d33684913962e072ee2` |
| [src/Broiler.Documents.Cli/Infrastructure/CommandLine.cs](../../../src/Broiler.Documents.Cli/Infrastructure/CommandLine.cs) | 195 | `fe2ec883b4a0185ee5c530c8d0693396c77b3408972ed3ee9dd350c033685eeb` |
| [src/Broiler.Documents.Cli/Infrastructure/CommandRegistry.cs](../../../src/Broiler.Documents.Cli/Infrastructure/CommandRegistry.cs) | 77 | `94879db84e645ec98dc06739b20a2e4ddadd8180dced9824105f14dffffe6bca` |
| [src/Broiler.Documents.Cli/Infrastructure/CommandSpec.cs](../../../src/Broiler.Documents.Cli/Infrastructure/CommandSpec.cs) | 74 | `d2fc433ee8ff3af27a999c96894d88f414f34a1c0fe1fdd7641164aeedf407ce` |
| [src/Broiler.Documents.Cli/Infrastructure/ExitCode.cs](../../../src/Broiler.Documents.Cli/Infrastructure/ExitCode.cs) | 40 | `e34741902195905087f9e0459fe510fd05894180a2b0a2dfbab4fe1866341032` |
| [src/Broiler.Documents.Cli/Infrastructure/HelpText.cs](../../../src/Broiler.Documents.Cli/Infrastructure/HelpText.cs) | 103 | `43fe88ef30698fc178877e525750ec7c5595d785ced9931b87dd2c4d61f60489` |
| [src/Broiler.Documents.Cli/Infrastructure/JsonOutput.cs](../../../src/Broiler.Documents.Cli/Infrastructure/JsonOutput.cs) | 22 | `b43158c70863ad515f1319f2e7990173258965e6bd3eebb13a6e98d500a6908b` |
| [src/Broiler.Documents.Cli/Program.cs](../../../src/Broiler.Documents.Cli/Program.cs) | 199 | `304bbf614f2aa7009f0cfaf4d19407eb1f9ed85d7e3cc82eebe8aeb28554679c` |
| [src/Broiler.Documents.Cli/Rendering/DocumentRasterizer.cs](../../../src/Broiler.Documents.Cli/Rendering/DocumentRasterizer.cs) | 89 | `5b19898cfccad794f9d5af472829e20cdb2489d635cfb928b3169212fc9ec8d3` |
| [src/Broiler.Documents.Cli/Rendering/FontResolution.cs](../../../src/Broiler.Documents.Cli/Rendering/FontResolution.cs) | 523 | `5d933c1e8035b7d87f243d06887cc6941c9dd7a83d042fa0ee9b422453335d18` |
| [src/Broiler.Documents.Cli/Rendering/PageSetup.cs](../../../src/Broiler.Documents.Cli/Rendering/PageSetup.cs) | 281 | `0e7909579c955d5aa1676aee3753949f32e3504c038ea188b02af4387074bd63` |
| [src/Broiler.Documents.Cli/Rendering/PageSetupLayout.cs](../../../src/Broiler.Documents.Cli/Rendering/PageSetupLayout.cs) | 20 | `a0ec1a08104904b8f6fde595c1a9dc29ac4126ef1f912431b1098d13de5e474b` |
| [src/Broiler.Documents.Cli/Rendering/RenderPipeline.cs](../../../src/Broiler.Documents.Cli/Rendering/RenderPipeline.cs) | 414 | `28c28b5c5dc377110999551bc9d8cc20dde3e85326915eec34951c5a7555eb07` |
