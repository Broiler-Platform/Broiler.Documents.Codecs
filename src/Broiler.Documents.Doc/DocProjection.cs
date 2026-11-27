using System;
using System.Collections.Generic;
using System.Text;
using Broiler.Documents.Model;

namespace Broiler.Documents.Doc;

internal sealed partial class DocReader
{
    private RichTextDocument Project(Body body, FormattingRun[] characterRuns, FormattingRun[] paragraphRuns,
        Dictionary<int, byte> sectionBreaks)
    {
        Styles styles = ReadStyles();
        ListProjection?[] lists = ReadLists();
        HashSet<int> anchors = ReadStoryAnchors();
        var output = new List<RichTextParagraph>();
        var tables = new List<DocumentTable>();
        var table = new TableProjection(this, output, tables);
        var fields = new Stack<Field>();
        var fragments = new List<RichTextParagraph>();
        var buffer = new StringBuilder();
        int pieceIndex = 0;
        int hiddenFields = 0;
        bool pageBreak = false;
        bool awaitingLowSurrogate = false;
        InlineStyle currentStyle = default;
        char[] text = body.Text;
        int sourceParagraphCount = 0;

        for (int start = 0; start < text.Length;)
        {
            _request.CancellationToken.ThrowIfCancellationRequested();
            CheckBudget(++sourceParagraphCount, Math.Min(262_144, 4L * _request.Limits.MaxParagraphCount));
            int end = start;
            while (end < text.Length - 1 && text[end] is not ('\r' or '\a' or '\f' or '\u000e'))
            {
                end++;
                if ((end & 8191) == 0)
                    _request.CancellationToken.ThrowIfCancellationRequested();
            }
            int endPieceIndex = pieceIndex;
            while (end >= body.Pieces[endPieceIndex].End)
                endPieceIndex++;
            Piece endPiece = body.Pieces[endPieceIndex];
            FormattingRun pap = Lookup(paragraphRuns, endPiece.FilePosition(end));
            var properties = new ParagraphProperties();
            InlineStyle basis = ResolveParagraphStyle(styles, pap.Style, properties);
            ApplyParagraph(pap.Properties, properties);
            ApplyParagraph(endPiece.Properties, properties);
            if (properties.ListIndex != 0)
            {
                int index = properties.ListIndex - 1;
                int level = properties.ListLevel;
                if ((uint)index < (uint)lists.Length && lists[index] is ListProjection numbering
                    && (uint)level < (uint)numbering.Paragraphs.Length)
                {
                    if (numbering.Paragraphs[level].Length != 0)
                    {
                        properties = new ParagraphProperties();
                        ResolveParagraphStyle(styles, pap.Style, properties);
                        ApplyParagraph(numbering.Paragraphs[level], properties);
                        ApplyParagraph(pap.Properties, properties);
                        ApplyParagraph(endPiece.Properties, properties);
                    }
                    var list = new ListReference(numbering.Definition, level);
                    properties.Style = properties.Style with { List = list, ListKind = list.Kind, IndentLevel = level };
                }
                else
                {
                    Loss("doc.lists.omitted", "A list label could not be represented.");
                }
            }

            CharacterProperties character = default;
            int nextBoundary = start;
            for (int cp = start; cp <= end; cp++)
            {
                if ((cp & 8191) == 0)
                    _request.CancellationToken.ThrowIfCancellationRequested();
                if (cp >= nextBoundary)
                {
                    while (cp >= body.Pieces[pieceIndex].End)
                        pieceIndex++;
                    Piece piece = body.Pieces[pieceIndex];
                    int fc = piece.FilePosition(cp);
                    FormattingRun chp = Lookup(characterRuns, fc);
                    character = ApplyCharacter(chp.Properties, new CharacterProperties(basis), basis, styles);
                    character = ApplyCharacter(piece.Properties, character, basis, styles);
                    int distance = chp.End - fc;
                    nextBoundary = cp + Math.Min(piece.End - cp, (int)((distance + (long)piece.Stride - 1) / piece.Stride));
                }
                char value = text[cp];
                if (awaitingLowSurrogate)
                    Require(char.IsLowSurrogate(value) && !character.Deleted && hiddenFields == 0 && !anchors.Contains(cp),
                        "A DOC text range splits a UTF-16 character.");
                if (character.Deleted || character.Inserted)
                    Loss("doc.revisions.omitted", "Tracked changes were imported in final view without change history.");
                if (character.Object)
                    Loss("doc.objects.omitted", "Pictures or embedded objects were omitted.");
                if (character.Deleted)
                {
                    Require(value is not ('\a' or '\u0013' or '\u0014' or '\u0015'),
                        "A tracked deletion crosses DOC table or field boundaries.");
                    continue;
                }

                switch (value)
                {
                    case '\u0013':
                        CheckBudget(fields.Count + 1, _request.Limits.MaxGroupDepth);
                        fields.TryPeek(out Field? parent);
                        fields.Push(new Field { Link = parent?.Link });
                        hiddenFields++;
                        continue;
                    case '\u0014':
                        Require(fields.TryPeek(out Field? current) && !current.Display, "An unbalanced DOC field separator was found.");
                        current!.Display = true;
                        hiddenFields--;
                        if (current.InstructionsOverflowed)
                            Warn("doc.fields.inert", "A long field instruction was omitted.");
                        else
                            current.Link = ReadFieldTarget(current.Instructions.ToString()) ?? current.Link;
                        continue;
                    case '\u0015':
                        Require(fields.TryPop(out Field? finished), "An unbalanced DOC field end was found.");
                        if (!finished!.Display)
                            hiddenFields--;
                        if (finished.HasDisplay && fields.TryPeek(out Field? outer))
                            outer.HasDisplay = true;
                        if (!finished.HasDisplay && (finished.Instructions.Length != 0 || finished.Display))
                            Loss("doc.fields.result", "A DOC field had no saved display content.");
                        continue;
                }

                if (hiddenFields != 0)
                {
                    if (fields.TryPeek(out Field? field) && !field.Display)
                    {
                        if (field.Instructions.Length < 8192)
                            field.Instructions.Append(value);
                        else
                            field.InstructionsOverflowed = true;
                    }
                    continue;
                }
                if (value is '\u0001' or '\b')
                {
                    Loss("doc.objects.omitted", "Pictures or embedded objects were omitted.");
                    continue;
                }
                if (anchors.Contains(cp) || value is '\u0002' or '\u0005')
                {
                    Loss("doc.stories.omitted", "A reference to omitted running content, a note or a comment was removed.");
                    continue;
                }
                if (value is '\r' or '\a' or '\f' or '\u000e')
                    continue;
                if (value == '\v')
                    value = '\u2028';
                else if ((value < ' ' && value != '\t') || (value is '\ufffe' or '\uffff'))
                {
                    Warn("doc.controls.omitted", "An unsupported Word text control was omitted.");
                    continue;
                }

                InlineStyle style = character.Style;
                if (fields.TryPeek(out Field? active))
                {
                    active.HasDisplay = true;
                    if (style.LinkHref is null && active.Link is not null)
                        style = style with { LinkHref = active.Link };
                }
                Require(char.IsLowSurrogate(value) == awaitingLowSurrogate, "The DOC body contains an incomplete UTF-16 character.");
                if (!awaitingLowSurrogate && style != currentStyle)
                {
                    FlushFragment(buffer, fragments, currentStyle);
                    currentStyle = style;
                }
                buffer.Append(value);
                awaitingLowSurrogate = char.IsHighSurrogate(value);
                CheckBudget(buffer.Length, _request.Limits.MaxRunLength);
            }

            char mark = text[end];
            if ((!character.Deleted && hiddenFields == 0) || end == text.Length - 1)
            {
                FlushFragment(buffer, fragments, currentStyle);
                bool layoutBreak = mark is '\f' or '\u000e';
                if (fragments.Count != 0 || !layoutBreak)
                {
                    ParagraphStyle style = properties.Style;
                    if (pageBreak)
                        style = style with { PageBreakBefore = true };
                    table.Add(JoinFragments(fragments, 0, fragments.Count).WithParagraphStyle(style)
                        .WithMarkStyle(character.Style), properties, mark);
                    pageBreak = false;
                }
                fragments.Clear();
                if (sectionBreaks.TryGetValue(end, out byte kind))
                {
                    Require(mark == '\f', "A DOC section end has no corresponding break control.");
                    pageBreak = kind >= 2;
                    if (kind is 1 or > 2)
                        Loss("doc.sections.breaks", "A column or page-parity section break was simplified.");
                }
                else if (mark == '\f')
                {
                    pageBreak = true;
                }
                if (mark == '\u000e')
                    Loss("doc.sections.columns", "A column break was omitted.");
            }
            start = end + 1;
        }
        Require(fields.Count == 0, "A DOC field is unterminated.");
        Require(!awaitingLowSurrogate, "The DOC body ends with an incomplete UTF-16 character.");
        table.Finish();
        return RichTextDocument.FromParagraphs(output).WithTables(tables);
    }

