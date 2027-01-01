using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Broiler.Documents.Corpus;

namespace Broiler.Documents.Office;

/// <summary>
/// Normalized round trips, independent of the rendering toolchain: each document
/// in its own format, or with a <see cref="ReSaveConversion"/> in another.
/// </summary>
internal static class ReSaveConformance
{
    /// <summary>
    /// Pages compared per document unless told otherwise. A document cut off at
    /// the limit fails, and the corpus holds documents of 48 to 367 pages.
    /// </summary>
    public const int DefaultMaxPages = 400;

    public static string DefaultFailedPath(string root, ReSaveConversion? conversion = null) => conversion is null
        ? Path.Combine(root, "tests", "office", "resave-failed-documents.txt")
        : Path.Combine(root, "tests", "office", "resave-cross", conversion.Name + ".txt");

    public static async Task<int> RunAsync(Program.Options options, BroilerDocTool tool,
        string workspace, string root)
    {
        ReSaveConversion? conversion = options.Conversion;
        string trackedPath = options.FailedDocumentsPath ?? DefaultFailedPath(root, conversion);
        var prior = FailedDocuments.Load(trackedPath);
        IReadOnlySet<string>? selected = options.Incremental ? prior :
            ExtrasSelection.Resolve(options.SampleList, options.SingleSample);
        if (options.Incremental)
        {
            IEnumerable<string> ids = prior;
            if (options.Only is not null)
                ids = ids.Where(id => id.Contains(options.Only, StringComparison.OrdinalIgnoreCase));
            if (options.MaxFiles is int limit) ids = ids.Take(limit);
            selected = ids.ToHashSet(StringComparer.Ordinal);
        }

        IReadOnlyList<ExtrasSample> samples = selected is { Count: 0 } ? [] :
            await ExtrasConformance.AcquireSamplesAsync(workspace, options.ExtrasUrl, options.ExtrasDirectory,
                options.Incremental ? null : options.Only, options.MaxFiles, selected, conversion?.From).ConfigureAwait(false);
        ExtrasSelection.RequireAll(selected, samples);
        Console.WriteLine("workspace   " + workspace);

        var crashes = CrashRegressions.Load(options.CrashRegressions ??
            Path.Combine(root, "tests", "office", "extras-crash-regressions.json"));
        var known = ReSaveRejections.Load(Path.Combine(root, "tests", "office", "resave-known-rejections.json"));
        ToolRun catalogRun = await tool.RunAsync(["formats", "--json", "--quiet"]).ConfigureAwait(false);
        JsonElement? catalog = catalogRun.Json();
        if (catalogRun.ExitCode != 0 || catalog is null || !catalog.Value.TryGetProperty("formats", out JsonElement formats))
            throw new InvalidDataException("Could not read the tool's format capabilities: " + catalogRun.StandardError);
        var writable = formats.EnumerateArray().Where(f => f.GetProperty("canWrite").GetBoolean())
            .Select(f => f.GetProperty("name").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? target = conversion is null ? null : CodecFor(formats, conversion.To);
        ReSaveCriterion criterion = target is null ? ReSaveCriterion.SameFormat
            : ReSaveCriterion.For(CodecFor(formats, conversion!.From, writing: false), target);
        bool render = options.ReSaveRender && criterion.Pages;
        Console.WriteLine("corpus      " + samples.Count + " re-save sample(s)" + (conversion is null ? string.Empty : ", " + conversion));
        Console.WriteLine("axis        " + criterion.Policy + (render
            ? " + images (" + options.Threshold.ToString(CultureInfo.InvariantCulture) + "% matching pixels)" : string.Empty));
        var rows = new ConcurrentBag<ReSaveReading>();
        await Parallelism.ForEachAsync(samples, options.Jobs, async sample =>
        {
            string? family = crashes.FamilyOf(sample);
            if (family is not null && target is not null)
            {
                // Its own format is checked by the same-format run. Here the
                // conversion has to end in an answer too, whatever it holds.
                ToolRun converted = await tool.RunAsync(["roundtrip", sample.LocalPath, "--via", target, "--json", "--quiet"])
                    .ConfigureAwait(false);
                string name = "resave/" + sample.Id;
                rows.Add(new ReSaveReading(sample.Id, "crash-regression", ExtrasConformance.IsHandledExit(converted.ExitCode)
                    ? CheckResult.Pass("resave", name, converted.Duration) with
                    {
                        Detail = "Crash-regression input: converted or refused with a documented exit; fidelity not compared.",
                    }
                    : CheckResult.ExpectExit("resave", name, 0, converted), Target: target));
                return;
            }
            if (family is not null)
            {
                var robust = await ExtrasConformance.EvaluateCrashRegressionAsync(tool, sample, family,
                    workspace, "semantic", options.Dpi, options.MaxPages, [], []).ConfigureAwait(false);
                CheckResult check = robust.Results.Single(r => r.Group == "robust") with
                {
                    Group = "resave", Name = "resave/" + sample.Id,
                    Detail = robust.Difference.BroilerReadFailed ? robust.Results[0].Detail :
                        "Crash-regression input: read/dump handled with documented exits; fidelity not compared."
                };
                rows.Add(new ReSaveReading(sample.Id, "crash-regression", check));
                return;
            }
            rows.Add(await EvaluateAsync(sample, Path.Combine(workspace, "resave", sample.Id),
                writable, known, arguments => tool.RunAsync(arguments), options.ReSaveRender, options.Threshold,
                options.Dpi, options.MaxPages, options.FontDirectories, options.Keep, target).ConfigureAwait(false));
        }).ConfigureAwait(false);
        ReSaveReading[] readings = rows.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
        CheckResult[] results = readings.Select(r => r.Check).ToArray();
        var header = new RunHeader(tool.Description, null, null, options.FontSet,
            System.Runtime.InteropServices.RuntimeInformation.OSDescription, render ? options.Dpi : 0, false);

        // The list says which failures are known. What a conversion loses may stay
        // known for long, so the two that matter are told apart from it: a document
        // that failed and is not listed, and one that is listed and passed.
        string[] failures = results.Where(r => r.Outcome == CheckOutcome.Failed)
            .Select(r => r.Name["resave/".Length..]).ToArray();
        string[] newFailures = [.. failures.Where(id => !prior.Contains(id))];

        // With images off, a listed document that fails by its pages would count as fixed.
        bool complete = conversion is null || render == criterion.Pages;
        string[] nowPassing = complete
            ? [.. samples.Select(s => s.Id).Where(prior.Contains).Except(failures, StringComparer.Ordinal)] : [];
        IReadOnlyList<ReSaveDifference> common = CommonDifferences(readings, options.Threshold);
        if (options.JsonReport is not null)
        {
            OfficeReporting.WriteJson(options.JsonReport, results, [], [], header, threshold: options.Threshold);
            var json = JsonNode.Parse(File.ReadAllText(options.JsonReport))!.AsObject();
            var camelCase = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            json["comparisonPolicy"] = criterion.Policy + (render ? "-render-v1" : "-v1");
            json["renderEnabled"] = render;
            json["renderThreshold"] = options.Threshold;
            json["from"] = conversion?.From;
            json["to"] = conversion?.To;
            json["newFailures"] = JsonSerializer.SerializeToNode(newFailures);
            json["nowPassing"] = JsonSerializer.SerializeToNode(nowPassing);
            json["commonDifferences"] = JsonSerializer.SerializeToNode(common, camelCase);
            json["resaves"] = JsonSerializer.SerializeToNode(readings, camelCase);
            File.WriteAllText(options.JsonReport, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        if (options.JUnitReport is not null)
            OfficeReporting.WriteJUnit(options.JUnitReport, results);
        if (options.IssueReport is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.IssueReport))!);
            File.WriteAllText(options.IssueReport, Markdown(readings, render, options.Threshold,
                conversion, criterion, newFailures, nowPassing, common));
        }

        if (options.Incremental || (options.Only is null && options.MaxFiles is null && selected is null))
            FailedDocuments.Save(trackedPath, !complete ? prior.Union(failures) : !options.Incremental ? failures :
                FailedDocuments.UpdateTracked(prior, samples.Select(s => s.Id), failures));
        OfficeReporting.WriteConsole(Console.Out, results, options.Verbose);
        return OfficeExitCodes.ForFailures(failures.Length);
    }

