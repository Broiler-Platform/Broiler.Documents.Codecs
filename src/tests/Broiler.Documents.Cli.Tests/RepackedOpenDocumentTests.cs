using System;
using System.IO;
using System.IO.Compression;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.TestSupport;
using Xunit;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// The ODT and the ODS codec look at the same package parts, so which of them
/// reads a package that a ZIP tool wrote again shows only with both composed.
/// </summary>
public sealed class RepackedOpenDocumentTests : IDisposable
{
    private readonly CliHarness _cli = new();

    public void Dispose() => _cli.Dispose();

    [Theory]
    [InlineData("ods", OdfLabel.First, false)]
    [InlineData("ods", OdfLabel.Last, false)]
    [InlineData("ods", OdfLabel.None, false)]
    [InlineData("ods", OdfLabel.First, true)]
    [InlineData("odt", OdfLabel.First, false)]
    [InlineData("odt", OdfLabel.Last, false)]
    [InlineData("odt", OdfLabel.None, false)]
    [InlineData("odt", OdfLabel.First, true)]
    public void A_Repacked_Package_Converts_With_Its_Content(string format, OdfLabel label, bool streamed)
    {
        string csv = _cli.Path("source.csv");
        string original = _cli.Path("original." + format);
        File.WriteAllText(csv, "Alpha,Beta\nGamma,Delta\n");
        CliHarness.RunExpecting(ExitCode.Ok, "convert", csv, "--out", original);

        // No extension, so that only the package says what it is.
        string repacked = _cli.Path("repacked");
        File.WriteAllBytes(repacked, OdfRepacker.Repack(
            File.ReadAllBytes(original), CompressionLevel.Optimal, label, streamed));

        string info = CliHarness.RunExpecting(ExitCode.Ok, "info", repacked).Output;
        string saved = _cli.Path("saved.csv");
        CliHarness.RunExpecting(ExitCode.Ok, "convert", repacked, "--out", saved);

        Assert.Contains(format.ToUpperInvariant() + " (", info, StringComparison.Ordinal);
        Assert.Contains("Gamma,Delta", File.ReadAllText(saved), StringComparison.Ordinal);
    }
}