    private void FlushFragment(StringBuilder buffer, List<RichTextParagraph> fragments, InlineStyle style)
    {
        if (buffer.Length == 0)
            return;
        CheckBudget(buffer.Length, _request.Limits.MaxRunLength);
        CheckBudget(fragments.Count + 1, 131_072);
        fragments.Add(RichTextParagraph.Create(buffer.ToString(), style));
        buffer.Clear();
    }

    // Balanced concatenation avoids repeatedly copying the accumulated text and runs.
    private static RichTextParagraph JoinFragments(List<RichTextParagraph> paragraphs, int at, int count)
    {
        if (count == 0)
            return RichTextParagraph.Empty;
        if (count == 1)
            return paragraphs[at];
        int first = count / 2;
        return JoinFragments(paragraphs, at, first).Append(JoinFragments(paragraphs, at + first, count - first));
    }

    private HashSet<int> ReadStoryAnchors()
    {
        var anchors = new HashSet<int>();
        foreach (var (index, entrySize) in new[] { (2, 2), (4, 30), (46, 2) })
        {
            byte[] plc = Table(index);
            if (plc.Length == 0)
                continue;
            Require(plc.Length >= 4 && (plc.Length - 4) % (4 + entrySize) == 0, "A DOC story reference index is malformed.");
            int count = (plc.Length - 4) / (4 + entrySize);
            CheckBudget(count, 262_144);
            for (int i = 0; i < count; i++)
            {
                int cp = I32(plc, i * 4);
                Require(cp >= 0 && cp < _bodyLength, "A DOC story reference points outside the body.");
                anchors.Add(cp);
            }
        }
        return anchors;
    }

