using System.IO.Compression;
using Broiler.Documents.Pdf.Filters;
using Broiler.Documents.Pdf.Syntax;

namespace Broiler.Documents.Pdf.Tests;

public sealed class PdfFilterTests
{
    private static PdfFilterContext Context(long maxBytes = 1 << 20, int ratio = 512, long declared = 0) =>
        new(maxBytes, ratio, declared);

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var compressor = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            compressor.Write(data, 0, data.Length);
        return output.ToArray();
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void Stage_Ceiling_Uses_The_Budget_Left_By_Nested_Decoding(int aggregateLimit, bool canDecodeOuter)
    {
        var outer = new CeilingObserverFilter();
        var pipeline = new PdfFilterPipeline([outer, new FlateDecodeFilter()]);
        var budget = new PdfWorkBudget(new PdfLimits(maxDecodedStreamBytes: aggregateLimit));
        var nested = new PdfStream(new PdfDictionary { ["Filter"] = new PdfName(PdfFilterNames.Flate) }, Deflate("ABCD"u8.ToArray()));
        var stream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfName(outer.Name),
            ["DecodeParms"] = new PdfDictionary { ["Data"] = nested },
        }, [42]);

        if (canDecodeOuter)
        {
            Assert.True(pipeline.Decode(stream, value => value, budget).Succeeded);
            Assert.Equal(1L, outer.ObservedCeiling);
        }
        else
        {
            var exception = Assert.Throws<PdfLimitExceededException>(() => pipeline.Decode(stream, value => value, budget));
            Assert.Equal(nameof(PdfLimits.MaxDecodedStreamBytes), exception.LimitName);
            Assert.Null(outer.ObservedCeiling);
        }
    }

    [Fact]
    public void Unfiltered_Streams_Use_Both_The_Single_And_Aggregate_Decoded_Limits()
    {
        var pipeline = new PdfFilterPipeline([]);
        var budget = new PdfWorkBudget(new PdfLimits(maxSingleStreamBytes: 4, maxDecodedStreamBytes: 6));
        var first = new PdfStream(new PdfDictionary(), "ABCD"u8.ToArray());
        var second = new PdfStream(new PdfDictionary(), "EF"u8.ToArray());
        var oversized = new PdfStream(new PdfDictionary(), "ABCDE"u8.ToArray());

        var singleLimit = Assert.Throws<PdfLimitExceededException>(() => pipeline.Decode(oversized, value => value, budget));
        Assert.Equal(nameof(PdfLimits.MaxSingleStreamBytes), singleLimit.LimitName);
        Assert.Same(first.RawData, pipeline.Decode(first, value => value, budget).Data);

        var aggregateLimit = Assert.Throws<PdfLimitExceededException>(() => pipeline.Decode(first, value => value, budget));
        Assert.Equal(nameof(PdfLimits.MaxDecodedStreamBytes), aggregateLimit.LimitName);
        Assert.Same(second.RawData, pipeline.Decode(second, value => value, budget).Data);
        Assert.Equal(6L, budget.DecodedBytes);
    }

    [Fact]
    public void A_Failed_Decoded_Byte_Reservation_Leaves_Both_Allowances_Available()
    {
        var budget = new PdfWorkBudget(new PdfLimits(maxDecodedStreamBytes: 10, maxWorkUnits: 6));
        budget.ChargeDecodedBytes(2);

        var bytes = Assert.Throws<PdfLimitExceededException>(() => budget.ChargeDecodedBytes(9));
        Assert.Equal(nameof(PdfLimits.MaxDecodedStreamBytes), bytes.LimitName);
        var work = Assert.Throws<PdfLimitExceededException>(() => budget.ChargeDecodedBytes(5));
        Assert.Equal(nameof(PdfLimits.MaxWorkUnits), work.LimitName);

        Assert.Equal(2L, budget.DecodedBytes);
        budget.ChargeDecodedBytes(4);
        Assert.Equal(6L, budget.DecodedBytes);
        Assert.Throws<PdfLimitExceededException>(() => budget.ChargeWork(1));
    }

    [Fact]
    public void A_Jpx_Stream_Can_Declare_An_Output_Size_Without_A_Sample_Depth()
    {
        var filter = new CeilingObserverFilter(PdfFilterNames.Jpx, producesByteStream: false);
        var pipeline = new PdfFilterPipeline([filter]);
        var stream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfName(PdfFilterNames.Jpx),
            ["Subtype"] = new PdfName("Image"),
            ["Width"] = new PdfNumber(10L),
            ["Height"] = new PdfNumber(20L),
        }, [42]);

        Assert.True(pipeline.DecodeImage(stream, value => value, new PdfWorkBudget(PdfLimits.Default)).Succeeded);
        Assert.Equal(800L, filter.ObservedDeclaredSize);
    }

    private sealed class CeilingObserverFilter(string name = "Observer", bool producesByteStream = true) : IPdfStreamFilter
    {
        public string Name => name;

        public string? Abbreviation => null;

        public bool ProducesByteStream => producesByteStream;

        public long? ObservedCeiling { get; private set; }
        public long ObservedDeclaredSize { get; private set; }

        public PdfFilterResult Decode(ReadOnlySpan<byte> input, PdfFilterParameters parameters, PdfFilterContext context)
        {
            ObservedCeiling = context.MaxDecodedBytes;
            ObservedDeclaredSize = context.DeclaredOutputBytes;
            return PdfFilterResult.Success(input.ToArray());
        }
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(6, false)]
    public void An_Xmp_Chain_Uses_The_Packet_Ceiling_Only_At_The_Final_Filter(int outputSize, bool fits)
    {
        var first = new CeilingObserverFilter("First");
        var final = new CeilingObserverFilter("Final");
        var pipeline = new PdfFilterPipeline([first, final]);
        var budget = new PdfWorkBudget(new PdfLimits(maxSingleStreamBytes: 64, maxXmpBytes: 4));
        var stream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfArray([new PdfName(first.Name), new PdfName(final.Name)]),
        }, new byte[outputSize]);

        PdfStreamDecodeResult result = pipeline.DecodeXmp(stream, value => value, budget);

        Assert.Equal(fits, result.Succeeded);
        if (!fits)
            Assert.Equal(PdfDiagnosticCodes.MetadataXmpUnusable, result.DiagnosticCode);
        Assert.Equal(64L, first.ObservedCeiling);
        Assert.Equal(4L, final.ObservedCeiling);
        Assert.Equal(2L * outputSize, budget.DecodedBytes);
    }

    [Theory]
    [InlineData(PdfFilterNames.AsciiHex, "41>")]
    [InlineData(PdfFilterNames.Ascii85, "z~>")]
    [InlineData(PdfFilterNames.RunLength, "\0A\u0080")]
    public void Built_In_Filter_Honors_An_Already_Cancelled_Token(string name, string encoded)
    {
        IPdfStreamFilter filter = Assert.Single(PdfCodecServices.Base.StreamFilters, candidate => candidate.Name == name);
        var token = new CancellationToken(canceled: true);
        var context = new PdfFilterContext(maxDecodedBytes: 64, maxExpansionRatio: 64, cancellationToken: token);
        byte[] input = System.Text.Encoding.Latin1.GetBytes(encoded);

        var exception = Assert.Throws<OperationCanceledException>(() => filter.Decode(input, PdfFilterParameters.Empty, context));

        Assert.Equal(token, exception.CancellationToken);
    }

    [Theory]
    [InlineData(PdfPredictor.Tiff, "0102")]
    [InlineData(15, "000102")]
    public void A_Predictor_Observes_Cancellation_After_Its_Filter_Returns(int predictor, string encoded)
    {
        using var cancellation = new CancellationTokenSource();
        var filter = new CancelAfterDecodeFilter(cancellation);
        var pipeline = new PdfFilterPipeline([filter], cancellation.Token);
        var budget = new PdfWorkBudget(PdfLimits.Default, cancellation.Token);
        var stream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfName(filter.Name),
            ["DecodeParms"] = new PdfDictionary
            {
                ["Predictor"] = new PdfNumber((long)predictor),
                ["Columns"] = new PdfNumber(2L),
            },
        }, Convert.FromHexString(encoded));

        var exception = Assert.Throws<OperationCanceledException>(() => pipeline.Decode(stream, value => value, budget));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    private sealed class CancelAfterDecodeFilter(CancellationTokenSource cancellation) : IPdfStreamFilter
    {
        public string Name => "CancellationTest";
        public string? Abbreviation => null;
        public bool ProducesByteStream => true;

        public PdfFilterResult Decode(ReadOnlySpan<byte> input, PdfFilterParameters parameters, PdfFilterContext context)
        {
            cancellation.Cancel();
            return PdfFilterResult.Success(input.ToArray());
        }
    }

    [Fact]
    public void Flate_Round_Trips_Compressed_Data()
    {
        byte[] original = PdfFileBuilder.Latin1(new string('x', 5000) + "tail");
        PdfFilterResult result = new FlateDecodeFilter().Decode(Deflate(original), PdfFilterParameters.Empty, Context());

        Assert.True(result.Succeeded);
        Assert.Equal(original, result.Data);
    }

    [Fact]
    public void Flate_Stops_A_Decompression_Bomb_At_Its_Ceiling()
    {
        byte[] bomb = Deflate(new byte[4 * 1024 * 1024]);
        PdfFilterResult result = new FlateDecodeFilter().Decode(bomb, PdfFilterParameters.Empty, Context(maxBytes: 64 * 1024));

        Assert.False(result.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterLimit, result.DiagnosticCode);
    }

    [Fact]
    public void A_Declared_Output_Size_Raises_The_Ratio_Ceiling_But_Not_The_Byte_One()
    {
        // The ratio is a guess at a reasonable output where nothing says. An
        // image says, so the guess gives way to it - and the byte ceiling, which
        // is the actual bound, does not move: a declaration larger than it buys
        // nothing at all.
        byte[] flat = Deflate(new byte[256 * 1024]);

        Assert.True(new FlateDecodeFilter()
            .Decode(flat, PdfFilterParameters.Empty, Context(maxBytes: 1 << 20, ratio: 2, declared: 256 * 1024))
            .Succeeded);

        Assert.False(new FlateDecodeFilter()
            .Decode(flat, PdfFilterParameters.Empty, Context(maxBytes: 64 * 1024, ratio: 2, declared: 256 * 1024))
            .Succeeded);
    }

    [Fact]
    public void A_Stream_That_Declares_Nothing_Is_Still_Held_To_The_Ratio()
    {
        // The guard is unchanged for everything that is not an image: a stream
        // with no declared size is bounded by the ratio exactly as before.
        byte[] flat = Deflate(new byte[256 * 1024]);

        Assert.False(new FlateDecodeFilter()
            .Decode(flat, PdfFilterParameters.Empty, Context(maxBytes: 1 << 20, ratio: 2))
            .Succeeded);
    }

    [Fact]
    public void Flate_Reports_Malformed_Input_Rather_Than_Throwing()
    {
        PdfFilterResult result = new FlateDecodeFilter().Decode(
            [1, 2, 3, 4, 5, 6, 7, 8],
            PdfFilterParameters.Empty,
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, result.DiagnosticCode);
    }

    [Fact]
    public void AsciiHex_Decodes_And_Stops_At_The_Terminator()
    {
        PdfFilterResult result = new AsciiHexDecodeFilter().Decode(
            PdfFileBuilder.Latin1("48 65 6C 6C 6F>ignored"),
            PdfFilterParameters.Empty,
            Context());

        Assert.True(result.Succeeded);
        Assert.Equal("Hello", System.Text.Encoding.ASCII.GetString(result.Data!));
    }

    [Fact]
    public void AsciiHex_Rejects_A_Non_Hexadecimal_Byte()
    {
        PdfFilterResult result = new AsciiHexDecodeFilter().Decode(
            PdfFileBuilder.Latin1("48zz"),
            PdfFilterParameters.Empty,
            Context());

        Assert.False(result.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, result.DiagnosticCode);
    }

    [Theory]
    [InlineData(" 41 42   > unused bytes", "4142")]
    [InlineData("41\r\n2 >", "4120")]
    public void AsciiHex_Charges_Only_Emitted_Bytes_At_The_Ceiling(string encoded, string hex)
    {
        byte[] input = System.Text.Encoding.ASCII.GetBytes(encoded);
        byte[] expected = Convert.FromHexString(hex);
        var filter = new AsciiHexDecodeFilter();

        PdfFilterResult exact = filter.Decode(input, PdfFilterParameters.Empty, new PdfFilterContext(expected.Length, 64));
        Assert.Equal(expected, exact.Data);

        PdfFilterResult below = filter.Decode(input, PdfFilterParameters.Empty, new PdfFilterContext(expected.Length - 1, 64));
        Assert.Equal(PdfDiagnosticCodes.FilterLimit, below.DiagnosticCode);
        Assert.Null(below.Data);
    }

    [Fact]
    public void Ascii85_Decodes_Groups_And_The_Zero_Shorthand()
    {
        // "z" stands for four zero bytes; the trailing group is short by one.
        PdfFilterResult result = new Ascii85DecodeFilter().Decode(
            PdfFileBuilder.Latin1("z87cURD]~>"),
            PdfFilterParameters.Empty,
            Context());

        Assert.True(result.Succeeded);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, result.Data!.Take(4).ToArray());
        Assert.Equal("Hello", System.Text.Encoding.ASCII.GetString(result.Data!, 4, result.Data!.Length - 4));
    }

    [Fact]
    public void Ascii85_Rejects_A_Single_Character_Final_Group()
    {
        // "87cUR" is one full group; "D]" is a valid two-character tail, while a
        // lone "D" cannot encode any whole number of bytes.
        PdfFilterResult valid = new Ascii85DecodeFilter().Decode(
            PdfFileBuilder.Latin1("87cURD]~>"),
            PdfFilterParameters.Empty,
            Context());

        PdfFilterResult shortGroup = new Ascii85DecodeFilter().Decode(
            PdfFileBuilder.Latin1("87cURD~>"),
            PdfFilterParameters.Empty,
            Context());

        Assert.True(valid.Succeeded);
        Assert.False(shortGroup.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, shortGroup.DiagnosticCode);
    }

    [Fact]
    public void RunLength_Decodes_Literal_And_Repeat_Runs()
    {
        // 2 -> three literal bytes; 254 -> repeat the next byte three times; 128 ends.
        byte[] encoded = [2, (byte)'a', (byte)'b', (byte)'c', 254, (byte)'z', 128];
        PdfFilterResult result = new RunLengthDecodeFilter().Decode(encoded, PdfFilterParameters.Empty, Context());

        Assert.True(result.Succeeded);
        Assert.Equal("abczzz", System.Text.Encoding.ASCII.GetString(result.Data!));
    }

    [Fact]
    public void RunLength_Rejects_A_Literal_Run_Past_The_End()
    {
        PdfFilterResult result = new RunLengthDecodeFilter().Decode([10, (byte)'a'], PdfFilterParameters.Empty, Context());
        Assert.False(result.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, result.DiagnosticCode);
    }

    [Theory]
    [InlineData(0, new byte[] { 1, 2, 3 }, new byte[] { 1, 2, 3 })]        // None
    [InlineData(1, new byte[] { 1, 1, 1 }, new byte[] { 1, 2, 3 })]        // Sub
    [InlineData(2, new byte[] { 1, 2, 3 }, new byte[] { 1, 2, 3 })]        // Up over a zero first row
    public void Png_Predictor_Reverses_Each_Row_Filter(int tag, byte[] row, byte[] expected)
    {
        byte[] data = [(byte)tag, .. row];
        Assert.True(PdfPredictor.TryReverse(data, 12, colors: 1, bitsPerComponent: 8, columns: 3,
            out byte[] result, out string? error, TestContext.Current.CancellationToken));
        Assert.Null(error);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Predictor_Rejects_Out_Of_Range_Parameters_Before_Indexing()
    {
        Assert.False(PdfPredictor.TryReverse([0, 1, 2], 12, colors: 0, bitsPerComponent: 8, columns: 3,
            out _, out string? error, TestContext.Current.CancellationToken));
        Assert.NotNull(error);

        Assert.False(PdfPredictor.TryReverse([0, 1, 2], 12, colors: 1, bitsPerComponent: 7, columns: 3,
            out _, out error, TestContext.Current.CancellationToken));
        Assert.NotNull(error);
    }

    [Fact]
    public void Tiff_Predictor_Accumulates_Along_A_Row()
    {
        byte[] data = [1, 1, 1, 5, 1, 1];
        Assert.True(PdfPredictor.TryReverse(data, PdfPredictor.Tiff, colors: 1, bitsPerComponent: 8, columns: 3,
            out byte[] result, out _, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 1, 2, 3, 5, 6, 7 }, result);
    }

    [Fact]
    public void Ascii85_Rejects_Overflowing_Partial_Group_And_Incomplete_Terminator()
    {
        var filter = new Ascii85DecodeFilter();

        // Four 'u' digits (84,84,84,84) padded with 'u' exceed uint.MaxValue
        PdfFilterResult overflow = filter.Decode(PdfFileBuilder.Latin1("uuuu~>"), PdfFilterParameters.Empty, Context());
        Assert.False(overflow.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, overflow.DiagnosticCode);

        // '~' not followed by '>'
        PdfFilterResult badEod = filter.Decode(PdfFileBuilder.Latin1("87cUR~X"), PdfFilterParameters.Empty, Context());
        Assert.False(badEod.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, badEod.DiagnosticCode);
    }

    [Fact]
    public void Pipeline_Validates_Filter_Arrays_Isolates_Throwing_Extensions_And_Redacts_Unknown_Names()
    {
        var budget = new PdfWorkBudget(PdfLimits.Default);
        var pipeline = new PdfFilterPipeline([new FlateDecodeFilter(), new ThrowingTestFilter()]);

        // Non-name entry in /Filter array must fail rather than shift DecodeParms
        var badFilterArray = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfArray([new PdfNumber(42L), new PdfName(PdfFilterNames.Flate)]),
        }, Deflate("ok"u8.ToArray()));
        PdfStreamDecodeResult badArrayResult = pipeline.Decode(badFilterArray, v => v, budget);
        Assert.False(badArrayResult.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, badArrayResult.DiagnosticCode);

        // Throwing extension filter converts to FilterMalformed instead of escaping
        var throwingStream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfName("ThrowingTest"),
        }, [1, 2, 3]);
        PdfStreamDecodeResult thrownResult = pipeline.Decode(throwingStream, v => v, budget);
        Assert.False(thrownResult.Succeeded);
        Assert.Equal(PdfDiagnosticCodes.FilterMalformed, thrownResult.DiagnosticCode);

        // Unknown filter name is not echoed into diagnostic prose
        var unknownStream = new PdfStream(new PdfDictionary
        {
            ["Filter"] = new PdfName("ProprietaryUntrustedFilterName99"),
        }, [1, 2, 3]);
        PdfStreamDecodeResult unknownResult = pipeline.Decode(unknownStream, v => v, budget);
        Assert.False(unknownResult.Succeeded);
        Assert.DoesNotContain("ProprietaryUntrustedFilterName99", unknownResult.Message ?? string.Empty, StringComparison.Ordinal);
    }

    private sealed class ThrowingTestFilter : IPdfStreamFilter
    {
        public string Name => "ThrowingTest";
        public string? Abbreviation => null;
        public bool ProducesByteStream => true;

        public PdfFilterResult Decode(ReadOnlySpan<byte> input, PdfFilterParameters parameters, PdfFilterContext context) =>
            throw new InvalidOperationException("Simulated extension fault.");
    }
}

