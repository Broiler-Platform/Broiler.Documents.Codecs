using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.Odt;

/// <summary>
/// The lists of paragraphs a tracked deletion joined. ODF's body has one
/// paragraph where the document has several, the deleted ones in a
/// <c>text:changed-region</c>, and a reader gives each of them its list from
/// the one or the other: the first deleted paragraph takes the body paragraph's
/// where that is in a list and text follows the deletion, and the text after it
/// takes that of the region's last paragraph where it has formatting of its own
/// (<see cref="OdtReader"/>'s ReadDeletion, and LibreOffice).
/// </summary>
public static partial class OdtWriter
{
    /// <summary>
    /// One list as the document counts it, whichever <c>text:list</c>s it is
    /// written in. Each of them is annotated with it, for
    /// <see cref="NameContinuedLists"/> to have them carry on one another.
    /// </summary>
    /// <param name="byName">
    /// True where its <c>text:list</c>s share their style with others, so that
    /// only a name says which one is carried on.
    /// </param>
    private sealed class CountedList(bool byName)
    {
        public bool ByName { get; } = byName;

        /// <summary>True once a <c>text:list</c> of it has been written.</summary>
        public bool Started { get; private set; }

        /// <summary>Writes this list on in <paramref name="list"/>, and returns whether it had been started before.</summary>
        public bool Carry(XElement list)
        {
            list.AddAnnotation(this);
            bool continues = Started;
            Started = true;
            return continues;
        }
    }

    /// <summary>
    /// How a joined paragraph's parts are counted: the list each is in, by
    /// identity, and the number it states, if any. While the paragraph is
    /// written, <see cref="Current"/> is the part whose formatting a reader has
    /// given the paragraph so far.
    /// </summary>
    private sealed class JoinedPlan(ParagraphStyle[] styles, object?[] lists, int?[] starts, int current)
    {
        public IReadOnlyList<ParagraphStyle> Styles { get; } = styles;

        /// <summary>The list of the body's paragraph, where it is an item that names none.</summary>
        public CountedList? BodyList => ListOf(Current);

        /// <summary>The number the body's paragraph states.</summary>
        public int? BodyStart => starts[Current];

        /// <summary>The part whose formatting the paragraph has.</summary>
        public int Current { get; private set; } = current;

        public ParagraphStyle CurrentStyle => Styles[Current];

        public CountedList? ListOf(int part) => lists[part] as CountedList;

        public int? StartOf(int part) => starts[part];

        /// <summary>
        /// Whether a part reads back as it is with the formatting the paragraph
        /// has: it is the same paragraph, or another item of the same list. A
        /// number either states would be given to both.
        /// </summary>
        public bool IsCurrent(int part) => Current == part || Alike(styles, lists, starts, Current, part);

        /// <summary>The text goes on in <paramref name="part"/>.</summary>
        public void GoOnIn(int part) => Current = part;

        public static bool Alike(ParagraphStyle[] styles, object?[] lists, int?[] starts, int first, int second) =>
            ReferenceEquals(lists[first], lists[second]) && starts[first] is null && starts[second] is null &&
            WithBreaks(styles[first], styles[second]) == styles[second];
    }

    /// <summary>
    /// Counts the parts of a joined paragraph and decides which of them the
    /// body's paragraph is formatted as. That is the one the text goes on in,
    /// which is what a consumer that leaves deletions out should show. But where
    /// that one is in a list, a reader puts the first deleted paragraph in it as
    /// well, and counts it. Where that is not where the first one was, the body
    /// has the first one's formatting, and the region's last paragraph gives the
    /// text after the deletion its own.
    /// </summary>
    /// <param name="paragraph">The joined paragraph; a paragraph that is not joined is its own.</param>
    /// <param name="afterStretch">
    /// True where a deleted stretch stands before the paragraph: the stretch has
    /// counted the first part, and left the paragraph formatted as it.
    /// </param>
    /// <returns>The paragraph the body has.</returns>
    private static RichTextParagraph PlanJoined(RichTextParagraph paragraph, PlainNumbering numbering, OdtWriteContext context,
        bool afterStretch = false)
    {
        if (context.JoinedBodies.TryGetValue(paragraph, out RichTextParagraph? planned))
            return planned;
        if (!context.JoinedParts.TryGetValue(paragraph, out ParagraphStyle[]? styles))
            return paragraph;

        var lists = new object?[styles.Length];
        var starts = new int?[styles.Length];
        for (int i = 0; i < styles.Length; i++)
        {
            ParagraphStyle style = styles[i];
            if (style.List is ListReference reference)
            {
                lists[i] = reference.Definition;
                starts[i] = reference.RestartAt;
            }
            else if (style.ListKind == ListKind.None)
            {
                numbering.Restart();
            }
            else
            {
                if (afterStretch && i == 0 ? numbering.StartedAgain : numbering.StartsAgain(style))
                    starts[i] = 1;
                if (style.ListKind == ListKind.Numbered)
                    lists[i] = numbering.List;
            }
        }

        int last = styles.Length - 1;
        RichTextParagraph body = paragraph;
        int current = afterStretch || !DeletedBeforeFirstBreak(paragraph) ? 0 : last;
        if (current == last && !JoinedPlan.Alike(styles, lists, starts, 0, last) &&
            (InList(styles[last], context) || InList(styles[0], context) && !DeletedWithFirstBreak(paragraph)))
        {
            body = paragraph.WithParagraphStyle(WithBreaks(styles[0], paragraph.Style));
            current = 0;
            if (context.PageStarts.TryGetValue(paragraph, out PageStart? pageStart))
                context.PageStarts[body] = pageStart;
        }

        context.JoinedBodies[paragraph] = body;
        context.JoinedPlans[body] = new JoinedPlan(styles, lists, starts, current);
        return body;
    }