    private string? ReadFieldTarget(string instruction)
    {
        ReadOnlySpan<char> text = instruction.AsSpan().Trim();
        const string command = "HYPERLINK";
        if (text.Length <= command.Length || !text[..command.Length].Equals(command, StringComparison.OrdinalIgnoreCase)
            || !char.IsWhiteSpace(text[command.Length]))
        {
            Warn("doc.fields.inert", "A field's saved display text was retained as inert text.");
            return null;
        }

        text = text[command.Length..].TrimStart();
        bool bookmark = text.StartsWith("\\l ".AsSpan(), StringComparison.OrdinalIgnoreCase);
        if (bookmark)
            text = text[3..].TrimStart();
        string? target = ReadFieldArgument(ref text);
        ReadOnlySpan<char> switches = text.TrimStart();
        if (!bookmark && switches.StartsWith("\\l ".AsSpan(), StringComparison.OrdinalIgnoreCase))
        {
            switches = switches[3..].TrimStart();
            string? fragment = ReadFieldArgument(ref switches);
            target = fragment is null ? null : target + "#" + fragment;
        }
        else if (bookmark)
        {
            target = "#" + target;
        }
        if (DocumentLinkTarget.IsAllowed(target))
            return target;

        Warn("doc.links.omitted", "A hyperlink target was stripped by the shared link policy.");
        return null;
    }

    private static string? ReadFieldArgument(ref ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
            return null;
        if (text[0] == '"')
        {
            int quote = text[1..].IndexOf('"');
            if (quote < 0 || (quote > 0 && text[quote] == '\\'))
                return null;
            string argument = text.Slice(1, quote).ToString();
            text = text[(quote + 2)..];
            return argument;
        }
        int space = text.IndexOfAny(' ', '\t', '\r');
        if (space < 0)
            space = text.Length;
        string result = text[..space].ToString();
        text = text[space..];
        return result;
    }

    private sealed class Field
    {
        internal StringBuilder Instructions { get; } = new();
        internal bool Display;
        internal bool HasDisplay;
        internal bool InstructionsOverflowed;
        internal string? Link;
    }
}
