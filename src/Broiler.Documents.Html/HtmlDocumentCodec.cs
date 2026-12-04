using System;
using System.IO;
using Broiler.Documents.Model;
using Broiler.Documents.Packaging;
using Broiler.Documents.Text;

namespace Broiler.Documents.Html;

/// <summary>
/// HTML codec over the Broiler rich-text model. The first subset is deliberately
/// document-fragment shaped: paragraphs, line breaks, common inline formatting,
/// links, and the model's paragraph styling fields.
/// </summary>
public sealed class HtmlDocumentCodec : DocumentCodec
{
    private const string TextHtml = "text/html";

    private static readonly string[] StrongMarkers =
    [
        "<!doctype html",
        "<html",
        "<head",
        "<body",
    ];

    private static readonly string[] FragmentMarkers =
    [
        "<p",
        "<div",
        "<span",
        "<a",
        "<strong",
        "<b",
        "<em",
        "<i",
        "<ul",
        "<ol",
        "<li",
        "<h1",
        "<h2",
        "<h3",
        "<br",
        "<section",
        "<article",
    ];

    public HtmlDocumentCodec() : base(new DocumentFormatDescriptor("HTML", [TextHtml, "application/xhtml+xml"], [".html", ".htm"])) { }

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override DocumentProbeResult Probe(DocumentProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ReadOnlySpan<byte> span = request.Prefix.Span;
        int start = TextPrefixScanner.SkipUtf8BomAndAsciiWhitespace(span);
        string prefix = DecodeAsciiPrefix(span[start..]);

        if (StartsWithAny(prefix, StrongMarkers))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.High,
                Descriptor.Name,
                TextHtml,
                start);
        }

        if (StartsWithAny(prefix, FragmentMarkers))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Medium,
                Descriptor.Name,
                TextHtml,
                start,
                "Matched a common HTML fragment element.");
        }

        DocumentSourceHints hints = request.Hints;
        if (Descriptor.MatchesExtension(BoundedStreamReader.GetExtension(hints.FileName)) ||
            Descriptor.MatchesMimeType(hints.MimeType))
        {
            return DocumentProbeResult.Match(
                DocumentProbeConfidence.Low,
                Descriptor.Name,
                TextHtml,
                diagnostic: "Matched by filename/MIME hint; no HTML content signature was present.");
        }

        return DocumentProbeResult.NoMatch();
    }

    public override DocumentReadResult Read(Stream source, DocumentReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        DocumentReadOptions effective = options ?? DocumentReadOptions.Default;
        if (!TryValidateOptions(effective, Name, out HtmlReadOptions? _, out DocumentReadResult? rejection))
            return rejection!;

        BoundedReadBuffer input = BoundedStreamReader.Read(source, effective.Limits.MaxDocumentBytes);
        return HtmlReader.Read(input.Bytes, effective, input.Truncated);
    }

    public override DocumentWriteResult Write(
        RichTextDocument document,
        Stream destination,
        DocumentWriteOptions? options = null)
    {
        DocumentWriteOptions effective = options ?? DocumentWriteOptions.Default;
        if (effective.GetType() != typeof(DocumentWriteOptions))
            return DocumentWriteResult.InvalidOptions(Name, typeof(DocumentWriteOptions), effective.GetType());

        return HtmlWriter.Write(document, destination, effective);
    }

    /// <summary>Serialize to a byte array (convenience over the stream overload).</summary>
    public static byte[] WriteToArray(RichTextDocument document, DocumentWriteOptions? options = null) =>
        HtmlWriter.WriteToArray(document, options);

    private static string DecodeAsciiPrefix(ReadOnlySpan<byte> bytes)
    {
        int length = Math.Min(bytes.Length, 512);
        char[] chars = new char[length];
        for (int i = 0; i < length; i++)
        {
            byte value = bytes[i];
            chars[i] = char.ToLowerInvariant(value <= 0x7F ? (char)value : '?');
        }

        return new string(chars);
    }

    private static bool StartsWithAny(string value, string[] markers)
    {
        foreach (string marker in markers)
        {
            if (value.StartsWith(marker, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
