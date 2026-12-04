using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Xml.Linq;

namespace Broiler.Documents.Packaging;

internal sealed record OpcRelationship(string Id, string Type, string Target, bool TargetModeExternal);

internal sealed class OpcRelationships
{
    private readonly Dictionary<string, OpcRelationship> _byId;

    public OpcRelationships(IEnumerable<OpcRelationship> relationships)
    {
        All = [.. relationships];
        _byId = new Dictionary<string, OpcRelationship>(StringComparer.Ordinal);
        foreach (OpcRelationship relationship in All)
            _byId[relationship.Id] = relationship;
    }

    public static OpcRelationships Empty { get; } = new([]);

    public IReadOnlyList<OpcRelationship> All { get; }

    public bool TryGet(string id, out OpcRelationship? relationship) => _byId.TryGetValue(id, out relationship);

    public string? FirstTargetOrDefault(Func<OpcRelationship, bool> predicate)
    {
        foreach (OpcRelationship relationship in All)
        {
            if (predicate(relationship))
                return relationship.Target;
        }

        return null;
    }
}

/// <summary>
/// Open Packaging Conventions (ECMA-376 Part 2) path normalization and bounded
/// <c>.rels</c> loading shared across Open XML codecs.
/// </summary>
internal static class OpcPackage
{
    public static readonly XNamespace PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    public static ZipArchiveEntry? FindEntry(ZipArchive archive, string path) =>
        DocumentPackage.FindEntry(archive, path);

    public static string RelationshipsPartPath(string partPath)
    {
        string normalized = partPath.TrimStart('/').Replace('\\', '/');
        int slash = normalized.LastIndexOf('/');
        if (slash < 0)
            return "_rels/" + normalized + ".rels";

        return normalized[..slash] + "/_rels/" + normalized[(slash + 1)..] + ".rels";
    }

    public static string BasePartDirectory(string partPath)
    {
        string normalized = partPath.TrimStart('/').Replace('\\', '/');
        int slash = normalized.LastIndexOf('/');
        return slash < 0 ? string.Empty : normalized[..slash];
    }

    public static string NormalizePackagePath(string baseDirectory, string target)
    {
        target = target.Replace('\\', '/');
        if (target.StartsWith('/'))
            return DocumentPackage.NormalizePath(target);

        var parts = new List<string>();
        if (!string.IsNullOrEmpty(baseDirectory))
            parts.AddRange(baseDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries));

        foreach (string part in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;
            if (part == "..")
            {
                if (parts.Count > 0)
                    parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return string.Join("/", parts);
    }

    public static string ResolvePartPath(
        OpcRelationships relationships,
        string relationshipType,
        string baseDirectory,
        string conventionalName)
    {
        foreach (OpcRelationship relationship in relationships.All)
        {
            if (relationship.Type.Equals(relationshipType, StringComparison.Ordinal) && !relationship.TargetModeExternal)
                return relationship.Target;
        }

        return NormalizePackagePath(baseDirectory, conventionalName);
    }

    public static OpcRelationships ReadRelationships(
        ZipArchive archive,
        string path,
        string baseDirectory,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics,
        string diagnosticCode,
        string partDescription = "Relationships",
        Func<ZipArchiveEntry, DocumentLimits, List<DocumentDiagnostic>, string, XDocument?>? xmlLoader = null,
        Func<string, string>? mapRelationshipType = null,
        bool inferExternalFromScheme = false)
    {
        ZipArchiveEntry? entry = FindEntry(archive, path);
        if (entry is null)
            return OpcRelationships.Empty;

        XDocument? rels = xmlLoader is not null
            ? xmlLoader(entry, limits, diagnostics, diagnosticCode)
            : DocumentPackage.LoadEntryXml(entry, limits.MaxBinBytes, diagnostics, diagnosticCode, partDescription);
        if (rels?.Root is null)
            return OpcRelationships.Empty;

        var relationships = new List<OpcRelationship>();
        foreach (XElement element in rels.Root.Elements(PackageRelationships + "Relationship"))
        {
            string? id = (string?)element.Attribute("Id");
            string? type = (string?)element.Attribute("Type");
            string? target = (string?)element.Attribute("Target");
            if (string.IsNullOrWhiteSpace(id) ||
                string.IsNullOrWhiteSpace(type) ||
                string.IsNullOrWhiteSpace(target))
            {
                continue;
            }

            bool external = string.Equals((string?)element.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)
                || (inferExternalFromScheme && (target.Contains("://", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)));
            string resolved = external ? target : NormalizePackagePath(baseDirectory, target);
            string normalizedType = mapRelationshipType is not null ? mapRelationshipType(type) : type;
            relationships.Add(new OpcRelationship(id, normalizedType, resolved, external));
        }

        return new OpcRelationships(relationships);
    }

    public static string? FindMainPartPath(
        ZipArchive archive,
        string officeDocumentRelationshipType,
        string? fallbackPartPath,
        DocumentLimits limits,
        List<DocumentDiagnostic> diagnostics,
        string relationshipsDiagnosticCode,
        Func<ZipArchiveEntry, DocumentLimits, List<DocumentDiagnostic>, string, XDocument?>? xmlLoader = null,
        Func<string, string>? mapRelationshipType = null)
    {
        OpcRelationships rootRels = ReadRelationships(
            archive,
            "_rels/.rels",
            string.Empty,
            limits,
            diagnostics,
            relationshipsDiagnosticCode,
            "Package Relationships",
            xmlLoader,
            mapRelationshipType);

        foreach (OpcRelationship rel in rootRels.All)
        {
            if (rel.Type.Equals(officeDocumentRelationshipType, StringComparison.Ordinal) && !rel.TargetModeExternal)
                return rel.Target;
        }

        if (!string.IsNullOrEmpty(fallbackPartPath) && FindEntry(archive, fallbackPartPath) is not null)
            return fallbackPartPath;

        return null;
    }
}
