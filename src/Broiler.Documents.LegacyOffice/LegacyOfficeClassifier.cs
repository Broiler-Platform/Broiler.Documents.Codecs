using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Broiler.Documents.LegacyOffice;

/// <summary>Identifies legacy Office families from compound-file content.</summary>
/// <remarks>
/// For automatic reading, pass a seekable input or materialize a non-seekable
/// compound file once and pass the resulting replayable snapshot to the
/// classifier and codec. Classification alone can inspect a non-seekable
/// input after its signature matches, consuming that input in the process.
/// </remarks>
public static class LegacyOfficeClassifier
{
    private const long MaxInspectionBytes = 16 * 1024 * 1024;

    /// <summary>Identifies the input within the caller's limits, without consulting filename or media-type hints.</summary>
    /// <param name="input">The input to inspect. Ownership remains with the caller.</param>
    /// <param name="limits">The prefix and document byte limits. Null uses the shared defaults.</param>
    /// <param name="cancellationToken">Cancellation for the inspection.</param>
    public static LegacyOfficeClassification Classify(
        DocumentInput input, DocumentLimits? limits = null, CancellationToken cancellationToken = default) =>
        ClassifyCore(input, limits ?? DocumentLimits.Default, cancellationToken, useAsync: false).GetAwaiter().GetResult();

    /// <summary>Identifies the input and permits asynchronous buffering of a non-seekable source.</summary>
    /// <param name="input">The input to inspect. Ownership remains with the caller.</param>
    /// <param name="limits">The prefix and document byte limits. Null uses the shared defaults.</param>
    /// <param name="cancellationToken">Cancellation for the inspection.</param>
    public static ValueTask<LegacyOfficeClassification> ClassifyAsync(
        DocumentInput input, DocumentLimits? limits = null, CancellationToken cancellationToken = default) =>
        ClassifyCore(input, limits ?? DocumentLimits.Default, cancellationToken, useAsync: true);

    /// <summary>
    /// Reads a compound input through the host's catalog. Returns null when the
    /// regular catalog should handle the input.
    /// </summary>
    /// <param name="catalog">The host's explicitly composed codecs.</param>
    /// <param name="request">The input, bounds, hints and cancellation. The caller owns the input.</param>
    /// <remarks>
    /// A seekable source is inspected in place. A forward-only compound input
    /// is captured once within the document byte limit and replayed to the reader.
    /// </remarks>
    public static DocumentCodecSelection? ReadIfCompoundFile(DocumentCodecCatalog catalog, DocumentReadRequest request)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        DocumentInput input = request.Input;
        DocumentInput? replay = null;
        try
        {
            if (!input.CanSeek)
            {
                request.CancellationToken.ThrowIfCancellationRequested();
                int prefixLength = (int)Math.Min(CompoundFile.SignatureLength,
                    Math.Min(request.Limits.MaxProbeBytes, request.Limits.MaxDocumentBytes));
                if (!HasInputSignature(input, prefixLength))
                    return null;
                replay = DocumentInput.FromBytes(input.MaterializeAsync(request.Limits.MaxDocumentBytes,
                    request.CancellationToken).GetAwaiter().GetResult());
                input = replay;
            }

            LegacyOfficeClassification classification = Classify(input, request.Limits, request.CancellationToken);
            if (classification.Status == LegacyOfficeStatus.NotCompoundFile)
                return null;
            DocumentCodecMatch? match = classification.SelectCodec(catalog, out DocumentDiagnostic? diagnostic);
            if (match is null)
                return Rejected(diagnostic!);
            var selectedRequest = new DocumentReadRequest(input, request.Options, request.CancellationToken, request.Hints);
            return new DocumentCodecSelection(match, match.Codec.Read(selectedRequest));
        }
        catch (Exception exception) when (IsInputFailure(exception))
        {
            return Rejected(ClassifyFailure(exception, request.CancellationToken).Diagnostic!);
        }
        finally
        {
            replay?.Dispose();
        }

