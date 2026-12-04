using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;

namespace Broiler.Documents.Cli.Documents;

/// <summary>A document that was read, together with how it was read and what the codec said about it.</summary>
public sealed class LoadedDocument(string source, DocumentCodec codec, DocumentProbeResult probe, DocumentReadResult result)
{

    /// <summary>The path this came from, or <c>-</c> for standard input.</summary>
    public string Source { get; } = source;

    public DocumentCodec Codec { get; } = codec;

    public DocumentProbeResult Probe { get; } = probe;

    public DocumentReadResult Result { get; } = result;

    public RichTextDocument Document => Result.Document;

    public string FormatName => Codec.Descriptor.Name;

    public IReadOnlyList<DocumentDiagnostic> Diagnostics => Result.Diagnostics;

    public DocumentResultStatus Status => Result.Status;

    public LoadedDocument WithDocument(RichTextDocument document) =>
        new(Source, Codec, Probe, new DocumentReadResult(document, Result.Diagnostics, Result.Status, Result.Resources, Result.Metadata));
}

/// <summary>Raised when a document could not be read. Carries the exit code the caller should use.</summary>
public sealed class DocumentIoException(int exitCode, string message,
    IReadOnlyList<DocumentDiagnostic>? diagnostics = null, DocumentResultStatus? sourceStatus = null,
    string? sourceFormat = null) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
    internal IReadOnlyList<DocumentDiagnostic>? Diagnostics { get; } = diagnostics;
    internal DocumentResultStatus? SourceStatus { get; } = sourceStatus;
    internal string? SourceFormat { get; } = sourceFormat;
}

/// <summary>
/// Reading and writing documents through the catalog, with the file-level
/// concerns - paths, standard streams, format overrides, atomic replacement -
/// kept out of the commands.
/// </summary>
public static class DocumentIo
{
    /// <summary>The token that means standard input or standard output.</summary>
    public const string StandardStreamToken = "-";

    /// <summary>
    /// Reads a document, letting the catalog choose the codec unless
    /// <paramref name="formatOverride"/> names one.
    /// </summary>
    /// <remarks>
    /// The override exists because content probing is a judgement, not an oracle:
    /// a Markdown file with no Markdown syntax in it is indistinguishable from
    /// plain text, and a harness that knows what it wrote should be able to say
    /// so rather than argue with a heuristic. When an override is given the probe
    /// still runs and is still reported, so a mismatch between what the caller
    /// declared and what the bytes look like is visible rather than silent.
    /// </remarks>
    /// <param name="optionsFor">
    /// Gives the options for the codec that will read the source, for a caller
    /// whose options are format-specific. A codec is handed only its own option
    /// type, so it is asked once the codec is known. Null reads with
    /// <paramref name="options"/> whatever the codec.
    /// </param>
    public static LoadedDocument Load(string source, DocumentCodecCatalog catalog, DocumentReadOptions options, string? formatOverride = null,
        Func<DocumentCodec, DocumentReadOptions>? optionsFor = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(options);

        var hints = new DocumentSourceHints(
            source == StandardStreamToken ? null : Path.GetFileName(source));

        using DocumentInput input = OpenReadInput(source, options.Limits.MaxDocumentBytes);

        if (string.IsNullOrEmpty(formatOverride))
        {
            LegacyOfficeClassification legacy = LegacyOfficeClassifier.Classify(input, options.Limits);
            DocumentCodecMatch? legacyMatch = legacy.SelectCodec(catalog, out DocumentDiagnostic? diagnostic);
            if (legacyMatch is not null)
            {
                var legacyOptions = optionsFor?.Invoke(legacyMatch.Codec) ?? options;
                var legacyResult = legacyMatch.Codec.Read(new DocumentReadRequest(input, legacyOptions, hints: hints));
                return new LoadedDocument(source, legacyMatch.Codec, legacyMatch.Result, legacyResult);
            }
            if (diagnostic is not null)
                throw new DocumentIoException(ExitCode.Read, diagnostic.Message, [diagnostic], DocumentResultStatus.Rejected);

            if (optionsFor is not null &&
                catalog.Select(input.Peek(options.Limits.MaxProbeBytes), hints, options.Limits) is DocumentCodecMatch chosen)
                options = optionsFor(chosen.Codec);

            DocumentCodecSelection selection = catalog.SelectAndRead(input, options, hints);
            if (selection.Match is null)
            {
                throw new DocumentIoException(
                    ExitCode.Read,
                    "No composed codec recognized " + Describe(source) + ". Known formats: " +
                    string.Join(", ", CodecComposition.FormatNames(catalog)) +
                    ". Pass --from to state the format explicitly.");
            }

            return new LoadedDocument(source, selection.Match.Codec, selection.Match.Result, selection.Result);
        }

        DocumentCodec codec = CodecComposition.Resolve(catalog, formatOverride)
            ?? throw new UsageException("Unknown format \"" + formatOverride + "\". Known formats: " +
            string.Join(", ", CodecComposition.FormatNames(catalog)) + ".");

        if (!codec.CanRead)
            throw new DocumentIoException(ExitCode.Read, "The " + codec.Name + " codec does not implement reading.");

        DocumentProbeResult probe = codec.Probe(new DocumentProbeRequest(input.Peek(options.Limits.MaxProbeBytes), hints, options.Limits));
        if (codec.Descriptor.Name is "XLS" or "DOC")
        {
            LegacyOfficeClassification legacy = LegacyOfficeClassifier.Classify(input, options.Limits);
            if (legacy.SelectCodec(catalog, out _) is DocumentCodecMatch match && ReferenceEquals(match.Codec, codec))
                probe = match.Result;
        }
        if (optionsFor is not null)
            options = optionsFor(codec);

        DocumentReadResult result = codec.Read(new DocumentReadRequest(input, options, hints: hints));
        return new LoadedDocument(source, codec, probe, result);
    }

