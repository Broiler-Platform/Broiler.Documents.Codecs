using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Documents.LegacyOffice;
using Broiler.Documents.Model;
using Broiler.Documents.Tables;
using static Broiler.Documents.LegacyOffice.CompoundFileWriter;

namespace Broiler.Documents.Doc;

internal sealed partial class DocWriter(DocumentWriteRequest request, List<DocumentDiagnostic> diagnostics)
{
    private const int TextStart = 2048;
    private readonly StringBuilder _text = new();
    private readonly List<Run> _characters = [];
    private readonly List<Run> _paragraphs = [];
    private readonly Dictionary<string, int> _fonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly LegacyWriteDiagnostics _warnings = new("doc.write.", diagnostics);
    private readonly List<(int Cp, byte Marker, byte Data)> _fields = [];
    private readonly Dictionary<ListDefinition, int> _lists = new(ReferenceEqualityComparer.Instance);
    private readonly List<ListLevel> _numbering = [];
    private ListDefinition? _implicitList;
    private ListKind _implicitKind;

    internal byte[] Build()
    {
        RichTextDocument document = request.Document;
        Check(document.ParagraphCount <= 200_000, "limit", "The DOC paragraph budget was exceeded.");
        Check(document.Shapes.Count == 0 && document.Notes.Count == 0 && document.RunningContent.IsEmpty,
            "content", "The DOC preview cannot export drawings, notes or running content.");
        Check(document.Sections.Count <= 1, "sections", "The DOC preview exports a single section.");
        PageGeometry? page = document.PageGeometry;
        if (document.Sections.Count != 0)
        {
            DocumentSection section = document.Sections[0];
            Check(section.ParagraphIndex == 0 && section.ParagraphEnd == document.ParagraphCount && section.ColumnCount == 1
                && !section.Hidden && section.RunningContent?.IsEmpty != false && section.PageStyles is null && section.PageNumberStart is null
                && section.LeftIndent == 0 && section.RightIndent == 0, "sections", "The section is outside the DOC preview.");
            page = section.Page ?? page;
        }
        if (document.PageBackground is not null)
            Warn("geometry", "The page background was omitted.");

        string defaultFont = document.StyleDefaults.FontFamily ?? "Times New Roman";
        int font = Font(defaultFont);
        var styleDefault = new InlineStyle { FontFamily = defaultFont, FontSize = document.StyleDefaults.FontSizePoints };
        int paragraphIndex = 0;
        foreach (DocumentTable table in document.Tables)
        {
            Check(table.ParagraphIndex >= paragraphIndex && table.ParagraphEnd <= document.ParagraphCount,
                "table", "The DOC preview needs nonoverlapping body tables.");
            for (; paragraphIndex < table.ParagraphIndex; paragraphIndex++)
                Paragraph(document.Paragraphs[paragraphIndex], '\r');
            WriteTable(table, document);
            paragraphIndex = table.ParagraphEnd;
        }
        for (; paragraphIndex < document.ParagraphCount; paragraphIndex++)
            Paragraph(document.Paragraphs[paragraphIndex], '\r');
        if (_text.Length == 0 || _text[^1] != '\r')
            Paragraph(RichTextParagraph.Empty, '\r');

        using var wordStream = new MemoryStream();
        using var word = new BinaryWriter(wordStream);
        using var tableStream = new MemoryStream();
        using var tableWriter = new BinaryWriter(tableStream);
        byte[] fib = new byte[TextStart];
        word.Write(fib);
        word.Write(Encoding.Unicode.GetBytes(_text.ToString()));
        int textEnd = checked((int)wordStream.Position);

        AddTable(1, Styles(styleDefault, font));
        AddTable(15, Fonts());
        AddTable(33, Bytes(b =>
        {
            b.Write((byte)2); b.Write(16); b.Write(0); b.Write(_text.Length);
            b.Write((ushort)0); b.Write(TextStart); b.Write((ushort)0);
        }));
        byte[] sectionProperties = Section(page);
        int sectionOffset = checked((int)wordStream.Position);
        word.Write((ushort)sectionProperties.Length);
        word.Write(sectionProperties);
        AddTable(6, Bytes(b =>
        {
            b.Write(0); b.Write(_text.Length);
            b.Write((ushort)0); b.Write(sectionOffset); b.Write((ushort)0); b.Write(-1);
        }));
        AddTable(12, FormattingPages(word, _characters, paragraph: false));
        AddTable(13, FormattingPages(word, _paragraphs, paragraph: true));
        AddTable(31, DocumentProperties(_text.Length, _paragraphs.Count));
        AddTable(32, Bytes(b =>
        {
            b.Write((ushort)0xffff);
            b.Write((ushort)18);
            b.Write((ushort)0);
            b.Write(new byte[36]); // The required associated-string table carries empty metadata.
        }));
        if (_numbering.Count != 0)
        {
            var (lists, overrides) = Numbering();
            AddTable(73, lists, 2 + _numbering.Count * 28);
            AddTable(74, overrides);
        }
        if (_fields.Count != 0)
        {
            AddTable(16, Bytes(b =>
            {
                foreach (var field in _fields) b.Write(field.Cp);
                b.Write(_text.Length);
                foreach (var field in _fields) { b.Write(field.Marker); b.Write(field.Data); }
            }));
        }

        Put16(fib, 0, 0xa5ec);
        Put16(fib, 2, 0x00c1);
        Put16(fib, 6, 0x0409);
        Put16(fib, 10, 0x1200); // Unicode and 1Table.
        Put16(fib, 12, 0x00bf);
        Put32(fib, 24, TextStart);
        Put32(fib, 28, textEnd);
        Put16(fib, 32, 14);
        Put16(fib, 62, 22);
        Put32(fib, 64, checked((int)wordStream.Length));
        Put32(fib, 76, _text.Length);
        Put16(fib, 152, 93);
        if (wordStream.Length < 4096)
            wordStream.SetLength(4096);
        wordStream.Position = 0;
        word.Write(fib);
        return CompoundFileWriter.Build(request.CancellationToken,
            ("WordDocument", wordStream.ToArray()), ("1Table", tableStream.ToArray()));

        void AddTable(int index, byte[] bytes, int? advertised = null)
        {
            Put32(fib, 154 + index * 8, checked((int)tableStream.Position));
            Put32(fib, 158 + index * 8, advertised ?? bytes.Length);
            tableWriter.Write(bytes);
        }
    }