        static DocumentCodecSelection Rejected(DocumentDiagnostic diagnostic) =>
            new(null, DocumentReadResult.Rejected(diagnostic.Code, diagnostic.Message));
    }

    internal static DocumentProbeResult Probe(DocumentProbeRequest request, LegacyOfficeFormat expected)
    {
        ArgumentNullException.ThrowIfNull(request);
        int length = (int)Math.Min(request.Prefix.Length, Math.Min(request.Limits.MaxProbeBytes, request.Limits.MaxDocumentBytes));
        if (!CompoundFile.HasSignature(request.Prefix.Span[..length]))
            return DocumentProbeResult.NoMatch();

        using var input = DocumentInput.FromBytes(request.Prefix[..length]);
        LegacyOfficeClassification classification = Inspect(
            input, request.Limits.MaxDocumentBytes, CancellationToken.None, useAsync: false, isPrefix: true)
            .GetAwaiter().GetResult();
        return classification.Format == expected && expected != LegacyOfficeFormat.None
            ? classification.ToProbe(length)
            : DocumentProbeResult.NoMatch();
    }

    internal static CompoundFile OpenForRead(DocumentReadRequest request, LegacyOfficeFormat expected) =>
        OpenForReadCore(request, expected, useAsync: false).GetAwaiter().GetResult();

    internal static ValueTask<CompoundFile> OpenForReadAsync(DocumentReadRequest request, LegacyOfficeFormat expected) =>
        OpenForReadCore(request, expected, useAsync: true);

    private static async ValueTask<LegacyOfficeClassification> ClassifyCore(
        DocumentInput input, DocumentLimits limits, CancellationToken cancellationToken, bool useAsync)
    {
        ArgumentNullException.ThrowIfNull(input);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            int prefixLength = (int)Math.Min(CompoundFile.SignatureLength, Math.Min(limits.MaxProbeBytes, limits.MaxDocumentBytes));
            bool hasSignature = HasInputSignature(input, prefixLength);
            cancellationToken.ThrowIfCancellationRequested();
            if (!hasSignature)
                return new LegacyOfficeClassification(LegacyOfficeStatus.NotCompoundFile);

            return await Inspect(input, limits.MaxDocumentBytes, cancellationToken, useAsync, isPrefix: false).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsInputFailure(exception))
        {
            return ClassifyFailure(exception, cancellationToken);
        }
    }

    private static async ValueTask<LegacyOfficeClassification> Inspect(
        DocumentInput input, long maxLength, CancellationToken cancellationToken, bool useAsync, bool isPrefix)
    {
        try
        {
            long readBudget = Math.Min(maxLength, MaxInspectionBytes);
            if (!isPrefix)
                readBudget -= CompoundFile.SignatureLength; // The host already read the signature.
            CompoundFileSource source = await CompoundFileSource.Open(input, maxLength, readBudget, cancellationToken, useAsync)
                .ConfigureAwait(false);
            using CompoundFile file = CompoundFile.Read(source, isPrefix);
            return Identify(file);
        }
        catch (Exception exception) when (IsInputFailure(exception))
        {
            return ClassifyFailure(exception, cancellationToken);
        }
    }

    private static async ValueTask<CompoundFile> OpenForReadCore(
        DocumentReadRequest request, LegacyOfficeFormat expected, bool useAsync)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CancellationToken.ThrowIfCancellationRequested();
        long maxLength = request.Options.Limits.MaxDocumentBytes;
        if (request.Input.KnownLength > maxLength || maxLength < CompoundFile.SignatureLength)
            throw new DocumentLimitExceededException("The configured input limit cannot admit this compound file.");
        if (!HasInputSignature(request.Input, CompoundFile.SignatureLength))
            throw Mismatch();

        CompoundFileSource source = await CompoundFileSource.Open(
            request.Input, maxLength, long.MaxValue, request.CancellationToken, useAsync)
            .ConfigureAwait(false);
        CompoundFile file = CompoundFile.Read(source);
        try
        {
            LegacyOfficeClassification classification = Identify(file);
            if (classification.Format != LegacyOfficeFormat.None && classification.Format != expected
                || classification.Status == LegacyOfficeStatus.UnsupportedContainer)
            {
                throw Mismatch();
            }
            if (classification.Status != LegacyOfficeStatus.Recognized)
                throw new CompoundFileException(classification);

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }

        static CompoundFileException Mismatch() => new(new LegacyOfficeClassification(LegacyOfficeStatus.FormatMismatch));
    }

    private static bool HasInputSignature(DocumentInput input, int prefixLength)
    {
        if (prefixLength < CompoundFile.SignatureLength)
            return false;
        if (!input.CanSeek)
            return CompoundFile.HasSignature(input.Peek(CompoundFile.SignatureLength).Span);

        using Stream stream = input.OpenStream();
        long start = stream.Position;
        try
        {
            Span<byte> signature = stackalloc byte[CompoundFile.SignatureLength];
            int read = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
            return CompoundFile.HasSignature(signature[..read]);
        }
        finally
        {
            stream.Position = start;
        }
    }

    private static bool IsInputFailure(Exception exception) =>
        exception is IOException or DocumentLimitExceededException or OperationCanceledException or ObjectDisposedException or NotSupportedException;

    private static LegacyOfficeClassification ClassifyFailure(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        CompoundFileException compound => compound.Classification,
        DocumentLimitExceededException => new(LegacyOfficeStatus.LimitExceeded),
        OperationCanceledException when cancellationToken.IsCancellationRequested => new(LegacyOfficeStatus.Cancelled),
        _ => new(LegacyOfficeStatus.Unreadable),
    };

    private static LegacyOfficeClassification Identify(CompoundFile file)
    {
        CompoundFile.CompoundStream? workbook = file.FindRootStream("Workbook");
        CompoundFile.CompoundStream? book = workbook is null ? file.FindRootStream("Book") : null;
        CompoundFile.CompoundStream? word = file.FindRootStream("WordDocument");
        bool encryptedPackage = file.FindRootStream("EncryptionInfo") is not null
            && file.FindRootStream("EncryptedPackage") is not null;

        LegacyOfficeClassification? xls = workbook is not null ? IdentifyWorkbook(workbook, isOldStream: false)
            : book is not null ? IdentifyWorkbook(book, isOldStream: true)
            : null;
        LegacyOfficeClassification? doc = word is not null ? IdentifyWord(word) : null;

        if (xls.HasValue && doc.HasValue || (xls.HasValue || doc.HasValue) && encryptedPackage)
            return new LegacyOfficeClassification(LegacyOfficeStatus.Ambiguous);
        if (encryptedPackage)
            return new LegacyOfficeClassification(LegacyOfficeStatus.EncryptedPackage);

        return xls ?? doc ?? new LegacyOfficeClassification(LegacyOfficeStatus.UnsupportedContainer);
    }

    private static LegacyOfficeClassification IdentifyWorkbook(CompoundFile.CompoundStream stream, bool isOldStream)
    {
        // MS-XLS §§2.1.7.20, 2.4.21. BIFF5/7 also uses record 0x0809
        // and can be recognized without interpreting workbook contents.
        Span<byte> bof = stackalloc byte[8];
        if (stream.Read(0, bof) != bof.Length || UInt16(bof, 0) != 0x0809 || UInt16(bof, 6) != 0x0005)
            throw CompoundFileException.Malformed();

        int recordSize = UInt16(bof, 2);
        int version = UInt16(bof, 4);
        if (recordSize > stream.Length - 4)
            throw CompoundFileException.Malformed();

        return (version, recordSize, isOldStream) switch
        {
            (0x0600, 16, false) => new(LegacyOfficeStatus.Recognized, LegacyOfficeFormat.Xls),
            (0x0500, 8, _) => new(LegacyOfficeStatus.UnsupportedVersion, LegacyOfficeFormat.Xls),
            _ => throw CompoundFileException.Malformed(),
        };
    }

    private static LegacyOfficeClassification IdentifyWord(CompoundFile.CompoundStream stream)
    {
        // MS-DOC §§2.5.1–2.5.2 and 2.5.14. The base structure identifies
        // protected Word files even when their later FIB bytes are protected.
        Span<byte> header = stackalloc byte[154];
        int read = stream.Read(0, header);
        if (read < 32)
            throw CompoundFileException.Malformed();

        int identifier = UInt16(header, 0);
        int version = UInt16(header, 2);
        if (identifier is 0xA5DC or 0xA697 && version is >= 0x0065 and <= 0x0069)
            return new LegacyOfficeClassification(LegacyOfficeStatus.UnsupportedVersion, LegacyOfficeFormat.Doc);
        if (identifier != 0xA5EC || version < 0x00C1)
            throw CompoundFileException.Malformed();

        bool encrypted = (UInt16(header, 10) & 0x0100) != 0;
        if (encrypted)
            return new LegacyOfficeClassification(LegacyOfficeStatus.Recognized, LegacyOfficeFormat.Doc);
        if (read != header.Length || UInt16(header, 32) != 14 || UInt16(header, 62) != 22)
            throw CompoundFileException.Malformed();

        int offsetsCount = UInt16(header, 152);
        long newValuesOffset = header.Length + (long)offsetsCount * 8;
        Span<byte> word = stackalloc byte[2];
        if (stream.Read(newValuesOffset, word) != word.Length)
            throw CompoundFileException.Malformed();

        int newValuesCount = UInt16(word, 0);
        if (newValuesCount != 0)
        {
            if (newValuesCount * 2L > stream.Length - newValuesOffset - 2
                || stream.Read(newValuesOffset + 2, word) != word.Length)
            {
                throw CompoundFileException.Malformed();
            }
            version = UInt16(word, 0);
        }

        (int Offsets, int NewValues) expected = version switch
        {
            0x00C1 => (0x005D, 0),
            0x00D9 => (0x006C, 2),
            0x0101 => (0x0088, 2),
            0x010C => (0x00A4, 2),
            0x0112 => (0x00B7, 5),
            _ => (0, 0),
        };
        // Writer's Word 97 export can put the effective newer version in
        // FibBase and omit the extension. The offset array still has that
        // version's dimensions (MS-DOC §2.5.14 and the LO-W fixture).
        if (version < 0x00C1 || offsetsCount == 0
            || expected.Offsets != 0 && (offsetsCount != expected.Offsets
                || newValuesCount != 0 && newValuesCount != expected.NewValues))
        {
            throw CompoundFileException.Malformed();
        }

        return new LegacyOfficeClassification(
            version is 0x00C1 or 0x00D9 or 0x0101 or 0x010C
                ? LegacyOfficeStatus.Recognized
                : LegacyOfficeStatus.UnsupportedVersion,
            LegacyOfficeFormat.Doc);
    }

    private static int UInt16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
}