    /// <summary>Reads a document and fails the run when the result is unusable.</summary>
    public static LoadedDocument LoadOrThrow(string source, DocumentCodecCatalog catalog, DocumentReadOptions options, string? formatOverride = null,
        Func<DocumentCodec, DocumentReadOptions>? optionsFor = null)
    {
        LoadedDocument loaded = Load(source, catalog, options, formatOverride, optionsFor);
        if (loaded.Result.Status == DocumentResultStatus.Rejected)
        {
            string reason = loaded.Diagnostics.Count > 0
                ? string.Join("; ", loaded.Diagnostics.Select(diagnostic => diagnostic.Message))
                : "the codec produced no usable document.";
            throw new DocumentIoException(
                ExitCode.Read,
                "The " + loaded.FormatName + " codec rejected " + Describe(source) + ": " + reason,
                loaded.Diagnostics, loaded.Status, loaded.FormatName);
        }

        return loaded;
    }

    internal static void RequireAcceptedImport(CommandContext context, LoadedDocument loaded)
    {
        if (loaded.Status != DocumentResultStatus.Partial || loaded.FormatName is not ("XLS" or "DOC"))
            return;

        foreach (DocumentDiagnostic diagnostic in loaded.Diagnostics)
            context.Warn(diagnostic.Code + ": " + diagnostic.Message);
        if (!context.Line.Has("allow-partial"))
        {
            throw new DocumentIoException(ExitCode.Read,
                "The " + loaded.FormatName + " import is partial. Pass --allow-partial to publish the usable content.",
                loaded.Diagnostics, loaded.Status, loaded.FormatName);
        }
    }