    private void Paragraph(RichTextParagraph paragraph, char mark, bool inTable = false)
    {
        request.CancellationToken.ThrowIfCancellationRequested();
        Check(paragraph.Length <= 1_000_000 && _text.Length + (long)paragraph.Length <= 12_000_000, "limit",
            "The DOC text budget was exceeded.");
        int start = _text.Length;
        int at = 0;
        foreach (StyleRun run in paragraph.Runs)
        {
            string text = paragraph.Text.Substring(at, run.Length);
            at += run.Length;
            if (run.Style.LinkHref is string link)
                WriteLink(link, text, run.Style);
            else
                Text(text, Character(run.Style));
        }
        Append(mark.ToString(), Character(paragraph.MarkStyle));
        _paragraphs.Add(new Run(start, _text.Length, ParagraphProperties(paragraph.Style, inTable)));
    }

    private void Text(string text, byte[] properties)
    {
        var normalized = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                normalized.Append(c).Append(text[++i]);
                continue;
            }
            Check(!char.IsSurrogate(c) && (c >= ' ' || c is '\t' or '\n' or '\v') && c is not ('\uffff' or '\ufffe'),
                "text", "DOC text contains a reserved control or incomplete Unicode.");
            normalized.Append(c is '\n' or '\u2028' ? '\v' : c);
        }
        Append(normalized.ToString(), properties);
    }

    private void Append(string text, byte[] properties)
    {
        if (text.Length == 0)
            return;
        Check(_text.Length + (long)text.Length <= 12_000_000 && _characters.Count < 220_000,
            "limit", "The DOC text or formatting budget was exceeded.");
        int start = _text.Length;
        _text.Append(text);
        if (_characters.Count > 0 && _characters[^1].Properties.AsSpan().SequenceEqual(properties))
            _characters[^1] = _characters[^1] with { End = _text.Length };
        else
            _characters.Add(new Run(start, _text.Length, properties));
    }

    private void WriteLink(string link, string text, InlineStyle style)
    {
        Check(DocumentLinkTarget.IsAllowed(link) && link.Length <= 2048 && link.IndexOfAny(['"', '\\']) < 0,
            "link", "A hyperlink cannot be preserved within the DOC export subset.");
        Marker('\u0013', 0x58);
        string argument = link.StartsWith('#') ? "\\l \"" + link[1..] + "\"" : "\"" + link + "\"";
        Append(" HYPERLINK " + argument + " ", []);
        Marker('\u0014', 0xff);
        Text(text, Character(style with { LinkHref = null }));
        Marker('\u0015', 0x80);

        void Marker(char c, byte flags)
        {
            _fields.Add((_text.Length, (byte)c, flags));
            Append(c.ToString(), [0x55, 0x08, 1]); // sprmCFSpec
        }
    }

    private void WriteTable(DocumentTable table, RichTextDocument document)
    {
        // A blank row of a sheet has no cells. It gets empty ones.
        int columns = table.Rows.FirstOrDefault(row => row.Cells.Count > 0)?.Cells.Count ?? 0;
        Check(columns is >= 1 and <= 16 && table.ParagraphCount > 0,
            "table", "The DOC preview needs a nonempty table of at most 16 columns.");
        double[] widths = table.ColumnWidths.Count == 0 ? Enumerable.Repeat(72d, columns).ToArray() : table.ColumnWidths.ToArray();
        Check(widths.Length == columns, "table", "The DOC table columns must form a rectangular grid.");
        var edges = new int[columns + 1];
        for (int i = 0; i < columns; i++)
        {
            int width = Twips(widths[i], 1, 31680);
            edges[i + 1] = checked(edges[i] + width);
            Check(edges[i + 1] <= 31680, "table", "The table width exceeds the DOC range.");
        }

        if (HiddenCells.HoldText(document, table))
            Warn("table-hidden", HiddenCells.ShownMessage);

        int index = table.ParagraphIndex;
        foreach (TableRow row in table.Rows)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            bool blank = row.Cells.Count == 0;
            Check(blank || row.Cells.Count == columns, "table", "The DOC preview requires a rectangular table.");
            if (row.IsHeader || row.MinHeight != 0 || !row.CanSplit || row.ExactHeight || row.IsHidden || row.KeepWithNext)
                Warn("table-style", "Advanced table row properties were omitted.");
            for (int col = 0; col < columns; col++)
            {
                if (blank)
                {
                    Paragraph(RichTextParagraph.Empty, '\a', inTable: true);
                    continue;
                }

                TableCell cell = row.Cells[col];
                Check(cell.ColumnIndex == col && cell.RowSpan == 1 && cell.ColumnSpan == 1 && !cell.IsRowSpanContinuation
                    && cell.ParagraphIndex == index && cell.ParagraphCount > 0 && cell.ParagraphIndex + cell.ParagraphCount <= table.ParagraphEnd,
                    "table", "The DOC preview requires simple unmerged cells with contiguous text.");
                Check(cell.Tables.Count == 0 && cell.Formula is null && cell.Note is null && cell.Hyperlink is null,
                    "table", "The DOC preview cannot export nested tables, cell formulas or annotations.");
                if (cell.Borders != default || !cell.Shading.IsEmpty || cell.VerticalAlignment != CellVerticalAlignment.Top)
                    Warn("table-style", "Cell borders, shading or vertical alignment were omitted.");
                _implicitList = null;
                for (int i = 0; i < cell.ParagraphCount; i++)
                    Paragraph(document.Paragraphs[index++], i + 1 == cell.ParagraphCount ? '\a' : '\r', inTable: true);
            }
            int start = _text.Length;
            Append("\a", []);
            _paragraphs.Add(new Run(start, _text.Length, Bytes(b =>
            {
                b.Write((ushort)0);
                TableDepth(b, inTable: true);
                b.Write((ushort)0x2417); b.Write((byte)1);
                b.Write((ushort)0xd608); b.Write((ushort)(2 + edges.Length * 2 + columns * 20));
                b.Write((byte)columns);
                foreach (int edge in edges) b.Write((short)edge);
                for (int col = 0; col < columns; col++)
                {
                    b.Write((ushort)0x0600);
                    b.Write((ushort)(edges[col + 1] - edges[col]));
                    b.Write(new byte[16]);
                }
                if (table.CellPadding != DocumentTable.DefaultCellPadding)
                    WriteMargins(b, 0xd634, 0, 1, new TableCellPadding(table.CellPadding, 0, table.CellPadding, 0));
                for (int col = 0; col < row.Cells.Count; col++)
                    if (row.Cells[col].Padding is TableCellPadding padding)
                        WriteMargins(b, 0xd632, col, col + 1, padding);
            })));
        }
        _implicitList = null;
        Check(index == table.ParagraphEnd, "table", "Table cell content does not cover its body range.");
    }

    private static void WriteMargins(BinaryWriter b, int op, int from, int to, TableCellPadding padding)
    {
        var sides = new Dictionary<int, int>();
        foreach (var (size, side) in new[] { (padding.Top, 1), (padding.Left, 2), (padding.Bottom, 4), (padding.Right, 8) })
        {
            int width = Twips(size, 0, 31680);
            sides[width] = sides.GetValueOrDefault(width) | side;
        }
        foreach (var (size, mask) in sides)
        {
            b.Write((ushort)op); b.Write((byte)6); b.Write((byte)from); b.Write((byte)to);
            b.Write((byte)mask); b.Write((byte)3); b.Write((ushort)size);
        }
    }

    private void Warn(string code, string message) => _warnings.Warn(code, message);

    private static void Check(bool condition, string code, string message) =>
        LegacyWriteDiagnostics.Check("doc.write.", condition, code, message);

    private static byte[] Bytes(Action<BinaryWriter> emit)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        emit(writer);
        return memory.ToArray();
    }

    private readonly record struct Run(int Start, int End, byte[] Properties)
    {
        internal int StartFc => TextStart + Start * 2;
        internal int EndFc => TextStart + End * 2;
    }
}
