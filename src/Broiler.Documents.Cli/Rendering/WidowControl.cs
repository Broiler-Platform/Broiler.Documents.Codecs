using Broiler.Documents.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.Documents.Cli.Rendering;

/// <summary>
/// Takes widow and orphan control off the paragraphs it would be laid out
/// wrongly for. Only what is laid out changes; the document keeps what it states.
/// </summary>
/// <remarks>
/// <para>
/// <c>DocumentLayout</c> keeps the lines a paragraph states together wherever the
/// paragraph stands. Three places are different, and a document Word saved as RTF
/// states the control on nearly every paragraph, so it meets them all:
/// </para>
/// <para>
/// <b>A table row that may split.</b> Writer turns the control off there "for
/// compatibility reasons" (<c>WidowsAndOrphans</c> in <c>widorp.cxx</c>), except
/// in a floating table of a Word document. Over 36 generated tables that takes
/// the words on LibreOffice's page from 99.2 % to all of them.
/// </para>
/// <para>
/// <b>Columns that are balanced</b>, because text follows them on the same page.
/// The layout stops balancing a section as soon as one of its paragraphs keeps
/// lines: 31 and 28 lines side by side became 46 and 4 and another page. Over 48
/// generated sections, 29 came out with LibreOffice's number of pages that way,
/// and all 48 do without the control. Columns nothing follows are filled one
/// after the other, and keep it.
/// </para>
/// <para>
/// <b>A paragraph that anchors a shape placed by the page.</b> Where its first
/// lines do not fit, the layout moves the paragraph to the next page, but leaves
/// the shape behind and draws it again there. Of 270 generated documents, 23
/// showed their picture twice, and so did <c>tdf135581.odt</c> saved as RTF. A
/// shape placed by its paragraph moves with it, and keeps the control.
/// </para>
/// </remarks>
internal static class WidowControl
{
    private static readonly ParagraphStyleDelta Unstated = new() { SetLineCounts = true };

    /// <summary>The document to lay out in place of <paramref name="document"/>; the same one where nothing has to change.</summary>
    public static RichTextDocument ForLayout(RichTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        IReadOnlyList<RichTextParagraph> paragraphs = document.Paragraphs;
        if (!paragraphs.Any(KeepsLines))
            return document;

        var off = new bool[paragraphs.Count];
        foreach (DocumentTable table in document.Tables)
            MarkSplittingRows(table, off);
        foreach (DocumentSection section in document.Sections.Where(section => IsBalanced(document, section)))
            Mark(off, section.ParagraphIndex, section.ParagraphCount, true);
        foreach (DocumentShape shape in document.Shapes.Where(shape => shape.OffsetFromPage))
            Mark(off, shape.ParagraphIndex, 1, true);

        for (int start = 0; start < off.Length; start++)
        {
            int end = start;
            bool keepsLines = false;
            for (; end < off.Length && off[end]; end++)
                keepsLines |= KeepsLines(paragraphs[end]);

            if (keepsLines)
            {
                document = document.ApplyParagraphStyle(
                    new RichTextRange(document.PositionAt(start, 0), document.ParagraphEnd(document.PositionAt(end - 1, 0))),
                    Unstated);
            }

            start = end;
        }

        return document;
    }

    private static bool KeepsLines(RichTextParagraph paragraph) =>
        paragraph.Style.OrphanLines is > 0 || paragraph.Style.WidowLines is > 0;

    private static void MarkSplittingRows(DocumentTable table, bool[] off)
    {
        // A floating table keeps the control, and so does everything in it.
        if (table.IsFloating)
        {
            Mark(off, table.ParagraphIndex, table.ParagraphCount, false);
            return;
        }

        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                Mark(off, cell.ParagraphIndex, cell.ParagraphCount, row.CanSplit);
                foreach (DocumentTable nested in cell.Tables)
                    MarkSplittingRows(nested, off);
            }
        }
    }

    /// <summary>True for columns that end on a page with text after them, which are made equally long.</summary>
    private static bool IsBalanced(RichTextDocument document, DocumentSection section)
    {
        if (section.ColumnCount < 2 || section.DontBalanceColumns || section.ParagraphEnd >= document.ParagraphCount)
            return false;

        DocumentSection? next = DocumentSection.Containing(document.Sections, section.ParagraphEnd);
        return next is null || next.BreakType == SectionBreakType.Continuous;
    }

    private static void Mark(bool[] off, int start, int count, bool value)
    {
        int from = Math.Clamp(start, 0, off.Length);
        off.AsSpan(from, Math.Clamp(count, 0, off.Length - from)).Fill(value);
    }
}
