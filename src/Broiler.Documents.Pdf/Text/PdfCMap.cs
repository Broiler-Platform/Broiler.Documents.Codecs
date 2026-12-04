using System;
using System.Collections.Generic;
using System.Text;
using Broiler.Documents.Pdf.Syntax;

namespace Broiler.Documents.Pdf.Text;

/// <summary>
/// A character-code map: the codespace ranges that say how many bytes a code
/// occupies, and the code-to-text mappings a <c>ToUnicode</c> CMap provides.
/// </summary>
/// <remarks>
/// <para>
/// <c>ToUnicode</c> is the primary and most trustworthy route from a PDF's bytes
/// to text, so it is parsed with its own bounded reader rather than being
/// inferred from an encoding. Only the operators that carry mappings are
/// honoured; the rest of the PostScript-flavoured CMap syntax is skipped.
/// </para>
/// <para>
/// Every mapping is charged against the document's CMap-entry budget, so a file
/// declaring millions of <c>bfrange</c> entries is rejected rather than absorbed.
/// Each range candidate examined during lookup is charged to the work budget.
/// </para>
/// </remarks>
internal sealed class PdfCMap
{
    private readonly List<CodespaceRange> _codespaces = [];
    private readonly Dictionary<(uint Code, int ByteLength), string> _singles = [];
    private readonly List<BfRange> _ranges = [];
    private readonly Dictionary<(uint Code, int ByteLength), uint> _cidSingles = [];
    private readonly List<CidRange> _cidRanges = [];
    private PdfCMap? _cidBase;

    private PdfCMap()
    {
    }

    /// <summary>The two-byte identity map that <c>Identity-H</c> and <c>Identity-V</c> name.</summary>
    public static PdfCMap IdentityTwoByte { get; } = CreateIdentity();

    /// <summary>True when the map carries no code-to-text information.</summary>
    public bool IsEmpty => _singles.Count == 0 && _ranges.Count == 0;

    public bool HasCidMappings => ReferenceEquals(this, IdentityTwoByte) ||
        _cidSingles.Count != 0 || _cidRanges.Count != 0 || _cidBase is not null;

    /// <summary>The number of bytes the code starting at <paramref name="offset"/> occupies.</summary>
    public int CodeLengthAt(byte[] data, int offset, PdfWorkBudget budget)
    {
        int probes = 0;
        // Codespace ranges are matched shortest-first, which is the format's own
        // rule and also the only order that terminates on malformed overlaps.
        for (int length = 1; length <= 4 && offset + length <= data.Length; length++)
        {
            uint code = ReadCode(data, offset, length);
            foreach (CodespaceRange range in _codespaces)
            {
                ChargeLookupProbe(budget, ref probes);
                if (range.ByteLength == length && code >= range.Low && code <= range.High)
                    return length;
            }
        }

        // No codespace matched. One byte is the format's default for a simple
        // font, and is the safe choice for a malformed map: it can never consume
        // bytes belonging to the next code.
        return _codespaces.Count == 0 ? 1 : Math.Min(_codespaces[0].ByteLength, Math.Max(1, data.Length - offset));
    }

    public bool TryMap(uint code, int byteLength, PdfWorkBudget budget, out string text)
    {
        if (_singles.TryGetValue((code, byteLength), out string? mapped))
        {
            text = mapped;
            return true;
        }

        int probes = 0;
        foreach (BfRange range in _ranges)
        {
            ChargeLookupProbe(budget, ref probes);
            if (range.ByteLength != byteLength || code < range.Low || code > range.High)
                continue;

            if (range.Destinations is { } destinations)
            {
                int index = (int)(code - range.Low);
                if (index >= 0 && index < destinations.Length)
                {
                    text = destinations[index];
                    return true;
                }

                continue;
            }

            text = Offset(range.BaseText, code - range.Low);
            return true;
        }

        text = string.Empty;
        return false;
    }

    public uint? MapCid(uint code, int byteLength, PdfWorkBudget budget)
    {
        if (ReferenceEquals(this, IdentityTwoByte))
            return byteLength == 2 ? code : null;

        if (_cidSingles.TryGetValue((code, byteLength), out uint cid))
            return cid;

        int probes = 0;
        foreach (CidRange range in _cidRanges)
        {
            ChargeLookupProbe(budget, ref probes);
            if (range.ByteLength == byteLength && code >= range.Low && code <= range.High)
                return range.FirstCid + (code - range.Low);
        }

        return _cidBase?.MapCid(code, byteLength, budget);
    }

    private static void ChargeLookupProbe(PdfWorkBudget budget, ref int probes)
    {
        budget.ChargeWork(1);
        if ((++probes & 0xFF) == 0)
            budget.ThrowIfCancelled();
    }

