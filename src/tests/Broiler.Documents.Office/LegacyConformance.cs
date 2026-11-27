using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Broiler.Documents.Corpus;

namespace Broiler.Documents.Office;

internal static class LegacyConformance
{
    internal static async Task<IReadOnlyList<CheckResult>> RunAsync(BroilerDocTool tool, LibreOfficeTool office,
        string workspace, Program.Options options, IReadOnlyList<string> families)
    {
        Directory.CreateDirectory(workspace);
        var results = new List<CheckResult>();
        int profile = 0;
        var tableReports = new Dictionary<string, JsonElement?>(StringComparer.Ordinal);
        string[] fonts = [.. FontPinning.Arguments(families, options.FontDirectories)];
        var evidence = new List<object>();
        var samples = new List<(string Id, string Format, string Input, string? SeedDigest, string Filter)>();
        if (options.ExtrasDirectory is string localDirectory)
        {
            foreach (string path in Directory.EnumerateFiles(localDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string format = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
                if (format is "doc" or "xls")
                    samples.Add((format + "-" + (samples.Count + 1), format, path, null, LibreOfficeTool.InputFilterFor(format)!));
            }
            if (samples.Count == 0)
                throw new InvalidDataException("The legacy input directory contains no DOC or XLS files.");
        }
        else
        {
            foreach (var (format, seedExtension, seed) in new[]
            {
                ("doc", "html", WriterSeed),
                ("xls", "fods", CalcSeed.Replace("{LONG_TEXT}", CalcLongText, StringComparison.Ordinal)),
            })
            {
                string source = Path.Combine(workspace, "legacy." + seedExtension);
                await File.WriteAllTextAsync(source, seed).ConfigureAwait(false);
                string filter = LibreOfficeTool.InputFilterFor(format)!;
                string? input = ConvertWithOffice(source, format + ":" + filter, "input-" + format, format + "/produce");
                if (input is not null)
                    samples.Add((format, format, input, Digest(source), filter));
            }
        }

        foreach (var (id, format, input, seedDigest, filter) in samples)
        {
            string sampleArea = Path.Combine(workspace, id);
            Directory.CreateDirectory(sampleArea);
            string[] destinations = format == "doc" ? ["docx", "odt"] : ["xlsx", "ods"];
            foreach (string destination in destinations)
            {
                string key = id + "/" + destination;
                string? reference = ConvertWithOffice(input, destination, Path.Combine(id, "reference-" + destination), key + "/reference");
                if (reference is null)
                    continue;

                string output = Path.Combine(sampleArea, "broiler." + destination);
                ToolRun convert = await tool.RunAsync("convert", input, "--out", output, "--allow-partial", "--json").ConfigureAwait(false);
                Check(key + "/convert", convert.ExitCode == 0 && File.Exists(output), convert.StandardError);
                if (convert.ExitCode != 0 || !File.Exists(output))
                    continue;

                if (format == "xls")
                {
                    string? expected = await Workbook(reference).ConfigureAwait(false);
                    string? actual = await Workbook(output).ConfigureAwait(false);
                    Check(key + "/workbook", expected is not null && expected == actual
                        && (seedDigest is null || HasCalcSeedValues(expected)),
                        $"Expected {expected}, observed {actual}.");
                    if (seedDigest is not null)
                    {
                        await CheckWorkbookLayout(reference, output, key + "/sheet-layout").ConfigureAwait(false);
                        await CheckOutline(input, output, key + "/outline").ConfigureAwait(false);
                    }
                }
                else
                {
                    ToolRun diff = await tool.RunAsync("compare", reference, output, "--mode", "document", "--ignore-inline-style",
                        "--ignore-paragraph-style", "--ignore-table-layout", "--json").ConfigureAwait(false);
                    Check(key + "/text-and-structure", diff.ExitCode == 0, diff.StandardOutput);
                    if (seedDigest is not null)
                        await CheckDocumentFidelity(reference, output, key + "/formatting").ConfigureAwait(false);
                    string? expected = await Layout(reference, Path.Combine(id, "reference-" + destination)).ConfigureAwait(false);
                    string? actual = await Layout(output, Path.Combine(id, "broiler-" + destination)).ConfigureAwait(false);
                    Check(key + "/pagination", expected is not null && expected == actual
                        && (seedDigest is null || expected.StartsWith("2/", StringComparison.Ordinal)),
                        $"Expected {expected}, observed {actual}.");
                }
                evidence.Add(new
                {
                    format, destination, filter, inputName = Path.GetFileName(input), seedSha256 = seedDigest, inputSha256 = Digest(input),
                    referenceSha256 = Digest(reference), outputSha256 = Digest(output), cli = convert.Json(),
                });

                if (seedDigest is not null)
                {
                    string binary = Path.Combine(sampleArea, "export-from-" + destination + "." + format);
                    ToolRun export = await tool.RunAsync("convert", reference, "--out", binary, "--allow-partial", "--json").ConfigureAwait(false);
                    bool exported = export.ExitCode == 0 && File.Exists(binary);
                    Check(key + "/export", exported, export.StandardError);
                    if (!exported)
                        continue;
                    string? reopened = ConvertWithOffice(binary, destination, Path.Combine(id, "reopen-" + destination), key + "/office-reopen");
                    if (reopened is null)
                        continue;
                    if (format == "xls")
                    {
                        string? original = await Workbook(reference).ConfigureAwait(false);
                        string? verified = await Workbook(reopened).ConfigureAwait(false);
                        Check(key + "/export-workbook", original is not null && original == verified && HasCalcSeedValues(original),
                            $"Expected {original}, observed {verified}.");
                        await CheckWorkbookLayout(reference, reopened, key + "/export-sheet-layout").ConfigureAwait(false);
                        await CheckOutline(reference, binary, key + "/export-outline").ConfigureAwait(false);
                        await CheckOutline(reference, reopened, key + "/office-outline").ConfigureAwait(false);
                    }
                    else
                    {
                        ToolRun diff = await tool.RunAsync("compare", reference, reopened, "--mode", "document", "--ignore-inline-style",
                            "--ignore-paragraph-style", "--ignore-table-layout", "--json").ConfigureAwait(false);
                        Check(key + "/export-text-and-structure", diff.ExitCode == 0, diff.StandardOutput);
                        await CheckDocumentFidelity(reference, reopened, key + "/export-formatting").ConfigureAwait(false);
                        string? original = await Layout(reference, Path.Combine(id, "reference-" + destination)).ConfigureAwait(false);
                        string? verified = await Layout(reopened, Path.Combine(id, "reopened-" + destination)).ConfigureAwait(false);
                        Check(key + "/export-pagination", original is not null && original == verified,
                            $"Expected {original}, observed {verified}.");
                    }
                    evidence.Add(new
                    {
                        format, source = destination, filter, exportSha256 = Digest(binary), reopenedSha256 = Digest(reopened), cli = export.Json(),
                    });
                }
            }
        }
        if (options.JsonReport is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.JsonReport))!);
            var report = new { libreOffice = office.Version, samples = evidence, checks = results };
            await File.WriteAllTextAsync(options.JsonReport, JsonSerializer.Serialize(report,
                new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(false);
        }
        return results;

        void Check(string name, bool passed, string detail) => results.Add(passed
            ? CheckResult.Pass("legacy-office", name) : CheckResult.Fail("legacy-office", name, detail));

        string? ConvertWithOffice(string path, string export, string folder, string key)
        {
            LibreOfficeRun run = office.Convert(path, export, Path.Combine(workspace, folder),
                Path.Combine(workspace, "profile-" + ++profile), options.LibreOfficeTimeout,
                LibreOfficeTool.InputFilterFor(Path.GetExtension(path)));
            string? expected = export.Contains(':', StringComparison.Ordinal) ? export[(export.IndexOf(':') + 1)..] : null;
            bool success = run.ExitCode == 0 && run.OutputPath is not null && run.FilterUsed is not null
                && (expected is null || expected == run.FilterUsed);
            Check(key, success, run.StandardOutput + run.StandardError);
            return success ? run.OutputPath : null;
        }

        async Task<string?> Workbook(string path)
        {
            if (await Tables(path).ConfigureAwait(false) is not JsonElement json)
                return null;
            var cells = json.GetProperty("tables").EnumerateArray().Select(sheet => new
            {
                name = sheet.GetProperty("name").GetString(),
                values = sheet.GetProperty("cells").EnumerateArray()
                    .Where(cell => !cell.GetProperty("isEmpty").GetBoolean() || cell.GetProperty("formula").ValueKind != JsonValueKind.Null)
                    .Select(cell => new
                    {
                        address = cell.GetProperty("coordinate").GetString(),
                        text = CompactText(cell.GetProperty("text").GetString()!),
                        formula = NormalizeFormula(cell.GetProperty("formula").GetString()),
                        type = cell.GetProperty("dataType").GetString(),
                        rowSpan = cell.GetProperty("rowSpan").GetInt32(),
                        columnSpan = cell.GetProperty("columnSpan").GetInt32(),
                    }),
            });
            return JsonSerializer.Serialize(cells);
        }

        async Task CheckWorkbookLayout(string reference, string actual, string key)
        {
            var expected = await Worksheet(reference).ConfigureAwait(false);
            var observed = await Worksheet(actual).ConfigureAwait(false);
            Check(key, expected is not null && observed is not null
                && expected.Value.FirstWidth is >= 58 and <= 66 && expected.Value.SecondWidth is >= 75 and <= 88
                && expected.Value.Height is >= 21 and <= 27
                && Math.Abs(expected.Value.FirstWidth - observed.Value.FirstWidth) <= 6
                && Math.Abs(expected.Value.SecondWidth - observed.Value.SecondWidth) <= 6
                && Math.Abs(expected.Value.Height - observed.Value.Height) <= 1,
                $"Expected width and height {expected}, observed {observed}.");
        }

        async Task<(double FirstWidth, double SecondWidth, double Height)?> Worksheet(string path)
        {
            if (await Tables(path).ConfigureAwait(false) is not JsonElement json)
                return null;
            JsonElement sheets = json.GetProperty("tables");
            if (sheets.GetArrayLength() == 0)
                return null;
            JsonElement sheet = sheets[0];
            JsonElement widths = sheet.GetProperty("layout").GetProperty("columnWidths");
            JsonElement worksheet = sheet.GetProperty("worksheet");
            JsonElement heights = worksheet.GetProperty("rowHeights");
            JsonElement date = sheet.GetProperty("cells").EnumerateArray()
                .FirstOrDefault(cell => cell.GetProperty("coordinate").GetString() == "A2");
            string? format = date.ValueKind == JsonValueKind.Object
                ? date.GetProperty("numberFormat").GetString()?.ToLowerInvariant() : null;
            if (widths.GetArrayLength() < 2 || heights.GetArrayLength() < 2
                || format is null || !format.Contains('y') || !format.Contains('m') || !format.Contains('d'))
                return null;
            return (widths[0].GetDouble(), widths[1].GetDouble(), heights[1].GetDouble());
        }

        async Task CheckOutline(string source, string destination, string key)
        {
            string? expected = Outline(await Tables(source).ConfigureAwait(false));
            string? actual = Outline(await Tables(destination).ConfigureAwait(false));
            Check(key, expected is not null && expected == actual,
                $"Expected worksheet summary directions {expected}, observed {actual}.");

            static string? Outline(JsonElement? report) => report is JsonElement table
                ? string.Join(", ", table.GetProperty("tables").EnumerateArray().Select(sheet =>
                {
                    JsonElement view = sheet.GetProperty("worksheet");
                    return $"{sheet.GetProperty("name").GetString()}:"
                        + $"{view.GetProperty("summaryRowsBelow").GetBoolean()}/{view.GetProperty("summaryColumnsRight").GetBoolean()}";
                })) : null;
        }

        async Task<JsonElement?> Tables(string path)
        {
            if (!tableReports.TryGetValue(path, out JsonElement? json))
            {
                ToolRun run = await tool.RunAsync("tables", path, "--cells", "--allow-partial", "--json").ConfigureAwait(false);
                json = run.ExitCode == 0 ? run.Json() : null;
                tableReports.Add(path, json);
            }
            return json;
        }

        async Task CheckDocumentFidelity(string reference, string actual, string key)
        {
            var expected = await DocumentFidelity(reference).ConfigureAwait(false);
            var observed = await DocumentFidelity(actual).ConfigureAwait(false);
            Check(key, expected is { Length: 2 } && observed is { Length: 2 }
                && expected.Zip(observed).All(widths => Math.Abs(widths.First - widths.Second) <= 1),
                $"Expected emphasis, hyperlink, list labels 4, 5 and 7 and table cells Alpha through Delta with widths "
                + $"{Widths(expected)}, observed {Widths(observed)}.");

            static string Widths(double[]? widths) => widths is null ? "an incomplete document" : string.Join(", ", widths);
        }

        async Task<double[]?> DocumentFidelity(string path)
        {
            ToolRun model = await tool.RunAsync("dump", path, "--as", "json", "--json").ConfigureAwait(false);
            ToolRun text = await tool.RunAsync("dump", path, "--as", "text", "--json").ConfigureAwait(false);
            ToolRun tables = await tool.RunAsync("tables", path, "--cells", "--json").ConfigureAwait(false);
            if (model.ExitCode != 0 || text.ExitCode != 0 || tables.ExitCode != 0
                || model.Json() is not JsonElement modelJson || text.Json() is not JsonElement textJson
                || tables.Json() is not JsonElement tableJson)
                return null;

            using var description = JsonDocument.Parse(modelJson.GetProperty("content").GetString()!);
            var runs = description.RootElement.GetProperty("paragraphs").EnumerateArray()
                .SelectMany(paragraph => paragraph.GetProperty("runs").EnumerateArray()).ToArray();
            string[] lines = textJson.GetProperty("content").GetString()!.Split('\n', StringSplitOptions.TrimEntries);
            JsonElement grids = tableJson.GetProperty("tables");
            if (!runs.Any(run => run.GetProperty("text").GetString()?.Trim() == "bold" && run.GetProperty("bold").GetBoolean())
                || !runs.Any(run => run.GetProperty("text").GetString()?.Trim() == "italic" && run.GetProperty("italic").GetBoolean())
                || !runs.Any(run => run.GetProperty("text").GetString()?.Trim() == "a link"
                    && run.GetProperty("link").GetString() == "https://example.org/")
                || !lines.Contains("4. First numbered item") || !lines.Contains("5. Second numbered item")
                || !lines.Contains("7. Restarted item")
                || grids.GetArrayLength() != 1 || grids[0].GetProperty("rowCount").GetInt32() != 2
                || grids[0].GetProperty("columnCount").GetInt32() != 2
                || !grids[0].GetProperty("cells").EnumerateArray().Select(cell => cell.GetProperty("text").GetString())
                    .SequenceEqual(new[] { "Alpha", "Beta", "Gamma", "Delta" }))
                return null;
            return grids[0].GetProperty("layout").GetProperty("columnWidths").EnumerateArray()
                .Select(width => width.GetDouble()).ToArray();
        }

        async Task<string?> Layout(string path, string name)
        {
            ToolRun run = await tool.RunAsync(["render", path, "--out", Path.Combine(workspace, name + "-{page}.png"),
                "--dpi", "36", "--json", .. fonts]).ConfigureAwait(false);
            if (run.ExitCode != 0 || run.Json() is not JsonElement root)
                return null;
            JsonElement render = root.GetProperty("render");
            JsonElement page = render.GetProperty("page");
            return render.GetProperty("layoutPageCount") + "/" + string.Join("/", new[]
            {
                "widthPoints", "heightPoints", "marginLeftPoints", "marginRightPoints", "marginTopPoints", "marginBottomPoints",
            }.Select(key => Math.Round(page.GetProperty(key).GetDouble(), 1)));
        }
    }

