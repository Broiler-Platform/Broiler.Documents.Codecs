using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Documents.Cli.Infrastructure;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;

namespace Broiler.Documents.Cli.Documents;

/// <summary>
/// The document manipulation language: one line per edit, applied in order.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>verb:field:field:...</c>, split on colons that are not
/// escaped with a backslash. Verbs whose last field is free text take the whole
/// remainder of the line, colons included, so <c>append:12:30 - start</c> appends
/// the text you would expect rather than demanding escapes for a common case.
/// </para>
/// <para>
/// Edits use the paragraph and character offsets reported by <c>dump --as json</c>.
/// Changes to paragraph ranges carry the model's tables, sections and shapes
/// through the same range adjustment rules as other document edits.
/// </para>
/// <para>
/// Every edit is checked against the document it is about to change, and an
/// out-of-range index is an error rather than a clamp. A script that silently
/// styled paragraph 9 because paragraph 12 did not exist would report a success
/// for work it did not do.
/// </para>
/// </remarks>
public static class EditOperations
{
    /// <summary>Human-readable grammar, printed by <c>edit --help</c>.</summary>
    public static IReadOnlyList<string> GrammarHelp { get; } =
    [
        "  append:TEXT                        Add a paragraph at the end.",
        "  insert:P:TEXT                      Insert a paragraph before paragraph P.",
        "  text:P:TEXT                        Replace paragraph P's text, keeping its paragraph style.",
        "  delete:PARAGRAPHS                  Delete paragraphs.",
        "  merge:P                            Join paragraph P with the one after it.",
        "  split:P:OFFSET                     Split paragraph P at a character offset.",
        "  replace:SEARCH:REPLACEMENT         Replace literal text everywhere, keeping the style at each hit.",
        "  inline:PARAGRAPHS:CHARS:PROPS      Apply inline formatting to a character range.",
        "  clear:PARAGRAPHS:CHARS             Reset inline formatting on a character range.",
        "  para:PARAGRAPHS:PROPS              Apply paragraph formatting.",
        "  image:P:OFFSET:PROPS               Insert an image file at a character offset.",
        "",
        "  PARAGRAPHS  3, 2-5, 2-$, * (all), $ (last).",
        "  CHARS       0-5, 3-$, * (whole paragraph). Offsets are UTF-16 indices into the",
        "              paragraph text, the same ones dump --as json reports.",
        "  PROPS       comma-separated key=value. Quote a value containing a comma.",
        "",
        "  inline keys  bold, italic, underline, strike (on|off); caps (none|all|small);",
        "               color, highlight (#RRGGBB, #RRGGBBAA, CSS name, or default);",
        "               font (family name or default); size (points or default);",
        "               link (URL or off).",
        "  para keys    align (left|center|right|justify); list (none|bullet|numbered);",
        "               indent (level); linespacing (multiplier); lineheight (points,",
        "               exact); minlineheight (points, at least); before, after (points);",
        "               pagebreak (on|off), which starts the paragraph on a new page.",
        "  image keys   file (path, required); width, height (points, default the encoded",
        "               pixel size read as CSS pixels); alt; name. This field runs to the",
        "               end of the line and is taken literally, so a path keeps its drive",
        "               colon and its backslashes.",
        "",
        "  Escapes      \\n newline, \\t tab, \\r return, \\: literal colon, \\\\ literal backslash.",
        "               A backslash before anything else keeps both characters. The image",
        "               props field is exempt entirely: it is taken exactly as written.",
    ];

    /// <summary>Reads operations from <c>--op</c> values and <c>--script</c> files, in that order.</summary>
    public static IReadOnlyList<string> Collect(CommandLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var operations = new List<string>(line.GetAll("op"));

        foreach (string path in line.GetAll("script"))
        {
            if (!File.Exists(path))
                throw new DocumentIoException(ExitCode.Input, "Script not found: " + path);

            foreach (string scriptLine in File.ReadAllLines(path))
            {
                string trimmed = scriptLine.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                    continue;
                operations.Add(trimmed);
            }
        }

        return operations;
    }

