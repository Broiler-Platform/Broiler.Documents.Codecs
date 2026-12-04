using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Packaging;
using Broiler.Documents.Text;

namespace Broiler.Documents.Rtf;

/// <summary>
/// The RTF codec. Phase 1 delivers format identification (<see cref="Probe"/>) and
/// tokenization (<see cref="RtfTokenizer"/>); the semantic reader (RTF → model)
/// arrives in Phase 2 and the writer (model → RTF) in Phase 3, so
/// <see cref="CanRead"/>/<see cref="CanWrite"/> are currently <see langword="false"/>.
/// </summary>
public sealed class RtfDocumentCodec : DocumentCodec
{
    private static readonly byte[] Signature = "{\\rtf"u8.ToArray();
    private const string ApplicationRtf = "application/rtf";

    public RtfDocumentCodec()
        : base(new DocumentFormatDescriptor(
            "RTF",
            [ApplicationRtf, "text/rtf"],
            [".rtf"]))
    {
    }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override DocumentProbeResult Probe(DocumentProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ReadOnlySpan<byte> span = request.Prefix.Span;

        int start = TextPrefixScanner.SkipUtf8BomAndAsciiWhitespace(span);
        if (StartsWith(span, start, Signature))
        {
            int after = start + Signature.Length;
            DocumentProbeConfidence confidence = after < span.Length && span[after] == (byte)'1'
                ? DocumentProbeConfidence.Certain
                : DocumentProbeConfidence.High;
            return DocumentProbeResult.Match(confidence, Descriptor.Name, ApplicationRtf, after);
        }

        // No content signature: fall back to advisory filename/MIME hints only.
        DocumentSourceHints hints = request.Hints;
        if (Descriptor.MatchesExtension(BoundedStreamReader.GetExtension(hints.FileName)) ||
            Descriptor.MatchesMimeType(hints.MimeType))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Low,
                Descriptor.Name,
                ApplicationRtf,
                diagnostic: "Matched by filename/MIME hint; no RTF content signature was present.");
        }

        return DocumentProbeResult.NoMatch();
    }

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        DocumentReadOptions effective = options ?? RtfReadOptions.Default;
        if (!TryValidateOptions(effective, Name, out RtfReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        byte[] bytes = BoundedStreamReader.ReadWithOverflowProbe(source, effective.Limits.MaxDocumentBytes);
        return RtfReader.Read(bytes, effective);
    }

    public override DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        DocumentWriteOptions effective = options ?? DocumentWriteOptions.Default;
        if (!TryValidateOptions(effective, Name, out RtfWriteOptions? _, out DocumentWriteResult? rejection))
            return rejection!;

        return RtfWriter.Write(document, destination, effective);
    }

    /// <summary>Tokenize an RTF byte buffer (see <see cref="RtfTokenizer"/>).</summary>
    public static RtfTokenizeResult Tokenize(ReadOnlyMemory<byte> content, DocumentLimits? limits = null) =>
        RtfTokenizer.Tokenize(content, limits);

    private static bool StartsWith(ReadOnlySpan<byte> span, int offset, ReadOnlySpan<byte> pattern)
    {
        if (offset < 0 || offset + pattern.Length > span.Length)
            return false;
        return span.Slice(offset, pattern.Length).SequenceEqual(pattern);
    }
}
