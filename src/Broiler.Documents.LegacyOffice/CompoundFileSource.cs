using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Broiler.Documents.LegacyOffice;

// Keeps CFB offsets relative to the start of this document, including when a
// caller gave DocumentInput a seekable stream already positioned inside a file.
internal sealed class CompoundFileSource : IDisposable
{
    private readonly Stream _stream;
    private readonly long _origin;
    private readonly CancellationToken _cancellation;
    private long _remainingReadBytes;
    private bool _disposed;

    private CompoundFileSource(Stream stream, long maxLength, long readBudget, CancellationToken cancellation)
    {
        _stream = stream;
        _origin = stream.Position;
        _cancellation = cancellation;
        _remainingReadBytes = readBudget;
        Length = stream.Length - _origin;
        if (Length < 0)
            throw new IOException("The stream is positioned beyond its end.");
        if (Length > maxLength)
            throw new DocumentLimitExceededException("The compound file exceeds the configured input length.");
    }

    public long Length { get; }

    public static async ValueTask<CompoundFileSource> Open(
        DocumentInput input, long maxLength, long readBudget, CancellationToken cancellation, bool useAsync)
    {
        cancellation.ThrowIfCancellationRequested();
        if (input.KnownLength > maxLength)
            throw new DocumentLimitExceededException("The compound file exceeds the configured input length.");

        Stream stream = input.OpenStream();
        try
        {
            if (!stream.CanSeek)
            {
                // One bounded snapshot supplies both the sector index and the
                // subsequent reads. Request one extra byte only to detect EOF.
                using Stream original = stream;
                var buffer = new MemoryStream();
                stream = buffer;
                byte[] chunk = new byte[8192];
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    long remaining = maxLength - buffer.Length;
                    int requested = remaining >= chunk.Length ? chunk.Length : (int)remaining + 1;
                    int read = useAsync
                        ? await original.ReadAsync(chunk.AsMemory(0, requested), cancellation).ConfigureAwait(false)
                        : original.Read(chunk.AsSpan(0, requested));
                    if (read == 0)
                        break;
                    if (read > remaining || buffer.Length + read > Array.MaxLength)
                        throw new DocumentLimitExceededException("The compound file exceeds the configured input length.");
                    buffer.Write(chunk.AsSpan(0, read));
                }
                buffer.Position = 0;
            }

            return new CompoundFileSource(stream, maxLength, readBudget, cancellation);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public void CheckCancellation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _cancellation.ThrowIfCancellationRequested();
    }

    public void Read(long offset, Span<byte> destination)
    {
        CheckCancellation();
        if (offset < 0 || offset > Length || destination.Length > Length - offset)
            throw CompoundFileException.Malformed();
        if (destination.Length > _remainingReadBytes)
            throw new DocumentLimitExceededException("Compound-file inspection exceeded its byte budget.");

        _remainingReadBytes -= destination.Length;
        _stream.Position = _origin + offset;
        while (!destination.IsEmpty)
        {
            CheckCancellation();
            int count = _stream.Read(destination);
            if (count == 0)
                throw CompoundFileException.Malformed();
            destination = destination[count..];
        }
        CheckCancellation();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            _stream.Position = _origin;
        }
        finally
        {
            _stream.Dispose();
        }
    }
}