    /// <summary>Applies every operation in order and returns the resulting document.</summary>
    public static RichTextDocument Apply(RichTextDocument document, IEnumerable<string> operations, DocumentConversionContextBuilder? resources = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(operations);

        var paragraphs = document.Paragraphs.ToList();
        IReadOnlyList<DocumentTable> tables = document.Tables;
        IReadOnlyList<DocumentSection> sections = document.Sections;
        IReadOnlyList<DocumentShape> shapes = document.Shapes;
        int index = 0;
        foreach (string operation in operations)
        {
            try
            {
                if (ApplyOne(paragraphs, operation, resources, tables, sections) is ParagraphChange change &&
                    change.Removed != change.Inserted)
                {
                    tables = [.. tables.Select(table => table.Shifted(change.At, change.Removed, change.Inserted))
                        .OfType<DocumentTable>()];
                    sections = [.. sections.Select(section => section.Shifted(change.At, change.Removed, change.Inserted))
                        .OfType<DocumentSection>()];
                    shapes = [.. shapes.Select(shape => ShiftShape(shape, change, paragraphs.Count))];
                }
            }
            catch (UsageException exception)
            {
                throw new UsageException(
                    "Operation " + (index + 1) + " (\"" + operation + "\"): " + exception.Message);
            }

            index++;
        }

        if (index == 0)
            return document;

        RichTextDocument edited = RichTextDocument.FromParagraphs(paragraphs);
        if (!ReferenceEquals(document.RunningContent, RunningContent.Empty))
            edited = edited.WithRunningContent(document.RunningContent);
        if (shapes.Count > 0)
            edited = edited.WithShapes(shapes);
        if (document.PageGeometry is not null)
            edited = edited.WithPageGeometry(document.PageGeometry);
        if (tables.Count > 0)
            edited = edited.WithTables(tables);
        if (!document.StyleDefaults.Equals(DocumentStyleDefaults.Default))
            edited = edited.WithStyleDefaults(document.StyleDefaults);
        if (sections.Count > 0)
            edited = edited.WithSections(sections);
        if (document.PageBackground is not null)
            edited = edited.WithPageBackground(document.PageBackground);
        if (!document.NoteNumbering.Equals(NoteNumbering.Default))
            edited = edited.WithNoteNumbering(document.NoteNumbering);
        if (!document.ShowsRevisions)
            edited = edited.WithShowsRevisions(false);
        return edited;
    }

    private readonly record struct ParagraphChange(int At, int Removed, int Inserted);

    private static DocumentShape ShiftShape(DocumentShape shape, ParagraphChange change, int count)
    {
        if (shape.IsPageAnchored || shape.ParagraphIndex < change.At)
            return shape;

        int anchor = shape.ParagraphIndex >= change.At + change.Removed
            ? shape.ParagraphIndex + change.Inserted - change.Removed
            : change.At;
        anchor = Math.Clamp(anchor, 0, count - 1);
        return anchor == shape.ParagraphIndex ? shape : shape.WithParagraphIndex(anchor);
    }

