using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;

namespace Broiler.Documents.Rtf;

/// <summary>The kind of style defined in an RTF style sheet.</summary>
internal enum RtfStyleKind
{
    Paragraph,
    Character,
}

/// <summary>A style parsed from an RTF <c>\stylesheet</c> table.</summary>
internal sealed class RtfStyle
{
    public int Id { get; set; }
    public RtfStyleKind Kind { get; set; } = RtfStyleKind.Paragraph;
    public string Name { get; set; } = string.Empty;

    /// <summary>The name as written, aliases after a comma included, which is what writerfilter matches against Writer's own.</summary>
    public string FullName { get; set; } = string.Empty;
    public int? BasedOn { get; set; }
    public int? Next { get; set; }
    public bool Additive { get; set; }

    // Paragraph formatting
    public TextAlignment? Alignment { get; set; }
    public float? LeftIndent { get; set; }
    public float? FirstLineIndent { get; set; }
    public float? RightIndent { get; set; }
    public int? IndentLevel { get; set; }
    public float? SpacingBefore { get; set; }
    public float? SpacingAfter { get; set; }
    public int? LineSpacing { get; set; }
    public bool? MultipleLineSpacing { get; set; }
    public int? ParagraphBackgroundIndex { get; set; }
    public BColor? ParagraphBackground { get; set; }
    public bool? PageBreakBefore { get; set; }
    public bool? KeepWithNext { get; set; }
    public bool? WidowControl { get; set; }
    public bool? AutoSpaceBefore { get; set; }
    public bool? AutoSpaceAfter { get; set; }
    public List<ParagraphTabStop>? TabStops { get; set; }

    // Character formatting
    public bool? Bold { get; set; }
    public bool? Italic { get; set; }
    public bool? Underline { get; set; }
    public bool? Strikethrough { get; set; }
    public bool? Hidden { get; set; }
    public TextCapitalization? Capitalization { get; set; }
    public float? FontSize { get; set; }
    public int? FontIndex { get; set; }
    public string? FontFamily { get; set; }
    public int? EastAsianFontIndex { get; set; }
    public string? EastAsianFontFamily { get; set; }
    public int? ForegroundColorIndex { get; set; }
    public BColor? Foreground { get; set; }
    public int? BackgroundColorIndex { get; set; }
    public BColor? Background { get; set; }

    /// <summary>
    /// The formatting this style's own entry states, before anything is
    /// inherited, among the properties a paragraph reset to its default when it
    /// does not repeat them.
    /// </summary>
    public RtfStyleOwnFormatting Own { get; set; }

    // Precomputed resolved structures
    public ParagraphStyle ResolvedParagraph { get; set; } = ParagraphStyle.Default;
    public InlineStyle ResolvedInline { get; set; } = InlineStyle.Default;
}

