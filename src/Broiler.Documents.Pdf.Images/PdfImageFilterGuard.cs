using System;
using Broiler.Documents.Pdf.Filters;

namespace Broiler.Documents.Pdf.Images;

/// <summary>
/// Shared fault-isolation boundary between untrusted PDF image streams and
/// managed image decoders: a decoder bug or unexpected exception on one image
/// must surface as a structured malformed-stream result rather than aborting
/// document reading.
/// </summary>
internal static class PdfImageFilterGuard
{
    public static bool IsCatchable(Exception exception) =>
        exception is not (OutOfMemoryException or StackOverflowException or OperationCanceledException);

    public static PdfFilterResult Malformed(string formatName, Exception exception) =>
        PdfFilterResult.Malformed($"The {formatName} data could not be decoded ({exception.GetType().Name}).");
}