    private static ParagraphChange? ApplyOne(
        List<RichTextParagraph> paragraphs,
        string operation,
        DocumentConversionContextBuilder? resources,
        IReadOnlyList<DocumentTable> tables,
        IReadOnlyList<DocumentSection> sections)
    {
        string[] fields = SplitFields(operation);
        string verb = fields[0].Trim().ToLowerInvariant();
        int before = paragraphs.Count;

        switch (verb)
        {
            case "append":
                AppendParagraphs(paragraphs, TailFrom(operation, 1));
                return new ParagraphChange(before, 0, paragraphs.Count - before);

            case "insert":
            {
                int at = ParagraphIndex(paragraphs, Field(fields, 1, "P"), allowEnd: true);
                InsertParagraphs(paragraphs, at, TailFrom(operation, 2));
                return new ParagraphChange(at, 0, paragraphs.Count - before);
            }

            case "text":
            {
                int at = ParagraphIndex(paragraphs, Field(fields, 1, "P"));
                SetText(paragraphs, at, TailFrom(operation, 2));
                return new ParagraphChange(at, 1, paragraphs.Count - before + 1);
            }

            case "delete":
            {
                (int start, int end) = ParagraphRange(paragraphs, Field(fields, 1, "PARAGRAPHS"));
                int removed = end - start + 1;
                DeleteParagraphs(paragraphs, (start, end));
                return new ParagraphChange(start, removed, paragraphs.Count - before + removed);
            }

            case "merge":
            {
                int at = ParagraphIndex(paragraphs, Field(fields, 1, "P"));
                if (at + 1 < before &&
                    (CrossesTableBoundary(tables, at) ||
                     sections.Any(section => SeparatesParagraphs(section.ParagraphIndex, section.ParagraphEnd, at))))
                {
                    throw new UsageException("The two paragraphs belong to different table cells or sections.");
                }
                Merge(paragraphs, at);
                return new ParagraphChange(at, 2, 1);
            }

            case "split":
            {
                int at = ParagraphIndex(paragraphs, Field(fields, 1, "P"));
                Split(paragraphs, at, Field(fields, 2, "OFFSET"));
                return new ParagraphChange(at, 1, 2);
            }

            case "replace":
                Replace(paragraphs, Unescape(Field(fields, 1, "SEARCH")), Unescape(TailFrom(operation, 2)));
                return null;

            case "inline":
                // PROPS is the last field, so it takes the rest of the line,
                // colons and all - the same rule the text-tail verbs follow. Read
                // as a single colon-delimited field it could not carry a URL:
                // `link=https://example.org/` arrived as `link=https`, which then
                // looks like a relative target and gets refused by every writer,
                // so the tool reported a plausible diagnostic for a value the
                // caller never wrote.
                ApplyInline(
                    paragraphs,
                    ParagraphRange(paragraphs, Field(fields, 1, "PARAGRAPHS")),
                    Field(fields, 2, "CHARS"),
                    ParseInlineDelta(TailFrom(operation, 3, name: "PROPS")));
                return null;

            case "clear":
                ApplyInline(
                    paragraphs,
                    ParagraphRange(paragraphs, Field(fields, 1, "PARAGRAPHS")),
                    Field(fields, 2, "CHARS"),
                    InlineStyleDelta.Clear);
                return null;

            case "image":
                InsertImage(
                    paragraphs,
                    ParagraphIndex(paragraphs, Field(fields, 1, "P")),
                    Field(fields, 2, "OFFSET"),
                    TailFrom(operation, 3, unescape: false),
                    resources);
                return null;

            case "para":
                // Its last field too. No paragraph property carries a colon
                // today, but the grammar is one grammar and a reader should not
                // have to remember which verb it holds for.
                ApplyParagraph(
                    paragraphs,
                    ParagraphRange(paragraphs, Field(fields, 1, "PARAGRAPHS")),
                    ParseParagraphDelta(TailFrom(operation, 2, name: "PROPS")));
                return null;

            default:
                throw new UsageException(
                    "Unknown operation \"" + fields[0] + "\". Known operations: append, insert, text, " +
                    "delete, merge, split, replace, inline, clear, para, image.");
        }
    }

