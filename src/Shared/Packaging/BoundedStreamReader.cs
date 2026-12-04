using System;
using System.Buffers;
using System.IO;
using System.Threading;

namespace Broiler.Documents.Packaging;

internal readonly record struct BoundedReadBuffer(byte[] Bytes, bool Truncated);

/// <summary>
/// Bounded stream materialization shared across document codecs so non-seekable
/// streams cannot allocate unbounded memory when limits are configured.
/// </summary>
internal static class BoundedStreamReader
{
    public static BoundedReadBuffer Read(Stream source, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        using var buffer = new MemoryStream();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(8192);
        long total = 0;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int read = source.Read(chunk, 0, chunk.Length);
                if (read == 0)
                    return new BoundedReadBuffer(buffer.ToArray(), Truncated: false);

                if (total + read > maxBytes)
                {
                    int allowed = (int)Math.Max(0, maxBytes - total);
                    if (allowed > 0)
                        buffer.Write(chunk, 0, allowed);
                    return new BoundedReadBuffer(buffer.ToArray(), Truncated: true);
                }

                buffer.Write(chunk, 0, read);
                total += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>
    /// Reads up to one chunk past <paramref name="maxBytes"/> for tokenizers (such as RTF)
    /// that inspect the overflow directly to report truncation diagnostics (ADR 0004).
    /// </summary>
    public static byte[] ReadWithOverflowProbe(Stream source, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        using var buffer = new MemoryStream();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(8192);
        long total = 0;

        try
        {
            int read;
            while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                buffer.Write(chunk, 0, read);
                total += read;
                if (total > maxBytes)
                    break;
            }

            return buffer.ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    public static string? GetExtension(string? fileName) =>
        string.IsNullOrWhiteSpace(fileName) ? null : Path.GetExtension(fileName);
}
