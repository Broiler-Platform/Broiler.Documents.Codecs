using System;
using Broiler.Documents.Cli.Composition;
using Broiler.Documents.Cli.Rendering;
using Broiler.Documents.Model;
using Broiler.Documents.Resources;
using Broiler.Graphics.Imaging;

namespace Broiler.Documents.Cli.Documents;

/// <summary>
/// Encodes as PNG the pictures a read left as decoded samples, so the writer a
/// document goes to has bytes to write.
/// </summary>
internal static class PictureEncoding
{
    /// <summary>The media type every encoding here produces.</summary>
    public const string MediaType = "image/png";

    /// <summary>
    /// Returns <paramref name="document"/> with each decoded picture in the model
    /// encoded as PNG, the conversion context that admits the encodings, and how
    /// many distinct pictures were encoded.
    /// </summary>
    public static (RichTextDocument Document, DocumentConversionContext? Resources, int Encoded) EncodeDecodedPictures(
        RichTextDocument document,
        DocumentConversionContext? resources)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (resources is null)
            return (document, resources, 0);

        DocumentConversionContextBuilder? builder = null;
        int encodedCount = 0;
        RichTextDocument rebuilt = document.MapPictures(image =>
        {
            if (!IsEncodable(image, resources))
                return image;

            builder ??= DocumentConversionContextBuilder.Continuing(
                resources,
                DocumentResourcePolicy.AllowOwnDocuments);
            encodedCount++;
            return Encode(image, resources, builder);
        });

        return encodedCount == 0
            ? (document, resources, 0)
            : (rebuilt, builder!.Build(), encodedCount);
    }

    private static bool IsEncodable(InlineImage image, DocumentConversionContext resources) =>
        !image.TryGetEncoded(out _, out _) &&
        image.Resource.TryGetPixels(out _) &&
        resources.IsAllowed(image.ResourceId, DocumentResourceOperations.Transform, image.Resource);

    private static InlineImage Encode(
        InlineImage image,
        DocumentConversionContext resources,
        DocumentConversionContextBuilder builder)
    {
        image.Resource.TryGetPixels(out BPixelBuffer? pixels);
        CodecComposition.RegisterImageCodecs();

        byte[] png;
        using (var bitmap = new BBitmap(pixels!.Width, pixels.Height, (byte[])pixels.Rgba.Clone(), takeOwnership: true))
            png = DocumentRasterizer.EncodePng(bitmap);

        var picture = new InlineImage(
            BImageResource.FromEncoded(png, MediaType, pixels.Width, pixels.Height),
            default,
            image.Width,
            image.Height,
            image.AltText,
            image.Name,
            image.Presentation);

        resources.TryGetEntry(image.ResourceId, out DocumentResourceEntry? entry);
        return builder.AdmitImage(picture, entry!.Provenance, entry.Disposition);
    }
}