/// <summary>
/// Which of the properties writerfilter puts back to their RTF defaults a
/// style's own entry states.
/// </summary>
/// <remarks>
/// An RTF writer repeats a style's formatting in every paragraph and run that
/// uses it, and writerfilter reads the style sheet that way: a paragraph or run
/// that names a style but not one of these properties its entry states gets the
/// property's default as direct formatting (<c>RTFSprms::cloneAndDeduplicate</c>,
/// "not found - try to override style with default", tdf#118047). soffice
/// 24.2 shows it: a paragraph <c>\pard\plain\s1</c> whose style states
/// <c>\qc\sb\sa\li\ri\fi\cbpat\b\i\ul\cf\f\fs40</c> is set left aligned, unindented,
/// unspaced and unshaded in 12 point, regular, black text in the default font,
/// while the style's <c>\sl</c>, <c>\keepn</c>, <c>\strike</c>, <c>\caps</c> and
/// <c>\highlight</c> stay. What a style inherits through <c>\sbasedon</c> is not
/// put back: a style stating nothing of its own shows its parent's formatting.
/// A character style is read the same way.
/// </remarks>
internal readonly record struct RtfStyleOwnFormatting(
    bool Alignment,
    bool LeftIndent,
    bool FirstLineIndent,
    bool RightIndent,
    bool SpacingBefore,
    bool SpacingAfter,
    bool Background,
    bool Font,
    bool FontSize,
    bool Bold,
    bool Italic,
    bool Underline,
    bool Foreground)
{
    public static RtfStyleOwnFormatting Of(RtfStyle style) => new(
        style.Alignment.HasValue,
        style.LeftIndent.HasValue || style.IndentLevel.HasValue,
        style.FirstLineIndent.HasValue,
        style.RightIndent.HasValue,
        style.SpacingBefore.HasValue,
        style.SpacingAfter.HasValue,
        style.ParagraphBackgroundIndex.HasValue,
        style.FontIndex.HasValue,
        style.FontSize.HasValue,
        style.Bold.HasValue,
        style.Italic.HasValue,
        style.Underline.HasValue,
        style.ForegroundColorIndex.HasValue);

    /// <summary>The paragraph formatting a paragraph naming the style is set in.</summary>
    public ParagraphStyle Reset(ParagraphStyle para)
    {
        ParagraphStyle d = ParagraphStyle.Default;
        if (Alignment) para = para with { Alignment = d.Alignment };
        if (LeftIndent) para = para with { IndentLevel = d.IndentLevel, LeftIndent = d.LeftIndent };
        if (FirstLineIndent) para = para with { FirstLineIndent = d.FirstLineIndent };
        if (RightIndent) para = para with { RightIndent = d.RightIndent };
        if (SpacingBefore) para = para with { SpacingBefore = d.SpacingBefore };
        if (SpacingAfter) para = para with { SpacingAfter = d.SpacingAfter };
        if (Background) para = para with { Background = d.Background };
        return para;
    }

    /// <summary>The character formatting a run naming the style is set in.</summary>
    public InlineStyle Reset(InlineStyle inline)
    {
        InlineStyle d = InlineStyle.Default;
        if (Font) inline = inline with { FontFamily = d.FontFamily };
        if (FontSize) inline = inline with { FontSize = d.FontSize };
        if (Bold) inline = inline with { Bold = d.Bold };
        if (Italic) inline = inline with { Italic = d.Italic };
        if (Underline) inline = inline with { Underline = d.Underline };
        if (Foreground) inline = inline with { Foreground = d.Foreground };
        return inline;
    }
}

/// <summary>
/// The style sheet read from an RTF document's <c>\stylesheet</c> destination.
/// </summary>
internal sealed class RtfStyleSheet
{
    private readonly Dictionary<int, RtfStyle> _paragraphStyles = [];
    private readonly Dictionary<int, RtfStyle> _characterStyles = [];

    public void AddParagraphStyle(RtfStyle style) => _paragraphStyles[style.Id] = style;

    public void AddCharacterStyle(RtfStyle style) => _characterStyles[style.Id] = style;

    public bool TryGetParagraphStyle(int id, [NotNullWhen(true)] out RtfStyle? style) =>
        _paragraphStyles.TryGetValue(id, out style);

    public string? CharacterStyleCalled(string name)
    {
        foreach (RtfStyle style in _characterStyles.Values)
            if (string.Equals(style.Name, name, StringComparison.OrdinalIgnoreCase))
                return style.Name;
        return null;
    }

    public bool TryGetCharacterStyle(int id, [NotNullWhen(true)] out RtfStyle? style) =>
        _characterStyles.TryGetValue(id, out style);

