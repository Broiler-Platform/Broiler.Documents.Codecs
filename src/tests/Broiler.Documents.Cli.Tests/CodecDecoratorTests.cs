using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Broiler.Documents;
using Broiler.Documents.Cli.Commands;
using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Documents;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.Csv;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Tests;

public sealed class CodecDecoratorTests
{
    [Fact]
    public async Task ReadOnlyCodec_Refuses_All_Write_Entry_Points_Consistently()
    {
        var readOnly = new ReadOnlyCodec(new CsvDocumentCodec());
        var doc = RichTextDocument.FromPlainText("hello");
        using var output = new MemoryStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var request = new DocumentWriteRequest(doc, output, cancellationToken: cts.Token, requireAtomic: true, isStaged: false);

        Assert.False(readOnly.CanWrite);
        Assert.Throws<NotSupportedException>(() => readOnly.Write(doc, output));
        Assert.Throws<NotSupportedException>(() => readOnly.Write(request));
        await Assert.ThrowsAsync<NotSupportedException>(async () => await readOnly.WriteAsync(request));
    }

    [Fact]
    public async Task ConfiguredCsvCodec_Forwards_Async_Read_And_Write_With_Configured_Dialect()
    {
        CommandLine line = CommandLine.Parse(DocumentCommands.Convert().Spec,
            ["--csv-read-delimiter", ";", "--csv-write-delimiter", ";", "--csv-header"]);
        DocumentCodecCatalog catalog = DocumentOptions.CreateCatalogFrom(line);
        DocumentCodec? csvCodec = catalog.FindByExtension(".csv");
        Assert.NotNull(csvCodec);

        byte[] inputBytes = Encoding.UTF8.GetBytes("ColA;ColB\r\n1;2\r\n");
        using DocumentInput input = DocumentInput.FromBytes(inputBytes);
        var readRequest = new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken);

        DocumentReadResult readResult = await csvCodec.ReadAsync(readRequest);
        Assert.Equal(DocumentResultStatus.Success, readResult.Status);
        DocumentTable table = Assert.Single(readResult.Document.Tables);
        Assert.All(table.Rows, row => Assert.Equal(2, row.Cells.Count));
        Assert.True(table.Rows[0].IsHeader);

        using var destination = new MemoryStream();
        var writeRequest = new DocumentWriteRequest(
            readResult.Document,
            destination,
            cancellationToken: TestContext.Current.CancellationToken);

        DocumentWriteResult writeResult = await csvCodec.WriteAsync(writeRequest);
        Assert.Equal(DocumentResultStatus.Success, writeResult.Status);
        string written = Encoding.UTF8.GetString(destination.ToArray());
        Assert.Contains("ColA;ColB", written, StringComparison.Ordinal);
    }
}
