namespace Broiler.Documents.Codecs.Tests;

/// <summary>
/// Guards PDF roadmap §11.3's chosen font path: a writer takes fonts from the
/// caller's configured set or from nowhere.
/// </summary>
public sealed class PdfFontProvisioningTests
{
    /// <summary>
    /// The types that find fonts on the machine running the conversion. Correct
    /// for drawing on a screen; forbidden for deciding what goes into a file.
    /// </summary>
    private static readonly string[] AmbientDiscovery =
    [
        "BSystemFonts",
        "InstalledFontScan",
        "BSystemFontFiles",
        "FallbackSystemFont",
    ];

    [Fact]
    public void The_Writer_Never_Reaches_For_A_Font_The_Machine_Happens_To_Have()
    {
        // §11.3 forbids ambient selection for export and forbids substituting an
        // OS font for one that cannot be embedded. Both are true today only
        // because no export path looks for a font at all, which is a fact about
        // the code rather than a rule anything enforced — so this enforces it.
        //
        // The failure it prevents is silent: a document exported on a machine
        // with a font and one without it would differ, and nothing would say so.
        string writing = Path.Combine(
            PdfGuardRoots.Component, "src", "Broiler.Documents.Pdf", "Writing");

        var offenders = Directory
            .EnumerateFiles(writing, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: path, Text: File.ReadAllText(path)))
            .SelectMany(file => AmbientDiscovery
                .Where(type => file.Text.Contains(type, StringComparison.Ordinal))
                .Select(type => Path.GetFileName(file.Path) + " mentions " + type))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(offenders);
    }
}