    /// <summary>
    /// Advances the last UTF-16 unit of a <c>bfrange</c> base value, which is how
    /// the format expresses a run of consecutive destinations.
    /// </summary>
    private static string Offset(string baseText, uint delta)
    {
        if (baseText.Length == 0 || delta == 0)
            return baseText;

        int last = baseText[^1] + (int)delta;
        if (last > char.MaxValue)
            return baseText;

        return baseText.Length == 1
            ? ((char)last).ToString()
            : string.Concat(baseText.AsSpan(0, baseText.Length - 1), ((char)last).ToString());
    }

    private static uint ReadCode(byte[] data, int offset, int length)
    {
        uint code = 0;
        for (int i = 0; i < length && offset + i < data.Length; i++)
            code = (code << 8) | data[offset + i];
        return code;
    }

    private static PdfCMap CreateIdentity()
    {
        var map = new PdfCMap();
        map._codespaces.Add(new CodespaceRange(2, 0, 0xFFFF));
        return map;
    }

    /// <summary>
    /// Parses a CMap program. <paramref name="resolveUseCMap"/> loads a map named
    /// by <c>usecmap</c>; it is bounded by the caller so the chain cannot recurse.
    /// </summary>
    public static PdfCMap Parse(
        byte[] data, PdfWorkBudget budget, Func<string, PdfCMap?>? resolveUseCMap = null, PdfCMap? inherited = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(budget);

        var map = new PdfCMap();
        var lexer = new PdfLexer(data, budget);
        var operands = new List<PdfToken>();

        while (true)
        {
            budget.ThrowIfCancelled();
            PdfToken token = lexer.ReadToken();
            if (token.Type == PdfTokenType.EndOfData)
                break;

            if (token.Type != PdfTokenType.Keyword)
            {
                // Operands accumulate until an operator consumes them. The cap keeps
                // a malformed file from growing the list without bound.
                if (operands.Count < 64)
                    operands.Add(token);
                continue;
            }

            switch (token.Text)
            {
                case "begincodespacerange":
                    ReadCodespaceRanges(map, lexer, budget);
                    break;
                case "beginbfchar":
                    ReadBfChars(map, lexer, budget);
                    break;
                case "beginbfrange":
                    ReadBfRanges(map, lexer, budget);
                    break;
                case "begincidchar":
                    ReadCidMappings(map, lexer, budget, isRange: false);
                    break;
                case "begincidrange":
                    ReadCidMappings(map, lexer, budget, isRange: true);
                    break;
                case "usecmap":
                    ApplyUseCMap(map, operands, resolveUseCMap);
                    break;
            }

            operands.Clear();
            budget.ChargeWork(2);
        }

        if (inherited is not null && map._cidBase is null)
            map.Inherit(inherited);

        if (map._codespaces.Count == 0)
        {
            // A ToUnicode map for a simple font often omits its codespace; single
            // bytes are the format's default and the only safe assumption.
            map._codespaces.Add(new CodespaceRange(1, 0, 0xFF));
        }

        return map;
    }

    private static void ApplyUseCMap(PdfCMap map, List<PdfToken> operands, Func<string, PdfCMap?>? resolve)
    {
        if (resolve is null || map._cidBase is not null)
            return;

        for (int i = operands.Count - 1; i >= 0; i--)
        {
            if (operands[i].Type != PdfTokenType.Name)
                continue;

            PdfCMap? parent = resolve(operands[i].Text);
            if (parent is null)
                return;

            map.Inherit(parent);
            return;
        }
    }

    private void Inherit(PdfCMap parent)
    {
        _codespaces.AddRange(parent._codespaces);
        foreach (var entry in parent._singles)
            _singles.TryAdd(entry.Key, entry.Value);
        _ranges.AddRange(parent._ranges);
        _cidBase = parent;
    }

    private static void ReadCidMappings(PdfCMap map, PdfLexer lexer, PdfWorkBudget budget, bool isRange)
    {
        while (true)
        {
            PdfToken low = lexer.ReadToken();
            if (low.Type != PdfTokenType.HexString || low.Bytes is not { Length: >= 1 and <= 4 } lowBytes)
                return;

            PdfToken high = isRange ? lexer.ReadToken() : low;
            if (high.Type != PdfTokenType.HexString || high.Bytes is not { } highBytes ||
                highBytes.Length != lowBytes.Length)
                return;

            PdfToken destination = lexer.ReadToken();
            if (destination.Type != PdfTokenType.Integer)
                return;

            uint lowCode = ToCode(lowBytes);
            uint highCode = ToCode(highBytes);
            if (highCode < lowCode || destination.Number is < 0 or > ushort.MaxValue ||
                highCode - lowCode > ushort.MaxValue - destination.Number)
                continue;

            budget.ChargeCMapEntries((int)(highCode - lowCode + 1));
            if (isRange)
                map._cidRanges.Add(new CidRange(lowBytes.Length, lowCode, highCode, (uint)destination.Number));
            else
                map._cidSingles[(lowCode, lowBytes.Length)] = (uint)destination.Number;
        }
    }