    private static bool CrossesTableBoundary(IReadOnlyList<DocumentTable> tables, int first)
    {
        foreach (DocumentTable table in tables)
        {
            if (SeparatesParagraphs(table.ParagraphIndex, table.ParagraphEnd, first))
                return true;
            if (first < table.ParagraphIndex || first >= table.ParagraphEnd)
                continue;

            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (SeparatesParagraphs(cell.ParagraphIndex, cell.ParagraphEnd, first) ||
                        CrossesTableBoundary(cell.Tables, first))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private static bool SeparatesParagraphs(int start, int end, int first) =>
        start < end && (start == first + 1 || end == first + 1);

    private static void AppendParagraphs(List<RichTextParagraph> paragraphs, string text)
    {
        foreach (string line in SplitLines(text))
            paragraphs.Add(RichTextParagraph.Plain(line));
    }

    private static void InsertParagraphs(List<RichTextParagraph> paragraphs, int index, string text)
    {
        string[] lines = SplitLines(text);
        for (int i = 0; i < lines.Length; i++)
            paragraphs.Insert(index + i, RichTextParagraph.Plain(lines[i]));
    }

    private static void SetText(List<RichTextParagraph> paragraphs, int index, string text)
    {
        // The paragraph's own style survives; its inline runs do not, because the
        // new text has no relationship to the old offsets they described.
        ParagraphStyle style = paragraphs[index].Style;
        string[] lines = SplitLines(text);

        paragraphs[index] = RichTextParagraph.Create(lines[0], InlineStyle.Default, style);
        for (int i = 1; i < lines.Length; i++)
            paragraphs.Insert(index + i, RichTextParagraph.Create(lines[i], InlineStyle.Default, style));
    }

    private static void DeleteParagraphs(List<RichTextParagraph> paragraphs, (int Start, int End) range)
    {
        paragraphs.RemoveRange(range.Start, range.End - range.Start + 1);

        // The model guarantees at least one paragraph; deleting the last one
        // leaves an empty document rather than an invalid one.
        if (paragraphs.Count == 0)
            paragraphs.Add(RichTextParagraph.Empty);
    }

    private static void Merge(List<RichTextParagraph> paragraphs, int index)
    {
        if (index + 1 >= paragraphs.Count)
            throw new UsageException("Paragraph " + index + " is the last one and has nothing to merge with.");

        paragraphs[index] = paragraphs[index].Append(paragraphs[index + 1]);
        paragraphs.RemoveAt(index + 1);
    }

    private static void Split(List<RichTextParagraph> paragraphs, int index, string offsetToken)
    {
        int offset = CharacterOffset(paragraphs[index], offsetToken);
        (RichTextParagraph head, RichTextParagraph tail) = paragraphs[index].SplitAt(offset);
        paragraphs[index] = head;
        paragraphs.Insert(index + 1, tail);
    }

    private static void Replace(List<RichTextParagraph> paragraphs, string search, string replacement)
    {
        if (search.Length == 0)
            throw new UsageException("replace needs a non-empty search string.");

        for (int i = 0; i < paragraphs.Count; i++)
        {
            RichTextParagraph paragraph = paragraphs[i];
            int from = 0;

            while (true)
            {
                int hit = paragraph.Text.IndexOf(search, from, StringComparison.Ordinal);
                if (hit < 0)
                    break;

                // Take the style from the first character being replaced, so
                // replacing a word inside a bold run stays bold.
                InlineStyle style = paragraph.StyleAt(hit);
                paragraph = paragraph.RemoveRange(hit, search.Length);
                if (replacement.Length > 0)
                    paragraph = paragraph.InsertText(hit, replacement, style);

                // Resume after the replacement, so replacing "a" with "aa"
                // terminates instead of matching what it just wrote.
                from = hit + replacement.Length;
                if (from > paragraph.Length)
                    break;
            }

            paragraphs[i] = paragraph;
        }
    }

    private static void ApplyInline(List<RichTextParagraph> paragraphs, (int Start, int End) range, string charRange, InlineStyleDelta delta)
    {
        for (int i = range.Start; i <= range.End; i++)
        {
            (int start, int length) = CharacterRange(paragraphs[i], charRange);
            if (length <= 0)
                continue;
            paragraphs[i] = paragraphs[i].ApplyInlineStyle(start, length, delta);
        }
    }

    /// <summary>
    /// Inserts an image as the one placeholder character the model represents a
    /// picture with, carrying the encoded bytes on the run's style.
    /// </summary>
    /// <remarks>
    /// The bytes are read here and never re-read, so a later edit to the file on
    /// disk cannot change the document that was built from it. Leaving the size
    /// unstated is meaningful rather than lazy: <c>HasExplicitSize</c> is false,
    /// and a writer that has to state a size falls back to the encoded pixel
    /// size the same way a renderer does.
    /// </remarks>
    private static void InsertImage(List<RichTextParagraph> paragraphs, int index, string offsetToken, string properties,
        DocumentConversionContextBuilder? resources)
    {
        string? file = null;
        double width = 0;
        double height = 0;
        string? alt = null;
        string? name = null;

        foreach ((string key, string value) in ParseProperties(properties))
        {
            switch (key)
            {
                case "file":
                case "path": file = value; break;
                case "width": width = Points(key, value); break;
                case "height": height = Points(key, value); break;
                case "alt":
                case "alttext": alt = value; break;
                case "name": name = value; break;
                default:
                    throw new UsageException(
                        "Unknown image property \"" + key + "\". Known: file, width, height, alt, name.");
            }
        }

        if (string.IsNullOrEmpty(file))
            throw new UsageException("image needs file=<path>.");
        if (!File.Exists(file))
            throw new DocumentIoException(ExitCode.Input, "Image not found: " + file);
        if (width < 0 || height < 0)
            throw new UsageException("image width and height cannot be negative.");

        // Both or neither: the model treats a zero in either as "no stated size",
        // so accepting one alone would silently discard it.
        if ((width > 0) != (height > 0))
            throw new UsageException("image width and height must be given together, or neither.");

        byte[] bytes = File.ReadAllBytes(file);
        var image = new InlineImage(
            bytes,
            ContentTypeFor(file, bytes),
            width,
            height,
            alt,
            name ?? Path.GetFileNameWithoutExtension(file));

        // A picture the caller named on the command line is theirs, and admitting
        // it here is what lets a writer emit it later. Without a context the
        // image still goes into the model, and a write reports dropping it.
        if (resources is not null)
        {
            image = resources.AdmitImage(
                image,
                DocumentResourceProvenance.CallerSupplied,
                DocumentResourceDisposition.Embedded);
        }

        RichTextParagraph paragraph = paragraphs[index];
        int offset = CharacterOffset(paragraph, offsetToken);
        InlineStyle style = paragraph.StyleBefore(offset) with { Image = image };

        paragraphs[index] = paragraph.InsertText(offset, InlineImage.PlaceholderText, style);
    }

    /// <summary>
    /// The image's media type, read from its bytes and falling back to its file
    /// extension.
    /// </summary>
    /// <remarks>
    /// Signature first, because the extension is a claim and the bytes are the
    /// fact: a PNG named <c>.jpg</c> would otherwise be written into a DOCX part
    /// declaring a content type nothing can decode.
    /// </remarks>
    private static string ContentTypeFor(string path, byte[] bytes)
    {
        if (DocumentImageFormats.ContentTypeForSignature(bytes) is string fromSignature)
            return fromSignature;

        string extension = Path.GetExtension(path);
        if (DocumentImageFormats.ContentTypeForExtension(extension) is string fromExtension)
            return fromExtension;

        if (extension.Equals(".svg", StringComparison.OrdinalIgnoreCase))
            return "image/svg+xml";

        throw new UsageException(
            "Cannot tell what kind of image \"" + path + "\" is: its bytes match no known " +
            "signature and its extension is not one this tool recognizes.");
    }

    private static void ApplyParagraph(List<RichTextParagraph> paragraphs, (int Start, int End) range, ParagraphStyleDelta delta)
    {
        for (int i = range.Start; i <= range.End; i++)
            paragraphs[i] = paragraphs[i].WithParagraphStyle(delta.Apply(paragraphs[i].Style));
    }

    private static InlineStyleDelta ParseInlineDelta(string properties)
    {
        var delta = new InlineStyleDelta();

        foreach ((string key, string value) in ParseProperties(properties))
        {
            delta = key switch
            {
                "bold" => delta with { Bold = Switch(key, value) },
                "italic" => delta with { Italic = Switch(key, value) },
                "underline" => delta with { Underline = Switch(key, value) },
                "strike" or "strikethrough" => delta with { Strikethrough = Switch(key, value) },
                "caps" or "capitalization" => delta with { Capitalization = Capitalization(value) },
                "color" or "foreground" => delta with { Foreground = ColorText.Parse(value, "color") },
                "highlight" or "background" => delta with { Background = ColorText.Parse(value, "highlight") },
                "font" or "fontfamily" => delta with
                {
                    SetFontFamily = true,
                    FontFamily = IsDefault(value) ? null : value,
                },
                "size" or "fontsize" => delta with
                {
                    SetFontSize = true,
                    FontSize = IsDefault(value) ? null : Points(key, value),
                },
                "link" => delta with
                {
                    SetLink = true,
                    LinkHref = IsOff(value) || IsDefault(value) ? null : value,
                },
                _ => throw new UsageException(
                    "Unknown inline property \"" + key + "\". Known: bold, italic, underline, strike, " +
                    "caps, color, highlight, font, size, link."),
            };
        }

        return delta;
    }

    private static ParagraphStyleDelta ParseParagraphDelta(string properties)
    {
        var delta = new ParagraphStyleDelta();

        foreach ((string key, string value) in ParseProperties(properties))
        {
            delta = key switch
            {
                "align" or "alignment" => delta with { Alignment = Alignment(value) },
                "list" or "listkind" => delta with { ListKind = List(value) },
                "indent" or "indentlevel" => delta with { IndentLevel = NonNegativeInt(key, value) },
                "linespacing" => delta with { LineSpacing = PositivePoints(key, value) },
                "lineheight" => delta with
                {
                    LineHeightRule = LineHeightRule.Exact, LineHeight = LineHeightPoints(key, value), LineSpacing = 1f,
                },
                "minlineheight" => delta with
                {
                    LineHeightRule = LineHeightRule.AtLeast, LineHeight = LineHeightPoints(key, value), LineSpacing = 1f,
                },
                "before" or "spacingbefore" => delta with { SpacingBefore = Points(key, value) },
                "after" or "spacingafter" => delta with { SpacingAfter = Points(key, value) },
                "pagebreak" or "pagebreakbefore" => delta with { PageBreakBefore = Switch(key, value) },
                _ => throw new UsageException("Unknown paragraph property \"" + key + "\". Known: align, list, indent, " +
                                        "linespacing, lineheight, minlineheight, before, after, pagebreak."),
            };
        }

        return delta;
    }

    private static IEnumerable<(string Key, string Value)> ParseProperties(string properties)
    {
        foreach (string entry in SplitProperties(properties))
        {
            int separator = entry.IndexOf('=');
            if (separator <= 0)
                throw new UsageException("Property \"" + entry + "\" is not key=value.");

            string key = entry[..separator].Trim().ToLowerInvariant();
            string value = Unquote(entry[(separator + 1)..].Trim());
            yield return (key, value);
        }
    }

    /// <summary>Splits on commas that are not inside double quotes.</summary>
    private static IEnumerable<string> SplitProperties(string properties)
    {
        var current = new StringBuilder();
        bool quoted = false;

        foreach (char character in properties)
        {
            if (character == '"')
            {
                quoted = !quoted;
                current.Append(character);
            }
            else if (character == ',' && !quoted)
            {
                if (current.Length > 0)
                    yield return current.ToString();
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        if (current.Length > 0)
            yield return current.ToString();
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

    private static bool IsDefault(string value) =>
        string.Equals(value, "default", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "inherit", StringComparison.OrdinalIgnoreCase);

    private static bool IsOff(string value) =>
        string.Equals(value, "off", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "none", StringComparison.OrdinalIgnoreCase);

    private static bool Switch(string key, string value) => value.ToLowerInvariant() switch
    {
        "on" or "true" or "yes" or "1" => true,
        "off" or "false" or "no" or "0" => false,
        _ => throw new UsageException(key + " expects on or off, not \"" + value + "\"."),
    };

    private static TextCapitalization Capitalization(string value) => value.ToLowerInvariant() switch
    {
        "none" or "off" => TextCapitalization.None,
        "all" or "allcaps" or "upper" => TextCapitalization.AllCaps,
        "small" or "smallcaps" => TextCapitalization.SmallCaps,
        _ => throw new UsageException("caps expects none, all, or small, not \"" + value + "\"."),
    };

    private static TextAlignment Alignment(string value) => value.ToLowerInvariant() switch
    {
        "left" or "start" => TextAlignment.Left,
        "center" or "centre" => TextAlignment.Center,
        "right" or "end" => TextAlignment.Right,
        "justify" or "both" => TextAlignment.Justify,
        _ => throw new UsageException(
            "align expects left, center, right, or justify, not \"" + value + "\"."),
    };

    private static ListKind List(string value) => value.ToLowerInvariant() switch
    {
        "none" or "off" => ListKind.None,
        "bullet" or "unordered" => ListKind.Bullet,
        "numbered" or "ordered" or "number" => ListKind.Numbered,
        _ => throw new UsageException("list expects none, bullet, or numbered, not \"" + value + "\"."),
    };

    private static float Points(string key, string value)
    {
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ||
            float.IsNaN(parsed) || float.IsInfinity(parsed))
        {
            throw new UsageException(key + " expects a finite number of points, not \"" + value + "\".");
        }

        return parsed;
    }

    private static float PositivePoints(string key, string value)
    {
        float parsed = Points(key, value);
        if (parsed <= 0)
            throw new UsageException(key + " must be greater than zero.");
        return parsed;
    }

    private static float LineHeightPoints(string key, string value) =>
        Math.Min(PositivePoints(key, value), ParagraphStyle.MaxLineHeight);

    private static int NonNegativeInt(string key, string value)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) || parsed < 0)
            throw new UsageException(key + " expects a whole number of zero or more, not \"" + value + "\".");
        return parsed;
    }

    private static int ParagraphIndex(List<RichTextParagraph> paragraphs, string token, bool allowEnd = false)
    {
        int limit = allowEnd ? paragraphs.Count : paragraphs.Count - 1;

        if (token == "$")
            return Math.Max(0, paragraphs.Count - 1);
        if (allowEnd && (token == "end" || token == "+"))
            return paragraphs.Count;

        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
            throw new UsageException("Expected a paragraph index, not \"" + token + "\".");

        if (index < 0 || index > limit)
        {
            throw new UsageException(
                "Paragraph " + index + " is out of range; the document has " + paragraphs.Count + " paragraph(s).");
        }

        return index;
    }

    private static (int Start, int End) ParagraphRange(List<RichTextParagraph> paragraphs, string token)
    {
        token = token.Trim();
        if (token is "*" or "all")
            return (0, paragraphs.Count - 1);

        int dash = token.IndexOf('-', 1);
        if (dash < 0)
        {
            int single = ParagraphIndex(paragraphs, token);
            return (single, single);
        }

        int start = ParagraphIndex(paragraphs, token[..dash]);
        int end = ParagraphIndex(paragraphs, token[(dash + 1)..]);
        if (end < start)
            throw new UsageException("Paragraph range \"" + token + "\" ends before it starts.");

        return (start, end);
    }

    private static (int Start, int Length) CharacterRange(RichTextParagraph paragraph, string token)
    {
        token = token.Trim();
        if (token is "*" or "all")
            return (0, paragraph.Length);

        int dash = token.IndexOf('-', 1);
        if (dash < 0)
        {
            int only = CharacterOffset(paragraph, token);
            return (only, Math.Min(1, paragraph.Length - only));
        }

        int start = CharacterOffset(paragraph, token[..dash]);
        int end = CharacterOffset(paragraph, token[(dash + 1)..]);
        if (end < start)
            throw new UsageException("Character range \"" + token + "\" ends before it starts.");

        return (start, end - start);
    }

    private static int CharacterOffset(RichTextParagraph paragraph, string token)
    {
        token = token.Trim();
        if (token == "$" || token.Length == 0)
            return paragraph.Length;

        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int offset))
            throw new UsageException("Expected a character offset, not \"" + token + "\".");