    private static bool HasCalcSeedValues(string workbook)
    {
        using var json = JsonDocument.Parse(workbook);
        JsonElement sheets = json.RootElement;
        if (sheets.GetArrayLength() != 2 || sheets[0].GetProperty("name").GetString() != "Summary"
            || sheets[1].GetProperty("name").GetString() != "Data")
            return false;
        return sheets[0].GetProperty("values").EnumerateArray().Any(cell =>
                cell.GetProperty("address").GetString() == "C1" && cell.GetProperty("text").GetString() == "44"
                && cell.GetProperty("formula").GetString() == "=B1+2")
            && sheets[0].GetProperty("values").EnumerateArray().Any(cell =>
                cell.GetProperty("address").GetString() == "B2" && cell.GetProperty("text").GetString() == "Merged"
                && cell.GetProperty("columnSpan").GetInt32() == 2)
            && sheets[0].GetProperty("values").EnumerateArray().Any(cell =>
                cell.GetProperty("address").GetString() == "A3"
                && cell.GetProperty("text").GetString() == CompactText(CalcLongText))
            && sheets[0].GetProperty("values").EnumerateArray().Any(cell =>
                cell.GetProperty("address").GetString() == "A2" && cell.GetProperty("text").GetString() == "2024-01-09"
                && cell.GetProperty("type").GetString() == "date")
            && sheets[1].GetProperty("values").EnumerateArray().Any(cell =>
                cell.GetProperty("address").GetString() == "A1" && cell.GetProperty("text").GetString() == "=literal è Ω"
                && cell.GetProperty("type").GetString() == "text" && cell.GetProperty("formula").ValueKind == JsonValueKind.Null);
    }

