using System.Text;
using System.Text.RegularExpressions;

namespace Broiler.Documents.Ods;

internal static partial class OdsFormula
{
    // The model uses A1 syntax. An OpenFormula same-sheet reference is [.A1]
    // (ODF 1.3 Part 4, §5.8). Only translate the simple expression grammar
    // here, so strings, names and sheet-qualified syntax are never rewritten.
    [GeneratedRegex(@"\G(?:(?<number>\d+(?:\.\d*)?(?:E[+-]?\d+)?|\.\d+(?:E[+-]?\d+)?)|(?<logical>TRUE|FALSE)(?![A-Z0-9_]|\s*\()|(?<cell>\$?[A-Z]{1,3}\$?[1-9]\d{0,6})(?![A-Z0-9_]|\s*\()|[-+*/^%()]|\s+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SimpleToken();

    public static string ToOpenFormula(string expression)
    {
        if (expression.Length > 4096)
            return expression;

        var output = new StringBuilder(expression.Length);
        for (int at = 0; at < expression.Length;)
        {
            Match token = SimpleToken().Match(expression, at);
            if (!token.Success)
                return expression;
            if (token.Groups["cell"].Success)
                output.Append("[.").Append(token.Value).Append(']');
            else if (token.Groups["logical"].Success)
                output.Append(token.Value.ToUpperInvariant()).Append("()");
            else
                output.Append(token.Value);
            at += token.Length;
        }
        return output.ToString();
    }
}