public sealed class PdfFilterCompositionTests
{
    [Fact]
    public void The_Base_Composition_Carries_Exactly_The_Filters_This_Repository_Implements()
    {
        PdfCodecServices services = PdfCodecServices.Base;

        Assert.True(services.SupportsFilter(PdfFilterNames.Flate));
        Assert.True(services.SupportsFilter(PdfFilterNames.AsciiHex));
        Assert.True(services.SupportsFilter(PdfFilterNames.Ascii85));
        Assert.True(services.SupportsFilter(PdfFilterNames.RunLength));

        // LZW joined them when IP-010 cleared. It is written here, depends on
        // nothing, and is the same shape of bounded byte filter as the other
        // four, so there was no outside component left to compose.
        Assert.True(services.SupportsFilter(PdfFilterNames.Lzw));

        // Everything still needing an outside component stays out of the base
        // build, whether or not its register row has cleared.
        Assert.False(services.SupportsFilter(PdfFilterNames.Dct));
        Assert.False(services.SupportsFilter(PdfFilterNames.CcittFax));
        Assert.False(services.SupportsFilter(PdfFilterNames.Jpx));
        Assert.False(services.SupportsFilter(PdfFilterNames.Jbig2));
    }

    [Fact]
    public void Each_Uncleared_Filter_Has_Its_Own_Stable_Diagnostic()
    {
        Assert.Equal(PdfDiagnosticCodes.FilterLzwUnsupported, PdfFilterNames.UnsupportedDiagnosticFor(PdfFilterNames.Lzw));
        Assert.Equal(PdfDiagnosticCodes.FilterCcittUnsupported, PdfFilterNames.UnsupportedDiagnosticFor(PdfFilterNames.CcittFax));
        Assert.Equal(PdfDiagnosticCodes.FilterJpxUnsupported, PdfFilterNames.UnsupportedDiagnosticFor(PdfFilterNames.Jpx));
        Assert.Equal(PdfDiagnosticCodes.FilterJbig2Unsupported, PdfFilterNames.UnsupportedDiagnosticFor(PdfFilterNames.Jbig2));

        // An abbreviation names the same filter as its long form.
        Assert.Equal(PdfFilterNames.Flate, PdfFilterNames.Canonicalize("Fl"));
        Assert.Equal(PdfFilterNames.Dct, PdfFilterNames.Canonicalize("DCT"));
    }

