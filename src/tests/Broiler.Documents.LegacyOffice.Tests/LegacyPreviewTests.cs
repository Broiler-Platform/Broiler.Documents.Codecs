using System.Diagnostics;
using Broiler.Documents.Doc;
using Broiler.Documents.Doc.Tests;
using Broiler.Documents.Model;
using Broiler.Documents.Xls;
using Broiler.Documents.Xls.Tests;

namespace Broiler.Documents.LegacyOffice.Tests;

public sealed class LegacyPreviewTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sync_And_Async_Readers_Agree_On_Valid_And_Damaged_Payloads(bool spreadsheet)
    {
        DocumentCodec codec = spreadsheet ? new XlsDocumentCodec() : new DocDocumentCodec();
        byte[] valid = spreadsheet ? Workbook(2) : Word(2);
        byte[] malformed = spreadsheet
            ? BiffFixture.File([], [new("One", []), new("Two", [])], overlappingOffset: true)
            : Word(2, wrongPiece: true);

        foreach (byte[] bytes in new[] { valid, malformed, valid[..^1], valid[..512] })
        {
            using var sync = DocumentInput.FromBytes(bytes);
            using var asyncInput = DocumentInput.FromStream(new ForwardOnly(bytes), leaveOpen: false);
            DocumentReadResult synchronous = codec.Read(new DocumentReadRequest(sync));
            DocumentReadResult asynchronous = await codec.ReadAsync(new DocumentReadRequest(asyncInput,
                cancellationToken: TestContext.Current.CancellationToken));
            var expected = ReferenceEquals(bytes, valid) ? DocumentResultStatus.Success : DocumentResultStatus.Rejected;
            Assert.Equal(expected, synchronous.Status);
            Assert.Equal(expected, asynchronous.Status);
            Assert.Equal(synchronous.Document.PlainText, asynchronous.Document.PlainText);
            Assert.Equal(synchronous.Diagnostics.Select(d => d.Code), asynchronous.Diagnostics.Select(d => d.Code));
        }
    }

    [Fact]
    public void Host_Selection_Replays_Compound_Input_And_Leaves_Other_Input_Available()
    {
        var catalog = new DocumentCodecCatalog([new XlsDocumentCodec(), new DocDocumentCodec()]);
        using var compound = DocumentInput.FromStream(new ForwardOnly(Word(2)), leaveOpen: false);
        var selection = LegacyOfficeClassifier.ReadIfCompoundFile(catalog, new DocumentReadRequest(compound));
        Assert.NotNull(selection);
        Assert.Equal("DOC", selection.Codec?.Name);
        Assert.Equal(DocumentResultStatus.Success, selection.Result.Status);

        using var ordinary = DocumentInput.FromStream(new ForwardOnly("regular input"u8.ToArray()), leaveOpen: false);
        Assert.Null(LegacyOfficeClassifier.ReadIfCompoundFile(catalog, new DocumentReadRequest(ordinary)));
        Assert.Equal("regular input"u8.ToArray(), ordinary.Materialize(32).ToArray());

        using var captured = DocumentInput.FromStream(new ForwardOnly(Workbook(2)), leaveOpen: false);
        var missingReader = LegacyOfficeClassifier.ReadIfCompoundFile(
            new DocumentCodecCatalog([new DocDocumentCodec()]), new DocumentReadRequest(captured));
        Assert.Equal(DocumentDiagnosticCodes.CapabilityNotComposed, Assert.Single(missingReader!.Result.Diagnostics).Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Host_Selection_Enforces_The_Forward_Only_Compound_Input_Limit(bool exactLimit)
    {
        var catalog = new DocumentCodecCatalog([new XlsDocumentCodec()]);
        byte[] bytes = Workbook(2);
        var options = new DocumentReadOptions(new DocumentLimits(maxDocumentBytes: exactLimit ? bytes.Length : bytes.Length - 1));
        using var input = DocumentInput.FromStream(new ForwardOnly(bytes), leaveOpen: false);

        var selected = LegacyOfficeClassifier.ReadIfCompoundFile(catalog, new DocumentReadRequest(input, options));

        Assert.NotNull(selected);
        if (exactLimit)
        {
            Assert.Equal(DocumentResultStatus.Success, selected.Result.Status);
            Assert.Equal(2, Assert.Single(selected.Result.Document.Tables).Rows.Count);
        }
        else
        {
            Assert.Null(selected.Codec);
            Assert.Equal(DocumentResultStatus.Rejected, selected.Result.Status);
            Assert.Equal(DocumentDiagnosticCodes.InputTooLarge, Assert.Single(selected.Result.Diagnostics).Code);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Measures_Ordinary_And_Large_Valid_Inputs(bool spreadsheet)
    {
        DocumentCodec codec = spreadsheet ? new XlsDocumentCodec() : new DocDocumentCodec();
        foreach ((string size, int count, long readBudget, long writeBudget) in new[]
        {
            ("ordinary", 10, 256L * 1024, 512L * 1024),
            ("large", spreadsheet ? 6000 : 25000, (spreadsheet ? 64L : 96L) * 1024 * 1024, (spreadsheet ? 96L : 128L) * 1024 * 1024),
        })
        {
            byte[] bytes = spreadsheet ? Workbook(count) : Word(count);
            var document = Read().Document;
            Measure("read", readBudget, () =>
            {
                var result = Read();
                Assert.Equal(count, spreadsheet ? Assert.Single(result.Document.Tables).Rows.Count : result.Document.ParagraphCount);
                return bytes.Length;
            });
            Measure("write", writeBudget, () =>
            {
                using var destination = new MemoryStream();
                var result = codec.Write(document, destination);
                Assert.Equal(DocumentDestinationState.Committed, result.DestinationState);
                Assert.True(result.Status == DocumentResultStatus.Success,
                    string.Join(", ", result.Diagnostics.Select(item => item.Code)));
                return result.BytesWritten;
            });

            DocumentReadResult Read()
            {
                using var source = DocumentInput.FromBytes(bytes);
                var result = codec.Read(new DocumentReadRequest(source));
                Assert.Equal(DocumentResultStatus.Success, result.Status);
                return result;
            }

            void Measure(string operation, long budget, Func<long> run)
            {
                long payload = run();
                Span<double> durations = stackalloc double[5];
                Span<long> allocations = stackalloc long[5];
                for (int i = 0; i < durations.Length; i++)
                {
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    Assert.Equal(payload, run());
                    allocations[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
                    durations[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                durations.Sort();
                allocations.Sort();
                output.WriteLine($"{codec.Name} {size} {operation}: {payload} payload bytes, median {durations[2]:F2} ms, {allocations[2]} allocated bytes");
                Assert.InRange(allocations[2], 0, budget);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Truncated_Export_Sectors_Reject_And_A_Subsequent_Read_Recovers(bool spreadsheet)
    {
        DocumentCodec codec = spreadsheet ? new XlsDocumentCodec() : new DocDocumentCodec();
        using var destination = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, codec.Write(
            RichTextDocument.FromPlainText(new string('Ω', 12_000)), destination).Status);
        byte[] bytes = destination.ToArray();
        for (int length = 512; length < bytes.Length; length += 512)
        {
            using var truncated = DocumentInput.FromBytes(bytes.AsMemory(0, length));
            DocumentReadResult result = await codec.ReadAsync(new DocumentReadRequest(truncated,
                cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal(DocumentResultStatus.Rejected, result.Status);
            Assert.Equal("legacy-office.container.malformed", Assert.Single(result.Diagnostics).Code);
        }

        destination.Position = 0;
        var recovered = codec.Read(destination);
        Assert.Equal(DocumentResultStatus.Success, recovered.Status);
        Assert.Equal(12_000, recovered.Document.PlainText.Length);
    }

    private static byte[] Word(int count, bool wrongPiece = false)
    {
        string text = string.Concat(Enumerable.Repeat("A legacy paragraph with a Unicode Ω.\r", count));
        var fixture = new DocFixture(capacity: Math.Max(8192, 3000 + 2 * text.Length));
        fixture.Segment(3000, text);
        return fixture.Build(wrongPointer: wrongPiece);
    }

    private static byte[] Workbook(int count)
    {
        var cells = new BiffFixture.Record[count * 2];
        for (int row = 0; row < count; row++)
        {
            cells[2 * row] = BiffFixture.Label(row, 0, "Legacy row");
            cells[2 * row + 1] = BiffFixture.Number(row, 1, row + 1);
        }
        return BiffFixture.File([], [new("Data", cells)]);
    }

    private sealed class ForwardOnly(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
