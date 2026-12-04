global using OdtManifest = Broiler.Documents.Packaging.OdfManifest;

using System.Collections.Generic;
using System.IO.Compression;
using System.Xml.Linq;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Odt;

/// <summary>
/// OpenDocument package plumbing: locating an entry, loading it as XML within
/// the read limits, and reading <c>META-INF/manifest.xml</c>.
/// </summary>
internal static class OdtPackage
{
    public static ZipArchiveEntry? FindEntry(ZipArchive archive, string path) =>
        OdfPackage.FindEntry(archive, path);

    public static XDocument? LoadEntryXml(
        ZipArchiveEntry entry,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics,
        string diagnosticCode,
        LoadOptions loadOptions = LoadOptions.None) =>
        DocumentPackage.LoadEntryXml(entry, limits.MaxBinBytes, diagnostics,
            diagnosticCode, "An ODT XML part", loadOptions, OdtNamespaces.ImpliedPrefixes);

    public static byte[]? ReadEntryBytes(ZipArchiveEntry entry, long maxBytes) =>
        DocumentPackage.ReadEntryBytes(entry, maxBytes);

    public static string NormalizePath(string path) =>
        OdfPackage.NormalizePath(path);

    public static OdtManifest ReadManifest(
        ZipArchive archive,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics) =>
        OdfPackage.ReadManifest(archive, limits, diagnostics, "odt.manifest", "An ODT XML part", OdtNamespaces.ImpliedPrefixes);
}