        if (offset < 0 || offset > paragraph.Length)
        {
            throw new UsageException(
                "Character offset " + offset + " is out of range; the paragraph has " +
                paragraph.Length + " character(s).");
        }

        return offset;
    }

    private static string Field(string[] fields, int index, string name)
    {
        if (index >= fields.Length)
            throw new UsageException("Missing " + name + " field.");
        return fields[index];
    }

    /// <summary>
    /// The rest of the operation from field <paramref name="index"/> onwards,
    /// colons and all. This is what makes <c>append:see 3:14 below</c> mean what
    /// it looks like.
    /// </summary>
    /// <remarks>
    /// <paramref name="unescape"/> is off for the <c>image</c> verb, whose tail
    /// carries a file path. Escapes and paths do not mix: on Windows a directory
    /// called <c>temp</c> or <c>new</c> would turn into a tab or a newline, and
    /// the failure would be a file-not-found error naming a path the caller never
    /// typed. That field needs no escapes - its parser splits on commas and equals
    /// signs, and a value containing a comma can be quoted.
    /// </remarks>
    private static string TailFrom(string operation, int index, bool unescape = true, string? name = null)
    {
        int position = 0;
        for (int field = 0; field < index; field++)
        {
            position = IndexOfUnescapedColon(operation, position);
            if (position < 0)
            {
                // A named tail says which field is missing, because for those
                // the caller is thinking in field names rather than positions.
                throw new UsageException(name is null
                    ? "Missing text after field " + field + "."
                    : "Missing " + name + " field.");
            }

            position++;
        }

        string tail = operation[position..];
        return unescape ? Unescape(tail) : tail;
    }

    /// <summary>Splits an operation into its colon-separated fields, honouring <c>\:</c>.</summary>
    private static string[] SplitFields(string operation)
    {
        var fields = new List<string>();
        int start = 0;

        while (true)
        {
            int colon = IndexOfUnescapedColon(operation, start);
            if (colon < 0)
            {
                fields.Add(operation[start..]);
                break;
            }

            fields.Add(operation[start..colon]);
            start = colon + 1;
        }

        return [.. fields];
    }

    private static int IndexOfUnescapedColon(string value, int start)
    {
        for (int i = start; i < value.Length; i++)
        {
            if (value[i] == '\\')
            {
                i++;
                continue;
            }

            if (value[i] == ':')
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Resolves the escapes an operation may contain.
    /// </summary>
    /// <remarks>
    /// A backslash before anything that is not an escape keeps <em>both</em>
    /// characters. That is not pedantry: a Windows path is an ordinary thing to
    /// write in an <c>image</c> operation, and a rule that swallowed every
    /// backslash would silently turn it into a path that does not exist. The
    /// escapes that do mean something are the short list below.
    /// </remarks>
    private static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0)
            return value;

        var builder = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                builder.Append(value[i]);
                continue;
            }

            char next = value[++i];
            switch (next)
            {
                case 'n': builder.Append('\n'); break;
                case 't': builder.Append('\t'); break;
                case 'r': builder.Append('\r'); break;
                case ':': builder.Append(':'); break;
                case '\\': builder.Append('\\'); break;
                default:
                    builder.Append('\\');
                    builder.Append(next);
                    break;
            }
        }

        return builder.ToString();
    }

    private static string[] SplitLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');
}
