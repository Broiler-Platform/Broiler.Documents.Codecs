using System;
using System.Collections.Generic;

namespace Broiler.Documents.Xls;

// MS-XLS §§2.4.58, 2.4.265 and 2.5.293–294. Only a continuation of the
// character array carries a new width flag. String headers, formatting runs,
// and phonetic data have different boundaries.
internal ref struct BiffStrings(BiffCursor cursor, XlsBudget budget, ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _data = data;
    private int _index;

    public static IReadOnlyList<string> ReadTable(BiffCursor cursor, XlsBudget budget, XlsDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> data = cursor.Data;
        BiffBytes.Require(data, 8, cursor.Offset);
        uint count = BiffBytes.U32(data, 4);
        if (count > BiffBytes.U32(data, 0) || count > (data.Length - 8 + cursor.Remaining) / 3)
            throw new BiffFormatException(cursor.Offset, "The BIFF8 shared string count is invalid.");
        if (count > 524288)
            throw XlsBudget.Limit();

        var strings = new List<string>();
        var reader = new BiffStrings(cursor, budget, data[8..]);
        for (uint i = 0; i < count; i++)
        {
            budget.CheckCancellation();
            strings.Add(reader.Read(rich: true, diagnostics));
        }
        reader.CheckEnd();
        return strings;
    }

    public string Read(bool rich = false, XlsDiagnostics? diagnostics = null)
    {
        MoveToData(characterData: false);
        ReadOnlySpan<byte> header = Take(3);
        int count = BiffBytes.U16(header, 0);
        byte flags = header[2];
        if (count > 32767)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 string exceeds its character range.");

        int runs = rich && (flags & 8) != 0 ? BiffBytes.U16(Take(2), 0) : 0;
        int phonetic = rich && (flags & 4) != 0 ? BiffBytes.I32(Take(4), 0) : 0;
        if (phonetic < 0)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 phonetic block declares a negative length.");

        string value = ReadCharacters(count, (flags & 1) != 0);
        Skip(runs * 4);
        Skip(phonetic);
        if (runs != 0 || phonetic != 0)
            WarnFormatting(diagnostics, cursor.Offset);
        return value;
    }

    public string ReadLegacyRichString(XlsDiagnostics diagnostics)
    {
        string result = Read();
        MoveToData(characterData: false);
        int runs = BiffBytes.U16(Take(2), 0);
        Skip(runs * 4);
        if (runs != 0)
            WarnFormatting(diagnostics, cursor.Offset);
        return result;
    }

    public string ReadShort()
    {
        ReadOnlySpan<byte> header = Take(2);
        return ReadCharacters(header[0], (header[1] & 1) != 0);
    }

    public void CheckEnd()
    {
        if (_index != _data.Length || cursor.Peek() == BiffType.Continue)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 string record has trailing data.");
    }

    private string ReadCharacters(int count, bool wide)
    {
        budget.Characters(count);
        if (count == 0)
            return string.Empty;

        char[] result = new char[count];
        int written = 0;
        while (written < count)
        {
            if (_index == _data.Length)
                wide = MoveToData(characterData: true);
            int width = wide ? 2 : 1;
            int take = Math.Min(count - written, (_data.Length - _index) / width);
            if (take == 0)
                throw new BiffFormatException(cursor.Offset, "A BIFF8 string breaks inside a character.");

            ReadOnlySpan<byte> text = Take(take * width);
            for (int i = 0; i < take; i++)
                result[written + i] = (char)(wide ? BiffBytes.U16(text, i * 2) : text[i]);
            written += take;
        }

        for (int i = 0; i < result.Length; i++)
        {
            if (char.IsSurrogate(result[i]) && (i + 1 == result.Length || !char.IsSurrogatePair(result[i], result[++i])))
                throw new BiffFormatException(cursor.Offset, "A BIFF8 string contains an incomplete UTF-16 character.");
        }
        return new string(result);
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _data.Length - _index)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 string header or field is truncated.");
        var slice = _data.Slice(_index, count);
        _index += count;
        return slice;
    }

    private void Skip(int count)
    {
        while (count > 0)
        {
            MoveToData(characterData: false);
            int skip = Math.Min(count, _data.Length - _index);
            _index += skip;
            count -= skip;
        }
    }

    private bool MoveToData(bool characterData)
    {
        if (_index < _data.Length)
            return false;
        if (cursor.Peek() != BiffType.Continue)
            throw new BiffFormatException(cursor.Offset, "A BIFF8 string is missing its continuation.");

        cursor.Read();
        _data = cursor.Data;
        _index = 0;
        if (_data.IsEmpty)
            throw new BiffFormatException(cursor.Offset, "A required BIFF8 string continuation is empty.");
        return characterData && (Take(1)[0] & 1) != 0;
    }

    public static void WarnFormatting(XlsDiagnostics? diagnostics, long offset) =>
        diagnostics?.Warn("xls.string.formatting", "Character formatting or phonetic guides in a cell string were flattened.", offset);
}
