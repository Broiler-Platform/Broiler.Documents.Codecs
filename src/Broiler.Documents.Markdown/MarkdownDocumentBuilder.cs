using Broiler.Documents.Resources;
using System.Collections.Generic;
using Broiler.Documents.Model;

namespace Broiler.Documents.Markdown;

internal sealed class MarkdownDocumentBuilder(DocumentLimits limits, List<DocumentDiagnostic> diagnostics, DocumentConversionContextBuilder? resources = null)
{
    public DocumentLimits Limits => limits;
    public DocumentConversionContextBuilder Resources { get; } = resources ?? new DocumentConversionContextBuilder(DocumentResourcePolicy.Default);
    private readonly List<RichTextParagraph> _paragraphs = [];
    private readonly List<DocumentTable> _tables = [];

    public int ParagraphCount => _paragraphs.Count;
    private readonly HashSet<string> _diagnosticOnce = new(System.StringComparer.Ordinal);

    public List<DocumentDiagnostic> Diagnostics { get; } = diagnostics;

    public void AddParagraph(string text, InlineStyle style, ParagraphStyle paragraphStyle) =>
        AddInlineParagraph([new MarkdownSegment(text, style)], paragraphStyle);

    public void AddInlineParagraph(IReadOnlyList<MarkdownSegment> segments, ParagraphStyle paragraphStyle)
    {
        if (!CanAddParagraphs(1))
            return;

        _paragraphs.Add(BuildParagraph(segments, paragraphStyle));
    }

    public bool CanAddParagraphs(int count)
    {
        if (count <= limits.MaxParagraphCount - _paragraphs.Count)
            return true;

        AddDiagnosticOnce("markdown.limit.paragraphs", "Markdown input exceeded MaxParagraphCount; remaining paragraphs were dropped.");
        return false;
    }

    public void AddTable(int start, IReadOnlyList<TableRow> rows) =>
        _tables.Add(new DocumentTable(start, _paragraphs.Count - start, rows));

    public RichTextParagraph BuildParagraph(IReadOnlyList<MarkdownSegment> segments, ParagraphStyle paragraphStyle)
    {
        RichTextParagraph paragraph = RichTextParagraph.Empty.WithParagraphStyle(paragraphStyle);
        int offset = 0;
        foreach (MarkdownSegment segment in segments)
        {
            string text = segment.Text;
            if (text.Length > limits.MaxRunLength)
            {
                int cut = limits.MaxRunLength;
                if (cut > 0 && char.IsHighSurrogate(text[cut - 1]) && cut < text.Length && char.IsLowSurrogate(text[cut]))
                    cut--;
                text = text[..cut];
                AddDiagnosticOnce("markdown.limit.run", "A Markdown text run exceeded MaxRunLength and was truncated.");
            }

            paragraph = paragraph.InsertText(offset, text, segment.Style);
            offset += text.Length;
        }

        return paragraph;
    }

    public RichTextDocument Build()
    {
        if (_paragraphs.Count == 0)
            return RichTextDocument.Empty;

        var document = RichTextDocument.FromParagraphs(_paragraphs);
        return _tables.Count == 0 ? document : document.WithTables(_tables);
    }

    private void AddDiagnosticOnce(string code, string message)
    {
        if (_diagnosticOnce.Add(code))
            Diagnostics.Add(DocumentDiagnostic.Warning(code, message));
    }
}
