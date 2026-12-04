using System;
using System.IO;
using System.Threading.Tasks;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Composition;

/// <summary>
/// Base decorator for CLI codec wrappers, forwarding every sync, request, and
/// async <see cref="DocumentCodec"/> entry point to <see cref="Inner"/> unless
/// overridden.
/// </summary>
public abstract class DelegatingDocumentCodec(DocumentCodec inner)
    : DocumentCodec((inner ?? throw new ArgumentNullException(nameof(inner))).Descriptor)
{
    /// <summary>The wrapped codec.</summary>
    public DocumentCodec Inner { get; } = inner;

    public override bool CanRead => Inner.CanRead;

    public override bool CanWrite => Inner.CanWrite;

    public override DocumentProbeResult Probe(DocumentProbeRequest request) => Inner.Probe(request);

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null) =>
        Inner.Read(source, options);

    public override DocumentReadResult Read(DocumentReadRequest request) =>
        Inner.Read(request);

    public override ValueTask<DocumentReadResult> ReadAsync(DocumentReadRequest request) =>
        Inner.ReadAsync(request);

    public override DocumentWriteResult Write(RichTextDocument document, Stream destination, DocumentWriteOptions? options = null) =>
        Inner.Write(document, destination, options);

    public override DocumentWriteResult Write(DocumentWriteRequest request) =>
        Inner.Write(request);

    public override ValueTask<DocumentWriteResult> WriteAsync(DocumentWriteRequest request) =>
        Inner.WriteAsync(request);
}
