using System;

namespace Broiler.Documents.LegacyOffice;

/// <summary>The legacy Office payload family established by its root stream.</summary>
public enum LegacyOfficeFormat
{
    /// <summary>No legacy payload family was established.</summary>
    None,
    /// <summary>An Excel binary workbook.</summary>
    Xls,
    /// <summary>A Word binary document.</summary>
    Doc,
}

/// <summary>The outcome of identifying a legacy Office input.</summary>
public enum LegacyOfficeStatus
{
    /// <summary>The input has no compound-file signature within the probe window.</summary>
    NotCompoundFile,
    /// <summary>The compound file establishes a legacy Office family in the preview version range.</summary>
    Recognized,
    /// <summary>The family is identifiable and the payload version is outside the preview range.</summary>
    UnsupportedVersion,
    /// <summary>The compound-file version or root contents are outside these formats.</summary>
    UnsupportedContainer,
    /// <summary>The compound file contains an encrypted Office package.</summary>
    EncryptedPackage,
    /// <summary>More than one payload identity is present at the root.</summary>
    Ambiguous,
    /// <summary>The container or payload identity is structurally invalid.</summary>
    Malformed,
    /// <summary>Inspection exceeded an input, directory or traversal budget.</summary>
    LimitExceeded,
    /// <summary>The caller cancelled inspection.</summary>
    Cancelled,
    /// <summary>The source could not be read.</summary>
    Unreadable,
    /// <summary>An explicit read selected a different legacy Office family.</summary>
    FormatMismatch,
}

/// <summary>A content verdict suitable for routing to an explicitly composed codec.</summary>
public readonly struct LegacyOfficeClassification
{
    internal LegacyOfficeClassification(LegacyOfficeStatus status, LegacyOfficeFormat format = LegacyOfficeFormat.None)
    {
        Status = status;
        Format = format;
    }

    /// <summary>The result of inspecting the compound file and identifying headers.</summary>
    public LegacyOfficeStatus Status { get; }

    /// <summary>The proved payload family, when available.</summary>
    public LegacyOfficeFormat Format { get; }

    /// <summary>The diagnostic for a failed identification, if available.</summary>
    public DocumentDiagnostic? Diagnostic => Status switch
    {
        LegacyOfficeStatus.UnsupportedVersion => Error("legacy-office.version.unsupported", "The legacy Office payload version is outside the read preview."),
        LegacyOfficeStatus.UnsupportedContainer => Error("legacy-office.container.unsupported", "The compound file is outside the legacy Office read preview."),
        LegacyOfficeStatus.EncryptedPackage => Error("legacy-office.package.encrypted", "The compound file contains an encrypted Office package."),
        LegacyOfficeStatus.Ambiguous => Error("legacy-office.container.ambiguous", "The compound file has competing root payload identities."),
        LegacyOfficeStatus.Malformed => Error("legacy-office.container.malformed", "The compound file or its identifying payload header is malformed."),
        LegacyOfficeStatus.LimitExceeded => Error(DocumentDiagnosticCodes.InputTooLarge, "Compound-file inspection exceeded a configured input or traversal limit."),
        LegacyOfficeStatus.Cancelled => Error(DocumentDiagnosticCodes.Cancelled, "Compound-file inspection was cancelled."),
        LegacyOfficeStatus.Unreadable => Error(DocumentDiagnosticCodes.InputUnreadable, "The source could not be read."),
        LegacyOfficeStatus.FormatMismatch => Error("legacy-office.format.mismatch", "The payload does not match the explicitly selected legacy Office format."),
        _ => null,
    };

    /// <summary>
    /// Resolves the identified family in <paramref name="catalog"/>. A null match
    /// with no diagnostic delegates selection to the host's regular catalog path.
    /// </summary>
    /// <param name="catalog">The host's explicitly composed catalog.</param>
    /// <param name="diagnostic">The failure diagnostic when a compound file cannot be routed.</param>
    public DocumentCodecMatch? SelectCodec(DocumentCodecCatalog catalog, out DocumentDiagnostic? diagnostic)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        diagnostic = Diagnostic;
        if (Format == LegacyOfficeFormat.None)
            return null;

        DocumentProbeResult probe = ToProbe();
        DocumentCodec? codec = catalog.FindByName(probe.FormatName!);
        if (codec is null || !codec.CanRead)
        {
            diagnostic = Error(DocumentDiagnosticCodes.CapabilityNotComposed,
                "The identified legacy Office reader is absent from this host.");
            return null;
        }

        // An older identifiable variant is routed to the same codec so explicit
        // and automatic reads return the same version rejection.
        diagnostic = null;
        return new DocumentCodecMatch(codec, probe);
    }

    internal DocumentProbeResult ToProbe(long? bytesConsumed = null) => Format switch
    {
        LegacyOfficeFormat.Xls => DocumentProbeResult.Match(DocumentProbeConfidence.High, "XLS", "application/vnd.ms-excel", bytesConsumed),
        LegacyOfficeFormat.Doc => DocumentProbeResult.Match(DocumentProbeConfidence.High, "DOC", "application/msword", bytesConsumed),
        _ => DocumentProbeResult.NoMatch(),
    };

    private static DocumentDiagnostic Error(string code, string message) =>
        new(DocumentDiagnosticSeverity.Error, code, message);
}

internal sealed class CompoundFileException(LegacyOfficeClassification classification) : System.IO.IOException
{
    public LegacyOfficeClassification Classification { get; } = classification;

    public static CompoundFileException Malformed() => new(new(LegacyOfficeStatus.Malformed));
}
