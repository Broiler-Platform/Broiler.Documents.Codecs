using System.Buffers.Binary;
using Broiler.Documents.Doc;
using Broiler.Documents.Model;
using Broiler.Documents.Xls;

namespace Broiler.Documents.LegacyOffice.Tests;

public sealed class LegacyWriteTests
{
    [Fact]
    public async Task Compound_Writer_Produces_Regular_Mini_Empty_And_Extended_Difat_Streams()
    {
        byte[] regular = new byte[8 * 1024 * 1024];
        regular[511] = 23;
        regular[^1] = 57;
        byte[] bytes = CompoundFileWriter.Build(TestContext.Current.CancellationToken,
            ("Workbook", regular), ("Empty", []), ("1Table", [1, 2, 3]), ("MiniTwo", [4]), ("MiniThree", [42]));
        using var input = DocumentInput.FromBytes(bytes);
        using CompoundFile file = CompoundFile.Read(await CompoundFileSource.Open(input, bytes.Length, bytes.Length * 3L,
            TestContext.Current.CancellationToken, useAsync: true));
        Assert.Equal(0, file.FindRootStream("empty")!.Length);
        Span<byte> buffer = stackalloc byte[3];
        Assert.Equal(3, file.FindRootStream("1Table")!.Read(0, buffer));
        Assert.Equal(new byte[] { 1, 2, 3 }, buffer.ToArray());
        Assert.Equal(1, file.FindRootStream("MiniThree")!.Read(0, buffer[..1]));
        Assert.Equal(42, buffer[0]);
        Assert.Equal(1, file.FindRootStream("Workbook")!.Read(regular.Length - 1, buffer[..1]));
        Assert.Equal(57, buffer[0]);
        Assert.True(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(72, 4)) > 0);
    }

    [Fact]
    public async Task Doc_Styles_Record_Their_Size_For_Word_Validation()
    {
        var document = RichTextDocument.FromPlainText("Style validation");
        using var destination = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, new DocDocumentCodec().Write(document, destination).Status);
        byte[] bytes = destination.ToArray();
        using var input = DocumentInput.FromBytes(bytes);
        using CompoundFile file = CompoundFile.Read(await CompoundFileSource.Open(input, bytes.Length, bytes.Length * 3L,
            TestContext.Current.CancellationToken, useAsync: true));

        Span<byte> position = stackalloc byte[8];
        Assert.Equal(position.Length, file.FindRootStream("WordDocument")!.Read(162, position));
        int offset = BinaryPrimitives.ReadInt32LittleEndian(position);
        var styles = new byte[BinaryPrimitives.ReadInt32LittleEndian(position[4..])];
        Assert.Equal(styles.Length, file.FindRootStream("1Table")!.Read(offset, styles));

        int entry = 2 + BinaryPrimitives.ReadUInt16LittleEndian(styles);
        int styleCount = BinaryPrimitives.ReadUInt16LittleEndian(styles.AsSpan(2));
        for (int i = 0; i < styleCount; i++)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(styles.AsSpan(entry));
            if (length != 0)
                Assert.Equal(length, BinaryPrimitives.ReadUInt16LittleEndian(styles.AsSpan(entry + 8)));
            entry += 2 + length;
        }
        Assert.Equal(styles.Length, entry);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deterministic_Sync_Async_And_Destination_States(bool doc)
    {
        DocumentCodec codec = doc ? new DocDocumentCodec() : new XlsDocumentCodec();
        var document = RichTextDocument.FromPlainText("text Ω");
        CancellationToken token = TestContext.Current.CancellationToken;
        using var direct = new MemoryStream();
        using var staged = new MemoryStream();
        var refused = codec.Write(new DocumentWriteRequest(document, direct, requireAtomic: true, cancellationToken: token));
        Assert.Equal(DocumentDestinationState.NotStarted, refused.DestinationState);
        Assert.Equal(DocumentDiagnosticCodes.CommitAtomicRequired, Assert.Single(refused.Diagnostics).Code);
        Assert.Equal(0, direct.Length);
        Assert.Equal(DocumentDestinationState.Committed, codec.Write(new DocumentWriteRequest(document, direct, cancellationToken: token)).DestinationState);

        var asyncResult = await codec.WriteAsync(new DocumentWriteRequest(document, staged,
            requireAtomic: true, isStaged: true, cancellationToken: token));
        Assert.Equal(DocumentDestinationState.Committed, asyncResult.DestinationState);
        Assert.Equal(direct.ToArray(), staged.ToArray());
        Assert.Equal(staged.Length, asyncResult.BytesWritten);
        staged.Position = 0;
        Assert.Equal("text Ω", codec.Read(staged).Document.PlainText);

        using var failing = new FailingDestination();
        var interrupted = codec.Write(new DocumentWriteRequest(document, failing, cancellationToken: token));
        Assert.Equal(DocumentResultStatus.Rejected, interrupted.Status);
        Assert.Equal(DocumentDestinationState.PartialDestination, interrupted.DestinationState);
        Assert.Equal(1, failing.Length);

        using var cancelled = new MemoryStream();
        var result = await codec.WriteAsync(new DocumentWriteRequest(document, cancelled, cancellationToken: new CancellationToken(true)));
        Assert.Equal(DocumentDestinationState.NotStarted, result.DestinationState);
        Assert.Equal(0, cancelled.Length);
    }

    private sealed class FailingDestination : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer[..1]);
            throw new IOException();
        }
    }
}
