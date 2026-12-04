using System;
using System.Buffers.Binary;
using Broiler.Documents.Pdf.Filters;
using Broiler.Media.Image.Managed.Jpx;

namespace Broiler.Documents.Pdf.Images;

/// <summary>
/// Decodes single-tile JPEG 2000 Part 1 (<c>JPXDecode</c>) streams into 8-bit
/// RGBA samples through <see cref="JpxImageDecoder"/>, and reports the validated
/// codestream tuple when a stream falls outside the supported Part 1 subset.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Codestream authority.</strong> A <c>JPXDecode</c> image may omit
/// <c>/ColorSpace</c> and <c>/BitsPerComponent</c> from its PDF dictionary
/// because the codestream carries them. This adapter validates the JP2 container
/// (when present) and the <c>SIZ</c>/<c>COD</c> headers first so malformed input,
/// stage byte-ceiling refusals, Part 2 extensions, and unimplemented Part 1
/// options are each reported under their own diagnostic code.
/// </para>
/// <para>
/// <strong>Part 1 only.</strong> The <c>Rsiz</c> capability field separates a Part
/// 1 core codestream from a Part 2 extended one. IP-007 clears the former; the
/// latter is a different standard with its own patent position, and is refused by
/// name rather than folded in.
/// </para>
/// </remarks>
public sealed class JpxStreamFilter : IPdfStreamFilter
{
    public string Name => PdfFilterNames.Jpx;

    public string? Abbreviation => null;

    /// <summary>False: the decoded output is 8-bit RGBA image samples, not a PDF syntax byte stream.</summary>
    public bool ProducesByteStream => false;

    public PdfFilterResult Decode(ReadOnlySpan<byte> input, PdfFilterParameters parameters, PdfFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);

        context.CancellationToken.ThrowIfCancellationRequested();

        bool boxed = input.StartsWith(JpxCodestreamReader.Jp2Signature);
        ReadOnlySpan<byte> codestream = input;
        JpxCodestreamHeader header;
        try
        {
            if (boxed && !TryReadCodestreamBox(input[JpxCodestreamReader.Jp2Signature.Length..], out codestream))
                return PdfFilterResult.Malformed("The JP2 container has no valid contiguous codestream box.");

            if (!JpxCodestreamReader.TryRead(codestream, out header, out string? error))
                return PdfFilterResult.Malformed(error!);
        }
        catch (Exception ex) when (PdfImageFilterGuard.IsCatchable(ex))
        {
            return PdfImageFilterGuard.Malformed("JPXDecode", ex);
        }

        string container = boxed ? "a JP2 container holding " : string.Empty;

        if (!header.IsPartOneCore)
        {
            return PdfFilterResult.Unsupported(
                PdfDiagnosticCodes.FilterJpxUnsupported,
                $"The page draws {container}a JPEG 2000 codestream declaring Rsiz {header.Capability}, which names " +
                "Part 2 extensions. IP-007 clears the Part 1 core coding system only, so this is outside the row " +
                $"rather than merely undecoded. The codestream is {header.Describe()}.");
        }

        // The decoder must start at this header, even when the outer input was boxed.
        if (!codestream.StartsWith((ReadOnlySpan<byte>)[0xFF, 0x4F, 0xFF, 0x51]))
            return PdfFilterResult.Malformed("The JPEG 2000 codestream does not begin with SOC followed by SIZ.");

        long ceiling = context.CeilingFor(input.Length);
        // The managed decoder only supports single-tile images and emits RGBA.
        // Preserve its unsupported-tile diagnostic before checking output size.
        if (header.TileWidth >= header.Width && header.TileHeight >= header.Height &&
            (long)header.Width * header.Height > Math.Min(ceiling, Array.MaxLength) / 4)
        {
            return PdfFilterResult.LimitExceeded("A JPX image would exceed this stage's decoded-byte ceiling.");
        }

        context.CancellationToken.ThrowIfCancellationRequested();
        JpxDecodeResult decoded;
        try
        {
            decoded = JpxImageDecoder.Decode(codestream, ceiling);
        }
        catch (Exception ex) when (PdfImageFilterGuard.IsCatchable(ex))
        {
            return PdfImageFilterGuard.Malformed("JPXDecode", ex);
        }

        context.CancellationToken.ThrowIfCancellationRequested();

        if (decoded.Refusal is string refusal)
        {
            if (IsLimitRefusal(refusal))
                return PdfFilterResult.LimitExceeded($"A JPX image would exceed this stage's decoded-byte ceiling ({refusal}).");

            if (IsMalformedRefusal(refusal))
                return PdfFilterResult.Malformed($"The JPX codestream is malformed: {refusal}.");

            // Refused by name rather than approximated, and the codestream's own
            // description goes with it so a caller knows what they have.
            return PdfFilterResult.Unsupported(
                PdfDiagnosticCodes.FilterJpxUnsupported,
                $"The page draws {container}a JPEG 2000 Part 1 codestream this build does not decode: {refusal}. " +
                $"The codestream is {header.Describe()}.");
        }

        if (decoded.Width != header.Width || decoded.Height != header.Height)
            return PdfFilterResult.Malformed("The decoded JPX image did not match its validated dimensions.");

        return PdfFilterResult.Success(decoded.Samples!);
    }

    private static bool IsLimitRefusal(string refusal) =>
        refusal.Contains("ceiling", StringComparison.OrdinalIgnoreCase);

    private static bool IsMalformedRefusal(string refusal) =>
        refusal is "no codestream begins with SOC followed by SIZ"
            or "a marker segment runs past the end of the codestream"
            or "a marker segment declares a length the codestream does not hold"
            or "a truncated SIZ segment"
            or "a SIZ segment shorter than its component list"
            or "a truncated COD segment"
            or "more decomposition levels than the format allows"
            or "the codestream states no usable image size"
            or "a packet header this build could not follow";

    internal static bool TryReadCodestreamBox(ReadOnlySpan<byte> boxes, out ReadOnlySpan<byte> codestream)
    {
        codestream = default;
        // The signature box has already been consumed.
        for (int box = 0; box < 63 && boxes.Length >= 8; box++)
        {
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(boxes);
            int headerBytes = 8;
            if (size == 1)
            {
                headerBytes = 16;
                if (boxes.Length < headerBytes)
                    return false;
                size = BinaryPrimitives.ReadUInt64BigEndian(boxes[8..]);
            }
            else if (size == 0)
            {
                size = (ulong)boxes.Length;
            }

            if (size < (ulong)headerBytes || size > (ulong)boxes.Length)
                return false;

            if (boxes.Slice(4, 4).SequenceEqual("jp2c"u8))
            {
                codestream = boxes[headerBytes..(int)size];
                return true;
            }

            boxes = boxes[(int)size..];
        }

        return false;
    }
}
