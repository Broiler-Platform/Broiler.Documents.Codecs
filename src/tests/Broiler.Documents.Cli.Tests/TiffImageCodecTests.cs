using Broiler.Documents.Cli.Composition;
using Broiler.Graphics.Imaging;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// The TIFF strips Word keeps logos in: tdf115094.docx stores two RGB pictures
/// LZW-compressed with horizontal differencing, which the codec refused, so the
/// page drew no picture at all.
/// </summary>
public sealed class TiffImageCodecTests
{
    // A 4 x 2 RGB TIFF, LZW with predictor 2, as an image library writes one.
    private const string LzwPredictedTiff =
        "SUkqACAAAACAP8AAAAwKCP8FBQPsgyDKBw8ADlPNGAgLAAABAwABAAAABAAAAAEBAwABAAAAAgAAAAIBAwADAAAAqgAAAAMBAwABAAAABQAAAAYBAwABAAAAAgAAABEBBAABAAAACAAAABUBAwABAAAAAwAAABYBAwABAAAAAgAAABcBBAABAAAAGAAAABwBAwABAAAAAQAAAD0BAwABAAAAAgAAAAAAAAAIAAgACAA=";

    [Fact]
    public void An_Lzw_Tiff_With_Horizontal_Differencing_Decodes()
    {
        CodecComposition.RegisterImageCodecs();
        using BBitmap bitmap = BBitmap.Decode(Convert.FromBase64String(LzwPredictedTiff));

        Assert.Equal(4, bitmap.Width);
        Assert.Equal(2, bitmap.Height);
        byte[] rgba = bitmap.ToPixelBuffer(copy: false).Rgba;
        byte[][] expected =
        [
            [255, 0, 0], [0, 255, 0], [0, 0, 255], [10, 20, 30],
            [200, 100, 50], [200, 100, 50], [200, 100, 50], [1, 2, 3],
        ];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], rgba.AsSpan(i * 4, 3).ToArray());
            Assert.Equal(255, rgba[i * 4 + 3]);
        }
    }
}