    internal static DocumentInput OpenReadInput(string source, long maxBytes)
    {
        if (source == StandardStreamToken)
            return DocumentInput.FromBytes(ReadAllBytes(source, maxBytes));

        FileStream? file = null;
        try
        {
            file = File.OpenRead(source);
            if (file.Length > maxBytes)
                throw new DocumentIoException(ExitCode.Input,
                    Describe(source) + " is " + file.Length + " bytes, over the " + maxBytes +
                    " byte limit. Raise it with --max-bytes.");
            DocumentInput input = DocumentInput.FromStream(file, leaveOpen: false);
            file = null;
            return input;
        }
        catch (FileNotFoundException)
        {
            throw new DocumentIoException(ExitCode.Input, "File not found: " + source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DocumentIoException(ExitCode.Input, "Cannot read " + source + ": " + exception.Message);
        }
        finally
        {
            file?.Dispose();
        }
    }

    /// <summary>
    /// Chooses the codec to write with: an explicit format name if one was
    /// given, otherwise the destination's file extension.
    /// </summary>
    public static DocumentCodec ResolveWriteCodec(DocumentCodecCatalog catalog, string destination, string? formatOverride)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        string token = formatOverride ?? Path.GetExtension(destination);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UsageException(
                "Cannot tell what format to write: " + Describe(destination) +
                " has no file extension and --to was not given.");
        }

        DocumentCodec codec = CodecComposition.Resolve(catalog, token)
            ?? throw new UsageException(
                "Unknown output format \"" + token + "\". Known formats: " +
                string.Join(", ", CodecComposition.FormatNames(catalog)) + ".");

        // Said of the tool, not the codec: PDF's codec writes, and this tool
        // composes it to read only.
        if (!codec.CanWrite)
            throw new UsageException("This tool does not write " + codec.Name + ".");