    /// <summary>The codec that owns a format key, as <c>roundtrip</c> names it: <c>md</c> is Markdown.</summary>
    private static string CodecFor(JsonElement formats, string key, bool writing = true)
    {
        foreach (JsonElement format in formats.EnumerateArray())
        {
            string name = format.GetProperty("name").GetString()!;
            if ((string.Equals(name, key, StringComparison.OrdinalIgnoreCase) ||
                 format.GetProperty("fileExtensions").EnumerateArray().Any(extension => extension.GetString() == "." + key)) &&
                (!writing || format.GetProperty("canWrite").GetBoolean()))
                return name;
        }

        throw new InvalidDataException("This tool " + (writing ? "does not write " : "has no codec for ") + key + ".");
    }

    internal static async Task<ReSaveReading> EvaluateAsync(ExtrasSample sample, string outputDirectory,
        IReadOnlySet<string> writable, ReSaveRejections known, Func<string[], Task<ToolRun>> run,
        bool render = true, double threshold = 80, int dpi = 144, int maxPages = DefaultMaxPages,
        IReadOnlyList<string>? fontDirectories = null, bool keepImages = false, string? target = null)
    {
        string name = "resave/" + sample.Id;
        ToolRun info = await run(["info", sample.LocalPath, "--json", "--quiet"]).ConfigureAwait(false);
        if (info.ExitCode != 0)
        {
            string? reason = known.ReasonFor(sample, info.ExitCode);
            return reason is not null
                ? new(sample.Id, "known-rejection", CheckResult.Skip("resave", name, reason) with { Command = info.CommandLine() }, Info: info.Json())
                : new(sample.Id, "read-failure", CheckResult.ExpectExit("resave", name, 0, info), Info: info.Json());
        }
        JsonElement? source = info.Json();
        if (source is null || !source.Value.TryGetProperty("format", out JsonElement formatValue) ||
            formatValue.ValueKind != JsonValueKind.String)
            return new(sample.Id, "invalid-report", CheckResult.Fail("resave", name,
                "info succeeded without a detected format in its JSON report.", info.CommandLine()));
        string format = formatValue.GetString()!;
        string via = target ?? format;
        if (target is not null && string.Equals(format, target, StringComparison.OrdinalIgnoreCase))
            return new(sample.Id, "same-format", CheckResult.Skip("resave", name, "Detected " + format +
                ", the target format: the same-format re-save covers it.") with { Command = info.CommandLine() }, format, Info: source, Target: target);
        if (!writable.Contains(via))
            return new(sample.Id, "unsupported-write", CheckResult.Skip("resave", name,
                "Detected " + format + ": the composed codec cannot write this format.") with { Command = info.CommandLine() }, format, Info: source);

        ReSaveCriterion criterion = ReSaveCriterion.For(format, via);
        render &= criterion.Pages;
        Directory.CreateDirectory(outputDirectory);
        // The CLI picks its canonical extension and reads the serialized file back.
        var arguments = new List<string> { "roundtrip", sample.LocalPath, "--via", via,
            "--keep", outputDirectory, "--json", "--quiet" };
        arguments.AddRange(criterion.Arguments);
        if (render)
        {
            arguments.AddRange(["--render", "--max-different-ratio", ((100 - threshold) / 100).ToString("R", CultureInfo.InvariantCulture),
                "--dpi", dpi.ToString(CultureInfo.InvariantCulture), "--max-pages", maxPages.ToString(CultureInfo.InvariantCulture)]);
            foreach (string directory in fontDirectories ?? []) arguments.AddRange(["--font-dir", directory]);
            if (keepImages)
                arguments.AddRange(["--render-out", Path.Combine(outputDirectory, "{side}-{page}.png"),
                    "--diff", Path.Combine(outputDirectory, "diff-{page}.png")]);
        }
        ToolRun trip = await run([.. arguments]).ConfigureAwait(false);
        return EvaluateRoundtrip(sample, format, source, trip, render, threshold, target) with { Target = target };
    }

