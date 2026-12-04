using System;
using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Composition;

/// <summary>
/// A codec this tool reads with and never writes with, whatever the codec
/// itself can do.
/// </summary>
/// <remarks>
/// <para>
/// PDF is the reason. <c>Broiler.Documents.Pdf</c> reads and writes, and the
/// roadmap (<c>docs/roadmap.md</c>, PDF delivery gates) lets an application open
/// PDF files before it lets one produce them: writing is the later
/// write-preview gate. Composing the codec as it comes would have given this
/// tool PDF destinations in <c>convert</c>, <c>new</c>, <c>edit</c> and
/// <c>roundtrip</c> along with the reading that was wanted.
/// </para>
/// <para>
/// Reporting <see cref="CanWrite"/> as false is the whole mechanism: every
/// command already asks before it writes, so a PDF destination is refused as a
/// usage error, and <c>formats</c> reports the codec as reading only. The write
/// members refuse as well, so nothing that forgot to ask gets a PDF out of it.
/// </para>
/// </remarks>
public sealed class ReadOnlyCodec(DocumentCodec inner) : DelegatingDocumentCodec(inner)
{
    public override bool CanWrite => false;

    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null) =>
        throw CreateWriteNotSupported();

    public override DocumentWriteResult Write(DocumentWriteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        throw CreateWriteNotSupported();
    }

    public override ValueTask<DocumentWriteResult> WriteAsync(DocumentWriteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        throw CreateWriteNotSupported();
    }

    private NotSupportedException CreateWriteNotSupported() =>
        new("This tool does not write " + Name + ".");
}
