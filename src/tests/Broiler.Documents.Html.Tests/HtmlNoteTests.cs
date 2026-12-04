using System.Text;
using Broiler.Documents.Model;
using Xunit;

namespace Broiler.Documents.Html.Tests;

public sealed class HtmlNoteTests
{
    [Fact]
    public void Reads_Footnote_Written_By_HtmlWriter_And_Round_Trips()
    {
        var note = new DocumentNote(NoteKind.Footnote, [RichTextParagraph.Plain("The note body text.")]);
        RichTextDocument document = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("Body text before ")
                .InsertText(17, DocumentNote.PlaceholderText, InlineStyle.Default with { Note = note })
                .InsertText(18, " and after.", InlineStyle.Default)
        ]);

        var codec = new HtmlDocumentCodec();
        using var stream = new MemoryStream();
        codec.Write(document, stream);
        string html = Encoding.UTF8.GetString(stream.ToArray());

        Assert.Contains("<sup>1</sup>", html);
        Assert.Contains("<hr>", html);
        Assert.Contains("1 The note body text.", html);

        stream.Position = 0;
        DocumentReadResult read = codec.Read(stream);
        RichTextDocument roundTripped = read.Document;

        Assert.Single(roundTripped.Notes);
        DocumentNote readNote = roundTripped.Notes[0];
        Assert.Equal(NoteKind.Footnote, readNote.Kind);
        Assert.Equal("The note body text.", readNote.Paragraphs[0].Text);

        Assert.Single(roundTripped.Paragraphs);
        RichTextParagraph p = roundTripped.Paragraphs[0];
        Assert.Contains(DocumentNote.PlaceholderText, p.Text);
        Assert.Contains(p.Runs, r => r.Style.Note is not null);
    }

    [Fact]
    public void Reads_Semantic_Footnotes_Section()
    {
        string html = """
            <!DOCTYPE html>
            <html>
            <body>
                <p>Hello world<sup><a href="#fn1" class="footnote-ref">1</a></sup></p>
                <section class="footnotes">
                    <ol>
                        <li id="fn1"><p>Footnote definition text.<a href="#fnref1" class="footnote-back">↩</a></p></li>
                    </ol>
                </section>
            </body>
            </html>
            """;

        var codec = new HtmlDocumentCodec();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
        DocumentReadResult read = codec.Read(stream);
        RichTextDocument document = read.Document;

        Assert.Single(document.Notes);
        DocumentNote note = document.Notes[0];
        Assert.Equal("Footnote definition text.", note.Paragraphs[0].Text.Trim());

        Assert.Single(document.Paragraphs);
        Assert.Contains(DocumentNote.PlaceholderText, document.Paragraphs[0].Text);
    }

    [Fact]
    public void Automatic_Notes_Stay_Automatic_And_Renumber_After_Html_Round_Trip()
    {
        var firstAuto = new DocumentNote(NoteKind.Footnote, [RichTextParagraph.Plain("First auto.")]);
        var customStar = new DocumentNote(NoteKind.Footnote, [RichTextParagraph.Plain("Star note.")], "*");
        RichTextDocument doc = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("A")
                .InsertText(1, DocumentNote.PlaceholderText, InlineStyle.Default with { Note = firstAuto })
                .InsertText(2, "B", InlineStyle.Default)
                .InsertText(3, DocumentNote.PlaceholderText, InlineStyle.Default with { Note = customStar }),
        ]);

        var codec = new HtmlDocumentCodec();
        using var htmlStream = new MemoryStream();
        codec.Write(doc, htmlStream);
        htmlStream.Position = 0;

        RichTextDocument roundTripped = codec.Read(htmlStream).Document;
        Assert.Equal(2, roundTripped.Notes.Count);
        Assert.Null(roundTripped.Notes[0].CustomMark);
        Assert.Equal("*", roundTripped.Notes[1].CustomMark);

        var prepended = new DocumentNote(NoteKind.Footnote, [RichTextParagraph.Plain("Inserted ahead.")]);
        RichTextDocument edited = RichTextDocument.FromParagraphs([
            RichTextParagraph.Plain("Lead")
                .InsertText(4, DocumentNote.PlaceholderText, InlineStyle.Default with { Note = prepended }),
            .. roundTripped.Paragraphs,
        ]);

        using var reExport = new MemoryStream();
        codec.Write(edited, reExport);
        string reExportHtml = Encoding.UTF8.GetString(reExport.ToArray());
        Assert.Contains("1 Inserted ahead.", reExportHtml);
        Assert.Contains("2 First auto.", reExportHtml);
        Assert.Contains("* Star note.", reExportHtml);
    }

    [Fact]
    public void Post_Hr_Prose_And_Bare_Footnote_Ref_Anchors_Are_Preserved()
    {
        var codec = new HtmlDocumentCodec();
        using var proseStream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<p>A<sup>2</sup></p><hr><p>2 Apples</p><p>Conclusion</p>"));
        RichTextDocument proseDoc = codec.Read(proseStream).Document;

        Assert.Empty(proseDoc.Notes);
        Assert.Equal(["A2", "2 Apples", "Conclusion"], proseDoc.Paragraphs.Select(p => p.Text));

        using var refStream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<p>Word<a href=\"#fn1\" class=\"footnote-ref\">1</a></p>" +
            "<section class=\"footnotes\"><ol><li id=\"fn1\"><p>Body of note.</p></li></ol></section>"));
        RichTextDocument refDoc = codec.Read(refStream).Document;

        DocumentNote note = Assert.Single(refDoc.Notes);
        Assert.Null(note.CustomMark);
        Assert.Equal("Body of note.", note.Paragraphs[0].Text);
        Assert.Equal("Word" + DocumentNote.PlaceholderText, refDoc.Paragraphs.Single().Text);
    }

    [Fact]
    public void NonBreaking_Space_Quoted_Css_Braces_And_Cross_Element_Run_Limit_Are_Handled()
    {
        var codec = new HtmlDocumentCodec();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<style>p { font-family: 'Alpha } Beta'; }</style>" +
            "<p>&nbsp;Title</p>" +
            "<p><span> </span><span>&nbsp;After</span></p>"));
        RichTextDocument doc = codec.Read(stream).Document;

        Assert.Equal("\u00A0Title", doc.Paragraphs[0].Text);
        Assert.Equal("Alpha } Beta", doc.Paragraphs[0].StyleAt(0).FontFamily);
        Assert.Equal("\u00A0After", doc.Paragraphs[1].Text);

        using var limitStream = new MemoryStream(Encoding.UTF8.GetBytes("<p><span>abc</span><span>def</span></p>"));
        DocumentReadResult limited = codec.Read(limitStream, new DocumentReadOptions(limits: new DocumentLimits(maxRunLength: 4)));
        Assert.Contains(limited.Diagnostics, d => d.Code == "html.limit.run");
        Assert.Equal("abcd", limited.Document.Paragraphs.Single().Text);
    }
}
