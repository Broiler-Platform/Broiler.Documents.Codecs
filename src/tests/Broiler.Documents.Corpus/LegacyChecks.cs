using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Broiler.Documents.Doc.Tests;
using Broiler.Documents.Xls.Tests;

namespace Broiler.Documents.Corpus;

internal static class LegacyChecks
{
    internal static async Task<IReadOnlyList<CheckResult>> RunAsync(BroilerDocTool tool, string workspace)
    {
        var results = new List<CheckResult>();
        var word = new DocFixture(0x10c, tableOne: true);
        word.Segment(3000, "Legacy paragraph Ω\r");
        var partial = new DocFixture();
        partial.Segment(3000, "Usable body\rOmitted note\r");
        byte[] spreadsheet = BiffFixture.File([], [
            new("Summary", [BiffFixture.Label(0, 0, "Workbook"), BiffFixture.Number(0, 1, 42)]),
            new("Data", [BiffFixture.Label(0, 0, "Selected sheet"), BiffFixture.BoolErr(0, 1, 1)]),
        ], cfbVersion: 4);

        ToolRun formats = await tool.RunAsync("formats", "--json");
        JsonElement? listed = formats.Json();
        Require("formats", formats, listed is JsonElement formatJson && new[] { "DOC", "XLS" }.All(name =>
            formatJson.GetProperty("formats").EnumerateArray().Any(row => row.GetProperty("name").GetString() == name
                && row.GetProperty("canRead").GetBoolean() && row.GetProperty("canWrite").GetBoolean())));

        foreach (var (format, bytes, fake, sample, modern) in new[]
        {
            ("DOC", word.Build(), ".xlsx", "Legacy paragraph Ω", new[] { "docx", "odt" }),
            ("XLS", spreadsheet, ".docx", "Workbook", new[] { "xlsx", "ods" }),
        })
        {
            string path = Path.Combine(workspace, "legacy-" + format + fake);
            await File.WriteAllBytesAsync(path, bytes);

            ToolRun probe = await tool.RunAsync("probe", path, "--json");
            Require(format + "/probe", probe, probe.ExitCode == 0 && Property(probe, "selected") == format);
            ToolRun piped = await tool.RunAsync(["dump", "-", "--quiet"], bytes);
            Require(format + "/stdin", piped, piped.ExitCode == 0 && piped.StandardOutput.Contains(sample, StringComparison.Ordinal));
            ToolRun explicitRead = await tool.RunAsync("dump", path, "--from", format, "--quiet");
            Require(format + "/explicit", explicitRead, explicitRead.ExitCode == 0 && explicitRead.StandardOutput.Contains(sample, StringComparison.Ordinal));
            ToolRun mismatch = await tool.RunAsync("dump", path, "--from", format == "DOC" ? "xls" : "doc", "--json");
            Require(format + "/mismatch", mismatch, mismatch.ExitCode == 3 && HasDiagnostic(mismatch, "legacy-office.format.mismatch"));

            foreach (string output in modern)
            {
                string destination = Path.Combine(workspace, "legacy-result." + output);
                ToolRun conversion = await tool.RunAsync("convert", path, "--out", destination, "--json");
                ToolRun check = await tool.RunAsync("dump", destination, "--quiet");
                Require(format + "/convert-" + output, conversion, conversion.ExitCode == 0 && Property(conversion, "sourceFormat") == format
                    && check.ExitCode == 0 && check.StandardOutput.Contains(sample, StringComparison.Ordinal));
            }

            string image = Path.Combine(workspace, "legacy-" + format + "-{page}.png");
            ToolRun render = await tool.RunAsync("render", path, "--out", image, "--dpi", "36", "--json");
            Require(format + "/render", render, render.ExitCode == 0
                && Directory.EnumerateFiles(workspace, "legacy-" + format + "-*.png").Any());

            string legacyOutput = Path.Combine(workspace, "legacy-verified." + format.ToLowerInvariant());
            await File.WriteAllTextAsync(legacyOutput, "original");
            ToolRun exported = await tool.RunAsync("convert", path, "--out", legacyOutput, "--allow-partial", "--json");
            ToolRun reread = await tool.RunAsync("dump", legacyOutput, "--quiet");
            Require(format + "/export", exported, exported.ExitCode == 0 && Property(exported, "destinationState") == "Committed"
                && reread.ExitCode == 0 && reread.StandardOutput.Contains(sample, StringComparison.Ordinal));

            if (format == "XLS")
                foreach (string sheet in new[] { "Data", "1" })
                {
                    ToolRun selected = await tool.RunAsync("dump", path, "--sheet", sheet, "--quiet");
                    Require("XLS/sheet-" + sheet, selected, selected.ExitCode == 0
                        && selected.StandardOutput.Contains("Selected sheet", StringComparison.Ordinal)
                        && !selected.StandardOutput.Contains("Workbook", StringComparison.Ordinal));
                }
        }

        string partialPath = Path.Combine(workspace, "legacy-partial.doc");
        string protectedOutput = Path.Combine(workspace, "legacy-partial-output.rtf");
        await File.WriteAllBytesAsync(partialPath, partial.Build(endnoteLength: 13));
        await File.WriteAllTextAsync(protectedOutput, "original");
        ToolRun refusedPartial = await tool.RunAsync("convert", partialPath, "--out", protectedOutput, "--json");
        Require("partial/file", refusedPartial, refusedPartial.ExitCode == 3 && Property(refusedPartial, "sourceStatus") == "partial"
            && HasDiagnostic(refusedPartial, "doc.stories.omitted") && await File.ReadAllTextAsync(protectedOutput) == "original");
        ToolRun refusedPipe = await tool.RunAsync("convert", partialPath, "--out", "-", "--to", "rtf", "--quiet");
        Require("partial/stdout", refusedPipe, refusedPipe.ExitCode == 3 && refusedPipe.StandardOutput.Length == 0);
        ToolRun accepted = await tool.RunAsync("convert", partialPath, "--out", protectedOutput, "--allow-partial", "--json");
        Require("partial/approved", accepted, accepted.ExitCode == 0 && Property(accepted, "sourceStatus") == "partial"
            && (await File.ReadAllTextAsync(protectedOutput)).Contains("Usable body", StringComparison.Ordinal));
        ToolRun acceptedPipe = await tool.RunAsync("convert", partialPath, "--out", "-", "--to", "rtf", "--allow-partial", "--quiet");
        Require("partial/approved-stdout", acceptedPipe, acceptedPipe.ExitCode == 0
            && acceptedPipe.StandardOutput.StartsWith("{\\rtf", StringComparison.Ordinal)
            && acceptedPipe.StandardOutput.Contains("Usable body", StringComparison.Ordinal)
            && acceptedPipe.StandardError.Contains("doc.stories.omitted", StringComparison.Ordinal));

        string styled = Path.Combine(workspace, "legacy-export-source.html");
        string stagedPath = Path.Combine(workspace, "protected-export.doc");
        await File.WriteAllTextAsync(styled, "<html><body><p><span style='background-color:#ff0000'>Body</span></p></body></html>");
        await File.WriteAllTextAsync(stagedPath, "original");
        ToolRun refusedExport = await tool.RunAsync("convert", styled, "--out", stagedPath, "--json");
        Require("export/partial-refused", refusedExport, refusedExport.ExitCode == 4
            && Property(refusedExport, "destinationState") == "NotStarted" && await File.ReadAllTextAsync(stagedPath) == "original");
        ToolRun acceptedExport = await tool.RunAsync("convert", styled, "--out", stagedPath, "--allow-partial", "--json");
        Require("export/partial-approved", acceptedExport, acceptedExport.ExitCode == 0
            && Property(acceptedExport, "destinationState") == "Committed" && Property(acceptedExport, "destinationStatus") == "partial");
        await File.WriteAllTextAsync(styled, "<html><body><p>Outside sheet</p><table><tr><td>Cell</td></tr></table></body></html>");
        stagedPath = Path.Combine(workspace, "protected-export.xls");
        await File.WriteAllTextAsync(stagedPath, "original");
        ToolRun rejectedExport = await tool.RunAsync("convert", styled, "--out", stagedPath, "--allow-partial", "--json");
        Require("export/content-refused", rejectedExport, rejectedExport.ExitCode == 4
            && Property(rejectedExport, "destinationState") == "NotStarted" && await File.ReadAllTextAsync(stagedPath) == "original");

        return results;

        void Require(string id, ToolRun run, bool pass) => results.Add(pass
            ? CheckResult.Pass("legacy", id)
            : CheckResult.Fail("legacy", id, $"Unexpected result (exit {run.ExitCode}): {run.StandardError}", run.CommandLine()));
    }

    private static string? Property(ToolRun run, string name) =>
        run.Json() is JsonElement json && json.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static bool HasDiagnostic(ToolRun run, string code) =>
        run.Json() is JsonElement json && json.TryGetProperty("readDiagnostics", out JsonElement diagnostics)
            && diagnostics.EnumerateArray().Any(item => item.GetProperty("code").GetString() == code);
}
