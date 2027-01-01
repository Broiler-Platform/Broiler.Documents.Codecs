using System.Text.Json;
using Broiler.Documents.Corpus;
using Broiler.Documents.Office;

namespace Broiler.Documents.Office.Tests;

/// <summary>Re-saves into another format: which documents, held to what, and against which list.</summary>
public sealed class CrossReSaveTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "office-cross-resave-tests", Guid.NewGuid().ToString("N"));
    private readonly string _corpus;
    private readonly string _repository;

    public CrossReSaveTests()
    {
        _corpus = Directory.CreateDirectory(Path.Combine(_directory, "corpus")).FullName;
        _repository = Path.Combine(_directory, "repository");
        string controls = Directory.CreateDirectory(Path.Combine(_repository, "tests", "office")).FullName;
        foreach (string file in new[] { "extras-crash-regressions.json", "resave-known-rejections.json" })
            File.Copy(Path.Combine(RepositoryRoot(), "tests", "office", file), Path.Combine(controls, file));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_Conversion_Names_Two_Formats_And_Its_Own_List()
    {
        Program.Options options = Program.Options.Parse(["--resave", "--resave-from", "ODT", "--resave-to", "docx"]);
        Assert.Equal(new ReSaveConversion("odt", "docx"), options.Conversion);
        Assert.Equal(Path.Combine("root", "tests", "office", "resave-cross", "odt-to-docx.txt"),
            ReSaveConformance.DefaultFailedPath("root", options.Conversion));
        Assert.Null(Program.Options.Parse(["--resave"]).Conversion);
    }

    [Fact]
    public void A_Committed_List_Names_Documents_Of_Its_Own_Source_Format()
    {
        // The lists come out of a run's artifact by hand, sixteen at a time.
        string[] lists = Directory.GetFiles(Path.Combine(RepositoryRoot(), "tests", "office", "resave-cross"), "*.txt");
        Assert.NotEmpty(lists);
        foreach (string list in lists)
        {
            string source = Path.GetFileName(list).Split("-to-")[0];
            Assert.All(FailedDocuments.Load(list), id => Assert.Equal(source, ExtrasConformance.FormatForExtension(id)));
        }
    }

    [Theory]
    [InlineData("--resave", "--resave-from", "odt")]
    [InlineData("--resave", "--resave-to", "docx")]
    [InlineData("--resave-from", "odt", "--resave-to", "docx")]
    [InlineData("--resave", "--resave-from", "odt", "--resave-to", "odt")]
    [InlineData("--resave", "--resave-from", "sxw", "--resave-to", "odt")]
    public void Half_A_Conversion_Or_An_Unknown_Source_Is_A_Usage_Error(params string[] arguments) =>
        Assert.Throws<ArgumentException>(() => Program.Options.Parse(arguments));

    [Theory]
    [InlineData("ODT", "ODT", "normalized-roundtrip", true, "")]
    [InlineData("ODT", "DOCX", "cross-format", true, "--allow-rounding")]
    [InlineData("XLSX", "ODS", "cross-format", true, "--allow-rounding --ignore-empty")]
    [InlineData("XLSX", "ODT", "cross-format", false, "--allow-rounding --ignore-empty --ignore-formulas")]
    [InlineData("DOCX", "XLSX", "cross-format-content", false, "--content-only")]
    [InlineData("ODS", "CSV", "cross-format-content", false, "--content-only")]
    [InlineData("DOCX", "Markdown", "cross-format-content", false, "--content-only")]
    public void What_A_Re_Save_Is_Held_To_Depends_On_What_The_Target_Can_Hold(
        string source, string target, string policy, bool pages, string arguments)
    {
        ReSaveCriterion criterion = ReSaveCriterion.For(source, target);
        Assert.Equal((policy, pages, arguments), (criterion.Policy, criterion.Pages, string.Join(' ', criterion.Arguments)));
    }

    [Fact]
    public async Task A_Conversion_Takes_Its_Source_Format_And_Allows_Only_Rounding()
    {
        Write("rounded.fodt", Spaced("0.353cm")); // 10.006 points, 10 in a DOCX
        Write("other.html", "<p>not an ODT</p>");

        (int exit, JsonElement report, string markdown) = await RunAsync("odt", "docx");

        Assert.Equal(0, exit);
        Assert.Equal("cross-format-render-v1", report.GetProperty("comparisonPolicy").GetString());
        Assert.Equal(("odt", "docx"), (report.GetProperty("from").GetString(), report.GetProperty("to").GetString()));
        JsonElement reading = Assert.Single(report.GetProperty("resaves").EnumerateArray());
        Assert.Equal("rounded.fodt", reading.GetProperty("id").GetString());
        Assert.Equal(("ODT", "DOCX"), (reading.GetProperty("format").GetString(), reading.GetProperty("target").GetString()));
        JsonElement result = reading.GetProperty("roundtrip").GetProperty("results")[0];
        Assert.EndsWith(".docx", result.GetProperty("keptAt").GetString());
        Assert.Equal(1, result.GetProperty("render").GetProperty("beforePageCount").GetInt32());
        Assert.Contains("# Office re-save conformance: ODT to DOCX", markdown);
    }

    [Fact]
    public async Task A_Text_Document_Saved_As_A_Spreadsheet_Is_Held_To_Its_Content()
    {
        Write("report.html", "<p>Before</p><p></p><table><tr><td>Name</td><td>Value</td></tr></table><p>After</p>");

        // Images are on by default. A page of paragraphs and a sheet do not look alike.
        (int exit, JsonElement report, _) = await RunAsync("html", "xlsx");

        Assert.Equal(0, exit);
        Assert.Equal("cross-format-content-v1", report.GetProperty("comparisonPolicy").GetString());
        Assert.False(report.GetProperty("renderEnabled").GetBoolean());
        JsonElement result = report.GetProperty("resaves")[0].GetProperty("roundtrip").GetProperty("results")[0];
        Assert.False(result.TryGetProperty("render", out _));
    }

    [Fact]
    public async Task New_Failures_And_Fixed_Ones_Are_Told_Apart_From_Known_Ones()
    {
        // No spreadsheet codec here holds a picture, so one that had to be dropped
        // fails and plain text passes.
        const string picture = "<p>a<img src=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAACCAIAAADwyuo0AAAAEElEQVQI12P8z4AATEhsBgAZNQED0EYliAAAAABJRU5ErkJggg==\"></p>";
        Write("known.html", picture);
        Write("new.html", picture);
        Write("fixed.html", "<p>plain</p>");
        string list = ReSaveConformance.DefaultFailedPath(_repository, new ReSaveConversion("html", "xlsx"));
        FailedDocuments.Save(list, ["known.html", "fixed.html"]);
        FailedDocuments.Save(ReSaveConformance.DefaultFailedPath(_repository), ["same-format.odt"]);

        (int exit, JsonElement report, string markdown) = await RunAsync("html", "xlsx");

        Assert.Equal(2, exit);
        Assert.Equal(["new.html"], report.GetProperty("newFailures").EnumerateArray().Select(id => id.GetString()));
        Assert.Equal(["fixed.html"], report.GetProperty("nowPassing").EnumerateArray().Select(id => id.GetString()));
        JsonElement common = Assert.Single(report.GetProperty("commonDifferences").EnumerateArray());
        Assert.Equal(2, common.GetProperty("samples").GetInt32());
        Assert.Contains("image present only on the left", common.GetProperty("text").GetString());
        Assert.Contains("not in the tracked list: 1. `new.html`", markdown);
        Assert.Contains("not failing any more: 1. `fixed.html`", markdown);

        // A complete run rewrites its own list and no other.
        Assert.Equal(["known.html", "new.html"], FailedDocuments.Load(list));
        Assert.Equal(["same-format.odt"], FailedDocuments.Load(ReSaveConformance.DefaultFailedPath(_repository)));

        // An incremental run rechecks that list, so nothing in it is new.
        (_, JsonElement again, _) = await RunAsync("html", "xlsx", "--incremental");
        Assert.Equal(2, again.GetProperty("failed").GetInt32());
        Assert.Empty(again.GetProperty("newFailures").EnumerateArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("--incremental")]
    public async Task Without_Images_Nothing_Is_Taken_Off_A_List(string selection)
    {
        // Nothing but its pages might be wrong with a listed document, and nobody looked.
        Write("listed.fodt", Spaced("0cm"));
        string list = ReSaveConformance.DefaultFailedPath(_repository, new ReSaveConversion("odt", "docx"));
        FailedDocuments.Save(list, ["listed.fodt"]);
        string[] arguments = selection.Length == 0 ? [] : [selection];

        (_, JsonElement report, _) = await RunAsync("odt", "docx", [.. arguments, "--no-resave-render"]);
        Assert.Equal(1, report.GetProperty("passed").GetInt32());
        Assert.Empty(report.GetProperty("nowPassing").EnumerateArray());
        Assert.Equal(["listed.fodt"], FailedDocuments.Load(list));

        (_, report, _) = await RunAsync("odt", "docx", arguments);
        Assert.Equal(["listed.fodt"], report.GetProperty("nowPassing").EnumerateArray().Select(id => id.GetString()));
        Assert.Empty(FailedDocuments.Load(list));
    }

    [Fact]
    public async Task A_Document_Already_In_The_Target_Format_Is_Left_To_The_Same_Format_Run()
    {
        string odt = Path.Combine(_directory, "source.odt");
        Write("source.fodt", Spaced("0cm"));
        ToolRun written = await Tool().RunAsync(["convert", Path.Combine(_corpus, "source.fodt"), "--out", odt, "--quiet"]);
        Assert.Equal(0, written.ExitCode);
        File.Move(odt, Path.Combine(_corpus, "misnamed.docx"));

        (int exit, JsonElement report, _) = await RunAsync("docx", "odt");

        Assert.Equal(0, exit);
        Assert.Equal(1, report.GetProperty("skipped").GetInt32());
        Assert.Equal("same-format", report.GetProperty("resaves")[0].GetProperty("category").GetString());
    }

    [Fact]
    public async Task A_Crash_Regression_Input_Is_Converted_Without_Comparing_It()
    {
        Write("ofz64109-1.fodt", "<broken xml");

        (int exit, JsonElement report, _) = await RunAsync("odt", "docx");

        Assert.Equal(0, exit);
        JsonElement reading = Assert.Single(report.GetProperty("resaves").EnumerateArray());
        Assert.Equal("crash-regression", reading.GetProperty("category").GetString());
        Assert.Equal("passed", report.GetProperty("checks")[0].GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData("pdf")] // read and never written
    [InlineData("sxw")]
    public async Task A_Target_The_Tool_Does_Not_Write_Stops_The_Run(string target) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync("odt", target));

    [Theory]
    [InlineData("spacing after 10.006 vs 0", "spacing after # vs #")]
    [InlineData("column AB width 64.006 vs 63", "column width # vs #")]
    [InlineData("paragraph only in the left document: \"\"", "paragraph only in the left document (empty)")]
    [InlineData("paragraph only in the left document: \"He said \"hi\" 3 times\"", "paragraph only in the left document")]
    [InlineData("text differs: \"2,345\" vs \"2345\"", "text differs")]
    [InlineData("cell value present only on right: \"x\"", "cell value present only on right")]
    [InlineData("formatting differs from character 12: font family default vs \"Calibri\"",
        "formatting differs from character #: font family default vs \"...\"")]
    [InlineData("formatting differs from character 5: note content differs (text differs: \"a\" vs \"b\")",
        "formatting differs from character #: note content differs (text differs)")]
    public void A_Difference_Is_Counted_Without_What_Belongs_To_One_Document(string detail, string general) =>
        Assert.Equal(general, ReSaveConformance.Generalize(detail));

    [Fact]
    public void A_Difference_Counts_Each_Document_Once_And_Says_When_The_Writer_Mentioned_Nothing()
    {
        static ReSaveReading Reading(string id, string severity, params string[] details) => new(id, "model-difference",
            CheckResult.Fail("resave", "resave/" + id, "changed"), Roundtrip: JsonSerializer.SerializeToElement(new
            {
                results = new[] { new {
                    writeDiagnostics = new[] { new { severity, code = "docx.something" } },
                    // Heard only here, where the new file is read back.
                    readDiagnostics = new[] { new { severity = "warning", code = "docx.table.rowheight" } },
                    comparison = new { differences = details.Select(detail => new { kind = "x", detail }) },
                } },
            }));

        IReadOnlyList<ReSaveDifference> common = ReSaveConformance.CommonDifferences([
            Reading("a.odt", "info", "spacing after 1 vs 2", "spacing after 3 vs 4"),
            Reading("b.odt", "warning", "spacing after 5 vs 6", "keep with next True vs False"),
            new("c.odt", "model-equal", CheckResult.Pass("resave", "resave/c.odt")),
        ]);

        Assert.Equal(
            [new ReSaveDifference("spacing after # vs #", 2, 1, "a.odt"),
             new ReSaveDifference("keep with next True vs False", 1, 0, "b.odt")],
            common);
    }

    [Theory]
    [InlineData(1, 2, 100, false, false, "images: number of pages")]
    [InlineData(1, 1, 100, false, false, "images: a page below the threshold")]
    [InlineData(1, 1, 0, true, false, "images: size of a page")]
    [InlineData(1, 1, 0, false, true, "images: more pages than --max-pages")]
    [InlineData(1, 1, 20, false, false, null)]
    public void A_Page_Is_Counted_By_What_Made_It_Fail(
        int before, int after, int different, bool sizeDiffers, bool truncated, string? cause)
    {
        ReSaveReading reading = new("a.odt", "model-difference", CheckResult.Fail("resave", "resave/a.odt", "changed"),
            Roundtrip: JsonSerializer.SerializeToElement(new
            {
                results = new[] { new {
                    comparison = new { differences = Array.Empty<object>() },
                    render = new { beforePageCount = before, afterPageCount = after, beforeTruncated = truncated, afterTruncated = false,
                        pages = new[] { new { page = 1, comparedPixels = 100, differingPixels = different, sizeDiffers } } },
                } },
            }));

        Assert.Equal(cause is null ? [] : [cause],
            ReSaveConformance.CommonDifferences([reading], threshold: 80).Select(difference => difference.Text));
    }

    private void Write(string name, string content) => File.WriteAllText(Path.Combine(_corpus, name), content);

    private async Task<(int Exit, JsonElement Report, string Markdown)> RunAsync(string from, string to, params string[] more)
    {
        string json = Path.Combine(_directory, "report.json"), markdown = Path.Combine(_directory, "report.md");
        Program.Options options = Program.Options.Parse(["--resave", "--resave-from", from, "--resave-to", to,
            "--extras-dir", _corpus, "--report", json, "--issue-out", markdown, "--dpi", "24", .. more]);
        int exit = await ReSaveConformance.RunAsync(options, Tool(), Path.Combine(_directory, "workspace"), _repository);
        using JsonDocument report = JsonDocument.Parse(File.ReadAllText(json));
        return (exit, report.RootElement.Clone(), File.ReadAllText(markdown));
    }

    private static BroilerDocTool Tool() => BroilerDocTool.Locate(RepositoryRoot(), null);

    private static string Spaced(string margin) =>
        "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
        "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" " +
        "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" " +
        "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" " +
        "office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.text\"><office:automatic-styles>" +
        "<style:style style:name=\"P\" style:family=\"paragraph\"><style:paragraph-properties fo:margin-bottom=\"" + margin +
        "\"/><style:text-properties fo:font-family=\"Arial\" fo:font-size=\"12pt\"/></style:style></office:automatic-styles><office:body><office:text><text:p text:style-name=\"P\">text</text:p>" +
        "</office:text></office:body></office:document>";

    private static string RepositoryRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Broiler.Documents.Codecs.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }
}
