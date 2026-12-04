using System;
using System.Threading;

namespace Broiler.Documents.Pdf.Filters;

/// <summary>
/// The predictor post-processing that FlateDecode and LZWDecode may declare
/// through <c>DecodeParms</c> (clause 7.4.4.4): TIFF predictor 2 and the PNG
/// predictors 10–15.
/// </summary>
/// <remarks>
/// Predictors are a property of the <em>stream</em>, not of the compression
/// algorithm, so they live here rather than inside a filter. That is why LZW got
/// predictor support the moment its filter landed, without a line of change here.
/// </remarks>
/// <remarks>
/// The PNG predictors are per-row: an encoder picks a filter for each row and
/// tags it, which is what "optimum selection" names on the encoding side. A
/// decoder has nothing to select — it honours whichever tag each row carries, so
/// all five are implemented and none is a mode this build can be missing.
/// </remarks>
internal static class PdfPredictor
{
    public const int None = 1;
    public const int Tiff = 2;
    public const int PngNone = 10;

    /// <summary>
    /// Reverses the declared prediction. Returns <see langword="false"/> with a
    /// reason when the parameters or the data do not describe a whole number of
    /// rows — predictors are one of the easiest places to smuggle an
    /// out-of-bounds read, so every arithmetic step is checked before use.
    /// </summary>
    public static bool TryReverse(
        byte[] data,
        int predictor,
        int colors,
        int bitsPerComponent,
        int columns,
        out byte[] result,
        out string? error,
        CancellationToken cancellationToken)
    {
        result = data;
        error = null;

        if (predictor <= None)
            return true;

        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetRowBytes(colors, bitsPerComponent, columns, out int rowBytes, out error))
            return false;

        if (predictor == Tiff)
            return TryReverseTiff(data, colors, bitsPerComponent, columns, rowBytes, cancellationToken, out result, out error);

        if (predictor is < PngNone or > 15)
        {
            error = "A stream declared an unknown predictor.";
            return false;
        }