    // The reference and BIFF token rendering can differ by the redundant pair
    // around the one admitted binary expression in this fixture.
    private static string? NormalizeFormula(string? formula) =>
        formula == "=(B1+2)" ? "=B1+2" : formula;

    private static string CompactText(string text) =>
        text.Length <= 256 ? text : "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Digest(string path)
    {
        using FileStream input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private const string WriterSeed = """
        <html><head><meta charset="utf-8"><style>
        @page {size:landscape; margin:54pt} body {font:12pt 'Liberation Serif'}
        </style></head><body><h1>Legacy heading</h1><p>Ordinary <b>bold</b> and <i>italic</i> text with <a href="https://example.org/">a link</a>.</p>
        <ol start="4"><li>First numbered item</li><li>Second numbered item</li></ol>
        <table><tr><td>Alpha</td><td>Beta</td></tr><tr><td>Gamma</td><td>Delta</td></tr></table>
        <ol start="7"><li>Restarted item</li></ol>
        <p style="page-break-before:always">Second page</p></body></html>
        """;

    private static readonly string CalcLongText = string.Concat(Enumerable.Repeat("abΩ😀", 1800));

    private const string CalcSeed = """
        <?xml version="1.0" encoding="UTF-8"?>
        <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
          xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
          xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
          xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
          xmlns:number="urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0"
          xmlns:of="urn:oasis:names:tc:opendocument:xmlns:of:1.2" office:version="1.3"
          office:mimetype="application/vnd.oasis.opendocument.spreadsheet">
        <office:automatic-styles>
          <style:style style:name="Column" style:family="table-column">
            <style:table-column-properties style:column-width="64pt"/>
          </style:style>
          <style:style style:name="WideColumn" style:family="table-column">
            <style:table-column-properties style:column-width="84pt"/>
          </style:style>
          <style:style style:name="Row" style:family="table-row">
            <style:table-row-properties style:row-height="24pt" style:use-optimal-row-height="false"/>
          </style:style>
          <number:date-style style:name="Date">
            <number:year number:style="long"/><number:text>-</number:text>
            <number:month number:style="long"/><number:text>-</number:text><number:day number:style="long"/>
          </number:date-style>
          <style:style style:name="DateCell" style:family="table-cell" style:data-style-name="Date"/>
        </office:automatic-styles>
        <office:body><office:spreadsheet>
          <table:table table:name="Summary">
          <table:table-column table:style-name="Column"/>
          <table:table-column table:style-name="WideColumn" table:number-columns-repeated="2"/>
          <table:table-row>
            <table:table-cell office:value-type="string"><text:p>Workbook</text:p></table:table-cell>
            <table:table-cell office:value-type="float" office:value="42"><text:p>42</text:p></table:table-cell>
            <table:table-cell table:formula="of:=[.B1]+2" office:value-type="float" office:value="44"><text:p>44</text:p></table:table-cell>
          </table:table-row>
          <table:table-row table:style-name="Row">
            <table:table-cell table:style-name="DateCell" office:value-type="date" office:date-value="2024-01-09"><text:p>2024-01-09</text:p></table:table-cell>
            <table:table-cell table:number-columns-spanned="2" office:value-type="string"><text:p>Merged</text:p></table:table-cell>
            <table:covered-table-cell/>
          </table:table-row>
          <table:table-row table:style-name="Row">
            <table:table-cell office:value-type="string"><text:p>{LONG_TEXT}</text:p></table:table-cell>
          </table:table-row>
          </table:table>
          <table:table table:name="Data"><table:table-row>
            <table:table-cell office:value-type="string"><text:p>=literal è Ω</text:p></table:table-cell>
          </table:table-row></table:table>
        </office:spreadsheet></office:body></office:document>
        """;
}
