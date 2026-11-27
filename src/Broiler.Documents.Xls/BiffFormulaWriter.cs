using System;
using System.Collections.Generic;
using System.Globalization;

namespace Broiler.Documents.Xls;

// Produces only same-sheet value references and scalar arithmetic tokens.
internal sealed class BiffFormulaWriter(string expression)
{
    private int _at = 1;
    private readonly List<byte> _tokens = [];

    internal static byte[]? Encode(string expression)
    {
        if (expression.Length is < 2 or > 512 || expression[0] != '=')
            return null;
        var parser = new BiffFormulaWriter(expression);
        if (!parser.ReadExpression(0, 0) || parser.Peek() != '\0' || parser._at != expression.Length
            || parser._tokens.Count > 256)
            return null;
        return [.. parser._tokens];
    }

    private bool ReadExpression(int precedence, int depth)
    {
        if (depth > 48)
            return false;
        char next = Peek();
        if (next is '+' or '-')
        {
            _at++;
            if (!ReadExpression(5, depth + 1))
                return false;
            _tokens.Add(next == '+' ? (byte)0x12 : (byte)0x13);
        }
        else if (next == '(')
        {
            _at++;
            if (!ReadExpression(0, depth + 1) || Peek() != ')')
                return false;
            _at++;
        }
        else if (char.IsAsciiDigit(next) || next == '.')
        {
            if (!Number())
                return false;
        }
        else if (!ReferenceOrBoolean())
        {
            return false;
        }

        for (next = Peek(); next != '\0'; next = Peek())
        {
            int rank = next switch { '+' or '-' => 1, '*' or '/' => 2, '^' => 3, '%' => 4, _ => -1 };
            if (rank < precedence)
                break;
            _at++;
            if (next != '%' && !ReadExpression(rank + 1, depth + 1))
                return false;
            _tokens.Add(next switch { '+' => 3, '-' => 4, '*' => 5, '/' => 6, '^' => 7, _ => 0x14 });
        }
        return true;
    }

    private bool Number()
    {
        int start = _at;
        while (_at < expression.Length && (char.IsAsciiDigit(expression[_at]) || expression[_at] == '.'))
            _at++;
        if (_at < expression.Length && (expression[_at] is 'e' or 'E'))
        {
            _at++;
            if (_at < expression.Length && (expression[_at] is '+' or '-'))
                _at++;
            while (_at < expression.Length && char.IsAsciiDigit(expression[_at]))
                _at++;
        }
        if (!double.TryParse(expression.AsSpan(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value))
            return false;
        if (value is >= 0 and <= 65535 && value == (ushort)value)
        {
            _tokens.Add(0x1e);
            Word((ushort)value);
        }
        else
        {
            _tokens.Add(0x1f);
            long bits = BitConverter.DoubleToInt64Bits(value);
            for (int i = 0; i < 8; i++)
                _tokens.Add((byte)(bits >> (i * 8)));
        }
        return true;
    }

    private bool ReferenceOrBoolean()
    {
        bool absoluteColumn = Take('$');
        int start = _at;
        int column = 0;
        while (_at < expression.Length && char.IsAsciiLetter(expression[_at]))
        {
            if (column <= 256)
                column = column * 26 + char.ToUpperInvariant(expression[_at]) - 'A' + 1;
            _at++;
        }
        var name = expression.AsSpan(start, _at - start);
        if (!absoluteColumn && (name.Equals("TRUE", StringComparison.OrdinalIgnoreCase)
            || name.Equals("FALSE", StringComparison.OrdinalIgnoreCase)))
        {
            _tokens.Add(0x1d);
            _tokens.Add(name.Length == 4 ? (byte)1 : (byte)0);
            return true;
        }
        if (column is < 1 or > 256)
            return false;
        bool absoluteRow = Take('$');
        start = _at;
        while (_at < expression.Length && char.IsAsciiDigit(expression[_at]))
            _at++;
        if (!int.TryParse(expression.AsSpan(start, _at - start), NumberStyles.None, CultureInfo.InvariantCulture, out int row)
            || row is < 1 or > 65536)
            return false;
        _tokens.Add(0x44);
        Word(row - 1);
        Word(column - 1 | (absoluteColumn ? 0 : 0x4000) | (absoluteRow ? 0 : 0x8000));
        return true;
    }

    private bool Take(char c)
    {
        if (_at >= expression.Length || expression[_at] != c)
            return false;
        _at++;
        return true;
    }

    private char Peek()
    {
        while (_at < expression.Length && char.IsWhiteSpace(expression[_at]))
            _at++;
        return _at < expression.Length ? expression[_at] : '\0';
    }

    private void Word(int value)
    {
        _tokens.Add((byte)value);
        _tokens.Add((byte)(value >> 8));
    }
}