        int bytesPerPixel = ((colors * bitsPerComponent) + 7) / 8;
        return TryReversePng(data, rowBytes, bytesPerPixel, cancellationToken, out result, out error);
    }

    /// <summary>Includes the one-byte PNG tag on each whole row that can fit the final output cap.</summary>
    public static long PngInputByteLimit(long outputLimit, int colors, int bitsPerComponent, int columns)
    {
        if (!TryGetRowBytes(colors, bitsPerComponent, columns, out int rowBytes, out _))
            return outputLimit;

        return outputLimit + Math.Min(outputLimit / rowBytes, long.MaxValue - outputLimit);
    }

    private static bool TryGetRowBytes(int colors, int bitsPerComponent, int columns, out int rowBytes, out string? error)
    {
        rowBytes = 0;
        if (colors is < 1 or > 32)
        {
            error = "A stream predictor declared an out-of-range /Colors value.";
            return false;
        }

        if (bitsPerComponent is not (1 or 2 or 4 or 8 or 16))
        {
            error = "A stream predictor declared an unsupported /BitsPerComponent value.";
            return false;
        }

        if (columns < 1)
        {
            error = "A stream predictor declared an out-of-range /Columns value.";
            return false;
        }

        long rowBits = (long)colors * bitsPerComponent * columns;
        long byteCount = (rowBits + 7) / 8;
        if (byteCount is <= 0 or > int.MaxValue)
        {
            error = "A stream predictor described a row larger than the addressable limit.";
            return false;
        }

        rowBytes = (int)byteCount;
        error = null;
        return true;
    }

    /// <summary>
    /// Undoes TIFF predictor 2, which differences each component against the same
    /// component of the pixel to its left.
    /// </summary>
    /// <remarks>
    /// Every component size the format allows is handled. One, two, and four bits
    /// divide eight exactly, so a component of those sizes never straddles a byte
    /// and the same bit accessor serves them and eight-bit components alike;
    /// sixteen-bit components are the one case that spans two bytes and has its
    /// own loop. The arithmetic is modulo the component size in all of them,
    /// which is what makes the difference reversible.
    /// </remarks>
    private static bool TryReverseTiff(
        byte[] data,
        int colors,
        int bitsPerComponent,
        int columns,
        int rowBytes,
        CancellationToken cancellationToken,
        out byte[] result,
        out string? error)
    {
        result = data;
        error = null;

        if (data.Length == 0)
        {
            result = [];
            return true;
        }

        if (data.Length % rowBytes != 0)
        {
            error = "A TIFF-predicted stream ended with an incomplete row.";
            return false;
        }

        int rows = data.Length / rowBytes;
        var output = (byte[])data.Clone();
        int componentsPerRow = columns * colors;

        for (int row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int rowStart = row * rowBytes;

            if (bitsPerComponent == 16)
            {
                int step = colors * 2;
                for (int i = step; i + 1 < rowBytes; i += 2)
                {
                    CheckCancellationAt(cancellationToken, i);
                    int previous = (output[rowStart + i - step] << 8) | output[rowStart + i - step + 1];
                    int current = (output[rowStart + i] << 8) | output[rowStart + i + 1];
                    int sum = (current + previous) & 0xFFFF;
                    output[rowStart + i] = (byte)(sum >> 8);
                    output[rowStart + i + 1] = (byte)sum;
                }

                continue;
            }

            int mask = (1 << bitsPerComponent) - 1;
            for (int component = colors; component < componentsPerRow; component++)
            {
                CheckCancellationAt(cancellationToken, component);
                int previous = ReadComponent(output, rowStart, component - colors, bitsPerComponent, rowBytes);
                int current = ReadComponent(output, rowStart, component, bitsPerComponent, rowBytes);
                WriteComponent(output, rowStart, component, bitsPerComponent, (current + previous) & mask, rowBytes);
            }
        }

        result = output;
        return true;
    }

    /// <summary>
    /// One packed component. Only called for sizes that divide a byte, so the
    /// value never spans two of them.
    /// </summary>
    private static int ReadComponent(byte[] data, int rowStart, int component, int bits, int rowBytes)
    {
        int byteIndex = (component * bits) >> 3;
        if (byteIndex >= rowBytes || rowStart + byteIndex >= data.Length)
            return 0;

        return Text.PdfImageSamples.ReadPackedSample(data.AsSpan(rowStart), component, bits);
    }

    private static void WriteComponent(byte[] data, int rowStart, int component, int bits, int value, int rowBytes)
    {
        int bitOffset = component * bits;
        int index = rowStart + (bitOffset >> 3);
        if (index >= data.Length || (bitOffset >> 3) >= rowBytes)
            return;

        int shift = 8 - bits - (bitOffset & 7);
        int mask = ((1 << bits) - 1) << shift;
        data[index] = (byte)((data[index] & ~mask) | ((value << shift) & mask));
    }

    private static bool TryReversePng(
        byte[] data,
        int rowBytes,
        int bytesPerPixel,
        CancellationToken cancellationToken,
        out byte[] result,
        out string? error)
    {
        result = data;
        error = null;

        // PNG prediction prefixes every row with a one-byte filter tag.
        int stride = rowBytes + 1;
        if (data.Length == 0)
        {
            // Nothing decodable; an empty result is correct and keeps callers simple.
            result = [];
            return true;
        }

        if (data.Length % stride != 0)
        {
            error = "A PNG-predicted stream ended with an incomplete row.";
            return false;
        }

        int rows = data.Length / stride;

        var output = new byte[(long)rows * rowBytes <= int.MaxValue ? rows * rowBytes : 0];
        if (output.Length == 0 && rows > 0)
        {
            error = "A PNG predictor described more output than the addressable limit.";
            return false;
        }

        Span<byte> previous = new byte[rowBytes];

        for (int row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int inputStart = row * stride;
            byte tag = data[inputStart];
            int outputStart = row * rowBytes;
            Span<byte> current = output.AsSpan(outputStart, rowBytes);
            data.AsSpan(inputStart + 1, rowBytes).CopyTo(current);

            switch (tag)
            {
                case 0: // None
                    break;
                case 1: // Sub
                    for (int i = bytesPerPixel; i < rowBytes; i++)
                    {
                        CheckCancellationAt(cancellationToken, i);
                        current[i] += current[i - bytesPerPixel];
                    }
                    break;
                case 2: // Up
                    for (int i = 0; i < rowBytes; i++)
                    {
                        CheckCancellationAt(cancellationToken, i);
                        current[i] += previous[i];
                    }
                    break;
                case 3: // Average
                    for (int i = 0; i < rowBytes; i++)
                    {
                        CheckCancellationAt(cancellationToken, i);
                        int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
                        current[i] += (byte)((left + previous[i]) / 2);
                    }

                    break;
                case 4: // Paeth
                    for (int i = 0; i < rowBytes; i++)
                    {
                        CheckCancellationAt(cancellationToken, i);
                        int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
                        int up = previous[i];
                        int upperLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                        current[i] += (byte)Paeth(left, up, upperLeft);
                    }

                    break;
                default:
                    error = "A PNG predictor row declared an unknown filter tag.";
                    return false;
            }

            current.CopyTo(previous);
        }

        result = output;
        return true;
    }

    private static void CheckCancellationAt(CancellationToken cancellationToken, int offset)
    {
        if ((offset & 0xFFF) == 0)
            cancellationToken.ThrowIfCancellationRequested();
    }

    private static int Paeth(int left, int up, int upperLeft)
    {
        int estimate = left + up - upperLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceUp = Math.Abs(estimate - up);
        int distanceUpperLeft = Math.Abs(estimate - upperLeft);

        if (distanceLeft <= distanceUp && distanceLeft <= distanceUpperLeft)
            return left;
        return distanceUp <= distanceUpperLeft ? up : upperLeft;
    }
}
