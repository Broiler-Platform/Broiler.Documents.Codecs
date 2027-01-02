using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Documents.Model;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>The page a sheet is printed on, with its header and footer.</summary>
internal sealed record SheetPage(PageGeometry Geometry, RunningContent Running)
{
    /// <summary>
    /// The page of a sheet that states none. The model's own stands in for it
    /// (<see cref="PageGeometry.A4"/>, "for a document that states none"), and the program
    /// that prints the sheet may choose another.
    /// </summary>
    public static SheetPage Unstated { get; } = new(PageGeometry.A4, RunningContent.Empty);

    public bool IsUnstated => Running.IsEmpty && Geometry == PageGeometry.A4;

    /// <summary>
    /// Whether the sheet states its paper. Margins without one come with the exact size of the
    /// model's own, which no file states: its 595.276 points are not quite the 210 mm of an A4.
    /// </summary>
    public bool StatesPaper => Geometry.Width != PageGeometry.A4.Width || Geometry.Height != PageGeometry.A4.Height;

    /// <summary>The pages of the sheets that start at the given paragraphs of a document.</summary>
    public static IReadOnlyList<SheetPage> Of(RichTextDocument document, IEnumerable<int> paragraphs) =>
        [.. paragraphs.Select(paragraph =>
        {
            DocumentSection? section = DocumentSection.Containing(document.Sections, paragraph);
            PageGeometry? geometry = section?.Page ?? document.PageGeometry;
            return new SheetPage(
                geometry is { IsUsable: true } ? geometry : PageGeometry.A4,
                section is null ? document.RunningContent : document.RunningContentFor(section));
        })];

    /// <summary>
    /// The document of a workbook with each sheet on its page. The sheets need sections of their
    /// own where one is printed on another page than the first, or under another header.
    /// </summary>
    /// <param name="always">Whether several sheets have sections in any case. A format without them then reports one it cannot write.</param>
    public static RichTextDocument Apply(RichTextDocument document, IReadOnlyList<SheetPage> pages, bool always)
    {
        document = document.WithPageGeometry(pages[0].Geometry).WithRunningContent(pages[0].Running);
        bool same = !always && pages.All(page => page.Geometry == pages[0].Geometry && IsSame(page.Running, pages[0].Running));
        return pages.Count < 2 || pages.Count != document.Tables.Count || same
            ? document
            : document.WithSections([.. document.Tables.Select((table, index) => new DocumentSection(
                table.ParagraphIndex, table.ParagraphCount, 1, 0, pages[index].Geometry, pages[index].Running,
                breakType: index == 0 ? SectionBreakType.Continuous : SectionBreakType.NextPage))]);
    }

    private static bool IsSame(RunningContent left, RunningContent right)
    {
        static bool Equal(IReadOnlyList<RichTextParagraph> left, IReadOnlyList<RichTextParagraph> right) =>
            left.Count == right.Count && left.Zip(right).All(pair =>
                pair.First.Text == pair.Second.Text && pair.First.Style.Equals(pair.Second.Style) && pair.First.Runs.SequenceEqual(pair.Second.Runs));

        return ReferenceEquals(left, right) || (left.DifferentFirstPage == right.DifferentFirstPage &&
            Enum.GetValues<PageSelection>().All(selection =>
                Equal(left.Header(selection), right.Header(selection)) && Equal(left.Footer(selection), right.Footer(selection))));
    }
}