    /// <summary>
    /// Resolves the styles' fonts and colours from the document's tables and
    /// their inheritance chains.
    /// </summary>
    /// <param name="fonts">The document's font table.</param>
    /// <param name="colors">The document's colour table.</param>
    /// <param name="defaultFontFamily">
    /// The family <c>\deff</c> names in the font table, or null where it names
    /// none there. writerfilter applies that font to all the text, so a style
    /// based on Writer's "Heading" that states no font of its own is drawn in
    /// it rather than in Heading's Liberation Sans: soffice 24.2 sets
    /// <c>{\rtf1\deff0{\fonttbl{\f0 Courier New;}}{\stylesheet{\s1 heading 1;}}\s1 H\par}</c>
    /// in Liberation Mono, Courier New's stand-in, at Heading's 14 points.
    /// </param>
    public void ResolveInheritance(RtfFontTable fonts, RtfColorTable colors, string? defaultFontFamily = null)
    {
        _defaultFontFamily = defaultFontFamily;
        // 1. Resolve font names and colors from the document's resource tables
        foreach (RtfStyle style in _paragraphStyles.Values)
        {
            style.Own = RtfStyleOwnFormatting.Of(style);
            ResolveResources(style, fonts, colors);
        }
        foreach (RtfStyle style in _characterStyles.Values)
        {
            style.Own = RtfStyleOwnFormatting.Of(style);
            ResolveResources(style, fonts, colors);
        }

        ResolveChains(_paragraphStyles, paragraph: true);
        ResolveChains(_characterStyles, paragraph: false);

        // Precompute ParagraphStyle and InlineStyle instances
        foreach (RtfStyle style in _paragraphStyles.Values)
            ComputeParagraphStyle(style);
        foreach (RtfStyle style in _characterStyles.Values)
            ComputeCharacterStyle(style);
    }

    private static void ResolveResources(RtfStyle style, RtfFontTable fonts, RtfColorTable colors)
    {
        if (style.FontIndex is int fi)
            style.FontFamily = fonts.Resolve(fi);
        if (style.EastAsianFontIndex is int eastAsian)
            style.EastAsianFontFamily = fonts.Resolve(eastAsian);
        if (style.ForegroundColorIndex is int ci)
            style.Foreground = colors.Get(ci);
        if (style.BackgroundColorIndex is int bi)
            style.Background = colors.Get(bi);
        if (style.ParagraphBackgroundIndex is int pbi)
            style.ParagraphBackground = colors.Get(pbi);
    }

    /// <summary>
    /// Writer's "Heading" paragraph style, as LibreOffice 24.2's default
    /// template has it: Liberation Sans 14 point, 12 points above, 6 below,
    /// kept with the next paragraph.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The spacing is the style pool's own (<c>DocumentStylePoolManager</c>:
    /// <c>SvxULSpaceItem(PT_12, PT_6)</c>), whole twips. The 0.423 cm and
    /// 0.212 cm an ODF export shows are those twips rounded to hundredths of a
    /// millimetre, not the value Writer lays out with, and taking them as exact
    /// left a heading spaced 11.991 points above that no RTF could say again.
    /// </para>
    /// <para>
    /// writerfilter gives an RTF style named after one of Writer's own its
    /// Writer name (<c>StyleSheetTable::ConvertStyleName</c>: "heading 1" is
    /// "Heading 1"), clears that style's own formatting and applies the RTF
    /// entry's, and keeps the Writer style's parent unless the entry states
    /// <c>\sbasedon</c>. Heading 1 to 9, Title and Subtitle are based on
    /// "Heading", so a paragraph in such a style is set in Heading's font,
    /// size and spacing (soffice 24.2, FODT export of
    /// <c>{\s3 heading 3;}</c>: "Heading 3", no formatting of its own, parent
    /// "Heading"; with <c>\sbasedon0</c> the parent is "Standard").
    /// </para>
    /// </remarks>
    private static readonly RtfStyle WriterHeading = new()
    {
        Name = "Heading",
        FontFamily = "Liberation Sans",
        FontSize = 14f,
        SpacingBefore = 12f,
        SpacingAfter = 6f,
        KeepWithNext = true,
    };