    /// <summary>True for a paragraph written in a <c>text:list</c>: an item, or a list header.</summary>
    private static bool InList(ParagraphStyle style, OdtWriteContext context) =>
        style.ListKind != ListKind.None ? !context.IsOutlineHeading(style) : IsListHeader(style);

    /// <summary>
    /// True when one change deleted all of the paragraph up to its first deleted
    /// break and the break. Where two did, neither's region holds the whole
    /// paragraph, and only the body can format it.
    /// </summary>
    private static bool DeletedWithFirstBreak(RichTextParagraph paragraph)
    {
        int breakAt = paragraph.Text.IndexOf(DeletedBreak);
        TextRevision? change = paragraph.StyleAt(breakAt).Revision;
        int offset = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            if (offset > breakAt)
                break;
            if (run.Length > 0 && !Equals(run.Style.Revision, change))
                return false;
            offset += run.Length;
        }

        return true;
    }

    /// <summary>
    /// The part a joined paragraph's first change ends right before, where that
    /// starts a page and nothing is kept ahead of it; null otherwise. The body's
    /// paragraph has that break then, which goes to the first deleted paragraph
    /// while the deletion is shown and to the text after it once it is accepted.
    /// Stated in the region it read back as a deleted break with an empty
    /// paragraph after it, and was lost with the deletion.
    /// </summary>
    private static int? PageStartAfterDeletion(ParagraphStyle[] styles, RichTextParagraph paragraph)
    {
        TextRevision? change = paragraph.StyleAt(0).Revision;
        int end = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            if (run.Length > 0 && !Equals(run.Style.Revision, change))
                break;
            end += run.Length;
        }

        if (change?.IsDeletion != true || end == 0 || paragraph.Text[end - 1] != DeletedBreak)
            return null;
        int part = paragraph.Text.AsSpan(0, end).Count(DeletedBreak);
        return styles[part] is { PageBreakBefore: true, PageBreakBeforeInDeletion: false } ? part : null;
    }

    /// <summary>
    /// A deleted paragraph without formatting of its own, which leaves that of
    /// the paragraph its text is put back into alone: an item keeps its place in
    /// its list, in every reader, where a list in the region would be another.
    /// </summary>
    private static XElement ParagraphWithoutFormatting(ParagraphStyle style, OdtWriteContext context)
    {
        string? name = context.NamedParagraphStyleId(style.StyleName) ?? context.NoteDefaultStyleName;
        return new XElement(
            OdtNamespaces.Text + "p",
            name is null ? null : new XAttribute(OdtNamespaces.Text + "style-name", name));
    }

    /// <summary>
    /// Has the <c>text:list</c>s of one list carry on one another, by name,
    /// where that is not plain from the file. This looks at what was written, in
    /// the order it is read, as shapes are not built in the order they stand.
    /// </summary>
    /// <remarks>
    /// LibreOffice carries <c>text:continue-numbering</c> on from the list
    /// straight before only, and starts it again otherwise; the attribute stays
    /// for a consumer that knows nothing else. Nor does it carry on a list named
    /// before it has been met. A deletion's region stands ahead of the body, and
    /// is read at its mark by others, so which of the two comes first depends on
    /// the reader: the first list of the region and the first of the body name
    /// each other, and either reader passes over the name it has not met.
    /// </remarks>
    private static void NameContinuedLists(IEnumerable<XElement> content, OdtWriteContext context)
    {
        XName styleName = OdtNamespaces.Text + "style-name";
        var regions = context.Regions.ToDictionary(static region => (string)region.Attribute(OdtNamespaces.Text + "id")!);
        var order = new List<CountedList>();
        var written = new Dictionary<CountedList, List<(XElement List, bool Deleted, bool AfterAnother)>>();
        string? before = null;
        foreach (XElement element in content.DescendantsAndSelf())
        {
            if (element.Name == OdtNamespaces.Text + "change" &&
                regions.TryGetValue((string?)element.Attribute(OdtNamespaces.Text + "change-id") ?? string.Empty, out XElement? region))
            {
                foreach (XElement list in region.Descendants(OdtNamespaces.Text + "list"))
                    Add(list, deleted: true);
            }
            else if (element.Name == OdtNamespaces.Text + "list")
            {
                Add(element, deleted: false);
            }
        }

        foreach (CountedList counted in order)
        {
            List<(XElement List, bool Deleted, bool AfterAnother)> lists = written[counted];
            bool byName = counted.ByName || lists.Exists(static list => list.Deleted);
            XElement? deleted = null;
            XElement? kept = null;
            foreach (var (list, isDeleted, afterAnother) in lists)
            {
                if ((isDeleted ? deleted ?? kept : kept ?? deleted) is XElement earlier && (byName || afterAnother))
                    ContinueList(list, earlier, context);
                if (isDeleted && deleted is null && kept is not null)
                    ContinueList(lists[0].List, list, context);
                if (isDeleted)
                    deleted = list;
                else
                    kept = list;
            }
        }

        void Add(XElement list, bool deleted)
        {
            // A list without a style is a level of the one it is in.
            if ((string?)list.Attribute(styleName) is not string style)
                return;

            if (list.Annotation<CountedList>() is CountedList counted)
            {
                if (!written.TryGetValue(counted, out var lists))
                {
                    written[counted] = lists = [];
                    order.Add(counted);
                }

                lists.Add((list, deleted, style != before));
            }

            if (!deleted)
                before = style;
        }
    }
}
