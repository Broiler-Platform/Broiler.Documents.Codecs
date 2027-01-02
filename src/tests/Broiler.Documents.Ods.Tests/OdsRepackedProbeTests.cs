using System.IO.Compression;
using Broiler.Documents.TestSupport;

namespace Broiler.Documents.Ods.Tests;

/// <summary>
/// Packages that a general ZIP tool wrote again: the <c>mimetype</c> entry is
/// compressed, not first, or has its size in a data descriptor.
/// </summary>
public sealed class OdsRepackedProbeTests
{
    private const string MediaType = "application/vnd.oasis.opendocument.spreadsheet";
    private const string OtherMediaType = "application/vnd.oasis.opendocument.text";
    private const string FileName = "budget.ods";

    private readonly OdsDocumentCodec _codec = new();

    [Theory]
    [InlineData(CompressionLevel.Optimal, OdfLabel.First, false)]
    [InlineData(CompressionLevel.Optimal, OdfLabel.Last, false)]
    [InlineData(CompressionLevel.Optimal, OdfLabel.First, true)]
    [InlineData(CompressionLevel.Optimal, OdfLabel.Last, true)]
    [InlineData(CompressionLevel.NoCompression, OdfLabel.Last, false)]
    [InlineData(CompressionLevel.NoCompression, OdfLabel.First, true)]
    public void A_Repacked_Mimetype_Entry_Is_Certain_And_The_Package_Reads(
        CompressionLevel level, OdfLabel label, bool streamed)
    {
        byte[] package = OdfRepacker.Repack(Package(), level, label, streamed);

        DocumentProbeResult result = _codec.Probe(new DocumentProbeRequest(package));

        Assert.Equal(DocumentProbeConfidence.Certain, result.Confidence);
        Assert.Equal(MediaType, result.MimeType);
        using var stream = new MemoryStream(package, writable: false);
        DocumentReadResult read = _codec.Read(stream);
        Assert.NotEqual(DocumentResultStatus.Rejected, read.Status);
        Assert.Contains("kept", read.Document.PlainText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Deflated_Mimetype_Entry_Of_Another_Type_Is_Not_Claimed_Even_With_A_Hint(bool streamed)
    {
        byte[] package = OdfRepacker.Repack(Package(), streamed: streamed, mediaType: OtherMediaType);

        Assert.False(_codec.Probe(new DocumentProbeRequest(package, new DocumentSourceHints(FileName))).IsMatch);
    }

    [Fact]
    public void A_Deflated_Template_Mimetype_Entry_Is_High_Confidence()
    {
        byte[] package = OdfRepacker.Repack(Package(), mediaType: MediaType + "-template");

        DocumentProbeResult result = _codec.Probe(new DocumentProbeRequest(package));

        Assert.Equal(DocumentProbeConfidence.High, result.Confidence);
        Assert.Equal(MediaType + "-template", result.MimeType);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Cut_Off_Deflated_Mimetype_Entry_Is_Not_Guessed_At(bool streamed)
    {
        byte[] package = OdfRepacker.Repack(Package(), streamed: streamed, mediaType: MediaType + "-template");
        int next = package.AsSpan(4).IndexOf("PK\x03\x04"u8) + 4;

        for (int length = 0; length < next; length++)
        {
            DocumentProbeResult result = _codec.Probe(new DocumentProbeRequest(package.AsMemory(0, length)));
            Assert.True(!result.IsMatch || result.MimeType == MediaType + "-template");
        }
    }

    /// <summary>A few bytes can inflate to a great many; such an entry is no label, and the manifest decides.</summary>
    [Fact]
    public void A_Mimetype_Entry_That_Inflates_Past_Any_Media_Type_Is_Not_Believed()
    {
        byte[] package = OdfRepacker.Repack(Package(), mediaType: MediaType + new string(' ', 20_000));

        Assert.Equal(DocumentProbeConfidence.High, _codec.Probe(new DocumentProbeRequest(package)).Confidence);
    }

    [Theory]
    [InlineData(CompressionLevel.Optimal, false)]
    [InlineData(CompressionLevel.Optimal, true)]
    [InlineData(CompressionLevel.NoCompression, false)]
    public void Without_A_Mimetype_Entry_The_Manifest_Decides(CompressionLevel level, bool streamed)
    {
        byte[] own = OdfRepacker.Repack(Package(), level, OdfLabel.None, streamed, manifest: Manifest(MediaType));
        byte[] other = OdfRepacker.Repack(Package(), level, OdfLabel.None, streamed, manifest: Manifest(OtherMediaType));

        DocumentProbeResult result = _codec.Probe(new DocumentProbeRequest(own));

        Assert.Equal(DocumentProbeConfidence.High, result.Confidence);
        Assert.Equal(MediaType, result.MimeType);
        Assert.False(_codec.Probe(new DocumentProbeRequest(other, new DocumentSourceHints(FileName))).IsMatch);
    }

    [Theory]
    [InlineData("<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"/>")]
    [InlineData("not xml")]
    public void A_Layout_That_States_No_Type_Is_Claimed_With_Less_Confidence_Than_One_That_Does(string manifest)
    {
        byte[] package = OdfRepacker.Repack(Package(), label: OdfLabel.None, manifest: manifest);

        Assert.Equal(DocumentProbeConfidence.Medium, _codec.Probe(new DocumentProbeRequest(package)).Confidence);
        Assert.Equal(
            DocumentProbeConfidence.High,
            _codec.Probe(new DocumentProbeRequest(package, new DocumentSourceHints(FileName))).Confidence);
    }

    /// <summary>With the DOCTYPE that OpenOffice.org put there, which must not be fetched.</summary>
    private static string Manifest(string mediaType) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<!DOCTYPE manifest:manifest PUBLIC \"-//OpenOffice.org//DTD Manifest 1.0//EN\" \"Manifest.dtd\">" +
        "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\">" +
        "<manifest:file-entry manifest:media-type=\"" + mediaType + "\" manifest:full-path=\"/\"/>" +
        "</manifest:manifest>";

    private static byte[] Package()
    {
        var cell = new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromText("kept"));
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("S1", [new SpreadsheetRow(0, [cell])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, new OdsDocumentCodec().Write(workbook.ToRichTextDocument(), stream).Status);
        return stream.ToArray();
    }
}
