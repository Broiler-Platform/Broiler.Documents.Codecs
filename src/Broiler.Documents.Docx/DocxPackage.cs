global using DocxRelationship = Broiler.Documents.Packaging.OpcRelationship;
global using DocxRelationships = Broiler.Documents.Packaging.OpcRelationships;

using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Xml.Linq;
using Broiler.Documents.Packaging;

namespace Broiler.Documents.Docx;

/// <summary>
/// Open Packaging Conventions plumbing shared by the DOCX parts: locating an
/// entry, loading it as XML within the read limits, resolving relationship
/// targets, and normalizing package paths.
/// </summary>
internal static class DocxPackage
{
    public static ZipArchiveEntry? FindEntry(ZipArchive archive, string path) =>
        OpcPackage.FindEntry(archive, path);

    /// <summary>
    /// Loads a package entry as XML within the read limits, with any ISO/IEC
    /// 29500 Strict namespace renamed to its Transitional equivalent, so every
    /// part reaches the reader under the names it asks for.
    /// </summary>
    public static XDocument? LoadEntryXml(ZipArchiveEntry entry, DocumentLimits limits, List<DocumentDiagnostic> diagnostics, string diagnosticCode) =>
        LoadEntryXml(entry, limits.MaxBinBytes, diagnostics, diagnosticCode);

    internal static XDocument? LoadEntryXml(ZipArchiveEntry entry, long maxBytes, List<DocumentDiagnostic> diagnostics, string diagnosticCode)
    {
        XDocument? xml = DocumentPackage.LoadEntryXml(entry, maxBytes, diagnostics, diagnosticCode, "A DOCX XML part");
        if (xml is not null &&
            DocxStrict.Normalize(xml) &&
            !diagnostics.Exists(diagnostic => diagnostic.Code == StrictDiagnosticCode))
        {
            diagnostics.Add(DocumentDiagnostic.Info(
                StrictDiagnosticCode,
                "The package uses the ISO/IEC 29500 Strict namespaces; they were read as their Transitional equivalents."));
        }

        return xml;
    }

    private const string StrictDiagnosticCode = "docx.strict";

    /// <summary>Copies an XML subtree using the LINQ to XML reader's iterative load.</summary>
    internal static XElement CopyElement(XElement source)
    {
        using var reader = source.CreateReader(ReaderOptions.None);
        return XElement.Load(reader, LoadOptions.PreserveWhitespace);
    }

    internal static XElement CopyElementAs(XName name, XElement? source)
    {
        if (source is null)
            return new XElement(name);
        XElement copy = CopyElement(source);
        copy.Name = name;
        return copy;
    }

    public static DocxRelationships ReadRelationships(
        ZipArchive archive,
        string path,
        string baseDirectory,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics,
        long? maxExpandedBytes = null) =>
        OpcPackage.ReadRelationships(
            archive,
            path,
            baseDirectory,
            limits,
            diagnostics,
            "docx.relationships",
            "A DOCX XML part",
            maxExpandedBytes is long maxBytes
                ? (entry, requestLimits, notices, code) => LoadEntryXml(entry, Math.Min(maxBytes, requestLimits.MaxBinBytes), notices, code)
                : LoadEntryXml,
            DocxStrict.ToTransitional);

    /// <summary>The path of the relationships part that belongs to <paramref name="partPath"/>.</summary>
    public static string RelationshipsPartPath(string partPath) =>
        OpcPackage.RelationshipsPartPath(partPath);

    public static string BasePartDirectory(string partPath) =>
        OpcPackage.BasePartDirectory(partPath);

    public static string NormalizePackagePath(string baseDirectory, string target) =>
        OpcPackage.NormalizePackagePath(baseDirectory, target);

    /// <summary>
    /// Resolves the path of a part referenced by relationship type, falling back
    /// to the conventional file name beside the main document when the
    /// relationship is absent.
    /// </summary>
    public static string ResolvePartPath(DocxRelationships relationships, string relationshipType, string baseDirectory, string conventionalName) =>
        OpcPackage.ResolvePartPath(relationships, relationshipType, baseDirectory, conventionalName);
}
