using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Odt;

/// <summary>
/// Tracked deletions that hold whole tables. ODF's body is the text with its
/// deletions taken out, so a deleted table and the deleted paragraphs around it
/// are one <c>text:changed-region</c>, marked by a <c>text:change</c> in the
/// paragraph the text goes on in. Written cell by cell instead, the table and
/// its paragraph ends came back as kept (<c>tdf132944.odt</c>,
/// <c>fdo66304-1.odt</c>).
/// </summary>
public static partial class OdtWriter
{
    /// <summary>
    /// A stretch of the body that a change deleted, tables and all.
    /// <see cref="Start"/> and <see cref="End"/> index the joined document, and
    /// the text goes on in the paragraph at <see cref="End"/>.
    /// </summary>
    private sealed record DeletedStretch(int Start, int End, RichTextDocument Marked, RichTextDocument Content, int From, int To, ParagraphStyle Next);

    /// <summary>
    /// Finds the deleted stretches of <paramref name="joined"/> that hold a
    /// table, records them, and returns the document with each paragraph a
    /// stretch ends at opening the page the stretch did.
    /// </summary>
    private static RichTextDocument PlanDeletedStretches(RichTextDocument unjoined, RichTextDocument joined, OdtWriteContext context)
    {
        if (joined.Tables.Count == 0 || joined.Tables.Count != unjoined.Tables.Count ||
            !unjoined.Tables.Any(table => IsDeleted(unjoined, table)))
            return joined;

        // Where each paragraph of the joined document starts in the other one.
        var starts = new int[joined.ParagraphCount + 1];
        for (int i = 0; i < joined.ParagraphCount; i++)
            starts[i + 1] = starts[i] + 1 + (joined.ParagraphCount == unjoined.ParagraphCount
                ? 0
                : joined.Paragraphs[i].Text.AsSpan().Count(DeletedBreak));
        if (starts[^1] != unjoined.ParagraphCount)
            return joined;

        RichTextDocument? content = null;
        RichTextParagraph[] paragraphs = [.. joined.Paragraphs];
        for (int index = 0; index < joined.ParagraphCount;)
        {
            (int end, bool holdsTable) = StretchFrom(index);
            if (!holdsTable || end >= joined.ParagraphCount || DocumentTable.StartingAt(joined.Tables, end) is not null ||
                joined.Sections.Any(section => section.ParagraphIndex > index && section.ParagraphIndex <= end))
            {
                index = Math.Max(index + 1, DocumentTable.StartingAt(joined.Tables, index)?.ParagraphEnd ?? end);
                continue;
            }

            content ??= WithoutRevisions(unjoined, context);
            RichTextParagraph first = unjoined.Paragraphs[starts[index]];
            bool opensWithTable = DocumentTable.StartingAt(joined.Tables, index) is not null;
            context.DeletedStretches[index] = new DeletedStretch(index, end, unjoined, content, starts[index], starts[end], NextStyle(paragraphs[end], context));
            ParagraphStyle host = paragraphs[end].Style;

            // A list item keeps its own formatting whatever is joined to it, and
            // so would hand it to the first deleted paragraph. The body has the
            // item as a plain paragraph instead, which the deletion's last
            // paragraph makes an item again.
            if (host.List is not null || host.ListKind != ListKind.None)
                host = host with { List = null, ListKind = ListKind.None, IndentLevel = 0, LeftIndent = null, FirstLineIndent = null };

            // A reader leaves the breaks of the paragraph it finds with the
            // first deleted paragraph; the last one's break is told by the
            // deleted paragraph before it.
            if (!opensWithTable)
            {
                host = host with
                {
                    PageBreakBefore = first.Style.PageBreakBefore,
                    ColumnBreakBefore = first.Style.ColumnBreakBefore,
                    PageBreakBeforeInDeletion = false,
                };
            }

            if (host != paragraphs[end].Style)
            {
                paragraphs[end] = paragraphs[end].WithParagraphStyle(host);
                if (context.JoinedParts.Remove(joined.Paragraphs[end], out ParagraphStyle[]? parts))
                    context.JoinedParts[paragraphs[end]] = parts;
            }
            index = end + 1;
        }

        return context.DeletedStretches.Count == 0 ? joined : WithParagraphs(joined, paragraphs);

        // The end of the run of deleted paragraphs and tables from an index on.
        (int End, bool HoldsTable) StretchFrom(int from)
        {
            bool table = false;
            int at = from;
            while (at < joined.ParagraphCount)
            {
                if (DocumentTable.StartingAt(joined.Tables, at) is DocumentTable grid)
                {
                    int number = joined.Tables.ToList().IndexOf(grid);
                    if (grid.Position is not null || !IsDeleted(unjoined, unjoined.Tables[number]))
                        break;
                    table = true;
                    at = grid.ParagraphEnd;
                }
                else if (paragraphs[at].MarkStyle.Revision?.IsDeletion == true && AllDeleted(paragraphs[at]))
                {
                    at++;
                }
                else
                {
                    break;
                }
            }

            return (at, table);
        }
    }