    internal static ReSaveReading EvaluateRoundtrip(ExtrasSample sample, string format, JsonElement? source, ToolRun run, bool render = true, double threshold = 80, string? target = null)
    {
        string name = "resave/" + sample.Id;
        JsonElement? report = run.Json();
        if (run.ExitCode is not (0 or 5))
            return new(sample.Id, "roundtrip-failure", CheckResult.ExpectExit("resave", name, 0, run), format, Info: source, Roundtrip: report);
        try
        {
            if (report is null) throw new InvalidDataException("no JSON report");
            JsonElement result = report.Value.GetProperty("results")[0];
            if (report.Value.GetProperty("results").GetArrayLength() != 1 ||
                !string.Equals(report.Value.GetProperty("sourceFormat").GetString(), format, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(result.GetProperty("format").GetString(), target ?? format, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("roundtrip reported a different format or result count");
            if ((result.TryGetProperty("writeStatus", out JsonElement writeStatus) && writeStatus.GetString() == "rejected") ||
                (result.TryGetProperty("readStatus", out JsonElement readStatus) && readStatus.GetString() == "rejected"))
                return new(sample.Id, "roundtrip-failure", CheckResult.Fail("resave", name,
                    "The codec rejected its write or could not read its own output. See roundtrip diagnostics in JSON.", run.CommandLine()), format, Info: source, Roundtrip: report);
            if (result.GetProperty("writeStatus").GetString() is not ("success" or "partial") ||
                result.GetProperty("readStatus").GetString() is not ("success" or "partial"))
                throw new InvalidDataException("unknown write/read status");
            string kept = result.GetProperty("keptAt").GetString() ?? throw new InvalidDataException("no saved output path");
            if (!File.Exists(kept)) throw new InvalidDataException("roundtrip produced no saved output file");
            // Byte identity is informational and never controls the fidelity verdict.
            using var input = File.OpenRead(sample.LocalPath);
            using var output = File.OpenRead(kept);
            bool bytesEqual = input.Length == output.Length && SHA256.HashData(input).AsSpan().SequenceEqual(SHA256.HashData(output));
            JsonElement comparison = result.GetProperty("comparison");
            bool modelEqual = comparison.GetProperty("equal").GetBoolean() && comparison.GetProperty("plainTextEqual").GetBoolean();
            (bool Equal, double? Similarity, string Detail) pixels = render
                ? EvaluateRender(result.GetProperty("render"), threshold) : (true, null, "image comparison disabled");
            bool equal = modelEqual && pixels.Equal;
            bool reportedEqual = result.GetProperty("equal").GetBoolean();
            if (reportedEqual != equal || (run.ExitCode == 0) != equal)
                throw new InvalidDataException("roundtrip exit and comparison verdict disagree");
            string detail = !modelEqual ? "Normalized model changed: " + comparison.GetProperty("differenceCount").GetInt32() +
                " structural difference(s); plain text equal: " + comparison.GetProperty("plainTextEqual").GetBoolean() +
                ".\n" + comparison.GetProperty("differences").ToString() : "Normalized model equal.";
            if (render) detail += "\nImages: " + pixels.Detail;
            (string? moved, string? emptied) = CellsOf(sample.LocalPath, kept, format, target ?? format, report.Value);
            if (moved is not null) detail += "\nCells: " + moved + " holds something, and is empty in the original file.";
            if (emptied is not null) detail += "\nCells: nothing is left of the sheet " + emptied + ".";
            CheckResult check = new("resave", name, equal && moved is null && emptied is null ? CheckOutcome.Passed : CheckOutcome.Failed,
                detail, run.CommandLine(), run.Duration);
            string category = !modelEqual ? "model-difference" : !pixels.Equal ? "render-difference" :
                moved is not null ? "moved-cells" : emptied is not null ? "lost-cells" : "model-equal";
            return new(sample.Id, category, check, format, bytesEqual, source, report, pixels.Similarity, MovedCell: moved, EmptiedSheet: emptied);
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            return new(sample.Id, "invalid-report", CheckResult.Fail("resave", name,
                "Invalid roundtrip report: " + ex.Message, run.CommandLine()), format, Info: source, Roundtrip: report);
        }
    }

    /// <summary>
    /// What a comparison of two workbooks as read cannot see: a cell that is empty in
    /// the file it came from, unless the reader said that it left rows out, and a sheet
    /// of which nothing is left.
    /// </summary>
    private static (string? Moved, string? Emptied) CellsOf(string original, string saved, string format, string target, JsonElement report)
    {
        if (!CellPositions.Covers(format) || !CellPositions.Covers(target))
            return (null, null);

        bool leftRowsOut = Codes(report, "sourceDiagnostics", "warning").Any(code => code.EndsWith(".limit.blank-rows", StringComparison.Ordinal));
        return (leftRowsOut ? null : CellPositions.FirstMoved(original, saved), CellPositions.FirstEmptied(original, saved));
    }

    internal static (bool Equal, double? Similarity, string Detail) EvaluateRender(JsonElement render, double threshold)
    {
        int before = render.GetProperty("beforePageCount").GetInt32();
        int after = render.GetProperty("afterPageCount").GetInt32();
        JsonElement pages = render.GetProperty("pages");
        if (before < 1 || after < 1 || pages.GetArrayLength() != Math.Min(before, after))
            throw new InvalidDataException("missing or incomplete rendered pages");
        bool truncated = render.GetProperty("beforeTruncated").GetBoolean() || render.GetProperty("afterTruncated").GetBoolean();
        bool equal = before == after && !truncated;
        double minimum = 100;
        int worst = 1;
        bool sizeMismatch = false;
        foreach (JsonElement page in pages.EnumerateArray())
        {
            long compared = page.GetProperty("comparedPixels").GetInt64();
            long differing = page.GetProperty("differingPixels").GetInt64();
            if (compared <= 0 || differing < 0 || differing > compared)
                throw new InvalidDataException("invalid rendered pixel counts");
            double ratio = (double)differing / compared;
            double similarity = 100 * (1 - ratio);
            if (similarity < minimum) { minimum = similarity; worst = page.GetProperty("page").GetInt32(); }
            bool pageSizeDiffers = HasDistinctPageSize(page);
            sizeMismatch |= pageSizeDiffers;
            equal &= !pageSizeDiffers && ratio <= (100 - threshold) / 100;
        }
        return (equal, minimum, $"worst page {worst}: {minimum.ToString("F2", CultureInfo.InvariantCulture)}% matching pixels; " +
            $"required {threshold.ToString(CultureInfo.InvariantCulture)}%; pages {before} vs {after}" +
            (sizeMismatch ? "; page image dimensions differ" : string.Empty) +
            (truncated ? "; rendering truncated (increase --max-pages)." : "."));
    }

    private static bool HasDistinctPageSize(JsonElement page)
    {
        if (page.TryGetProperty("left", out JsonElement left) &&
            page.TryGetProperty("right", out JsonElement right) &&
            left.TryGetProperty("width", out JsonElement lw) &&
            left.TryGetProperty("height", out JsonElement lh) &&
            right.TryGetProperty("width", out JsonElement rw) &&
            right.TryGetProperty("height", out JsonElement rh))
        {
            // Rasterizers (e.g. pdftoppm at 144 DPI) can round equivalent physical sizes
            // such as 215.9mm vs 612pt by 1 pixel (1225 vs 1224).
            return Math.Abs(lw.GetInt32() - rw.GetInt32()) > 1 ||
                   Math.Abs(lh.GetInt32() - rh.GetInt32()) > 1;
        }

        return page.GetProperty("sizeDiffers").GetBoolean();
    }

    /// <summary>
    /// What the failures have in common: each difference without its particulars,
    /// the most widespread first. One missing feature can fail hundreds of
    /// documents, and a list of documents does not show that.
    /// </summary>
    internal static IReadOnlyList<ReSaveDifference> CommonDifferences(IReadOnlyList<ReSaveReading> readings, double threshold = 80)
    {
        var groups = new Dictionary<string, (int Samples, int Silent, string Example)>(StringComparer.Ordinal);
        foreach (ReSaveReading reading in readings.Where(r => r.Check.Outcome == CheckOutcome.Failed))
        {
            (IReadOnlyCollection<string> differences, bool reported) = DifferencesOf(reading, threshold);
            foreach (string difference in differences)
            {
                (int samples, int silent, string example) = groups.GetValueOrDefault(difference, (0, 0, reading.Id));
                groups[difference] = (samples + 1, silent + (reported ? 0 : 1), example);
            }
        }

        return [.. groups.Select(group => new ReSaveDifference(
                group.Key, group.Value.Samples, group.Value.Silent, group.Value.Example))
            .OrderByDescending(difference => difference.Samples)
            .ThenBy(difference => difference.Text, StringComparer.Ordinal)
            .Take(50)];
    }

    /// <returns>A reading's distinct differences, and whether the writer warned that it dropped or changed something.</returns>
    private static (IReadOnlyCollection<string> Differences, bool Reported) DifferencesOf(ReSaveReading reading, double threshold)
    {
        if (reading.Category is "read-failure" or "invalid-report" ||
            reading.Roundtrip is not JsonElement roundtrip ||
            !roundtrip.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() != 1)
            return ([reading.Category], false);

        JsonElement result = results[0];
        // What the reader says about the new file, nobody hears who saves one.
        string[] errors = [.. Codes(result, "writeDiagnostics", "error"), .. Codes(result, "readDiagnostics", "error")];
        bool reported = Codes(result, "writeDiagnostics", "error").Concat(Codes(result, "writeDiagnostics", "warning")).Any();
        if (reading.Category == "roundtrip-failure")
            return (errors.Length > 0 ? [.. errors.Select(code => "rejected: " + code).Distinct()] : [reading.Category], reported);

        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonElement difference in result.GetProperty("comparison").GetProperty("differences").EnumerateArray())
            found.Add(Generalize(difference.GetProperty("detail").GetString() ?? string.Empty));
        if (reading.MovedCell is not null)
            found.Add("cells: something stands where the original file has nothing");
        if (reading.EmptiedSheet is not null)
            found.Add("cells: nothing is left of a sheet");
        if (result.TryGetProperty("render", out JsonElement render) && !EvaluateRender(render, threshold).Equal)
        {
            // Once a page is added, every page after it shows other content, so
            // the pixels of those say nothing more.
            found.Add(render.GetProperty("beforeTruncated").GetBoolean() || render.GetProperty("afterTruncated").GetBoolean()
                ? "images: more pages than --max-pages"
                : render.GetProperty("beforePageCount").GetInt32() != render.GetProperty("afterPageCount").GetInt32()
                ? "images: number of pages"
                : render.GetProperty("pages").EnumerateArray().Any(HasDistinctPageSize) ? "images: size of a page"
                : "images: a page below the threshold");
        }

        return (found, reported);
    }

    private static IEnumerable<string> Codes(JsonElement result, string list, string severity) =>
        result.TryGetProperty(list, out JsonElement diagnostics)
            ? diagnostics.EnumerateArray()
                .Where(diagnostic => diagnostic.GetProperty("severity").GetString() == severity)
                .Select(diagnostic => diagnostic.GetProperty("code").GetString() ?? "?")
            : [];

    /// <summary>
    /// A difference without what belongs to one sample: its text, its numbers and
    /// its column. Whether there was any text stays, because an empty paragraph
    /// too many and a sentence lost are different findings.
    /// </summary>
    internal static string Generalize(string detail)
    {
        // A document's text may hold quotes of its own, so it is cut off rather than matched.
        Match text = Regex.Match(detail, "(?<what>(text|value) differs|document|only on (left|right)): \"(?<empty>\"\\)?$)?");
        if (text.Success)
        {
            detail = detail[..(text.Groups["what"].Index + text.Groups["what"].Length)] +
                (text.Groups["empty"].Success ? " (empty)" : string.Empty) +
                (detail[..text.Index].Contains("note content differs (", StringComparison.Ordinal) ? ")" : string.Empty);
        }

        detail = Regex.Replace(detail, "\"[^\"]+\"", "\"...\"");
        detail = Regex.Replace(detail, "^column [A-Z]+ ", "column ");
        return Regex.Replace(detail, @"-?\d+(\.\d+)?", "#");
    }

    internal static string Markdown(IReadOnlyList<ReSaveReading> readings, bool render = true, double threshold = 80,
        ReSaveConversion? conversion = null, ReSaveCriterion? criterion = null, IReadOnlyList<string>? newFailures = null,
        IReadOnlyList<string>? nowPassing = null, IReadOnlyList<ReSaveDifference>? common = null)
    {
        criterion ??= ReSaveCriterion.SameFormat;
        var text = new StringBuilder("# Office re-save conformance" + (conversion is null ? string.Empty : ": " + conversion) + "\n\n");
        text.AppendLine(criterion.Description + " Byte identity is informational.");
        text.AppendLine(render ? $"Images: enabled; every page must have at least {threshold.ToString(CultureInfo.InvariantCulture)}% matching pixels, equal page counts/sizes, and no truncation."
            : "Images: disabled (model-only comparison).");
        text.AppendLine($"\nSamples: {readings.Count}; passed: {readings.Count(r => r.Check.Outcome == CheckOutcome.Passed)}; failed: {readings.Count(r => r.Check.Outcome == CheckOutcome.Failed)}; skipped: {readings.Count(r => r.Check.Outcome == CheckOutcome.Skipped)}.");
        if (newFailures is { Count: > 0 })
            text.AppendLine($"\nFailing and not in the tracked list: {newFailures.Count}. {Ids(newFailures)}");
        if (nowPassing is { Count: > 0 })
            text.AppendLine($"\nIn the tracked list and not failing any more: {nowPassing.Count}. {Ids(nowPassing)}");
        if (common is { Count: > 0 })
        {
            text.AppendLine("\n## Most common differences\n");
            text.AppendLine("One document can have several. *Silent* counts those whose writer warned about nothing.\n");
            text.AppendLine("| Documents | Silent | Difference | Example |");
            text.AppendLine("| ---: | ---: | --- | --- |");
            foreach (ReSaveDifference difference in common.Take(12))
                text.AppendLine($"| {difference.Samples} | {difference.Silent} | {difference.Text.Replace("|", "\\|", StringComparison.Ordinal)} | `{difference.Example}` |");
        }
        foreach (var group in readings.GroupBy(r => r.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            text.AppendLine($"\n## {group.Key}: {group.Count()}\n");
            foreach (ReSaveReading row in group.Take(3))
            {
                // Bound individual excerpts; complete diagnostics remain in JSON/JUnit/logs.
                string detail = row.Check.Detail ?? row.Format ?? "handled";
                if (detail.Length > 900) detail = detail[..900] + " ...";
                text.AppendLine($"- `{row.Id}`: {detail.ReplaceLineEndings(" ")}");
            }
        }
        text.AppendLine("\nDownload the workflow artifact for every sample, full diagnostics, and reproduction commands.");
        return text.ToString();
    }

    private static string Ids(IReadOnlyList<string> ids) =>
        string.Join(", ", ids.Take(20).Select(id => "`" + id + "`")) + (ids.Count > 20 ? ", ..." : ".");
}

/// <param name="Format">The detected source format.</param>
/// <param name="Target">The format saved in, or null for the document's own.</param>
/// <param name="MovedCell">A cell of the new workbook that is empty in the original file, or null.</param>
/// <param name="EmptiedSheet">A sheet of the original file of which the new workbook has nothing, or null.</param>
internal sealed record ReSaveReading(string Id, string Category, CheckResult Check, string? Format = null,
    bool? ByteIdentical = null, JsonElement? Info = null, JsonElement? Roundtrip = null, double? MinimumPageSimilarity = null,
    string? Target = null, string? MovedCell = null, string? EmptiedSheet = null);

/// <summary>One difference many samples share.</summary>
/// <param name="Silent">How many of them the writer warned about nothing in: by this project's contract, the defects.</param>
internal sealed record ReSaveDifference(string Text, int Samples, int Silent, string Example);
