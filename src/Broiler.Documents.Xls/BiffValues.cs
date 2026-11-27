using System;
using System.Collections.Generic;
using System.Globalization;
using Broiler.Documents.Model;

namespace Broiler.Documents.Xls;

internal static class BiffValues
{
    // MS-XLS §§2.5.217 (RkNumber), 2.5.133 (FormulaValue) and 2.5.198.2 (BErr).
    public static double Rk(int bits)
    {
        double value = (bits & 2) != 0
            ? bits >> 2
            : BitConverter.Int64BitsToDouble((long)(bits & ~3) << 32);
        return (bits & 1) != 0 ? value / 100 : value;
    }

    public static CellValue Number(double value, long offset) => double.IsFinite(value)
        ? CellValue.FromNumber(value)
        : throw new BiffFormatException(offset, "A BIFF8 numeric cell contains a non-finite value.");

    public static CellValue Boolean(int value, long offset) => value switch
    {
        0 => CellValue.False,
        1 => CellValue.True,
        _ => throw new BiffFormatException(offset, "A BIFF8 Boolean cell contains an invalid value."),
    };

    public static CellValue Error(int value, long offset, XlsDiagnostics diagnostics)
    {
        if (value == 0)
        {
            diagnostics.Omit("xls.cell.error-unsupported", "A BIFF8 error outside the workbook model was retained as text.", offset);
            return CellValue.FromText("#NULL!");
        }
        return CellValue.FromError(value switch
        {
            7 => FormulaError.Div0,
            15 => FormulaError.Value,
            23 => FormulaError.Ref,
            29 => FormulaError.Name,
            36 => FormulaError.Num,
            42 => FormulaError.NA,
            _ => throw new BiffFormatException(offset, "A BIFF8 cell contains an unknown error value."),
        });
    }

    public static (CellValue Value, string? Formula) ReadFormula(BiffCursor cursor, XlsBudget budget, XlsDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> data = cursor.Data;
        long offset = cursor.Offset;
        BiffBytes.Require(data, 22, offset);
        int count = BiffBytes.U16(data, 20);
        BiffBytes.Require(data, 22 + count, offset);
        bool shared = (BiffBytes.U16(data, 14) & 8) != 0;
        string? formula = shared || data.Length != 22 + count ? null : Translate(data.Slice(22, count));
        if (formula is null)
            diagnostics.Omit("xls.formula.unsupported", "A BIFF8 formula outside the expression subset was omitted. Its saved value was retained when available.", offset);

        // Value information must be captured before advancing to an associated record.
        int kind = BiffBytes.U16(data, 12) == 0xFFFF ? data[6] : -1;
        int nonNumericValue = data[8];
        double numeric = kind == -1 ? BiffBytes.Double(data, 6) : 0;
        if (cursor.Peek() is BiffType.SharedFormula or BiffType.Array or BiffType.Table)
        {
            cursor.Read();
            cursor.SkipContinuations();
            formula = null;
            diagnostics.Omit("xls.formula.unsupported", "A BIFF8 formula outside the expression subset was omitted. Its saved value was retained when available.", offset);
        }

        CellValue value;
        switch (kind)
        {
            case -1 when double.IsFinite(numeric):
                value = CellValue.FromNumber(numeric);
                break;
            case 0 when cursor.Peek() == BiffType.String:
                cursor.Read();
                var text = new BiffStrings(cursor, budget, cursor.Data);
                value = CellValue.FromText(text.Read());
                text.CheckEnd();
                break;
            case 1:
                value = Boolean(nonNumericValue, offset);
                break;
            case 2:
                value = Error(nonNumericValue, offset, diagnostics);
                break;
            case 3:
                value = CellValue.FromText(string.Empty);
                break;
            default:
                diagnostics.Omit("xls.formula.cache-missing", "A formula has no usable saved value.", offset);
                value = CellValue.Empty;
                break;
        }
        return (value, formula);
    }

    // MS-XLS §2.5.198. Syntactically closed output for the admitted postfix
    // tokens only. Absolute/relative flags affect $ notation. PtgRef still
    // stores the actual row and column, unlike the shared-formula token.
    private static string? Translate(ReadOnlySpan<byte> tokens)
    {
        if (tokens.Length is 0 or > 256)
            return null;

        var stack = new Stack<string>();
        int at = 0;
        while (at < tokens.Length)
        {
            byte token = tokens[at++];
            string? binary = token switch { 3 => "+", 4 => "-", 5 => "*", 6 => "/", 7 => "^", _ => null };
            if (binary is not null)
            {
                if (!stack.TryPop(out string? right) || !stack.TryPop(out string? left))
                    return null;
                stack.Push("(" + left + binary + right + ")");
                continue;
            }

            if (token is >= 0x12 and <= 0x15)
            {
                if (!stack.TryPop(out string? operand))
                    return null;
                stack.Push(token switch
                {
                    0x12 => "(+" + operand + ")",
                    0x13 => "(-" + operand + ")",
                    0x14 => "(" + operand + "%)",
                    _ => "(" + operand + ")",
                });
                continue;
            }

            int operandBytes = token switch { 0x1D => 1, 0x1E => 2, 0x1F => 8, 0x24 or 0x44 or 0x64 => 4, _ => 0 };
            if (operandBytes == 0 || operandBytes > tokens.Length - at)
                return null;
            ReadOnlySpan<byte> bytes = tokens.Slice(at, operandBytes);
            string? literal = token switch
            {
                0x1D => bytes[0] switch { 0 => "FALSE", 1 => "TRUE", _ => null },
                0x1E => BiffBytes.U16(bytes, 0).ToString(CultureInfo.InvariantCulture),
                0x1F => FormatLiteral(BiffBytes.Double(bytes, 0)),
                _ => Reference(BiffBytes.U16(bytes, 0), BiffBytes.U16(bytes, 2)),
            };
            if (literal is null)
                return null;
            stack.Push(literal);
            at += operandBytes;
        }
        return stack.Count == 1 ? "=" + stack.Pop() : null;
    }

    private static string? FormatLiteral(double value)
    {
        if (!double.IsFinite(value))
            return null;
        string number = value.ToString("R", CultureInfo.InvariantCulture);
        return value < 0 ? "(" + number + ")" : number;
    }

    private static string? Reference(int row, int columnFlags)
    {
        int column = columnFlags & 0x3FFF;
        if (column > 255)
            return null;

        string letters = new CellAddress(0, column).Format()[..^1];
        return ((columnFlags & 0x4000) == 0 ? "$" : "") + letters
            + ((columnFlags & 0x8000) == 0 ? "$" : "") + (row + 1).ToString(CultureInfo.InvariantCulture);
    }
}
