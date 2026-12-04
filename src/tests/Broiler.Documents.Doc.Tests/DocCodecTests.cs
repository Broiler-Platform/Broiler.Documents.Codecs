using System.Security.Cryptography;
using Broiler.Documents.Docx;
using Broiler.Documents.Model;
using Broiler.Documents.Odt;
using Broiler.Documents.Pagination;
using static Broiler.Documents.Doc.Tests.DocFixture;

namespace Broiler.Documents.Doc.Tests;

public sealed class DocCodecTests
{
    private static readonly DocDocumentCodec Codec = new();

    [Theory]
    [InlineData(0xc1, false, "FD41E18459674BE23D6D859D74DA2ECF12B1B975D366A0F2B40C940A8B31707B")]
    [InlineData(0xd9, true, "104A29515728C949396F12F6EEBC019563CA38C0690E682E3B234D03D07EC571")]
    [InlineData(0x101, false, "2351AD934AC4A38174AB0E6AF32A5DDFE470FE13A02FEC0E6E55BA63F3F038B7")]
    [InlineData(0x10c, true, "70B43349A7D99CA14261A57127ADA7032C899B981359F37FDD3080A1EB5096CF")]
    public async Task Imports_Main_Story_In_Logical_Order_Across_Mixed_Pieces(int version, bool tableOne, string digest)
    {
        var fixture = new DocFixture(version, tableOne);
        fixture.Compressed(4000, (byte)'A', 0x91, 0xe9, (byte)'\t');
        fixture.Segment(3000, "Ω😀\vB\rC\fNext\rEndnote\r");
        byte[] bytes = fixture.Build(endnoteLength: 8, macros: true);
        Assert.Equal(digest, Convert.ToHexString(SHA256.HashData(bytes)));
        using var stream = new MemoryStream(bytes);
        using var input = DocumentInput.FromStream(stream, leaveOpen: true);
        var result = await Codec.ReadAsync(new DocumentReadRequest(input, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        Assert.Equal(new[] { "A‘é\tΩ😀\u2028B", "C", "Next" }, result.Document.Paragraphs.Select(p => p.Text));
        Assert.True(result.Document.Paragraphs[2].Style.PageBreakBefore);
        Assert.Contains(result.Diagnostics, d => d.Code == "doc.stories.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "doc.macros.omitted");
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(0x100, "doc.protection.unsupported")]
    [InlineData(0x8000, "doc.protection.unsupported")]
    [InlineData(1, "doc.kind.unsupported")]
    [InlineData(2, "doc.kind.unsupported")]
    public void Rejects_Unsupported_Fib_Flags_Before_Reading_Body(int flags, string code)
    {
        var fixture = new DocFixture(flags: flags);
        var result = Read(fixture.Build(omitSelectedTable: true));
        Assert.Equal(DocumentResultStatus.Rejected, result.Status);
        Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void Rejects_Wrong_Table_Bad_Piece_Budgets_And_Cancellation()
    {
        var fixture = new DocFixture();
        fixture.Segment(3000, "long\r");
        Assert.Equal(DocumentResultStatus.Rejected, Read(fixture.Build(omitSelectedTable: true)).Status);

        fixture = new DocFixture();
        fixture.Segment(3000, "long\r");
        Assert.Equal(DocumentResultStatus.Rejected, Read(fixture.Build(wrongPointer: true)).Status);

        fixture = new DocFixture();
        fixture.Segment(3000, "long\r");
        byte[] valid = fixture.Build();
        using var stream = new MemoryStream(valid);
        var limited = Codec.Read(stream, new DocumentReadOptions(limits: new DocumentLimits(maxRunLength: 3)));
        Assert.Equal(DocumentDiagnosticCodes.InputTooLarge, Assert.Single(limited.Diagnostics).Code);
        stream.Position = 0;
        var docLimited = Codec.Read(stream, new DocumentReadOptions(limits: new DocumentLimits(maxDocumentBytes: 256)));
        Assert.Equal(DocumentResultStatus.Rejected, docLimited.Status);
        Assert.Equal(DocumentDiagnosticCodes.InputTooLarge, Assert.Single(docLimited.Diagnostics).Code);
        using var input = DocumentInput.FromBytes(valid);
        var cancelled = Codec.Read(new DocumentReadRequest(input, cancellationToken: new CancellationToken(true)));
        Assert.Equal(DocumentDiagnosticCodes.Cancelled, Assert.Single(cancelled.Diagnostics).Code);
        Assert.Equal(DocumentResultStatus.Success, Read(valid).Status);
    }

    [Fact]
    public void Projects_Tracked_Text_Field_Caches_And_Filtered_Links()
    {
        const string text = "OldNew \u0013HYPERLINK \"https://example.org/a\"\u0014safe\u0015 "
            + "\u0013HYPERLINK \"file:///private\"\u0014inert\u0015 \u0013DATE\u0014saved\u0015\r";
        var fixture = new DocFixture();
        const int fc = 3000;
        fixture.Segment(fc, text);
        fixture.Fkp(false, fc + 2 * text.Length,
            (fc, [.. Word(0x0800), 1]), (fc + 6, [.. Word(0x0801), 1]), (fc + 12, []));
        var result = Read(fixture.Build());

        Assert.Equal(DocumentResultStatus.Partial, result.Status);
        var p = Assert.Single(result.Document.Paragraphs);
        Assert.Equal("New safe inert saved", p.Text);
        Assert.Equal("https://example.org/a", p.StyleAt(4).LinkHref);
        Assert.Null(p.StyleAt(9).LinkHref);
        Assert.Contains(result.Diagnostics, d => d.Code == "doc.revisions.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "doc.links.omitted");
        Assert.Contains(result.Diagnostics, d => d.Code == "doc.fields.inert");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Converts_Semantics_And_Paginates_The_Admitted_Geometry(bool odt)
    {
        var fixture = new DocFixture();
        const string text = "Head\rItem\rA\aB\a\aNext\r";
        const int fc = 3000;
        fixture.Segment(fc, text);
        fixture.Geometry(text.Length);
        fixture.Lists();
        byte[] grid = [.. Word(0xd608), .. Word(48), 2, .. Word(0), .. Word(1200), .. Word(2400), .. new byte[40]];
        fixture.Fkp(true, fc + text.Length * 2,
            (fc, [.. Word(0), .. Word(0x244b), 0, .. Word(0x2461), 1, .. Word(0xa414), .. Word(240)]),
            (fc + 10, [.. Word(0), .. Word(0x460b), .. Word(1)]),
            (fc + 20, [.. Word(0), .. Word(0x2416), 1]),
            (fc + 28, [.. Word(0), .. Word(0x2416), 1, .. Word(0x2417), 1, .. grid]),
            (fc + 30, [.. Word(0), .. Word(0x2407), 1]));
        fixture.Fkp(false, fc + text.Length * 2,
            (fc, [.. Word(0x0835), 1, .. Word(0x4a43), .. Word(24)]), (fc + 8, []));
        var result = Read(fixture.Build());
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        AssertSemantics(result.Document);
        Assert.Equal(new[] { 60d, 60d }, Assert.Single(result.Document.Tables).ColumnWidths);

        PageGeometry page = result.Document.PageGeometry!;
        var box = new DocumentPageBox(page.Width, page.Height, page.MarginLeft, page.MarginRight, page.MarginTop, page.MarginBottom);
        using (var pages = new DocumentPaginator(new LayoutSettings()).Paginate(result.Document, box, TestContext.Current.CancellationToken))
        {
            Assert.Equal(2, pages.Layout.Pages.Count);
            Assert.NotEmpty(pages.Layout.Pages[0].Lines);
            Assert.NotEmpty(pages.Layout.Pages[1].Lines);
        }

        DocumentCodec destination = odt ? new OdtDocumentCodec() : new DocxDocumentCodec();
        using var output = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, destination.Write(result.Document, output).Status);
        output.Position = 0;
        var roundTrip = destination.Read(output);
        Assert.True(roundTrip.IsUsable);
        AssertSemantics(roundTrip.Document);
    }

    private static void AssertSemantics(RichTextDocument document)
    {
        Assert.Equal(new[] { "Head", "Item", "A", "B", "Next" }, document.Paragraphs.Select(p => p.Text));
        Assert.Equal(1, document.Paragraphs[0].Style.HeadingLevel);
        Assert.Equal(TextAlignment.Center, document.Paragraphs[0].Style.Alignment);
        Assert.Equal(12, document.Paragraphs[0].Style.SpacingAfter);
        Assert.True(document.Paragraphs[0].StyleAt(0).Bold);
        Assert.Equal(12, document.Paragraphs[0].StyleAt(0).FontSize);
        Assert.Equal(4, document.Paragraphs[1].Style.List?.LevelStyle.Start);
        Assert.True(document.Paragraphs[^1].Style.PageBreakBefore);
        Assert.Equal(2, Assert.Single(Assert.Single(document.Tables).Rows).Cells.Count);
        Assert.True(document.PageGeometry?.IsLandscape);
        Assert.Equal(54, document.PageGeometry?.MarginLeft);
    }

    [Fact]
    public void Resolves_Inherited_Styles_And_Applies_Direct_Formatting_And_Tab_Stops()
    {
        var fixture = new DocFixture();
        fixture.Segment(3000, "A\tB\r");
        fixture.Styles();
        fixture.Fkp(true, 3008, (3000, [.. Word(1), .. Word(0xc60d), 5, 0, 1, .. Word(1440), 2]));
        fixture.Fkp(false, 3008, (3000, [.. Word(0x4a30), .. Word(2), .. Word(0x0835), 0, .. Word(0x6870), 12, 34, 56, 0]), (3002, []));
        var result = Read(fixture.Build());

        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var paragraph = Assert.Single(result.Document.Paragraphs);
        Assert.Equal("A\tB", paragraph.Text);
        Assert.Equal(2, paragraph.Style.HeadingLevel);
        Assert.Equal(8, paragraph.Style.SpacingBefore);
        Assert.Equal(new ParagraphTabStop(72, TabAlignment.Right), Assert.Single(paragraph.Style.TabStops!));
        Assert.Equal(14, paragraph.StyleAt(0).FontSize);
        Assert.False(paragraph.StyleAt(0).Bold);
        Assert.True(paragraph.StyleAt(0).Italic);
        Assert.Equal(Broiler.Graphics.Color.BColor.FromArgb(12, 34, 56), paragraph.StyleAt(0).Foreground);
        Assert.True(paragraph.StyleAt(2).Bold);
        Assert.False(paragraph.StyleAt(2).Italic);
    }

    [Theory]
    [InlineData(-144, LineHeightRule.Exact)]
    [InlineData(300, LineHeightRule.AtLeast)]
    public void Direct_Proportional_Spacing_Overrides_The_Inherited_Fixed_Rule(int inheritedTwips, LineHeightRule inheritedRule)
    {
        const int start = 3000;
        const string inheritedText = "Inherited\r";
        const string directText = "Direct\r";
        int directStart = start + 2 * inheritedText.Length;
        int end = directStart + 2 * directText.Length;
        var fixture = new DocFixture();
        fixture.Segment(start, inheritedText + directText);
        fixture.Styles([.. Word(0x6412), .. Word(inheritedTwips), .. Word(0)]);
        fixture.Fkp(true, end,
            (start, Word(1)),
            (directStart, [.. Word(1), .. Word(0x6412), .. Word(480), .. Word(1)]));

        DocumentReadResult result = Read(fixture.Build());

        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Collection(result.Document.Paragraphs,
            inherited =>
            {
                Assert.Equal("Inherited", inherited.Text);
                Assert.Equal(inheritedRule, inherited.Style.LineHeightRule);
                Assert.Equal(Math.Abs(inheritedTwips) / 20f, inherited.Style.LineHeight);
            },
            direct =>
            {
                Assert.Equal("Direct", direct.Text);
                Assert.Equal(LineHeightRule.Proportional, direct.Style.LineHeightRule);
                Assert.Equal(0f, direct.Style.LineHeight);
                Assert.Equal(2f, direct.Style.LineSpacing);
                Assert.Equal(24d, direct.Style.LineBoxHeight(12));
            });
    }

    [Fact]
    public void Projects_An_Empty_Merge_Continuation_And_Direct_Cell_Margins()
    {
        var fixture = new DocFixture();
        fixture.Segment(3000, "Wide\a\a\aAfter\r");
        byte[] grid = [.. Word(0xd608), .. Word(48), 2, .. Word(0), .. Word(800), .. Word(1800),
            2, 0, .. new byte[18], 1, 0, .. new byte[18]];
        fixture.Fkp(true, 3026,
            (3000, [.. Word(0), .. Word(0x2416), 1]),
            (3012, [.. Word(0), .. Word(0x2416), 1, .. Word(0x2417), 1, .. grid,
                .. Word(0xd634), 6, 0, 1, 0x0a, 3, .. Word(40)]),
            (3014, []));
        var result = Read(fixture.Build());

        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var table = Assert.Single(result.Document.Tables);
        Assert.Equal(new double[] { 40, 50 }, table.ColumnWidths);
        var cell = Assert.Single(Assert.Single(table.Rows).Cells);
        Assert.Equal(2, cell.ColumnSpan);
        Assert.Equal(new TableCellPadding(2, 0, 2, 0), cell.Padding);
        Assert.Equal(1, cell.ParagraphCount);
        Assert.Equal(new[] { "Wide", "After" }, result.Document.Paragraphs.Select(p => p.Text));
    }

    private static DocumentReadResult Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return Codec.Read(stream);
    }
}
