namespace CvAccelerator.Api.Endpoints;

/// <summary>File with an explicit Content-Disposition (inline or attachment, with <c>filename*</c> for Unicode).</summary>
internal sealed class FileWithDispositionResult(byte[] content, string contentType, string contentDisposition) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.Headers.ContentDisposition = contentDisposition;
        return TypedResults.File(content, contentType).ExecuteAsync(httpContext);
    }
}