    [Fact]
    public void A_Composed_Filter_Replaces_The_Built_In_Of_The_Same_Name()
    {
        var services = new PdfCodecServices([new StubFilter(PdfFilterNames.Flate)]);

        int flateCount = services.StreamFilters.Count(filter =>
            PdfFilterNames.Canonicalize(filter.Name) == PdfFilterNames.Flate);

        Assert.Equal(1, flateCount);
        Assert.IsType<StubFilter>(services.StreamFilters.First(filter =>
            PdfFilterNames.Canonicalize(filter.Name) == PdfFilterNames.Flate));
    }

    [Fact]
    public void Adding_A_Reviewed_Filter_Keeps_The_Built_Ins()
    {
        PdfCodecServices services = PdfCodecServices.Base.WithStreamFilters(new StubFilter(PdfFilterNames.Lzw));

        Assert.True(services.SupportsFilter(PdfFilterNames.Lzw));
        Assert.True(services.SupportsFilter(PdfFilterNames.Flate));
    }

    [Fact]
    public void Adding_A_Second_Reviewed_Filter_Keeps_The_First()
    {
        // "Additional" is additional to this graph, not to Base. Composing two
        // reviewed decoders in two calls used to compose only the second.
        PdfCodecServices services = PdfCodecServices.Base
            .WithStreamFilters(new StubFilter(PdfFilterNames.Dct))
            .WithStreamFilters(new StubFilter(PdfFilterNames.CcittFax));

        Assert.True(services.SupportsFilter(PdfFilterNames.Dct));
        Assert.True(services.SupportsFilter(PdfFilterNames.CcittFax));
        Assert.True(services.SupportsFilter(PdfFilterNames.Flate));
    }

