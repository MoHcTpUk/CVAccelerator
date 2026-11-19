using System.Text;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;
using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Microsoft.Net.Http.Headers;

namespace CvAccelerator.Api.Endpoints;

/// <summary>History of sent CVs: a succeeded job is recorded with <c>POST /api/applications</c> ("Отправлено").</summary>
public static class ApplicationsEndpoints
{
    public const string ApplicationNotFoundDetail = "Запись истории не найдена";
    public const string JobNotSucceededDetail = "CV ещё не готово: задача не завершилась успешно";
    public const string AlreadySubmittedDetail = "Эта задача уже отмечена как отправленная";

    public const int MaxCommentLength = 4000;

    /// <summary>Largest PDF accepted by <c>PUT /api/applications/{id}/pdf</c>.</summary>
    public const int MaxPdfBytes = 20 * 1024 * 1024;

    /// <summary>Largest CV JSON accepted by <c>PUT /api/applications/{id}/cv</c>.</summary>
    public const int MaxCvJsonBytes = 2 * 1024 * 1024;

    public static string ApplicationPath(long id) => $"/api/applications/{id}";

    public static string PdfPath(long id) => $"/api/applications/{id}/pdf";

    public static string CvPath(long id) => $"/api/applications/{id}/cv";

    public const string ExportPath = "/api/applications/export";

    public static RouteGroupBuilder MapApplicationsEndpoints(this RouteGroupBuilder api)
    {
        var applications = api.MapGroup("/applications");
        applications.MapPost("/", CreateAsync);
        applications.MapGet("/", ListAsync);
        applications.MapGet("/export", ExportAsync);
        applications.MapGet("/{id:long}", GetAsync);
        applications.MapGet("/{id:long}/pdf", GetPdfAsync);
        applications.MapGet("/{id:long}/cv", GetCvAsync);
        applications.MapPut("/{id:long}/pdf", UploadPdfAsync);
        applications.MapPut("/{id:long}/cv", UploadCvAsync);
        applications.MapPatch("/{id:long}", UpdateAsync);
        applications.MapDelete("/{id:long}", DeleteAsync);
        return api;
    }

    private static async Task<IResult> CreateAsync(
        CreateApplicationRequest body,
        IJobStore jobs,
        IApplicationStore applications,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        if (!JobId.TryParse(body.JobId, out var jobId))
            throw new BadRequestException("jobId: ожидается идентификатор задачи");
        var comment = ValidateComment(body.Comment);

        var job = await jobs.GetAsync(jobId, ct).ConfigureAwait(false);
        var request = await jobs.GetRequestAsync(jobId, ct).ConfigureAwait(false);
        if ((job is null || request is null) && body.Fallback is { } fallback)
            return await CreateFromFallbackAsync(jobId, fallback, comment, applications, timeProvider, ct).ConfigureAwait(false);
        if (job is null || request is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: JobsEndpoints.JobNotFoundDetail);
        if (job.Status != JobStatus.Succeeded)
            return Conflict(JobNotSucceededDetail);
        if (job.ApplicationId is not null)
            return Conflict(AlreadySubmittedDetail);

        var pdf = await jobs.GetPdfAsync(jobId, ct).ConfigureAwait(false);
        var cv = await jobs.GetResultCvAsync(jobId, ct).ConfigureAwait(false);
        if (pdf is null || cv is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: JobsEndpoints.JobNotFoundDetail);

        var now = timeProvider.GetUtcNow();
        long id;
        try
        {
            id = await applications.AddAsync(
                new NewApplication(
                    jobId.ToString(),
                    request.CompanyName,
                    request.VacancyUrl,
                    request.VacancyText,
                    request.ProviderId,
                    request.AgentId,
                    request.ModelId,
                    job.FinishedAt ?? now,
                    now,
                    job.PdfFileName ?? "cv.pdf",
                    CvJson.Serialize(cv),
                    pdf,
                    comment,
                    job.AtsScore),
                ct).ConfigureAwait(false);
        }
        catch (DuplicateApplicationException)
        {
            return Conflict(AlreadySubmittedDetail);
        }

        await jobs.UpdateAsync(jobId, s => s with { ApplicationId = id }, CancellationToken.None).ConfigureAwait(false);
        return TypedResults.Created(ApplicationPath(id), new CreateApplicationResponse(id));
    }