    /// <summary>
    /// The style of what follows a stretch: where the paragraph the text goes on
    /// in opens with deleted paragraphs of its own, that of the first of them.
    /// </summary>
    private static ParagraphStyle NextStyle(RichTextParagraph paragraph, OdtWriteContext context) =>
        (context.JoinedParts.TryGetValue(paragraph, out ParagraphStyle[]? parts) && DeletedBeforeFirstBreak(paragraph)
            ? parts[0]
            : paragraph.Style) with { PageBreakBefore = false, ColumnBreakBefore = false };

    private static bool AllDeleted(RichTextParagraph paragraph) =>
        paragraph.Runs.All(static run => run.Length == 0 || run.Style.Revision?.IsDeletion == true);

    /// <summary>Whether every paragraph of a table and its end are deleted, which is how a reader marks a deleted table.</summary>
    private static bool IsDeleted(RichTextDocument document, DocumentTable table)
    {
        for (int i = table.ParagraphIndex; i < table.ParagraphEnd; i++)
        {
            if (document.Paragraphs[i].MarkStyle.Revision?.IsDeletion != true || !AllDeleted(document.Paragraphs[i]))
                return false;
        }

        return table.ParagraphEnd > table.ParagraphIndex;
    }

    /// <summary>The document as it was before its changes were marked, for writing what a region holds.</summary>
    private static RichTextDocument WithoutRevisions(RichTextDocument document, OdtWriteContext context)
    {
        var plain = new RichTextParagraph[document.ParagraphCount];
        for (int i = 0; i < plain.Length; i++)
        {
            RichTextParagraph paragraph = document.Paragraphs[i];
            RichTextParagraph copy = RichTextParagraph.Empty.WithParagraphStyle(paragraph.Style with { PageBreakBefore = false });
            int offset = 0;
            foreach (StyleRun run in paragraph.Runs)
            {
                if (run.Length > 0)
                    copy = copy.InsertText(offset, paragraph.Text.Substring(offset, run.Length), run.Style with { Revision = null });
                offset += run.Length;
            }

            plain[i] = copy.WithMarkStyle(paragraph.MarkStyle with { Revision = null });
            if (paragraph.Style.PageBreakBefore && i > 0)
                context.BreaksAfter.Add(plain[i - 1]);
        }

        return WithParagraphs(document, plain);
    }

    private static RichTextDocument WithParagraphs(RichTextDocument document, IEnumerable<RichTextParagraph> paragraphs) =>
        RichTextDocument.FromParagraphs(paragraphs)
            .WithRunningContent(document.RunningContent)
            .WithShapes(document.Shapes)
            .WithPageGeometry(document.PageGeometry)
            .WithTables(document.Tables)
            .WithStyleDefaults(document.StyleDefaults)
            .WithSections(document.Sections)
            .WithPageBackground(document.PageBackground)
            .WithNoteNumbering(document.NoteNumbering)
            .WithShowsRevisions(document.ShowsRevisions);

    /// <summary>A part of a deleted paragraph, or a deleted table.</summary>
    private readonly record struct DeletedPiece(int Paragraph, int Start, int End, DocumentTable? Table = null);

    /// <summary>
    /// Writes a stretch's regions, one for each change in it, and returns the
    /// marks that stand for them at the head of the paragraph the text goes on
    /// in. The last region ends the deletion with an empty paragraph in that
    /// paragraph's own style.
    /// </summary>
    private static List<XElement> BuildDeletedStretch(DeletedStretch stretch, PlainNumbering numbering, OdtWriteContext context)
    {
        numbering.InDeletion = true;
        var marks = new List<XElement>();
        var pieces = new List<DeletedPiece>();
        TextRevision? current = null;
        for (int index = stretch.From; index < stretch.To;)
        {
            RichTextParagraph paragraph = stretch.Marked.Paragraphs[index];
            if (DocumentTable.StartingAt(stretch.Marked.Tables, index) is DocumentTable table)
            {
                if (!Equals(current, paragraph.MarkStyle.Revision))
                    Close(paragraph.MarkStyle.Revision, followedBy: null);
                pieces.Add(new DeletedPiece(index, 0, 0, table));
                index = table.ParagraphEnd;
                continue;
            }

            int start = 0;
            int offset = 0;
            foreach (StyleRun run in paragraph.Runs)
            {
                if (run.Length == 0)
                    continue;
                ChangeTo(run.Style.Revision);
                offset += run.Length;
            }

            ChangeTo(paragraph.MarkStyle.Revision);
            pieces.Add(new DeletedPiece(index, start, offset));
            index++;

            // The region before ends with what of the paragraph is its own,
            // which at the paragraph's start is the break before it.
            void ChangeTo(TextRevision? revision)
            {
                if (Equals(current, revision))
                    return;
                Close(revision, new DeletedPiece(index, start, offset));
                start = offset;
            }
        }

        Close(null, new DeletedPiece(-1, 0, 0));
        numbering.InDeletion = false;
        return marks;

        void Close(TextRevision? next, DeletedPiece? followedBy)
        {
            if (current is not null && pieces.Count > 0)
            {
                // A break after the last paragraph takes a paragraph to end at.
                if (followedBy is DeletedPiece last)
                    pieces.Add(last);
                else if (pieces[^1].Table is null)
                    pieces.Add(new DeletedPiece(-1, 0, 0));
                marks.Add(new XElement(
                    OdtNamespaces.Text + "change",
                    new XAttribute(OdtNamespaces.Text + "change-id", context.AddRegion(current, BuildDeletedPieces(stretch, pieces, numbering, context)))));
            }
            else if (current is not null && followedBy is DeletedPiece { Paragraph: >= 0 } only && only.End > only.Start)
            {
                marks.Add(new XElement(
                    OdtNamespaces.Text + "change",
                    new XAttribute(OdtNamespaces.Text + "change-id", context.AddRegion(current, BuildDeletedPieces(stretch, [only], numbering, context)))));
            }

            pieces.Clear();
            current = next;
        }
    }

