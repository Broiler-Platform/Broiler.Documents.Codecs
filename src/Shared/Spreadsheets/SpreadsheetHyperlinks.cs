using System;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Documents.SpreadsheetInterop;

/// <summary>
/// Shared hyperlink target admission and default cell-link styling across XLSX and ODS codecs.
/// </summary>
internal static class SpreadsheetHyperlinks
{
    private const int MaxSpreadsheetColumns = 16_384;
    private const int MaxSpreadsheetRows = 1_048_576;

    public static readonly BColor DefaultLinkColor = new(17, 85, 204);

    /// <summary>
    /// Admits safe external URLs (<c>http</c>, <c>https</c>, <c>mailto</c>), non-empty
    /// fragments (<c>#Sheet2.A1</c>), and internal worksheet cell/range references
    /// (<c>Sheet2!B5</c>, <c>'Sheet 2'!A1:B5</c>, <c>Sheet2.A1</c>) while rejecting unsafe schemes
    /// (<c>javascript:</c>, <c>data:</c>, <c>file:</c>, <c>vbscript:</c>), relative file paths,
    /// control characters, and unpaired surrogates.
    /// </summary>
    public static bool IsAllowedTarget(string? target)
    {
        if (string.IsNullOrEmpty(target))
            return false;

        if (DocumentLinkTarget.IsAllowed(target))
            return true;

        // Check for control chars or unpaired surrogates before inspecting internal sheet refs.
        for (int i = 0; i < target.Length; i++)
        {
            char c = target[i];
            if (char.IsControl(c))
                return false;
            if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < target.Length && char.IsLowSurrogate(target[i + 1]))
                {
                    i++;
                    continue;
                }

                return false;
            }
        }

        return IsInternalWorksheetReference(target.AsSpan());
    }

    private static bool IsInternalWorksheetReference(ReadOnlySpan<char> target)
    {
        bool inQuotes = false;
        int bangIndex = -1;
        int firstDotIndex = -1;
        for (int i = 0; i < target.Length; i++)
        {
            char c = target[i];
            if (c == '\'')
            {
                if (inQuotes && i + 1 < target.Length && target[i + 1] == '\'')
                {
                    i++;
                    continue;
                }

                inQuotes = !inQuotes;
                continue;
            }

            if (inQuotes)
                continue;

            if (c is '/' or '\\')
                return false;

            if (c == '!' && bangIndex < 0)
                bangIndex = i;
            else if (c == '.' && firstDotIndex < 0)
                firstDotIndex = i;
        }

        if (inQuotes)
            return false;

        int sepIndex = bangIndex >= 0 ? bangIndex : firstDotIndex;
        bool isDot = bangIndex < 0;
        if (sepIndex <= 0 || sepIndex >= target.Length - 1)
            return false;

        if (!IsValidSheetToken(target[..sepIndex]))
            return false;

        ReadOnlySpan<char> right = target[(sepIndex + 1)..];
        int colonIndex = IndexOfUnquoted(right, ':');
        if (colonIndex < 0)
            return IsStrictA1Cell(right);

        ReadOnlySpan<char> startPart = right[..colonIndex];
        ReadOnlySpan<char> endPart = right[(colonIndex + 1)..];
        if (IndexOfUnquoted(endPart, ':') >= 0)
            return false;

        if (!IsStrictA1Cell(startPart))
            return false;

        if (isDot)
        {
            int secondDot = IndexOfUnquoted(endPart, '.');
            if (secondDot >= 0)
            {
                if (!IsValidSheetToken(endPart[..secondDot]))
                    return false;
                endPart = endPart[(secondDot + 1)..];
            }
        }

        return IsStrictA1Cell(endPart);
    }

    private static bool IsValidSheetToken(ReadOnlySpan<char> token)
    {
        if (token.IsEmpty)
            return false;

        if (token[0] == '$')
            token = token[1..];
        if (token.IsEmpty)
            return false;

        if (token[0] == '\'')
        {
            if (token.Length < 3 || token[^1] != '\'')
                return false;

            int charCount = 0;
            for (int i = 1; i < token.Length - 1; i++)
            {
                char c = token[i];
                if (c == '\'')
                {
                    if (i + 1 >= token.Length - 1 || token[i + 1] != '\'')
                        return false;
                    i++;
                }
                else if (c is '[' or ']' or ':' or '*' or '?' or '/' or '\\')
                {
                    return false;
                }

                charCount++;
            }

            return charCount is > 0 and <= 31;
        }

        if (token.Length > 31)
            return false;

        for (int i = 0; i < token.Length; i++)
        {
            char c = token[i];
            if (!(char.IsLetterOrDigit(c) || c == '_'))
                return false;
        }

        return true;
    }

    private static bool IsStrictA1Cell(ReadOnlySpan<char> token)
    {
        if (token.IsEmpty)
            return false;

        int i = 0;
        if (token[i] == '$')
            i++;

        int colStart = i;
        while (i < token.Length && char.IsAsciiLetter(token[i]))
            i++;
        int colLen = i - colStart;
        if (colLen is < 1 or > 3)
            return false;

        if (i < token.Length && token[i] == '$')
            i++;

        int rowStart = i;
        if (rowStart >= token.Length || token[rowStart] is < '1' or > '9')
            return false;

        while (i < token.Length && char.IsAsciiDigit(token[i]))
            i++;
        if (i != token.Length || i - rowStart > 7)
            return false;

        return CellAddress.TryParse(token.ToString(), out CellAddress addr) &&
               addr.Column is >= 0 and < MaxSpreadsheetColumns &&
               addr.Row is >= 0 and < MaxSpreadsheetRows;
    }

    private static int IndexOfUnquoted(ReadOnlySpan<char> span, char target)
    {
        bool inQuotes = false;
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (c == '\'')
            {
                if (inQuotes && i + 1 < span.Length && span[i + 1] == '\'')
                {
                    i++;
                    continue;
                }

                inQuotes = !inQuotes;
            }
            else if (!inQuotes && c == target)
            {
                return i;
            }
        }

        return -1;
    }

    public static InlineStyle ApplyDefaultLinkStyle(InlineStyle font, CellHyperlink hyperlink)
    {
        if (font == InlineStyle.Default)
            return font with { Foreground = DefaultLinkColor, Underline = true, LinkHref = hyperlink.Target };

        return font.IsLink ? font : font with { LinkHref = hyperlink.Target };
    }
}
