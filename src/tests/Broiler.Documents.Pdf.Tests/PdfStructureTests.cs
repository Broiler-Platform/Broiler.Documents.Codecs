using System.IO.Compression;
using System.Text;
using Broiler.Documents.Pdf.Filters;
using Broiler.Documents.Pdf.Structure;
using Broiler.Documents.Pdf.Syntax;

namespace Broiler.Documents.Pdf.Tests;

public sealed class PdfStructureTests
{
    private static PdfReadResult Read(byte[] pdf, PdfReadOptions? options = null)
    {
        using var stream = new MemoryStream(pdf);
        return new PdfDocumentCodec().ReadPdf(stream, options);
    }

    [Fact]
    public void Reads_A_Classic_Cross_Reference_Table()
    {
        PdfReadResult result = Read(PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("Hello")));

        Assert.NotEqual(DocumentResultStatus.Rejected, result.Status);
        Assert.Equal(1, result.PageCount);
        Assert.Contains("Hello", result.Document.PlainText);
    }

    [Fact]
    public void Resolves_Offsets_Relative_To_A_Header_That_Is_Not_At_Byte_Zero()
    {
        var builder = new PdfFileBuilder().WithPreamble("junk bytes before the header\n");
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int font = builder.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int content = builder.AddStream(string.Empty, PdfFileBuilder.ShowText("Preamble"));
        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Contains("Preamble", result.Document.PlainText);
    }

    [Fact]
    public void Rejects_An_Encrypted_Document_Before_Interpreting_Any_Content()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int encrypt = builder.AddObject("<< /Filter /Standard /V 2 /R 3 /Length 128 /P -44 >>");
        int content = builder.AddStream(string.Empty, PdfFileBuilder.ShowText("Secret"));
        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog, $"/Encrypt {encrypt} 0 R"));

        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.EncryptionUnsupported);
        Assert.Equal(0, result.PageCount);

        // Nothing about the document's content may leak through a rejection.
        Assert.DoesNotContain("Secret", result.Document.PlainText);
        Assert.All(result.Diagnostics, d => Assert.DoesNotContain("Secret", d.Message));
    }

    [Fact]
    public void Reads_A_Cross_Reference_Stream_And_An_Object_Stream()
    {
        byte[] pdf = BuildStreamedFile();
        PdfReadResult result = Read(pdf);

        Assert.NotEqual(DocumentResultStatus.Rejected, result.Status);
        Assert.Equal(1, result.PageCount);
        Assert.Contains("Streamed", result.Document.PlainText);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.XrefRecovered);
    }

    [Fact]
    public void Recovers_A_File_Whose_Cross_Reference_Table_Is_Missing()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int font = builder.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int content = builder.AddStream(string.Empty, PdfFileBuilder.ShowText("Recovered"));
        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.BuildWithoutXref());

        Assert.Contains("Recovered", result.Document.PlainText);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.XrefRecovered);

        // A recovered document is never reported as a clean parse.
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
    }

    [Fact]
    public void An_Incremental_Update_Yields_The_Latest_Revision_Only()
    {
        byte[] original = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("First revision"));
        byte[] updated = AppendRevision(original, PdfFileBuilder.ShowText("Second revision"));

        PdfReadResult result = Read(updated);

        Assert.Contains("Second revision", result.Document.PlainText);
        Assert.DoesNotContain("First revision", result.Document.PlainText);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.RevisionsHistoryDropped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_Incremental_Update_Keeps_A_Removed_Object_Free(bool streamXref)
    {
        (byte[] pdf, int optional, int previousXref) = BuildOptionalObject();
        using var updated = new MemoryStream();
        updated.Write(pdf);
        long xref = updated.Position;
        if (streamXref)
        {
            int revisionObject = optional + 1;
            Write(updated, $"{revisionObject} 0 obj\n" +
                $"<< /Type /XRef /Size {revisionObject + 1} /Root 1 0 R /Prev {previousXref} " +
                $"/Index [0 1 {optional} 2] /W [1 4 2] /Length 21 >>\nstream\n");
            WriteXrefRow(updated, 0, optional, 65535);
            WriteXrefRow(updated, 0, 0, 1);
            WriteXrefRow(updated, 1, xref, 0);
            Write(updated, "\nendstream\nendobj\n");
        }
        else
        {
            Write(updated, $"xref\n0 1\n{optional:D10} 65535 f \n{optional} 1\n0000000000 00001 f \n");
            Write(updated, $"trailer\n<< /Size {optional + 1} /Root 1 0 R /Prev {previousXref} >>\n");
        }
        Write(updated, $"startxref\n{xref}\n%%EOF\n");

        PdfObjectStore store = ReadObjectStore(updated.ToArray());

        Assert.IsType<PdfDictionary>(store.Resolve(store.Trailer["Root"]));
        Assert.Null(store.Resolve(new PdfReference(optional, 0)));
        Assert.Null(store.Resolve(new PdfReference(optional, 1)));
        Assert.False(store.WasRecovered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_Indirect_Reference_Must_Match_The_Generation_Even_When_Cached(bool cacheFirst)
    {
        (byte[] pdf, int optional, _) = BuildOptionalObject();
        PdfObjectStore store = ReadObjectStore(pdf);
        var current = new PdfReference(optional, 0);
        var other = new PdfReference(optional, 1);
        if (cacheFirst)
            Assert.IsType<PdfString>(store.Resolve(current));

        Assert.Null(store.Resolve(other));
        Assert.IsType<PdfString>(store.Resolve(current));
    }

    [Fact]
    public void A_Hybrid_Companion_Supplies_The_Current_Compressed_Object()
    {
        (byte[] pdf, int optional, int previousXref) = BuildOptionalObject();
        using var updated = new MemoryStream();
        updated.Write(pdf);
        int container = optional + 1;
        int companion = container + 1;
        long containerOffset = updated.Position;
        string header = $"{optional} 0 ";
        string objectData = header + "(Current optional label)";
        Write(updated, $"{container} 0 obj\n" +
            $"<< /Type /ObjStm /N 1 /First {header.Length} /Length {objectData.Length} >>\n" +
            $"stream\n{objectData}\nendstream\nendobj\n");
        long companionOffset = updated.Position;
        Write(updated, $"{companion} 0 obj\n" +
            $"<< /Type /XRef /Size {companion + 1} /Index [{optional} 1] /W [1 4 2] /Length 7 >>\nstream\n");
        WriteXrefRow(updated, 2, container, 0);
        Write(updated, "\nendstream\nendobj\n");
        long xref = updated.Position;
        Write(updated, $"xref\n{container} 2\n{containerOffset:D10} 00000 n \n{companionOffset:D10} 00000 n \n"
            + $"trailer\n<< /Size {companion + 1} /Root 1 0 R /XRefStm {companionOffset} /Prev {previousXref} >>\n"
            + $"startxref\n{xref}\n%%EOF\n");

        PdfObjectStore store = ReadObjectStore(updated.ToArray());

        var label = Assert.IsType<PdfString>(store.Resolve(new PdfReference(optional, 0)));
        Assert.Equal("Current optional label", Encoding.ASCII.GetString(label.Bytes));
        Assert.False(store.WasRecovered);
    }

    private static (byte[] Pdf, int Optional, int Xref) BuildOptionalObject()
    {
        var builder = new PdfFileBuilder().WithVersion("1.5");
        int catalog = builder.AddObject("<< /Type /Catalog /Pages 2 0 R >>");
        builder.AddObject("<< /Type /Pages /Kids [] /Count 0 >>");
        int optional = builder.AddObject("(Original optional label)");
        byte[] pdf = builder.Build(catalog);
        return (pdf, optional, Encoding.Latin1.GetString(pdf).IndexOf("\nxref\n", StringComparison.Ordinal) + 1);
    }

    private static PdfObjectStore ReadObjectStore(byte[] pdf, PdfLimits? limits = null)
    {
        PdfLimits effective = limits ?? PdfLimits.Default;
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        return Assert.IsType<PdfObjectStore>(PdfObjectStore.Load(pdf,
            new PdfWorkBudget(effective, cancellation),
            new PdfDiagnosticSink(effective.MaxDiagnostics),
            new PdfFilterPipeline(PdfCodecServices.Base.StreamFilters, cancellation)));
    }

    private static void WriteXrefRow(MemoryStream output, byte type, long second, int third) =>
        output.Write([type, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8),
            (byte)second, (byte)(third >> 8), (byte)third]);

    [Fact]
    public void Loading_A_Stream_And_Its_Indirect_Length_Uses_Two_Object_Loads()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.AddObject("<< /Type /Catalog /Pages 2 0 R >>");
        builder.AddObject("<< /Type /Pages /Kids [] /Count 0 >>");
        int length = builder.AddObject("4");
        int data = builder.AddObject($"<< /Length {length} 0 R >>\nstream\nABCD\nendstream");
        byte[] pdf = builder.Build(catalog);

        PdfObjectStore sufficient = ReadObjectStore(pdf, new PdfLimits(maxNestingDepth: 2));
        var stream = Assert.IsType<PdfStream>(sufficient.GetObject(data));
        Assert.Equal("ABCD", Encoding.ASCII.GetString(stream.RawData));

        PdfObjectStore limited = ReadObjectStore(pdf, new PdfLimits(maxNestingDepth: 1));
        var exception = Assert.Throws<PdfLimitExceededException>(() => limited.GetObject(data));
        Assert.Equal(nameof(PdfLimits.MaxNestingDepth), exception.LimitName);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Stream_Length_Recovery_Honors_The_Payload_Limit(string lineEnding)
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.AddObject("<< /Type /Catalog /Pages 2 0 R >>");
        builder.AddObject("<< /Type /Pages /Kids [] /Count 0 >>");
        int data = builder.AddObject($"<< /Length 1 >>\nstream{lineEnding}ABCD{lineEnding}endstream");
        byte[] pdf = builder.Build(catalog);

        PdfObjectStore sufficient = ReadObjectStore(pdf, new PdfLimits(maxSingleStreamBytes: 4));
        var stream = Assert.IsType<PdfStream>(sufficient.GetObject(data));
        Assert.Equal("ABCD", Encoding.ASCII.GetString(stream.RawData));
        Assert.Contains(sufficient.Diagnostics.Build(), diagnostic => diagnostic.Code == PdfDiagnosticCodes.ObjectMalformed);

        PdfObjectStore limited = ReadObjectStore(pdf, new PdfLimits(maxSingleStreamBytes: 3));
        var exception = Assert.Throws<PdfLimitExceededException>(() => limited.GetObject(data));
        Assert.Equal(nameof(PdfLimits.MaxSingleStreamBytes), exception.LimitName);
    }

    [Fact]
    public void Preamble_Damaged_Xref_Recovery_And_PdfDocEncoding_Euro_RoundTrip()
    {
        // Build a valid 1-page PDF, prepend a 24-byte preamble, and corrupt startxref so ScanForObjects runs
        byte[] valid = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("RecoveredAfterPreamble"));
        byte[] preamble = Encoding.ASCII.GetBytes("PREAMBLE-BYTES-BEFORE!!\n");
        var damaged = new byte[preamble.Length + valid.Length];
        Buffer.BlockCopy(preamble, 0, damaged, 0, preamble.Length);
        Buffer.BlockCopy(valid, 0, damaged, preamble.Length, valid.Length);

        string latin = Encoding.Latin1.GetString(damaged);
        int xrefIdx = latin.LastIndexOf("xref\n", StringComparison.Ordinal);
        Assert.True(xrefIdx > 0);
        damaged[xrefIdx] = (byte)'X'; // invalidate xref keyword so recovery scanner runs

        PdfReadResult recovered = Read(damaged);
        Assert.Contains("RecoveredAfterPreamble", recovered.Document.PlainText, StringComparison.Ordinal);
        Assert.Contains(recovered.Diagnostics, d => d.Code == PdfDiagnosticCodes.XrefRecovered);

        // PDFDocEncoding 0xA0 <-> Euro sign ('€', U+20AC), while U+00A0 NBSP is outside PDFDocEncoding
        Assert.Equal('€', Structure.PdfDocEncoding.ToChar(0xA0));
        Assert.True(Structure.PdfDocEncoding.TryFromChar('€', out byte euroByte));
        Assert.Equal(0xA0, euroByte);
        Assert.False(Structure.PdfDocEncoding.TryFromChar('\u00A0', out _));

        // PdfTextString UTF-16BE replaces lone surrogates and odd trailing bytes with U+FFFD
        string sanitized = Structure.PdfTextString.Decode([0xFE, 0xFF, 0xD8, 0x00, 0x00, 0x41, 0x12]);
        Assert.Equal("\uFFFDA\uFFFD", sanitized);
    }

    [Fact]
    public void Records_A_Pdf_2_Declaration_As_Tolerance_Rather_Than_Conformance()
    {
        var builder = new PdfFileBuilder().WithVersion("2.0");
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int font = builder.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int content = builder.AddStream(string.Empty, PdfFileBuilder.ShowText("Tolerated"));
        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Equal(2, result.DeclaredVersion.Major);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.VersionToleratedNotSupported);
        Assert.Contains("Tolerated", result.Document.PlainText);
    }

    [Fact]
    public void A_Catalog_Version_Overrides_The_Header_Only_Upward()
    {
        byte[] higher = PdfFileBuilder.SinglePage(
            PdfFileBuilder.ShowText("x"),
            extraCatalogEntries: " /Version /1.7 ");
        Assert.Equal(new Structure.PdfVersion(1, 7), Read(higher).DeclaredVersion);

        var builder = new PdfFileBuilder().WithVersion("1.7");
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int content = builder.AddStream(string.Empty, "BT ET");
        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R /Version /1.3 >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /Contents {content} 0 R >>");

        Assert.Equal(new Structure.PdfVersion(1, 7), Read(builder.Build(catalog)).DeclaredVersion);
    }

    [Fact]
    public void Inventories_Developer_Extensions_Without_Enabling_Anything()
    {
        byte[] pdf = PdfFileBuilder.SinglePage(
            PdfFileBuilder.ShowText("Extended"),
            extraCatalogEntries: " /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> >> ");

        PdfReadResult result = Read(pdf);

        Assert.Single(result.Extensions);
        Assert.Equal("ADBE", result.Extensions[0].Prefix);
        Assert.Equal(3, result.Extensions[0].ExtensionLevel);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.ExtensionUnsupported);
    }

    [Fact]
    public void Inherits_Page_Attributes_Down_The_Page_Tree()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int root = builder.Reserve();
        int branch = builder.Reserve();
        int page = builder.Reserve();
        int font = builder.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int content = builder.AddStream(string.Empty, PdfFileBuilder.ShowText("Inherited"));

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {root} 0 R >>");
        builder.SetObject(root, $"<< /Type /Pages /Kids [{branch} 0 R] /Count 1 /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} 0 R >> >> >>");
        builder.SetObject(branch, $"<< /Type /Pages /Parent {root} 0 R /Kids [{page} 0 R] /Count 1 >>");
        // The leaf declares neither MediaBox nor Resources; both must be inherited.
        builder.SetObject(page, $"<< /Type /Page /Parent {branch} 0 R /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Equal(1, result.PageCount);
        Assert.Contains("Inherited", result.Document.PlainText);
    }

    [Fact]
    public void A_Page_Tree_Cycle_Terminates_With_A_Diagnostic()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int root = builder.Reserve();
        int branch = builder.Reserve();

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {root} 0 R >>");
        builder.SetObject(root, $"<< /Type /Pages /Kids [{branch} 0 R] /Count 1 >>");
        builder.SetObject(branch, $"<< /Type /Pages /Parent {root} 0 R /Kids [{root} 0 R] /Count 1 >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.ObjectCycle);
    }

    [Fact]
    public void Reads_The_Normalized_Metadata_Allowlist_And_Drops_The_Rest()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int content = builder.AddStream(string.Empty, "BT ET");
        int info = builder.AddObject(
            "<< /Title (A Title) /Author (Ada; Grace) /Subject (Testing) /Keywords (one, two) " +
            "/Creator (Broiler) /Producer (Broiler) /CreationDate (D:20260101120000+02'00') " +
            "/CustomPrivateKey (should not survive) >>");

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R /Lang (en-GB) >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog, $"/Info {info} 0 R"));

        Assert.Equal("A Title", result.Metadata.Title);
        Assert.Equal(["Ada", "Grace"], result.Metadata.Authors);
        Assert.Equal(["one", "two"], result.Metadata.Keywords);
        Assert.Equal("en-GB", result.Metadata.Language);
        Assert.True(result.Metadata.CreationDate!.Value.HasUtcOffset);
        Assert.Equal(TimeSpan.FromHours(2), result.Metadata.CreationDate!.Value.Value.Offset);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.MetadataDropped);
    }

    [Fact]
    public void A_Zone_Less_Date_Keeps_Its_Missing_Offset()
    {
        Assert.True(Structure.PdfMetadataReader.TryParseDate("D:20260101120000", out DocumentDate date));
        Assert.False(date.HasUtcOffset);

        Assert.True(Structure.PdfMetadataReader.TryParseDate("D:20260101120000Z", out DocumentDate utc));
        Assert.True(utc.HasUtcOffset);

        Assert.False(Structure.PdfMetadataReader.TryParseDate("D:20261301120000", out _));
        Assert.False(Structure.PdfMetadataReader.TryParseDate("not a date", out _));
    }

    [Theory]
    [InlineData("D:00010101140000+14'00'", 14)]
    [InlineData("D:99991231095959-14'00'", -14)]
    [InlineData("D:20260101120000+14'01'", null)]
    [InlineData("D:00010101000000+00'01'", null)]
    [InlineData("D:99991231235959-00'01'", null)]
    public void Info_Date_Range_Preserves_Other_Metadata(string date, int? offsetHours)
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int content = builder.AddStream(string.Empty, "BT ET");
        int info = builder.AddObject($"<< /Title (A Title) /CreationDate ({date}) >>");

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog, $"/Info {info} 0 R"));

        Assert.NotEqual(DocumentResultStatus.Rejected, result.Status);
        Assert.Equal("A Title", result.Metadata.Title);
        if (offsetHours is int hours)
        {
            Assert.True(result.Metadata.CreationDate!.Value.HasUtcOffset);
            Assert.Equal(TimeSpan.FromHours(hours), result.Metadata.CreationDate.Value.Value.Offset);
        }
        else
        {
            Assert.Null(result.Metadata.CreationDate);
        }
    }

    [Fact]
    public void An_Xmp_Packet_Is_Detected_And_Dropped()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int content = builder.AddStream(string.Empty, "BT ET");
        int metadata = builder.AddStream("/Type /Metadata /Subtype /XML", "<?xpacket begin=''?><x:xmpmeta/>");

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R /Metadata {metadata} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.MetadataRawDropped);
    }

    [Fact]
    public void A_Stream_Whose_Filter_Is_Not_Composed_Is_Skipped_With_Its_Own_Code()
    {
        var builder = new PdfFileBuilder();
        int catalog = builder.Reserve();
        int pages = builder.Reserve();
        int page = builder.Reserve();
        int font = builder.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int content = builder.AddStream(string.Empty, "not really fax data", filter: "CCITTFaxDecode");

        builder.SetObject(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        builder.SetObject(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        builder.SetObject(page, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");

        PdfReadResult result = Read(builder.Build(catalog));

        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.FilterCcittUnsupported);
        Assert.Equal(DocumentResultStatus.Partial, result.Status);
    }

    [Fact]
    public void Rejects_Input_Larger_Than_The_Configured_Limit()
    {
        byte[] pdf = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("Hello"));
        var options = new PdfReadOptions(pdfLimits: new PdfLimits(maxInputBytes: 32));

        PdfReadResult result = Read(pdf, options);

        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.Limit);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Input_Limit_Uses_The_Stricter_Of_Shared_And_Pdf_Limits(bool sharedLimitIsLower, bool fits)
    {
        byte[] pdf = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("Hello"));
        long lower = pdf.LongLength - (fits ? 0 : 1);
        long higher = pdf.LongLength + 1;
        var options = new PdfReadOptions(
            limits: new DocumentLimits(maxDocumentBytes: sharedLimitIsLower ? lower : higher),
            pdfLimits: new PdfLimits(maxInputBytes: sharedLimitIsLower ? higher : lower));
        var codec = new PdfDocumentCodec();

        using var typedSource = new ForwardOnlyReadStream(pdf);
        PdfReadResult typed = codec.ReadPdf(typedSource, options, TestContext.Current.CancellationToken);
        using var requestSource = new ForwardOnlyReadStream(pdf);
        using DocumentInput input = DocumentInput.FromStream(requestSource);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(input.Peek(5).Span));
        DocumentReadResult requested = codec.Read(new DocumentReadRequest(input, options));

        if (fits)
        {
            Assert.Equal(DocumentResultStatus.Success, typed.Status);
            Assert.Equal(DocumentResultStatus.Success, requested.Status);
            Assert.Equal("Hello", typed.Document.PlainText);
            Assert.Equal("Hello", requested.Document.PlainText);
        }
        else
        {
            Assert.Equal(DocumentResultStatus.Rejected, typed.Status);
            DocumentDiagnostic limit = Assert.Single(typed.Diagnostics, diagnostic => diagnostic.Code == PdfDiagnosticCodes.Limit);
            Assert.Contains(
                sharedLimitIsLower ? nameof(DocumentLimits.MaxDocumentBytes) : nameof(PdfLimits.MaxInputBytes),
                limit.Message, StringComparison.Ordinal);
            Assert.Equal(DocumentResultStatus.Rejected, requested.Status);
            Assert.Contains(requested.Diagnostics, diagnostic => diagnostic.Code == DocumentDiagnosticCodes.InputTooLarge);
        }
    }

    [Fact]
    public void A_Cancelled_Read_Does_Not_Consume_The_Source()
    {
        byte[] pdf = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("Hello"));
        var codec = new PdfDocumentCodec();
        var cancellation = new CancellationToken(canceled: true);

        using var typedSource = new ForwardOnlyReadStream(pdf);
        PdfReadResult typed = codec.ReadPdf(typedSource, cancellationToken: cancellation);
        using var requestSource = new ForwardOnlyReadStream(pdf);
        using DocumentInput input = DocumentInput.FromStream(requestSource);
        DocumentReadResult requested = codec.Read(new DocumentReadRequest(input, cancellationToken: cancellation));

        Assert.Equal(0, typedSource.ReadCount);
        Assert.Equal(0, requestSource.ReadCount);
        Assert.Equal(DocumentResultStatus.Rejected, typed.Status);
        Assert.Equal(DocumentResultStatus.Rejected, requested.Status);
        Assert.Contains(typed.Diagnostics, diagnostic => diagnostic.Code == PdfDiagnosticCodes.Cancelled);
        Assert.Contains(requested.Diagnostics, diagnostic => diagnostic.Code == PdfDiagnosticCodes.Cancelled);
    }

    [Fact]
    public void A_Typed_Read_Checks_Cancellation_Between_Stream_Reads()
    {
        byte[] pdf = PdfFileBuilder.SinglePage(PdfFileBuilder.ShowText("Hello"));
        using var cancellation = new CancellationTokenSource();
        using var source = new ForwardOnlyReadStream(pdf, cancellation.Cancel);

        PdfReadResult result = new PdfDocumentCodec().ReadPdf(source, cancellationToken: cancellation.Token);

        Assert.Equal(1, source.ReadCount);
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == PdfDiagnosticCodes.Cancelled);
    }

    [Fact]
    public void Rejects_Input_With_No_Pdf_Header()
    {
        PdfReadResult result = Read(PdfFileBuilder.Latin1("this is not a PDF at all"));

        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == PdfDiagnosticCodes.HeaderMissing);
    }

    // ---- fixtures -------------------------------------------------------------

    private sealed class ForwardOnlyReadStream(byte[] bytes, Action? onRead = null) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public int ReadCount { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadCount++;
            int read = base.Read(buffer, offset, count);
            onRead?.Invoke();
            return read;
        }
    }

    private static byte[] BuildStreamedFile()
    {
        // Objects 1 (catalog), 2 (pages) and 3 (page) live inside object stream 5;
        // object 6 is the cross-reference stream that points at all of them.
        const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";
        const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
        const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] " +
                            "/Resources << /Font << /F1 7 0 R >> >> /Contents 4 0 R >>";

        string[] bodies = [Catalog, Pages, Page];
        var offsets = new StringBuilder();
        var payload = new StringBuilder();
        for (int i = 0; i < bodies.Length; i++)
        {
            offsets.Append(i + 1).Append(' ').Append(payload.Length).Append(' ');
            payload.Append(bodies[i]).Append(' ');
        }

        string header = offsets.ToString();
        byte[] objectStreamData = Deflate(PdfFileBuilder.Latin1(header + payload));

        var output = new MemoryStream();
        Write(output, "%PDF-1.5\n");

        var positions = new Dictionary<int, long>
        {
            [4] = output.Length
        };
        string content = PdfFileBuilder.ShowText("Streamed");
        Write(output, $"4 0 obj\n<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");

        positions[7] = output.Length;
        Write(output, "7 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

        positions[5] = output.Length;
        Write(output, $"5 0 obj\n<< /Type /ObjStm /N {bodies.Length} /First {header.Length} /Filter /FlateDecode /Length {objectStreamData.Length} >>\nstream\n");
        output.Write(objectStreamData, 0, objectStreamData.Length);
        Write(output, "\nendstream\nendobj\n");

        long xrefPosition = output.Length;

        // /W [1 4 2]: one type byte, a four-byte field, and a two-byte field.
        var rows = new List<byte>();
        void Row(byte type, long second, int third)
        {
            rows.Add(type);
            rows.Add((byte)(second >> 24));
            rows.Add((byte)(second >> 16));
            rows.Add((byte)(second >> 8));
            rows.Add((byte)second);
            rows.Add((byte)(third >> 8));
            rows.Add((byte)third);
        }

        Row(0, 0, 65535);                 // object 0, the free head
        Row(2, 5, 0);                     // object 1 in stream 5, index 0
        Row(2, 5, 1);                     // object 2 in stream 5, index 1
        Row(2, 5, 2);                     // object 3 in stream 5, index 2
        Row(1, positions[4], 0);
        Row(1, positions[5], 0);
        Row(1, xrefPosition, 0);          // object 6, this stream
        Row(1, positions[7], 0);

        byte[] xrefData = Deflate([.. rows]);
        Write(output, $"6 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {xrefData.Length} >>\nstream\n");
        output.Write(xrefData, 0, xrefData.Length);
        Write(output, $"\nendstream\nendobj\nstartxref\n{xrefPosition}\n%%EOF\n");

        return output.ToArray();
    }

    private static byte[] AppendRevision(byte[] original, string newContent)
    {
        // A minimal incremental update: redefine the content stream and add a
        // second cross-reference section chained to the first through /Prev.
        string text = Encoding.Latin1.GetString(original);
        int previousXref = int.Parse(
            text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + 9)..]
                .TrimStart()
                .Split('\n')[0]
                .Trim(),
            System.Globalization.CultureInfo.InvariantCulture);

        int size = int.Parse(
            text[(text.LastIndexOf("/Size ", StringComparison.Ordinal) + 6)..].Split(' ')[0],
            System.Globalization.CultureInfo.InvariantCulture);

        int root = int.Parse(
            text[(text.LastIndexOf("/Root ", StringComparison.Ordinal) + 6)..].Split(' ')[0],
            System.Globalization.CultureInfo.InvariantCulture);

        // The single-page fixture puts the content stream in the last object.
        int contentObject = size - 1;

        var output = new MemoryStream();
        output.Write(original, 0, original.Length);

        long objectOffset = output.Length;
        Write(output, $"{contentObject} 0 obj\n<< /Length {newContent.Length} >>\nstream\n{newContent}\nendstream\nendobj\n");

        long xref = output.Length;
        Write(output, $"xref\n{contentObject} 1\n{objectOffset:D10} 00000 n \n");
        Write(output, $"trailer\n<< /Size {size} /Root {root} 0 R /Prev {previousXref} >>\nstartxref\n{xref}\n%%EOF\n");

        return output.ToArray();
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var compressor = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            compressor.Write(data, 0, data.Length);
        return output.ToArray();
    }

    private static void Write(MemoryStream stream, string text)
    {
        byte[] bytes = PdfFileBuilder.Latin1(text);
        stream.Write(bytes, 0, bytes.Length);
    }
}