    private static XElement[] BuildDeletedPieces(DeletedStretch stretch, IReadOnlyList<DeletedPiece> pieces,
        PlainNumbering numbering, OdtWriteContext context)
    {
        var written = new List<XElement>();
        for (int i = 0; i < pieces.Count;)
        {
            // Whole paragraphs and tables in a row are written together, so that
            // a list's items stay one list.
            int whole = i;
            while (whole < pieces.Count && IsWhole(pieces[whole]))
                whole++;
            if (whole > i)
            {
                int to = pieces[whole - 1].Table?.ParagraphEnd ?? pieces[whole - 1].Paragraph + 1;
                written.AddRange(BuildBlocks(stretch.Content, stretch.Content.Tables, pieces[i].Paragraph, to, context,
                    numbering: numbering));
                i = whole;
                continue;
            }

            RichTextDocument part = RichTextDocument.FromParagraphs([PartOf(pieces[i])]);
            written.AddRange(BuildBlocks(part, part.Tables, 0, 1, context, numbering: numbering));
            i++;
        }

        State(written.Count > 0 ? written[0] : null, pieces[0]);
        State(written.Count > 0 ? written[^1] : null, pieces[^1]);
        return [.. written];

        bool IsWhole(DeletedPiece piece) => piece.Table is not null ||
            piece.Paragraph >= 0 && piece.Start == 0 && piece.End == stretch.Content.Paragraphs[piece.Paragraph].Length;

        RichTextParagraph PartOf(DeletedPiece piece)
        {
            if (piece.Paragraph < 0)
                return RichTextParagraph.Empty.WithParagraphStyle(stretch.Next);

            RichTextParagraph whole = stretch.Content.Paragraphs[piece.Paragraph];
            RichTextParagraph part = RichTextParagraph.Empty.WithParagraphStyle(whole.Style);
            int offset = 0;
            foreach (StyleRun run in whole.Runs)
            {
                int from = Math.Max(offset, piece.Start);
                int to = Math.Min(offset + run.Length, piece.End);
                if (to > from)
                    part = part.InsertText(from - piece.Start, whole.Text[from..to], run.Style);
                offset += run.Length;
            }

            return part.WithMarkStyle(whole.MarkStyle);
        }

        void State(XElement? paragraph, DeletedPiece piece)
        {
            if (paragraph?.Name == OdtNamespaces.Text + "p")
                StateFormatting(paragraph, (piece.Paragraph < 0 ? stretch.Next : stretch.Content.Paragraphs[piece.Paragraph].Style).StyleName, context);
        }
    }

    private static ParagraphStyle WithBreaks(ParagraphStyle style, ParagraphStyle breaks) => style with
    {
        PageBreakBefore = breaks.PageBreakBefore,
        ColumnBreakBefore = breaks.ColumnBreakBefore,
        PageBreakBeforeInDeletion = breaks.PageBreakBeforeInDeletion,
        SoftPageBreakBefore = breaks.SoftPageBreakBefore,
        SoftPageMarkerOffsets = breaks.SoftPageMarkerOffsets,
    };

    /// <summary>
    /// Gives a deleted paragraph in a plain paragraph style an automatic style
    /// that says so. A reader takes the formatting of one without for that of
    /// the paragraph the deletion's mark is in.
    /// </summary>
    private static void StateFormatting(XElement paragraph, string? namedStyle, OdtWriteContext context)
    {
        string? name = (string?)paragraph.Attribute(OdtNamespaces.Text + "style-name");
        if (name is null || name == context.NoteDefaultStyleName || context.IsNamedParagraphStyle(name))
            paragraph.SetAttributeValue(OdtNamespaces.Text + "style-name", context.GetStatedParagraphStyleName(namedStyle));
    }
}