    private static void ReadCodespaceRanges(PdfCMap map, PdfLexer lexer, PdfWorkBudget budget)
    {
        while (true)
        {
            PdfToken low = lexer.ReadToken();
            if (low.Type != PdfTokenType.HexString)
                return; // endcodespacerange, or malformed input

            PdfToken high = lexer.ReadToken();
            if (high.Type != PdfTokenType.HexString)
                return;

            byte[] lowBytes = low.Bytes ?? [];
            byte[] highBytes = high.Bytes ?? [];
            int length = Math.Max(1, Math.Min(4, lowBytes.Length));
            map._codespaces.Add(new CodespaceRange(length, ToCode(lowBytes), ToCode(highBytes)));
            budget.ChargeCMapEntries(1);

            if (map._codespaces.Count > 64)
                return;
        }
    }

    private static void ReadBfChars(PdfCMap map, PdfLexer lexer, PdfWorkBudget budget)
    {
        while (true)
        {
            PdfToken source = lexer.ReadToken();
            if (source.Type != PdfTokenType.HexString)
                return;

            PdfToken destination = lexer.ReadToken();
            string? text = DestinationText(destination);
            if (text is null)
                return;

            if (source.Bytes is { Length: >= 1 and <= 4 } sourceBytes)
                map._singles[(ToCode(sourceBytes), sourceBytes.Length)] = text;
            budget.ChargeCMapEntries(1);
        }
    }

    private static void ReadBfRanges(PdfCMap map, PdfLexer lexer, PdfWorkBudget budget)
    {
        while (true)
        {
            PdfToken low = lexer.ReadToken();
            if (low.Type != PdfTokenType.HexString)
                return;

            PdfToken high = lexer.ReadToken();
            if (high.Type != PdfTokenType.HexString)
                return;

            if (low.Bytes is not { Length: >= 1 and <= 4 } lowBytes ||
                high.Bytes is not { } highBytes || highBytes.Length != lowBytes.Length)
                return;

            uint lowCode = ToCode(lowBytes);
            uint highCode = ToCode(highBytes);
            if (highCode < lowCode)
                (lowCode, highCode) = (highCode, lowCode);

            long span = (long)highCode - lowCode + 1;
            if (span > budget.Limits.MaxCMapEntries)
                throw PdfWorkBudget.Exceeded(nameof(PdfLimits.MaxCMapEntries), budget.Limits.MaxCMapEntries);

            PdfToken destination = lexer.ReadToken();
            if (destination.Type == PdfTokenType.ArrayStart)
            {
                var destinations = new List<string>();
                while (true)
                {
                    PdfToken entry = lexer.ReadToken();
                    if (entry.Type is PdfTokenType.ArrayEnd or PdfTokenType.EndOfData)
                        break;

                    string? text = DestinationText(entry);
                    if (text is null)
                        break;
                    destinations.Add(text);
                    if (destinations.Count > span)
                        break;
                }

                map._ranges.Add(new BfRange(lowBytes.Length, lowCode, highCode, string.Empty, [.. destinations]));
                budget.ChargeCMapEntries(destinations.Count);
                continue;
            }

            string? baseText = DestinationText(destination);
            if (baseText is null)
                return;

            map._ranges.Add(new BfRange(lowBytes.Length, lowCode, highCode, baseText, null));

            // A range costs one entry against the budget per code it can produce:
            // the mapping is lazy, but the promise it makes is not.
            budget.ChargeCMapEntries((int)Math.Min(span, int.MaxValue));
        }
    }

    // A bfchar/bfrange destination is a UTF-16BE hex string, or a glyph name.
    private static string? DestinationText(PdfToken token) => token.Type switch
    {
        PdfTokenType.HexString => Utf16BigEndian(token.Bytes ?? []),
        PdfTokenType.Name => PdfEncodings.TryMapGlyphName(token.Text, out string mapped) ? mapped : string.Empty,
        PdfTokenType.Integer => ((char)(int)Math.Clamp(token.Number, 0, char.MaxValue)).ToString(),
        _ => null,
    };

    private static string Utf16BigEndian(byte[] bytes) =>
        Structure.PdfTextString.DecodeUtf16BigEndian(bytes);

    private static uint ToCode(byte[] bytes)
    {
        uint code = 0;
        for (int i = 0; i < bytes.Length && i < 4; i++)
            code = (code << 8) | bytes[i];
        return code;
    }

    private readonly record struct CidRange(int ByteLength, uint Low, uint High, uint FirstCid);

    private readonly struct CodespaceRange(int byteLength, uint low, uint high)
    {
        public int ByteLength { get; } = byteLength;

        public uint Low { get; } = low;

        public uint High { get; } = high;
    }

    private readonly struct BfRange(int byteLength, uint low, uint high, string baseText, string[]? destinations)
    {
        public int ByteLength { get; } = byteLength;

        public uint Low { get; } = low;

        public uint High { get; } = high;

        public string BaseText { get; } = baseText;

        /// <summary>Explicit per-code destinations, when the range used an array form.</summary>
        public string[]? Destinations { get; } = destinations;
    }
}
