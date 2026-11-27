using System.Buffers.Binary;
using Broiler.Documents.Model;
using static Broiler.Documents.LegacyOffice.Tests.CompoundFileFixture;

namespace Broiler.Documents.LegacyOffice.Tests;

public sealed class CompoundFileTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Root_Streams_Expose_Exact_Ranges_In_Both_Allocation_Tables(int version)
    {
        byte[] small = Payload(4095);
        byte[] atCutoff = Payload(4096);
        byte[] large = Payload(4123);
        CompoundFileFixture fixture = BuildWithLayout(version, 0,
            new("Workbook", Workbook()), new("Small", small), new("AtCutoff", atCutoff),
            new("Large", large), new("Empty", []), new("Folder", null),
            new("Nested", [1, 2, 3], Parent: 6));

        using var input = DocumentInput.FromBytes(fixture.Bytes);
        using CompoundFile file = LegacyOfficeClassifier.OpenForRead(new(input, cancellationToken: TestContext.Current.CancellationToken), LegacyOfficeFormat.Xls);
        Check("sMaLl", small, 63);
        Check("AtCutoff", atCutoff, 511);
        Check("Large", large, fixture.SectorSize - 1);

        CompoundFile.CompoundStream empty = Assert.IsType<CompoundFile.CompoundStream>(file.FindRootStream("Empty"));
        Assert.Equal(0, empty.Length);
        Assert.Equal(0, empty.Read(0, new byte[1]));
        Assert.Null(file.FindRootStream("Absent"));
        Assert.Null(file.FindRootStream("Nested"));

        void Check(string name, byte[] expected, int start)
        {
            CompoundFile.CompoundStream stream = Assert.IsType<CompoundFile.CompoundStream>(file.FindRootStream(name));
            Assert.Equal(expected.Length, stream.Length);
            byte[] data = new byte[expected.Length + 1];
            Assert.Equal(expected.Length, stream.Read(0, data));
            Assert.Equal(expected, data.AsSpan(0, expected.Length).ToArray());
            Assert.Equal(0, data[^1]);
            Span<byte> range = stackalloc byte[12];
            Assert.Equal(12, stream.Read(start, range));
            Assert.True(expected.AsSpan(start, 12).SequenceEqual(range));
            Assert.Equal(0, stream.Read(expected.Length, range));
        }
    }

    [Fact]
    public void Extended_Difat_Resolves_Directory_And_Stream_Allocation()
    {
        CompoundFileFixture fixture = BuildWithLayout(3, 14000, new("Workbook", Workbook()),
            new("One", [1]), new("Two", [2]), new("Three", [3]), new("Four", [4]));
        Assert.True(fixture.DifatStart > 0);
        Assert.True(fixture.DirectoryStart > DocumentLimits.DefaultMaxProbeBytes);
        using var input = DocumentInput.FromBytes(fixture.Bytes);
        Assert.Equal(LegacyOfficeFormat.Xls, LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Format);
        using CompoundFile file = LegacyOfficeClassifier.OpenForRead(new(input, cancellationToken: TestContext.Current.CancellationToken), LegacyOfficeFormat.Xls);
        var result = new byte[1];
        Assert.Equal(1, file.FindRootStream("Four")!.Read(0, result));
        Assert.Equal(4, result[0]);
    }

    [Fact]
    public void Directory_Entry_Limit_Is_Independent_Of_The_Input_Length_Limit()
    {
        var entries = new CompoundFileFixture.Entry[65536];
        entries[0] = new("Workbook", Workbook());
        for (int i = 1; i < entries.Length; i++)
            entries[i] = new(i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture), []);

        var fixture = BuildWithLayout(3, 0, entries);
        using var input = DocumentInput.FromBytes(fixture.Bytes);
        Assert.True(fixture.Bytes.Length < DocumentLimits.DefaultMaxDocumentBytes);
        var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(LegacyOfficeStatus.LimitExceeded, identified.Status);
        Assert.Equal(DocumentDiagnosticCodes.InputTooLarge, identified.Diagnostic!.Code);
    }

    [Theory]
    [InlineData("directory-loop")]
    [InlineData("repeated-directory-entry")]
    [InlineData("mini-loop")]
    [InlineData("mini-overlap")]
    [InlineData("regular-loop")]
    [InlineData("regular-overlap")]
    [InlineData("overlap-fat")]
    [InlineData("bad-mini-fat-count")]
    [InlineData("bad-difat-sector")]
    [InlineData("size-larger-than-chain")]
    [InlineData("bad-name-length")]
    public void Invalid_Structure_Has_The_Same_Outcome_In_Classification_And_Direct_Read(string problem)
    {
        CompoundFileFixture fixture = BuildWithLayout(3, problem == "bad-difat-sector" ? 14000 : 0,
            new("Workbook", Workbook()), new("Small", Payload(132)), new("Tiny", [1, 2]),
            new("Large", Payload(4097)), new("Other", Payload(4097)));
        byte[] bytes = fixture.Bytes;
        switch (problem)
        {
            case "directory-loop":
                int directory = (fixture.DirectoryStart / fixture.SectorSize) - 1;
                WriteInt(bytes, fixture.FatStart + 4 * directory, directory);
                break;
            case "repeated-directory-entry":
                WriteInt(bytes, fixture.DirectoryEntryOffset(1) + 68, 1);
                break;
            case "mini-loop":
                int mini = StartOf(fixture, 2);
                WriteInt(bytes, fixture.MiniFatStart + 4 * mini, mini);
                break;
            case "mini-overlap":
                WriteInt(bytes, fixture.DirectoryEntryOffset(3) + 116, StartOf(fixture, 1));
                break;
            case "regular-loop":
                int regular = StartOf(fixture, 4);
                WriteInt(bytes, fixture.FatStart + 4 * regular, regular);
                break;
            case "regular-overlap":
                WriteInt(bytes, fixture.DirectoryEntryOffset(5) + 116, StartOf(fixture, 4));
                break;
            case "overlap-fat":
                WriteInt(bytes, fixture.DirectoryEntryOffset(4) + 116, 0);
                break;
            case "bad-mini-fat-count":
                WriteInt(bytes, 64, 2);
                break;
            case "bad-difat-sector":
                WriteInt(bytes, fixture.DifatStart, 0);
                break;
            case "size-larger-than-chain":
                WriteInt(bytes, fixture.DirectoryEntryOffset(1) + 120, 125);
                break;
            case "bad-name-length":
                WriteU16(bytes, fixture.DirectoryEntryOffset(1) + 64, 65);
                break;
        }

        using var input = DocumentInput.FromBytes(bytes);
        Assert.Equal(LegacyOfficeStatus.Malformed, LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
        var failure = Assert.Throws<CompoundFileException>(() => LegacyOfficeClassifier.OpenForRead(new(input, cancellationToken: TestContext.Current.CancellationToken), LegacyOfficeFormat.Xls));
        Assert.Equal(LegacyOfficeStatus.Malformed, failure.Classification.Status);
    }

    [Fact]
    public void Truncation_And_Mutations_Do_Not_Escape_Classification_Or_Leak_Operation_State()
    {
        byte[] original = Build(new("Workbook", Workbook()), new("Small", Payload(93))).Bytes;
        for (int length = 0; length < original.Length; length += 23)
        {
            using var input = DocumentInput.FromBytes(original.AsMemory(0, length));
            Assert.Equal(length < 8 ? LegacyOfficeStatus.NotCompoundFile : LegacyOfficeStatus.Malformed,
                LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
        }

        var random = new Random(1818);
        for (int i = 0; i < 160; i++)
        {
            byte[] bytes = (byte[])original.Clone();
            bytes[random.Next(bytes.Length)] ^= (byte)random.Next(1, 256);
            using var changed = DocumentInput.FromBytes(bytes);
            var first = LegacyOfficeClassifier.Classify(changed, cancellationToken: TestContext.Current.CancellationToken);
            var second = LegacyOfficeClassifier.Classify(changed, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(first.Status, second.Status);
            Assert.Equal(first.Format, second.Format);

            using var input = DocumentInput.FromBytes(original);
            Assert.Equal(LegacyOfficeStatus.Recognized, LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
        }
    }

    [Fact]
    public void V3_Ignores_The_High_Length_Word_While_V4_Uses_It()
    {
        foreach (int version in new[] { 3, 4 })
        {
            CompoundFileFixture fixture = BuildWithLayout(version, 0, new CompoundFileFixture.Entry("Workbook", Workbook()));
            WriteInt(fixture.Bytes, fixture.DirectoryEntryOffset(1) + 124, 1);
            using var input = DocumentInput.FromBytes(fixture.Bytes);
            Assert.Equal(version == 3 ? LegacyOfficeStatus.Recognized : LegacyOfficeStatus.Malformed,
                LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
        }
    }

    private static int StartOf(CompoundFileFixture fixture, int id) =>
        BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(fixture.DirectoryEntryOffset(id) + 116));

    private static byte[] Payload(int length) => Enumerable.Range(0, length).Select(n => (byte)(n % 251)).ToArray();
}

public sealed class LegacyOfficeClassifierTests
{
    private const string Mismatch = "legacy-office.format.mismatch";

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Catalog_Routing_Uses_Full_Content_Independent_Of_Hints_And_Order(int version)
    {
        byte[] xls = BuildWithLayout(version, 8, new CompoundFileFixture.Entry("Workbook", Workbook())).Bytes;
        var workbook = new IdentityCodec(LegacyOfficeFormat.Xls);
        var word = new IdentityCodec(LegacyOfficeFormat.Doc);
        var conflictingHints = new DocumentSourceHints("other.doc", "application/msword");

        foreach (var catalog in new[] { new DocumentCodecCatalog([word, workbook]), new DocumentCodecCatalog([workbook, word]) })
        {
            using var input = DocumentInput.FromBytes(xls);
            Assert.Null(catalog.Select(input.Peek(DocumentLimits.DefaultMaxProbeBytes), conflictingHints));
            var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
            DocumentCodecMatch match = Assert.IsType<DocumentCodecMatch>(identified.SelectCodec(catalog, out var diagnostic));
            Assert.Null(diagnostic);
            Assert.Same(workbook, match.Codec);
            foreach (var hints in new[] { DocumentSourceHints.Empty, conflictingHints, new DocumentSourceHints("book.xls", "application/vnd.ms-excel") })
                Assert.Equal(DocumentResultStatus.Success, match.Codec.Read(new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken, hints: hints)).Status);
            var rejected = word.Read(new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken, hints: conflictingHints));
            Assert.Equal(Mismatch, Assert.Single(rejected.Diagnostics).Code);
        }

        using var withoutXls = DocumentInput.FromBytes(xls);
        var classification = LegacyOfficeClassifier.Classify(withoutXls, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(classification.SelectCodec(new DocumentCodecCatalog([word]), out var absent));
        Assert.Equal(DocumentDiagnosticCodes.CapabilityNotComposed, absent!.Code);
    }

    [Fact]
    public void A_Sufficient_Prefix_Proves_One_Family()
    {
        byte[] bytes = Build(new CompoundFileFixture.Entry("Workbook", Workbook())).Bytes;
        Assert.True(bytes.Length < DocumentLimits.DefaultMaxProbeBytes);

        var request = new DocumentProbeRequest(bytes, new DocumentSourceHints("wrong.doc"), DocumentLimits.Default);
        Assert.True(LegacyOfficeClassifier.Probe(request, LegacyOfficeFormat.Xls).IsMatch);
        Assert.False(LegacyOfficeClassifier.Probe(request, LegacyOfficeFormat.Doc).IsMatch);

        var tooShort = new DocumentProbeRequest(bytes, new DocumentSourceHints("book.xls"), new DocumentLimits(maxProbeBytes: 512));
        Assert.False(LegacyOfficeClassifier.Probe(tooShort, LegacyOfficeFormat.Xls).IsMatch);
    }

    [Theory]
    [InlineData(0x00C1)]
    [InlineData(0x00D9)]
    [InlineData(0x0101)]
    [InlineData(0x010C)]
    [InlineData(0x0112)]
    public void Word_Uses_The_Effective_Fib_Version(int version)
    {
        byte[] doc = Build(new CompoundFileFixture.Entry("WordDocument", WordDocument(version))).Bytes;
        using var input = DocumentInput.FromBytes(doc);
        LegacyOfficeClassification detected = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(LegacyOfficeFormat.Doc, detected.Format);
        Assert.Equal(version == 0x0112 ? LegacyOfficeStatus.UnsupportedVersion : LegacyOfficeStatus.Recognized, detected.Status);
    }

    [Fact]
    public void Word_Uses_The_Base_Fib_Version_When_The_Exporter_Omits_The_Extension()
    {
        byte[] word = WordDocument(0x0101, useExtendedVersion: false);
        using var input = DocumentInput.FromBytes(Build(new CompoundFileFixture.Entry("WordDocument", word)).Bytes);
        var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(LegacyOfficeStatus.Recognized, identified.Status);
        Assert.Equal(LegacyOfficeFormat.Doc, identified.Format);

        // The version-specific table count must still match.
        WriteU16(word, 152, 135);
        AssertRoute(Build(new CompoundFileFixture.Entry("WordDocument", word)),
            LegacyOfficeStatus.Malformed, LegacyOfficeFormat.None);
    }

    [Fact]
    public void Earlier_Compound_Word_And_Excel_Variants_Are_Identified_As_Unsupported()
    {
        using var book = DocumentInput.FromBytes(Build(new CompoundFileFixture.Entry("Book", Workbook(0x0500, 12))).Bytes);
        AssertUnsupported(book, LegacyOfficeFormat.Xls);
        var older = new byte[100];
        WriteU16(older, 0, 0xA5DC);
        WriteU16(older, 2, 0x0065);
        using var doc = DocumentInput.FromBytes(Build(new CompoundFileFixture.Entry("WordDocument", older)).Bytes);
        AssertUnsupported(doc, LegacyOfficeFormat.Doc);

        static void AssertUnsupported(DocumentInput input, LegacyOfficeFormat expected)
        {
            var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(expected, identified.Format);
            Assert.Equal(LegacyOfficeStatus.UnsupportedVersion, identified.Status);
            var codec = new IdentityCodec(expected);
            DocumentCodecMatch match = Assert.IsType<DocumentCodecMatch>(
                identified.SelectCodec(new DocumentCodecCatalog([codec]), out var diagnostic));
            Assert.Null(diagnostic);
            var rejected = match.Codec.Read(new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("legacy-office.version.unsupported", Assert.Single(rejected.Diagnostics).Code);
        }
    }

    [Fact]
    public void A_Dual_Save_Workbook_Uses_The_Modern_Globals_Identity()
    {
        byte[] bytes = Build(new("Book", Workbook(0x0500, 12)), new("Workbook", Workbook())).Bytes;
        using var input = DocumentInput.FromBytes(bytes);
        Assert.Equal(LegacyOfficeStatus.Recognized, LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void An_Encrypted_Word_Fib_Base_Still_Establishes_The_Family()
    {
        byte[] word = WordDocument()[..32];
        WriteU16(word, 10, 0x8100);
        using var input = DocumentInput.FromBytes(Build(new CompoundFileFixture.Entry("WordDocument", word)).Bytes);
        var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(LegacyOfficeFormat.Doc, identified.Format);
        Assert.Equal(LegacyOfficeStatus.Recognized, identified.Status);
    }

    [Fact]
    public void Nested_Streams_Do_Not_Compete_With_Root_Identities()
    {
        AssertRoute(Build(new("Workbook", Workbook()), new("Embedded", null), new("WordDocument", WordDocument(), 2)),
            LegacyOfficeStatus.Recognized, LegacyOfficeFormat.Xls);
        AssertRoute(Build(new("WordDocument", WordDocument()), new("Embedded", null), new("Workbook", Workbook(), 2)),
            LegacyOfficeStatus.Recognized, LegacyOfficeFormat.Doc);
        AssertRoute(Build(new("Embedded", null), new("Workbook", Workbook(), 1)),
            LegacyOfficeStatus.UnsupportedContainer, LegacyOfficeFormat.None);
    }

    [Fact]
    public void Compound_Failure_Outcomes_Do_Not_Fall_Back_To_The_Catalog()
    {
        AssertRoute(Build(new("WordDocument", WordDocument()), new("Workbook", Workbook())),
            LegacyOfficeStatus.Ambiguous, LegacyOfficeFormat.None);
        AssertRoute(Build(new("EncryptedPackage", [1]), new("EncryptionInfo", [2])),
            LegacyOfficeStatus.EncryptedPackage, LegacyOfficeFormat.None);
        AssertRoute(Build(new("Workbook", Workbook()), new("EncryptedPackage", [1]), new("EncryptionInfo", [2])),
            LegacyOfficeStatus.Ambiguous, LegacyOfficeFormat.None);
        AssertRoute(Build(new("Workbook", Workbook()), new("WORKBOOK", Workbook())),
            LegacyOfficeStatus.Malformed, LegacyOfficeFormat.None);
        AssertRoute(Build(new CompoundFileFixture.Entry("WordDocument", [1, 2, 3, 4])),
            LegacyOfficeStatus.Malformed, LegacyOfficeFormat.None);
        AssertRoute(Build(new CompoundFileFixture.Entry("Other", [1, 2, 3, 4])),
            LegacyOfficeStatus.UnsupportedContainer, LegacyOfficeFormat.None);
    }

    [Fact]
    public void Non_Compound_Inputs_Leave_Selection_And_Content_To_The_Regular_Path()
    {
        foreach (byte[] bytes in new[] { "PK\u0003\u0004"u8.ToArray(), "{\\rtf1 body}"u8.ToArray(), "Text"u8.ToArray(), Workbook(0x0500, 12) })
        {
            using var nonSeekable = new NonSeekableStream(bytes, 3);
            using var input = DocumentInput.FromStream(nonSeekable, leaveOpen: true);
            var identified = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(LegacyOfficeStatus.NotCompoundFile, identified.Status);
            Assert.Null(identified.SelectCodec(new DocumentCodecCatalog([]), out var diagnostic));
            Assert.Null(diagnostic);
            Assert.Equal(bytes, input.Materialize(512).ToArray());
        }
    }

    [Fact]
    public void Seekable_Inspection_Restores_The_Start_For_A_Followup_Read()
    {
        byte[] bytes = Build(new CompoundFileFixture.Entry("Workbook", Workbook())).Bytes;
        using var stream = new MemoryStream([1, 2, 3, .. bytes]);
        stream.Position = 3;
        using var input = DocumentInput.FromStream(stream, leaveOpen: true);
        Assert.Equal(LegacyOfficeStatus.Recognized, LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken).Status);
        Assert.Equal(3, stream.Position);
        using (CompoundFile file = LegacyOfficeClassifier.OpenForRead(new(input, cancellationToken: TestContext.Current.CancellationToken), LegacyOfficeFormat.Xls))
            Assert.Equal(20, file.FindRootStream("Workbook")!.Length);
        Assert.Equal(3, stream.Position);
        Assert.Equal(LegacyOfficeStatus.LimitExceeded, LegacyOfficeClassifier.Classify(
            input, new DocumentLimits(maxDocumentBytes: bytes.Length - 1), TestContext.Current.CancellationToken).Status);
        Assert.Equal(3, stream.Position);
    }

    [Fact]
    public async Task Async_And_Sync_Classification_And_Direct_Read_Can_Consume_NonSeekable_Input()
    {
        byte[] bytes = BuildWithLayout(4, 0, new CompoundFileFixture.Entry("Workbook", Workbook())).Bytes;
        using var syncStream = new NonSeekableStream(bytes, 131);
        using var asyncStream = new NonSeekableStream(bytes, 137);
        using var sync = DocumentInput.FromStream(syncStream, leaveOpen: true);
        using var async = DocumentInput.FromStream(asyncStream, leaveOpen: true);
        var token = TestContext.Current.CancellationToken;
        var synchronous = LegacyOfficeClassifier.Classify(sync, cancellationToken: TestContext.Current.CancellationToken);
        var asynchronous = await LegacyOfficeClassifier.ClassifyAsync(async, cancellationToken: token);
        Assert.Equal(LegacyOfficeStatus.Recognized, synchronous.Status);
        Assert.Equal(synchronous.Status, asynchronous.Status);
        Assert.Equal(synchronous.Format, asynchronous.Format);
        Assert.True(asyncStream.AsyncReads > 0);

        using var original = new NonSeekableStream(bytes, 127);
        using var reusable = DocumentInput.FromStream(original, leaveOpen: true);
        using var snapshot = DocumentInput.FromBytes(await reusable.MaterializeAsync(bytes.Length, token));
        Assert.Equal(LegacyOfficeStatus.Recognized, (await LegacyOfficeClassifier.ClassifyAsync(snapshot, cancellationToken: token)).Status);
        using (CompoundFile file = await LegacyOfficeClassifier.OpenForReadAsync(new(snapshot, cancellationToken: token), LegacyOfficeFormat.Xls))
            Assert.Equal(20, file.FindRootStream("Workbook")!.Length);

        using var directStream = new NonSeekableStream(bytes, 133);
        using var direct = DocumentInput.FromStream(directStream, leaveOpen: true);
        using (CompoundFile file = await LegacyOfficeClassifier.OpenForReadAsync(new(direct, cancellationToken: token), LegacyOfficeFormat.Xls))
            Assert.Equal(20, file.FindRootStream("Workbook")!.Length);
        Assert.True(directStream.AsyncReads > 0);
    }

    [Fact]
    public async Task Limits_And_Cancellation_Apply_Before_And_During_Inspection()
    {
        byte[] bytes = Build(new CompoundFileFixture.Entry("Workbook", Workbook())).Bytes;
        using var input = DocumentInput.FromBytes(bytes);
        Assert.Equal(LegacyOfficeStatus.NotCompoundFile,
            LegacyOfficeClassifier.Classify(input, new DocumentLimits(maxProbeBytes: 7), TestContext.Current.CancellationToken).Status);
        Assert.Equal(LegacyOfficeStatus.Recognized,
            LegacyOfficeClassifier.Classify(input, new DocumentLimits(maxDocumentBytes: bytes.Length, maxProbeBytes: 8), TestContext.Current.CancellationToken).Status);
        Assert.Equal(LegacyOfficeStatus.LimitExceeded,
            LegacyOfficeClassifier.Classify(input, new DocumentLimits(maxDocumentBytes: bytes.Length - 1), TestContext.Current.CancellationToken).Status);

        using var oversize = new NonSeekableStream(bytes, 109);
        using var limited = DocumentInput.FromStream(oversize);
        Assert.Equal(LegacyOfficeStatus.LimitExceeded, (await LegacyOfficeClassifier.ClassifyAsync(limited,
            new DocumentLimits(maxDocumentBytes: bytes.Length - 3), TestContext.Current.CancellationToken)).Status);
        Assert.Equal(bytes.Length - 2, oversize.BytesRead);

        using var cancel = new CancellationTokenSource();
        using var source = new NonSeekableStream(bytes, 113, count => { if (count > 800) cancel.Cancel(); });
        using var cancelled = DocumentInput.FromStream(source);
        Assert.Equal(LegacyOfficeStatus.Cancelled,
            (await LegacyOfficeClassifier.ClassifyAsync(cancelled, cancellationToken: cancel.Token)).Status);
        Assert.InRange(source.BytesRead, 801, bytes.Length - 1);
        Assert.Equal(LegacyOfficeStatus.Cancelled,
            LegacyOfficeClassifier.Classify(input, cancellationToken: cancel.Token).Status);
    }

    [Fact]
    public void Cancellation_During_Sector_Traversal_Restores_The_Seekable_Source()
    {
        var fixture = BuildWithLayout(3, 8, new CompoundFileFixture.Entry("Workbook", Workbook()));
        using var cancel = new CancellationTokenSource();
        using var stream = new CancellingFile(fixture.Bytes, fixture.DirectoryStart, cancel);
        using var input = DocumentInput.FromStream(stream, leaveOpen: true);
        Assert.Equal(LegacyOfficeStatus.Cancelled,
            LegacyOfficeClassifier.Classify(input, cancellationToken: cancel.Token).Status);
        Assert.Equal(0, stream.Position);
    }

    private static void AssertRoute(CompoundFileFixture fixture, LegacyOfficeStatus expected, LegacyOfficeFormat family)
    {
        using var input = DocumentInput.FromBytes(fixture.Bytes);
        LegacyOfficeClassification classification = LegacyOfficeClassifier.Classify(input, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, classification.Status);
        Assert.Equal(family, classification.Format);
        if (expected == LegacyOfficeStatus.Recognized)
            return;

        var catalog = new DocumentCodecCatalog([new IdentityCodec(LegacyOfficeFormat.Xls), new IdentityCodec(LegacyOfficeFormat.Doc)]);
        Assert.Null(classification.SelectCodec(catalog, out var diagnostic));
        Assert.NotNull(diagnostic);
    }

    // Exercises the Core catalog contract using only the M1 identity reader.
    // The XLS and DOC importers supply actual document projections in M2/M3.
    private sealed class IdentityCodec(LegacyOfficeFormat family)
        : DocumentCodec(new DocumentFormatDescriptor(family == LegacyOfficeFormat.Xls ? "XLS" : "DOC"))
    {
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override DocumentProbeResult Probe(DocumentProbeRequest request) => LegacyOfficeClassifier.Probe(request, family);

        public override DocumentReadResult Read(DocumentReadRequest request)
        {
            try
            {
                using CompoundFile file = LegacyOfficeClassifier.OpenForRead(request, family);
                return new DocumentReadResult(RichTextDocument.Empty, status: DocumentResultStatus.Success);
            }
            catch (CompoundFileException exception)
            {
                var diagnostic = exception.Classification.Diagnostic!;
                return DocumentReadResult.Rejected(diagnostic.Code, diagnostic.Message);
            }
        }

        public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
        {
            using var input = DocumentInput.FromStream(source, leaveOpen: true);
            return Read(new DocumentReadRequest(input, options));
        }

        public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null) =>
            throw new NotSupportedException();
    }

    private sealed class NonSeekableStream(byte[] bytes, int chunkLimit, Action<int>? onRead = null) : Stream
    {
        public int BytesRead { get; private set; }
        public int AsyncReads { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int count = Math.Min(chunkLimit, Math.Min(buffer.Length, bytes.Length - BytesRead));
            bytes.AsSpan(BytesRead, count).CopyTo(buffer);
            BytesRead += count;
            onRead?.Invoke(BytesRead);
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AsyncReads++;
            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class CancellingFile(byte[] bytes, int directoryStart, CancellationTokenSource cancel)
        : MemoryStream(bytes)
    {
        public override int Read(Span<byte> buffer)
        {
            int count = base.Read(buffer);
            if (Position > directoryStart)
                cancel.Cancel();
            return count;
        }
    }
}
