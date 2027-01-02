using System.IO.Compression;
using System.Text;

namespace Broiler.Documents.TestSupport;

public enum OdfLabel
{
    First,
    Last,
    None,
}

/// <summary>Writes an OpenDocument package again the way general ZIP tools do, which do not know what its <c>mimetype</c> entry is for.</summary>
internal static class OdfRepacker
{
    /// <param name="package">The package to write again.</param>
    /// <param name="level">How every entry is compressed; anything but <see cref="CompressionLevel.NoCompression"/> deflates.</param>
    /// <param name="label">Where the <c>mimetype</c> entry goes.</param>
    /// <param name="streamed">Writes as to a pipe, so that the sizes are in data descriptors after the entries and not in their headers.</param>
    /// <param name="mediaType">Replaces the content of the <c>mimetype</c> entry.</param>
    /// <param name="manifest">Replaces the content of the manifest.</param>
    internal static byte[] Repack(
        byte[] package,
        CompressionLevel level = CompressionLevel.Optimal,
        OdfLabel label = OdfLabel.First,
        bool streamed = false,
        string? mediaType = null,
        string? manifest = null)
    {
        using var source = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        IEnumerable<ZipArchiveEntry> parts = source.Entries.Where(entry => entry.FullName != "mimetype");
        ZipArchiveEntry mimetype = source.GetEntry("mimetype")!;
        parts = label switch
        {
            OdfLabel.First => parts.Prepend(mimetype),
            OdfLabel.Last => parts.Append(mimetype),
            _ => parts,
        };

        using var buffer = new MemoryStream();
        using (var target = new ZipArchive(streamed ? new Pipe(buffer) : buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry part in parts)
            {
                string? replacement = part.FullName switch
                {
                    "mimetype" => mediaType,
                    "META-INF/manifest.xml" => manifest,
                    _ => null,
                };
                using Stream to = target.CreateEntry(part.FullName, level).Open();
                using Stream from = replacement is null ? part.Open() : new MemoryStream(Encoding.UTF8.GetBytes(replacement));
                from.CopyTo(to);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>A stream that can only be written forwards.</summary>
    private sealed class Pipe(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }
}
