using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Broiler.Documents.Csv;

/// <summary>
/// Splits CSV text into records and fields, one record at a time.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is RFC 4180's: fields separated by the delimiter, records by a
/// line break, and a field that holds a delimiter, a quote or a line break
/// enclosed in double quotes, with a quote inside written twice. Spaces belong
/// to the field. The last record may or may not end with a line break.
/// </para>
/// <para>
/// It reads more than the RFC writes, because files that break the grammar are
/// common and losing their text would be worse than reading them generously. A
/// line break is CRLF, LF or a lone CR. A quote in the middle of an unquoted
/// field is kept as a character, and text after a closing quote is appended to
/// the field, which is what spreadsheets do with both; each is noted in
/// <see cref="SawStrayQuote"/>. A quoted field still open at the end of the
/// text runs to the end, noted in <see cref="SawUnterminatedQuote"/>.
/// </para>
/// </remarks>
internal sealed class CsvParser(string text, char delimiter, CancellationToken cancellationToken = default)
{
    private StringBuilder? _field;
    private int _position;
    private long _nextCancellationCheck;

    /// <summary>True once a quote has been read where the grammar does not allow one.</summary>
    public bool SawStrayQuote { get; private set; }

    /// <summary>True once a quoted field has run to the end of the text.</summary>
    public bool SawUnterminatedQuote { get; private set; }

    /// <summary>Counts the next record without allocating field strings.</summary>
    public bool TryCountRecord(out int fieldCount, out bool hasText) =>
        ScanRecord(fields: null, int.MaxValue, out fieldCount, out hasText);

    /// <summary>The next record's fields, or null if its line breaks exceed the available paragraphs.</summary>
    public List<string>? ReadRecord(int extraParagraphs)
    {
        var fields = new List<string>();
        return ScanRecord(fields, extraParagraphs, out _, out _) ? fields : null;
    }

    private bool ScanRecord(List<string>? fields, int extraParagraphs, out int fieldCount, out bool hasText)
    {
        fieldCount = 0;
        hasText = false;
        if (_position >= text.Length)
            return false;

        StringBuilder? field = fields is null ? null : _field ??= new StringBuilder();
        while (true)
        {
            CheckCancellation();
            field?.Clear();
            bool endOfRecord = ReadField(field, ref hasText, ref extraParagraphs);
            if (extraParagraphs < 0)
                return false;

            fieldCount++;
            fields?.Add(field!.ToString());
            if (endOfRecord)
                return true;
        }
    }

    /// <summary>
    /// Scans one field and optionally collects its text. Returns true when the field ends the record.
    /// </summary>
    private bool ReadField(StringBuilder? field, ref bool hasText, ref int extraParagraphs)
    {
        if (_position < text.Length && text[_position] == '"')
        {
            _position++;
            if (!ReadQuoted(field, ref hasText, ref extraParagraphs))
            {
                if (extraParagraphs >= 0)
                    SawUnterminatedQuote = true;
                return true;
            }

            if (_position < text.Length && text[_position] != delimiter && !IsLineBreak(text[_position]))
                SawStrayQuote = true;
        }

        return ReadUnquoted(field, ref hasText);
    }

    /// <summary>Reads a quoted field's content up to its closing quote.</summary>
    private bool ReadQuoted(StringBuilder? field, ref bool hasText, ref int extraParagraphs)
    {
        while (_position < text.Length)
        {
            CheckCancellation();
            char c = text[_position++];
            if (c != '"')
            {
                hasText = true;
                if (field is not null && (c == '\n' || (c == '\r' && (_position == text.Length || text[_position] != '\n')))
                    && --extraParagraphs < 0)
                    return false;

                field?.Append(c);
                continue;
            }

            if (_position < text.Length && text[_position] == '"')
            {
                hasText = true;
                field?.Append('"');
                _position++;
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>Reads unquoted text up to the delimiter, a line break, or the end.</summary>
    private bool ReadUnquoted(StringBuilder? field, ref bool hasText)
    {
        int start = _position;
        while (_position < text.Length)
        {
            CheckCancellation();
            char c = text[_position];
            if (c == delimiter || IsLineBreak(c))
                break;

            if (c == '"')
                SawStrayQuote = true;

            _position++;
        }

        hasText |= _position != start;
        field?.Append(text, start, _position - start);
        if (_position == text.Length)
            return true;
        if (text[_position] == delimiter)
        {
            _position++;
            return false;
        }

        ConsumeLineBreak();
        return true;
    }

    private void CheckCancellation()
    {
        if (_position >= _nextCancellationCheck)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _nextCancellationCheck = (long)_position + DelimitedTableBuilder.CancellationStride;
        }
    }

    private void ConsumeLineBreak()
    {
        if (text[_position] == '\r' && _position + 1 < text.Length && text[_position + 1] == '\n')
            _position += 2;
        else
            _position++;
    }

    private static bool IsLineBreak(char c) => c is '\r' or '\n';
}
