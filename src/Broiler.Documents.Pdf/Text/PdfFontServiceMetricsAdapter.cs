using System;
using Broiler.Documents.Model.Fonts;

namespace Broiler.Documents.Pdf.Text;

/// <summary>
/// Adapts an <see cref="IOperationFontService"/> to <see cref="IPdfFontMetricsProvider"/>,
/// translating resolved face metrics into PDF 1/1000 em font space.
/// </summary>
/// <remarks>
/// A matching face program supplies exact metrics when it has them. The adapter
/// can fall back to <see cref="PdfApproximateFontMetrics"/> for an unmapped face
/// or missing metrics. The writer uses an operation-local adapter to report
/// whether it actually used approximate metrics
/// (<see cref="PdfDiagnosticCodes.WriteMetricsApproximate"/>).
/// </remarks>
public sealed class PdfFontServiceMetricsAdapter : IPdfFontMetricsProvider
{
    private readonly IOperationFontService _fontService;
    private readonly IPdfFontMetricsProvider _fallback;
    private readonly bool _trackFallback;
    private bool _usedApproximateFallback;

    public PdfFontServiceMetricsAdapter(
        IOperationFontService fontService,
        IPdfFontMetricsProvider? fallback = null)
        : this(fontService, fallback ?? PdfApproximateFontMetrics.Instance, trackFallback: false)
    {
    }

    private PdfFontServiceMetricsAdapter(
        IOperationFontService fontService, IPdfFontMetricsProvider fallback, bool trackFallback)
    {
        _fontService = fontService ?? throw new ArgumentNullException(nameof(fontService));
        _fallback = fallback;
        _trackFallback = trackFallback;
    }

    /// <summary>The underlying operation-scoped font service.</summary>
    public IOperationFontService FontService => _fontService;

    public bool IsApproximate =>
        _trackFallback ? _usedApproximateFallback : _fontService.MappedFamilies.Count == 0;

    internal PdfFontServiceMetricsAdapter TrackWriteUsage() =>
        new(_fontService, _fallback, trackFallback: true);

    public double GetAdvanceWidth(PdfStandardFont font, char character)
    {
        // Courier is fixed pitch 600 thousandths of an em by definition
        if (PdfStandardFonts.IsFixedPitch(font))
            return 600;

        ResolvedFontFace? face = ResolveStandardFont(font);
        if (face?.TrueType is not null)
        {
            return face.GetAdvancePdfUnits(character);
        }

        NoteFallback();
        return _fallback.GetAdvanceWidth(font, character);
    }

    public double GetAscent(PdfStandardFont font)
    {
        ResolvedFontFace? face = ResolveStandardFont(font);
        if (face is not null && face.DesignAscender > 0)
        {
            return face.GetVerticalMetricsPdfUnits().Ascent;
        }

        NoteFallback();
        return _fallback.GetAscent(font);
    }

    public double GetDescent(PdfStandardFont font)
    {
        ResolvedFontFace? face = ResolveStandardFont(font);
        if (face is not null && face.DesignDescender != 0)
        {
            return face.GetVerticalMetricsPdfUnits().Descent;
        }

        NoteFallback();
        return _fallback.GetDescent(font);
    }

    private void NoteFallback()
    {
        if (_trackFallback && !_usedApproximateFallback)
            _usedApproximateFallback = _fallback.IsApproximate;
    }

    private ResolvedFontFace? ResolveStandardFont(PdfStandardFont font)
    {
        (string family, bool bold, bool italic) = MapStandardFont(font);
        var (face, outcome) = _fontService.ResolveWithOutcome(family, bold, italic);
        if (outcome is FontResolutionOutcome.ExactMatch or FontResolutionOutcome.StyleMatch or FontResolutionOutcome.DirectoryMatch)
        {
            return face;
        }

        return null;
    }

    private static (string Family, bool Bold, bool Italic) MapStandardFont(PdfStandardFont font) => font switch
    {
        PdfStandardFont.Helvetica => ("Helvetica", false, false),
        PdfStandardFont.HelveticaBold => ("Helvetica", true, false),
        PdfStandardFont.HelveticaOblique => ("Helvetica", false, true),
        PdfStandardFont.HelveticaBoldOblique => ("Helvetica", true, true),
        PdfStandardFont.TimesRoman => ("Times New Roman", false, false),
        PdfStandardFont.TimesBold => ("Times New Roman", true, false),
        PdfStandardFont.TimesItalic => ("Times New Roman", false, true),
        PdfStandardFont.TimesBoldItalic => ("Times New Roman", true, true),
        PdfStandardFont.Courier => ("Courier New", false, false),
        PdfStandardFont.CourierBold => ("Courier New", true, false),
        PdfStandardFont.CourierOblique => ("Courier New", false, true),
        PdfStandardFont.CourierBoldOblique => ("Courier New", true, true),
        PdfStandardFont.Symbol => ("Symbol", false, false),
        PdfStandardFont.ZapfDingbats => ("ZapfDingbats", false, false),
        _ => ("Helvetica", false, false),
    };
}
