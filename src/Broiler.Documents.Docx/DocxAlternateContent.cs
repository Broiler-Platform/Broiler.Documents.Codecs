using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Broiler.Documents.Docx;

/// <summary>
/// Chooses the branch of an <c>mc:AlternateContent</c> block this reader reads.
/// </summary>
internal static class DocxAlternateContent
{
    /// <summary>
    /// The drawing canvas namespace (<c>wpc:wpc</c>). The reader does not lay out
    /// a canvas: it would find the first text box inside it and lose the rest.
    /// </summary>
    internal static readonly XNamespace WordCanvas = "http://schemas.microsoft.com/office/word/2010/wordprocessingCanvas";

    private static readonly HashSet<string> SupportedNamespaceUris = new(StringComparer.Ordinal)
    {
        DocxNamespaces.Wordprocessing.NamespaceName,
        "http://purl.oclc.org/ooxml/wordprocessingml/main",
        DocxNamespaces.Drawing.NamespaceName,
        "http://purl.oclc.org/ooxml/drawingml/main",
        DocxNamespaces.WordDrawing.NamespaceName,
        "http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing",
        DocxNamespaces.Picture.NamespaceName,
        "http://purl.oclc.org/ooxml/drawingml/picture",
        DocxNamespaces.DrawingChart.NamespaceName,
        "http://purl.oclc.org/ooxml/drawingml/chart",
        "http://schemas.openxmlformats.org/drawingml/2006/diagram",
        "http://purl.oclc.org/ooxml/drawingml/diagram",
        DocxNamespaces.Vml.NamespaceName,
        DocxNamespaces.VmlWord.NamespaceName,
        "urn:schemas-microsoft-com:office:office",
        DocxNamespaces.WordShape.NamespaceName,
        DocxNamespaces.WordGroup.NamespaceName,
        "http://schemas.microsoft.com/office/word/2010/wordprocessingDrawing",
        "http://schemas.microsoft.com/office/word/2010/wordml",
        "http://schemas.microsoft.com/office/word/2012/wordml",
        "http://schemas.microsoft.com/office/drawing/2010/main",
    };

    private static readonly HashSet<string> SupportedUnboundPrefixes = new(StringComparer.Ordinal)
    {
        "w", "wp", "wp14", "wps", "wpg", "w14", "w15", "a", "a14", "pic", "c", "dgm", "v", "o", "w10",
    };

    /// <summary>
    /// The first <c>mc:Choice</c> whose <c>Requires</c> names only namespaces this
    /// reader supports, otherwise the <c>mc:Fallback</c> (ECMA-376 part 3, §10.2.1).
    /// Drawing canvas (<c>wpc</c>) is accepted only when no fallback exists so Word's
    /// VML twin in <c>mc:Fallback</c> is preferred whenever present.
    /// </summary>
    internal static XElement? Branch(XElement alternate)
    {
        XElement? fallback = alternate.Element(DocxNamespaces.MarkupCompatibility + "Fallback");
        bool hasFallback = fallback is not null;
        foreach (XElement choice in alternate.Elements(DocxNamespaces.MarkupCompatibility + "Choice"))
        {
            if (IsChoiceSupported(choice, hasFallback))
                return choice;
        }

        return fallback;
    }

    private static bool IsChoiceSupported(XElement choice, bool hasFallback)
    {
        string? requires = (string?)choice.Attribute("Requires");
        if (string.IsNullOrWhiteSpace(requires))
            return true;

        foreach (string prefix in requires.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            XNamespace? ns = choice.GetNamespaceOfPrefix(prefix);
            if (ns is not null)
            {
                if (ns == WordCanvas)
                {
                    if (hasFallback)
                        return false;
                    continue;
                }

                if (!SupportedNamespaceUris.Contains(ns.NamespaceName))
                    return false;
            }
            else if (prefix == "wpc")
            {
                if (hasFallback)
                    return false;
            }
            else if (!SupportedUnboundPrefixes.Contains(prefix))
            {
                return false;
            }
        }

        return true;
    }
}