    /// <summary>The job is gone from the server: records what the browser sent, the CV JSON is not saved.</summary>
    private static async Task<IResult> CreateFromFallbackAsync(
        JobId jobId,
        ApplicationFallback fallback,
        string? comment,
        IApplicationStore applications,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fallback.ProviderId) || string.IsNullOrWhiteSpace(fallback.ModelId))
            throw new BadRequestException("fallback: ожидаются providerId и modelId");

        byte[]? pdf = null;
        if (!string.IsNullOrEmpty(fallback.PdfBase64))
        {
            try
            {
                pdf = Convert.FromBase64String(fallback.PdfBase64);
            }
            catch (FormatException)
            {
                throw new BadRequestException("fallback.pdfBase64: ожидается PDF в base64");
            }
        }

        var now = timeProvider.GetUtcNow();
        long id;
        try
        {
            id = await applications.AddAsync(
                new NewApplication(
                    jobId.ToString(),
                    NullIfBlank(fallback.CompanyName),
                    NullIfBlank(fallback.VacancyUrl),
                    fallback.VacancyText ?? "",
                    fallback.ProviderId.Trim(),
                    NullIfBlank(fallback.AgentId),
                    fallback.ModelId.Trim(),
                    fallback.AdaptedAt ?? now,
                    now,
                    NullIfBlank(fallback.PdfFileName) ?? "cv.pdf",
                    CvJson: null,
                    pdf,
                    comment,
                    fallback.AtsScore),
                ct).ConfigureAwait(false);
        }
        catch (DuplicateApplicationException)
        {
            return Conflict(AlreadySubmittedDetail);
        }

        return TypedResults.Created(ApplicationPath(id), new CreateApplicationResponse(id));
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<IResult> ListAsync(IApplicationStore applications, CancellationToken ct)
    {
        var records = await applications.ListAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(records.Select(r => ApplicationDto.From(r)).ToList());
    }

    /// <summary>The whole history as a CSV attachment, UTF-8 with a BOM so that Excel reads Cyrillic correctly.</summary>
    private static async Task<IResult> ExportAsync(IApplicationStore applications, TimeProvider timeProvider, CancellationToken ct)
    {
        var records = await applications.ListAsync(ct).ConfigureAwait(false);
        var csv = ApplicationsCsv.Write(records, timeProvider.LocalTimeZone);
        var date = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeProvider.LocalTimeZone);
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName($"applications-{date:yyyy-MM-dd}.csv");
        return new FileWithDispositionResult(
            [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv)], "text/csv; charset=utf-8", disposition.ToString());
    }

    private static async Task<IResult> GetAsync(long id, IApplicationStore applications, CancellationToken ct)
    {
        var record = await applications.GetAsync(id, ct).ConfigureAwait(false);
        return record is null ? NotFound() : TypedResults.Ok(ApplicationDto.From(record, withVacancyText: true));
    }

    private static async Task<IResult> GetPdfAsync(long id, string? download, IApplicationStore applications, CancellationToken ct)
    {
        var record = await applications.GetAsync(id, ct).ConfigureAwait(false);
        var pdf = record is null ? null : await applications.GetPdfAsync(id, ct).ConfigureAwait(false);
        if (pdf is null)
            return NotFound();

        var asAttachment = download is "1" || string.Equals(download, "true", StringComparison.OrdinalIgnoreCase);
        var disposition = new ContentDispositionHeaderValue(asAttachment ? "attachment" : "inline");
        disposition.SetHttpFileName(record!.PdfFileName);
        return new FileWithDispositionResult(pdf, "application/pdf", disposition.ToString());
    }

    private static async Task<IResult> GetCvAsync(long id, IApplicationStore applications, CancellationToken ct)
    {
        var record = await applications.GetAsync(id, ct).ConfigureAwait(false);
        var cv = record is null ? null : await applications.GetCvJsonAsync(id, ct).ConfigureAwait(false);
        if (cv is null)
            return NotFound();

        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(Path.ChangeExtension(record!.PdfFileName, ".json"));
        return new FileWithDispositionResult(Encoding.UTF8.GetBytes(cv), "application/json", disposition.ToString());
    }

    /// <summary>
    /// Replaces the application's PDF with the request body (<c>application/pdf</c>); <paramref name="fileName"/> becomes
    /// its file name. Returns the updated application.
    /// </summary>
    private static async Task<IResult> UploadPdfAsync(
        long id, string? fileName, HttpRequest request, IApplicationStore applications, CancellationToken ct)
    {
        var pdf = await ReadBodyAsync(request, MaxPdfBytes, ct).ConfigureAwait(false)
            ?? throw new BadRequestException($"PDF: не больше {MaxPdfBytes / 1024 / 1024} МБ");
        if (!pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new BadRequestException("Ожидается PDF-файл");

        var name = Path.GetFileName(fileName?.Trim() ?? "");
        if (name.Length == 0 || name.Length > 255)
            name = "cv.pdf";
        else if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            name += ".pdf";

        var record = await applications.ReplacePdfAsync(id, pdf, name, ct).ConfigureAwait(false);
        return record is null ? NotFound() : TypedResults.Ok(ApplicationDto.From(record));
    }

    /// <summary>Replaces the application's final CV JSON with the request body, validated and saved canonically.</summary>
    private static async Task<IResult> UploadCvAsync(
        long id, HttpRequest request, IApplicationStore applications, CancellationToken ct)
    {
        var bytes = await ReadBodyAsync(request, MaxCvJsonBytes, ct).ConfigureAwait(false)
            ?? throw new BadRequestException($"CV JSON: не больше {MaxCvJsonBytes / 1024 / 1024} МБ");
        CvDocument cv;
        try
        {
            cv = CvJson.Parse(Encoding.UTF8.GetString(bytes));
        }
        catch (CvJsonException ex)
        {
            throw new BadRequestException(ex.Message);
        }

        var record = await applications.ReplaceCvJsonAsync(id, CvJson.Serialize(cv), ct).ConfigureAwait(false);
        return record is null ? NotFound() : TypedResults.Ok(ApplicationDto.From(record));
    }

    /// <returns>The body, or null when it is larger than <paramref name="maxBytes"/>.</returns>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, int maxBytes, CancellationToken ct)
    {
        if (request.ContentLength > maxBytes)
            return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    /// <summary>Comment, color, favorite, rejection and answer marks; returns the updated application.</summary>
    private static async Task<IResult> UpdateAsync(
        long id, UpdateApplicationRequest body, IApplicationStore applications, CancellationToken ct)
    {
        var comment = ValidateComment(body.Comment);
        if (body.Color is { Length: > 0 } color && !ApplicationColors.All.Contains(color, StringComparer.Ordinal))
            throw new BadRequestException($"color: ожидается одно из {string.Join(", ", ApplicationColors.All)} или пустая строка");

        var record = await applications.UpdateAnnotationsAsync(
            id, new ApplicationAnnotationsUpdate(comment, body.Color, body.IsFavorite, body.IsRejected, body.IsAnswered), ct).ConfigureAwait(false);
        return record is null ? NotFound() : TypedResults.Ok(ApplicationDto.From(record));
    }

    private static async Task<IResult> DeleteAsync(long id, IApplicationStore applications, CancellationToken ct) =>
        await applications.DeleteAsync(id, ct).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound();

    private static string? ValidateComment(string? comment)
    {
        comment = comment?.Trim();
        if (comment?.Length > MaxCommentLength)
            throw new BadRequestException($"comment: не длиннее {MaxCommentLength} символов");
        return comment;
    }

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: detail);

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: ApplicationNotFoundDetail);
}
