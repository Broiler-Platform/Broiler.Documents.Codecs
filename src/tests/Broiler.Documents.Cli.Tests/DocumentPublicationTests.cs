using Broiler.Documents.Cli.Documents;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.Model;
using Broiler.Documents.Rtf;

namespace Broiler.Documents.Cli.Tests;

public sealed class DocumentPublicationTests
{
    [Fact]
    public void A_Completed_Save_Replaces_The_Path_While_An_Open_Reader_Keeps_The_Previous_File()
    {
        using var harness = new CliHarness();
        string path = harness.Path("document.rtf");
        var codec = new RtfDocumentCodec();
        DocumentIo.Save(RichTextDocument.FromPlainText("Before"), path, codec, DocumentWriteOptions.Default);
        byte[] previous = File.ReadAllBytes(path);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        DocumentWriteResult saved = DocumentIo.Save(
            RichTextDocument.FromPlainText("After"), path, codec, DocumentWriteOptions.Default);

        using var current = File.OpenRead(path);
        Assert.Equal(DocumentResultStatus.Success, saved.Status);
        Assert.Equal("After", codec.Read(current).Document.PlainText);
        using var old = new MemoryStream();
        reader.CopyTo(old);
        Assert.Equal(previous, old.ToArray());
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        Assert.Empty(Directory.EnumerateFiles(harness.Directory, ".broilerdoc-*.tmp"));
    }

    [Fact]
    public void An_Unpublishable_Destination_Keeps_Its_Contents_And_The_Stage_Is_Removed()
    {
        using var harness = new CliHarness();
        string path = harness.Path("destination.rtf");
        Directory.CreateDirectory(path);
        string sentinel = Path.Combine(path, "existing.txt");
        File.WriteAllText(sentinel, "Keep these bytes.");

        var exception = Assert.Throws<DocumentIoException>(() => DocumentIo.Save(
            RichTextDocument.FromPlainText("New data"), path, new RtfDocumentCodec(), DocumentWriteOptions.Default));

        Assert.Contains("Cannot write", exception.Message, StringComparison.Ordinal);
        Assert.Equal("Keep these bytes.", File.ReadAllText(sentinel));
        Assert.Empty(Directory.EnumerateFiles(harness.Directory, ".broilerdoc-*.tmp"));
    }
}