        return codec;
    }

    /// <summary>
    /// Writes a document, staging the whole output in memory before it replaces
    /// anything on disk.
    /// </summary>
    /// <remarks>
    /// Writing straight to the destination file would leave a truncated document
    /// in place when a codec stops half way, and the result would still be
    /// reported as a rejection with the file already destroyed. Staging keeps the
    /// existing file intact unless a complete replacement exists, which matters
    /// most in the loop this tool is built for: an overnight conversion sweep
    /// that fails on file 400 should not have eaten file 400.
    /// </remarks>
    public static DocumentWriteResult Save(RichTextDocument document, string destination, DocumentCodec codec,
        DocumentWriteOptions options, bool allowPartial = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(options);

        if (codec.Name is "DOC" or "XLS")
            return SaveLegacy(document, destination, codec, options, allowPartial);

        using var staging = new MemoryStream();
        DocumentWriteResult result = codec.Write(new DocumentWriteRequest(document, staging, options));
        if (result.Status == DocumentResultStatus.Rejected)
            return result;

        if (destination == StandardStreamToken)
        {
            WriteAllBytes(destination, staging.ToArray());
            return result;
        }

        try
        {
            PublishFile(destination, staging);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DocumentIoException(ExitCode.Input, "Cannot write " + destination + ": " + exception.Message);
        }

        return result;
    }

    private static DocumentWriteResult SaveLegacy(RichTextDocument document, string destination, DocumentCodec codec,
        DocumentWriteOptions options, bool allowPartial)
    {
        using var staging = new MemoryStream();
        DocumentWriteResult result = codec.Write(new DocumentWriteRequest(document, staging, options,
            requireAtomic: destination != StandardStreamToken, isStaged: true));
        if (result.Status == DocumentResultStatus.Rejected)
            return new DocumentWriteResult(0, result.Diagnostics, result.Status, DocumentDestinationState.NotStarted);
        if (result.Status == DocumentResultStatus.Partial && !allowPartial)
            return new DocumentWriteResult(0, result.Diagnostics.Append(DocumentDiagnostic.Error(
                "legacy-office.write.approval-required", "Pass --allow-partial to publish this legacy export.")),
                DocumentResultStatus.Rejected, DocumentDestinationState.NotStarted);

        if (destination == StandardStreamToken)
        {
            try
            {
                using Stream stdout = Console.OpenStandardOutput();
                staging.Position = 0;
                staging.CopyTo(stdout);
                return result;
            }
            catch (IOException)
            {
                return new DocumentWriteResult(0, [DocumentDiagnostic.Error("legacy-office.write.destination",
                    "Standard output could not be written.")], DocumentResultStatus.Rejected, DocumentDestinationState.PartialDestination);
            }
        }

        try
        {
            PublishFile(destination, staging);
            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return DocumentWriteResult.Rejected("legacy-office.write.destination", "The staged export could not replace the destination.");
        }
    }

    private static void PublishFile(string destination, Stream staging)
    {
        string path = Path.GetFullPath(destination);
        EnsureDirectory(path);
        bool exists = File.Exists(path);
        if (exists)
        {
            // Test write access without truncating the existing destination.
            using var existing = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        }

        string temp = Path.Combine(Path.GetDirectoryName(path)!, ".broilerdoc-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool ownsTemp = false;
        try
        {
            UnixFileMode? unixMode = !OperatingSystem.IsWindows() && exists ? File.GetUnixFileMode(path) : null;
            bool encrypt = OperatingSystem.IsWindows() && exists && (File.GetAttributes(path) & FileAttributes.Encrypted) != 0;
            using (FileStream file = CreateStagingFile(temp, path, exists, unixMode))
            {
                ownsTemp = true;
                if (!encrypt)
                    WriteStage(file, staging);
            }

            if (OperatingSystem.IsWindows() && encrypt)
            {
                File.Encrypt(temp);
                using var file = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None);
                WriteStage(file, staging);
            }

            if (!OperatingSystem.IsWindows() && unixMode is { } mode)
                File.SetUnixFileMode(temp, mode);

            if (exists)
                File.Replace(temp, path, destinationBackupFileName: null);
            else
                File.Move(temp, path);
        }
        finally
        {
            if (ownsTemp)
            {
                try { File.Delete(temp); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static FileStream CreateStagingFile(string temp, string path, bool exists, UnixFileMode? unixMode)
    {
        if (OperatingSystem.IsWindows() && exists)
        {
            var security = new FileInfo(path).GetAccessControl(AccessControlSections.Access);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);
            return new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None,
                bufferSize: 4096, FileOptions.None, security);
        }

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows() && unixMode is { } mode)
            options.UnixCreateMode = mode;
        return new FileStream(temp, options);
    }

    private static void WriteStage(FileStream file, Stream staging)
    {
        staging.Position = 0;
        staging.CopyTo(file);
        file.Flush(flushToDisk: true);
    }

    /// <summary>Reads a file, or standard input for <c>-</c>, refusing anything over the limit.</summary>
    public static byte[] ReadAllBytes(string source, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source == StandardStreamToken)
        {
            using Stream input = Console.OpenStandardInput();
            return ReadBounded(input, maxBytes, "standard input");
        }

        if (!File.Exists(source))
            throw new DocumentIoException(ExitCode.Input, "File not found: " + source);

        try
        {
            var info = new FileInfo(source);
            if (info.Length > maxBytes)
            {
                throw new DocumentIoException(ExitCode.Input,
                    Describe(source) + " is " + info.Length + " bytes, over the " + maxBytes +
                    " byte limit. Raise it with --max-bytes.");
            }

            return File.ReadAllBytes(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DocumentIoException(ExitCode.Input, "Cannot read " + source + ": " + exception.Message);
        }
    }

    /// <summary>Writes a file, or standard output for <c>-</c>, creating the directory if needed.</summary>
    public static void WriteAllBytes(string destination, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(bytes);

        if (destination == StandardStreamToken)
        {
            using Stream output = Console.OpenStandardOutput();
            output.Write(bytes, 0, bytes.Length);
            return;
        }

        try
        {
            EnsureDirectory(destination);
            File.WriteAllBytes(destination, bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new DocumentIoException(ExitCode.Input, "Cannot write " + destination + ": " + exception.Message);
        }
    }

    /// <summary>Creates the directory a file is about to be written into.</summary>
    public static void EnsureDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);
    }

    private static string Describe(string source) =>
        source == StandardStreamToken ? "standard input" : "\"" + source + "\"";

    private static byte[] ReadBounded(Stream stream, long maxBytes, string what)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        long total = 0;

        while (true)
        {
            int read = stream.Read(chunk, 0, chunk.Length);
            if (read == 0)
                break;

            total += read;
            if (total > maxBytes)
            {
                throw new DocumentIoException(
                    ExitCode.Input,
                    what + " exceeded the " + maxBytes + " byte limit. Raise it with --max-bytes.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
