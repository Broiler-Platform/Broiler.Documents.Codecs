global using FlatPrefixInfo = Broiler.Documents.Packaging.OdfFlatPrefixInfo;

using System;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Odt;

/// <summary>
/// Recognises the flat form of an ODF text document (<c>.fodt</c>).
/// </summary>
internal static class OdtFlatDocument
{
    /// <summary>The extension LibreOffice and the ODF tools save a flat text document under.</summary>
    public const string Extension = ".fodt";

    public static bool LooksLikeXml(ReadOnlySpan<byte> bytes) =>
        OdfFlatDocument.LooksLikeXml(bytes);

    /// <summary>True for the text document and text template media types.</summary>
    public static bool IsTextMediaType(string mediaType) =>
        mediaType.Equals(OdtNamespaces.PackageMediaType, StringComparison.Ordinal) ||
        mediaType.Equals(OdtNamespaces.TemplateMediaType, StringComparison.Ordinal);

    public static FlatPrefixInfo InspectPrefix(ReadOnlySpan<byte> span) =>
        OdfFlatDocument.InspectPrefix(span);
}