    [Fact]
    public void Another_With_Method_Keeps_A_Composed_Filter()
    {
        PdfCodecServices services = PdfCodecServices.Base
            .WithStreamFilters(new StubFilter(PdfFilterNames.Dct))
            .WithUriPolicy(PdfUriPolicy.Default);

        Assert.True(services.SupportsFilter(PdfFilterNames.Dct));
    }

    [Fact]
    public void A_Replacement_For_A_Built_In_Survives_A_Rebuild()
    {
        // LZW is a built-in, and a caller may replace it with one that declines
        // (IP-010). The rebuild carries the replacement rather than restoring
        // the built-in over it, which is why the carry-over test is by concrete
        // type and not by filter name.
        PdfCodecServices services = PdfCodecServices.Base
            .WithStreamFilters(new StubFilter(PdfFilterNames.Lzw))
            .WithUriPolicy(PdfUriPolicy.Default);

        IPdfStreamFilter lzw = Assert.Single(services.StreamFilters, filter =>
            PdfFilterNames.Canonicalize(filter.Name) == PdfFilterNames.Lzw);

        Assert.IsType<StubFilter>(lzw);
    }

    [Fact]
    public void A_Rebuild_Does_Not_Duplicate_A_Built_In()
    {
        PdfCodecServices services = PdfCodecServices.Base
            .WithStreamFilters(new StubFilter(PdfFilterNames.Dct))
            .WithUriPolicy(PdfUriPolicy.Default);

        Assert.Equal(
            services.StreamFilters.Count,
            services.StreamFilters
                .Select(filter => PdfFilterNames.Canonicalize(filter.Name))
                .Distinct(StringComparer.Ordinal)
                .Count());
    }

    private sealed class StubFilter(string name) : IPdfStreamFilter
    {
        public string Name { get; } = name;

        public string? Abbreviation => null;

        public bool ProducesByteStream => true;

        public PdfFilterResult Decode(ReadOnlySpan<byte> input, PdfFilterParameters parameters, PdfFilterContext context) =>
            PdfFilterResult.Success(input.ToArray());
    }
}
