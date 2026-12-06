using System.Text.Json;
using System.Text.RegularExpressions;

namespace Broiler.Documents.Codecs.Tests;

/// <summary>
/// Guards the PDF Phase 0 reset. These tests intentionally protect architecture
/// and governance only; they do not imply that PDF parsing or writing exists.
/// </summary>
/// <remarks>
/// Two roots are in play. Everything this component owns - its docs, its
/// registers, its own source - is checked against <see cref="PdfGuardRoots.Component"/>
/// and always runs. The one guard that reaches into an application head is
/// checked against <see cref="PdfGuardRoots.Aggregate"/> and skips when this
/// repository is built standalone, because the head simply is not there to
/// inspect; see <see cref="PdfGuardRoots"/>.
/// </remarks>
public sealed partial class PdfPhaseZeroGuardTests
{
    /// <summary>
    /// Shared source trees inside this repository. Core assemblies (Broiler.Documents
    /// and Broiler.Documents.Model) live in the Core repository and are checked through
    /// their public assemblies below.
    /// </summary>
    private static readonly string[] SharedSourceRoots =
    [
        "src/Shared",
    ];

    [Fact]
    public void Cli_Has_No_Legacy_External_Pdf_Process_Surface()
    {
        // The command line this guards moved into this repository as
        // Broiler.Documents.Cli, and the guard did not move with it: it kept
        // reading `src/Broiler.Cli/Program.cs` in the aggregate, a path that then
        // existed nowhere. It was skipped rather than failing only because the
        // aggregate detector was broken too. Pointed at the CLI that exists, it
        // needs no aggregate at all and runs everywhere.
        string root = PdfGuardRoots.Component;

        string program = string.Concat(Directory
            .EnumerateFiles(Path.Combine(root, "src", "Broiler.Documents.Cli"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !PdfGuardRoots.IsBuildOutput(path))
            .Select(File.ReadAllText));

        string[] retiredTokens =
        [
            "--convert-pdf",
            "--preserve-layout",
            "BROILER_PDF_APP",
            "PdfConverterProcessRunner",
            "Broiler.Pdf",
        ];

        Assert.All(retiredTokens, token => Assert.DoesNotContain(token, program, StringComparison.OrdinalIgnoreCase));

        // The converter's own test file, wherever it might reappear.
        Assert.Empty(Directory
            .EnumerateFiles(Path.Combine(root, "src"), "PdfToWordConverterTests.cs", SearchOption.AllDirectories)
            .Where(path => !PdfGuardRoots.IsBuildOutput(path))
            .ToArray());
    }

    [Fact]
    public void Shared_Components_Do_Not_Expose_Pdf_Specific_Types_Or_Namespaces()
    {
        string root = PdfGuardRoots.Component;
        var violations = new List<string>();
        var pdfType = MyRegex();

        foreach (string relativeRoot in SharedSourceRoots)
        {
            string sourceRoot = Path.Combine(root, relativeRoot);

            Assert.True(Directory.Exists(sourceRoot),
                $"Shared source root '{relativeRoot}' is missing.");

            foreach (string file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
                         .Where(path => !PdfGuardRoots.IsBuildOutput(path)))
            {
                string source = File.ReadAllText(file);
                if (source.Contains("namespace Broiler.Documents.Pdf", StringComparison.Ordinal) ||
                    pdfType.IsMatch(source))
                    violations.Add(Path.GetRelativePath(root, file));
            }

            foreach (string project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
            {
                if (File.ReadAllText(project).Contains("Broiler.Documents.Pdf", StringComparison.OrdinalIgnoreCase))
                    violations.Add(Path.GetRelativePath(root, project));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Shared_Packages_Do_Not_Expose_Pdf_Specific_Types_Or_References()
    {
        System.Reflection.Assembly[] assemblies =
        [
            typeof(DocumentCodec).Assembly,
            typeof(RichTextDocument).Assembly,
            typeof(Graphics.Color.BColor).Assembly,
            System.Reflection.Assembly.Load("Broiler.Media.Image"),
        ];
        foreach (var assembly in assemblies)
        {
            Assert.DoesNotContain(assembly.GetExportedTypes(), type =>
                Regex.IsMatch(type.Name, @"^Pdf[A-Z]", RegexOptions.CultureInvariant) ||
                (type.Namespace?.StartsWith("Broiler.Documents.Pdf", StringComparison.Ordinal) ?? false));
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
                reference.Name?.StartsWith("Broiler.Documents.Pdf", StringComparison.Ordinal) ?? false);
        }
    }

    [GeneratedRegex(@"\b(?:class|record|struct|interface|enum)\s+Pdf[A-Z]", RegexOptions.CultureInvariant)]
    private static partial Regex MyRegex();
}