    /// <summary>Whether Writer bases the style an RTF entry of this name maps to on "Heading".</summary>
    internal static bool IsBasedOnWriterHeading(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Equals("Title", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Subtitle", StringComparison.OrdinalIgnoreCase))
            return true;
        return trimmed.Length == 9 &&
            trimmed.StartsWith("heading ", StringComparison.OrdinalIgnoreCase) &&
            trimmed[8] is >= '1' and <= '9';
    }

    private string? _defaultFontFamily;

    private void ResolveChains(Dictionary<int, RtfStyle> styles, bool paragraph)
    {
        var visited = new HashSet<int>();
        var chain = new List<RtfStyle>();
        foreach (RtfStyle start in styles.Values)
        {
            RtfStyle? current = start;
            while (current is not null && visited.Add(current.Id))
            {
                chain.Add(current);
                current = Parent(current);
            }

            // A cycle needs another pass for properties that wrap around the
            // starting style. Each style keeps its own values and fills gaps
            // from the closest ancestor that supplies them.
            int cycleStart = current is null ? -1 : chain.IndexOf(current);
            if (cycleStart >= 0)
            {
                for (int i = chain.Count - 1; i >= cycleStart; i--)
                    ApplyInheritance(chain[i], Parent(chain[i]), paragraph);
            }

            for (int i = chain.Count - 1; i >= 0; i--)
                ApplyInheritance(chain[i], Parent(chain[i]), paragraph);
            chain.Clear();
        }

        RtfStyle? Parent(RtfStyle style) =>
            style.BasedOn is int id && id != style.Id && styles.TryGetValue(id, out RtfStyle? parent)
                ? parent
                : null;
    }

    private void ApplyInheritance(RtfStyle style, RtfStyle? parent, bool paragraph)
    {
        if (parent is null)
        {
            if (paragraph && style.BasedOn is null && IsBasedOnWriterHeading(style.FullName))
            {
                style.FontFamily ??= _defaultFontFamily ?? WriterHeading.FontFamily;
                style.FontSize ??= WriterHeading.FontSize;
                style.SpacingBefore ??= WriterHeading.SpacingBefore;
                style.SpacingAfter ??= WriterHeading.SpacingAfter;
                style.KeepWithNext ??= WriterHeading.KeepWithNext;
            }
            return;
        }

        if (paragraph)
        {
            // Inherit unset paragraph properties
            style.Alignment ??= parent.Alignment;
            style.IndentLevel ??= parent.IndentLevel;
            style.LeftIndent ??= parent.LeftIndent;
            style.FirstLineIndent ??= parent.FirstLineIndent;
            style.RightIndent ??= parent.RightIndent;
            style.SpacingBefore ??= parent.SpacingBefore;
            style.SpacingAfter ??= parent.SpacingAfter;
            style.LineSpacing ??= parent.LineSpacing;
            style.MultipleLineSpacing ??= parent.MultipleLineSpacing;
            style.ParagraphBackground ??= parent.ParagraphBackground;
            style.PageBreakBefore ??= parent.PageBreakBefore;
            style.KeepWithNext ??= parent.KeepWithNext;
            style.WidowControl ??= parent.WidowControl;
            style.AutoSpaceBefore ??= parent.AutoSpaceBefore;
            style.AutoSpaceAfter ??= parent.AutoSpaceAfter;
            style.TabStops ??= parent.TabStops;
        }

        // Inherit unset character formatting
        style.FontFamily ??= parent.FontFamily;
        style.EastAsianFontFamily ??= parent.EastAsianFontFamily;
        style.FontSize ??= parent.FontSize;
        style.Bold ??= parent.Bold;
        style.Italic ??= parent.Italic;
        style.Underline ??= parent.Underline;
        style.Strikethrough ??= parent.Strikethrough;
        style.Foreground ??= parent.Foreground;
        style.Background ??= parent.Background;
        style.Capitalization ??= parent.Capitalization;
        style.Hidden ??= parent.Hidden;
    }

    private static void ComputeParagraphStyle(RtfStyle style)
    {
        ParagraphStyle para = ParagraphStyle.Default;
        if (style.Alignment.HasValue) para = para with { Alignment = style.Alignment.Value };
        if (style.IndentLevel.HasValue) para = para with { IndentLevel = style.IndentLevel.Value };
        if (style.LeftIndent.HasValue) para = para with { LeftIndent = style.LeftIndent.Value };
        if (style.FirstLineIndent is float first && first != 0) para = para with { FirstLineIndent = first };
        if (style.RightIndent is float right && right != 0) para = para with { RightIndent = right };
        if (style.SpacingBefore.HasValue) para = para with { SpacingBefore = style.SpacingBefore.Value };
        if (style.SpacingAfter.HasValue) para = para with { SpacingAfter = style.SpacingAfter.Value };
        if (style.LineSpacing.HasValue)
            para = ApplyLineSpacing(para, style.LineSpacing.Value, style.MultipleLineSpacing == true);
        if (style.ParagraphBackground.HasValue && !style.ParagraphBackground.Value.IsEmpty)
            para = para with { Background = style.ParagraphBackground.Value };
        if (style.PageBreakBefore.HasValue)
            para = para with { PageBreakBefore = style.PageBreakBefore.Value };
        if (style.KeepWithNext == true)
            para = para with { KeepWithNext = true };
        if (style.WidowControl is bool keepsTwoLines)
            para = para with { OrphanLines = keepsTwoLines ? 2 : 0, WidowLines = keepsTwoLines ? 2 : 0 };
        if (style.TabStops is { Count: > 0 })
            para = para with { TabStops = new ParagraphTabStops(style.TabStops) };

        style.ResolvedParagraph = style.Own.Reset(para);
        style.ResolvedInline = style.Own.Reset(ApplyInlineFormatting(InlineStyle.Default, style));
    }

    private static void ComputeCharacterStyle(RtfStyle style)
    {
        style.ResolvedInline = ApplyInlineFormatting(InlineStyle.Default, style);
    }

    internal static ParagraphStyle ApplyLineSpacing(ParagraphStyle para, long amount, bool multiple) =>
        amount == 0
            ? para with { LineSpacing = 1f, LineHeightRule = LineHeightRule.Proportional, LineHeight = 0f }
            : multiple
                ? para with { LineSpacing = (float)Math.Min(Math.Abs(amount) / 240d, 100d), LineHeightRule = LineHeightRule.Proportional, LineHeight = 0f }
                : para with
                {
                    LineSpacing = 1f,
                    LineHeightRule = amount < 0 ? LineHeightRule.Exact : LineHeightRule.AtLeast,
                    LineHeight = Math.Min(ParagraphStyle.MaxLineHeight, Math.Abs(amount) / 20f),
                };

    internal static InlineStyle ApplyInlineFormatting(InlineStyle current, RtfStyle style)
    {
        InlineStyle result = current;
        if (style.FontFamily is not null) result = result with { FontFamily = style.FontFamily };
        if (style.EastAsianFontFamily is not null) result = result with { EastAsianFontFamily = style.EastAsianFontFamily };
        if (style.FontSize.HasValue) result = result with { FontSize = style.FontSize.Value };
        if (style.Bold.HasValue) result = result with { Bold = style.Bold.Value };
        if (style.Italic.HasValue) result = result with { Italic = style.Italic.Value };
        if (style.Underline.HasValue) result = result with { Underline = style.Underline.Value };
        if (style.Strikethrough.HasValue) result = result with { Strikethrough = style.Strikethrough.Value };
        if (style.Foreground.HasValue && !style.Foreground.Value.IsEmpty) result = result with { Foreground = style.Foreground.Value };
        if (style.Background.HasValue && !style.Background.Value.IsEmpty) result = result with { Background = style.Background.Value };
        if (style.Capitalization.HasValue && style.Capitalization.Value != TextCapitalization.None)
            result = result with { Capitalization = style.Capitalization.Value };
        if (style.Hidden.HasValue) result = result with { Hidden = style.Hidden.Value };
        return result;
    }
}
