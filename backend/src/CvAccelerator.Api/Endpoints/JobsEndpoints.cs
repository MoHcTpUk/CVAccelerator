using System.Text.Json;
using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using Microsoft.Net.Http.Headers;

namespace CvAccelerator.Api.Endpoints;

public static class JobsEndpoints
{
    public const string QueueFullDetail = "Очередь задач переполнена";
    public const string JobNotFoundDetail = "Задача не найдена";
    public const string JobInProgressDetail = "Задача ещё выполняется";

    public static string JobPath(JobId id) => $"/api/jobs/{id}";

    public static string PdfPath(JobId id) => $"/api/jobs/{id}/pdf";

    public static RouteGroupBuilder MapJobsEndpoints(this RouteGroupBuilder api)
    {
        var jobs = api.MapGroup("/jobs");
        jobs.MapPost("/", CreateAsync);
        jobs.MapGet("/{id}", GetAsync);
        jobs.MapGet("/{id}/pdf", GetPdfAsync);
        return api;
    }

    private static async Task<IResult> CreateAsync(
        CreateJobRequest body,
        IAgentCatalog catalog,
        IPipelineRunner pipeline,
        IJobStore store,
        IJobQueue queue,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.VacancyText))
            throw new BadRequestException("Текст вакансии пуст");

        var agentId = body.AgentId ?? "";
        var modelId = body.ModelId ?? "";
        if (!catalog.TryResolve(agentId, modelId, out _))
        {
            throw new BadRequestException(catalog.Agents.Any(a => string.Equals(a.Id, agentId, StringComparison.Ordinal))
                ? $"Модель '{modelId}' недоступна для агента '{agentId}'"
                : $"Неизвестный агент '{agentId}'");
        }

        var baseCv = ParseBaseCv(body.BaseCv);

        var id = JobId.New();
        var request = new AdaptationRequest(body.VacancyText, baseCv, agentId, modelId);
        var snapshot = JobSnapshot.CreateQueued(id, request, pipeline.StepNames, timeProvider.GetUtcNow());

        await store.CreateAsync(snapshot, request, ct).ConfigureAwait(false);
        if (!queue.TryEnqueue(id))
        {
            await store.UpdateAsync(
                id,
                s => s with
                {
                    Status = JobStatus.Failed,
                    FinishedAt = timeProvider.GetUtcNow(),
                    Error = new PipelineError("job", QueueFullDetail, null),
                },
                CancellationToken.None).ConfigureAwait(false);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: QueueFullDetail);
        }

        return TypedResults.Accepted(JobPath(id), new CreateJobResponse(id.ToString()));
    }

    private static CvDocument ParseBaseCv(JsonElement? element)
    {
        try
        {
            return element switch
            {
                null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } =>
                    throw new BadRequestException("baseCv: поле обязательно"),
                { ValueKind: JsonValueKind.Object } cv => CvJson.Parse(cv),
                { ValueKind: JsonValueKind.String } text => CvJson.Parse(text.GetString()!),
                { } other => throw new BadRequestException(
                    $"baseCv: ожидается JSON-объект или строка с JSON, получено: {other.ValueKind}"),
            };
        }
        catch (CvJsonException ex)
        {
            throw new BadRequestException("baseCv: " + ex.Message);
        }
    }

    private static async Task<IResult> GetAsync(string id, IJobStore store, CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        return job is null ? NotFound() : TypedResults.Ok(JobDto.From(job));
    }

    private static async Task<IResult> GetPdfAsync(string id, string? download, IJobStore store, CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();

        switch (job.Status)
        {
            case JobStatus.Failed:
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: job.Error?.Message ?? "Задача завершилась с ошибкой");
            case JobStatus.Queued or JobStatus.Running:
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: JobInProgressDetail);
        }

        var pdf = await store.GetPdfAsync(jobId, ct).ConfigureAwait(false);
        if (pdf is null)
            return NotFound();

        var asAttachment = download is "1" || string.Equals(download, "true", StringComparison.OrdinalIgnoreCase);
        var disposition = new ContentDispositionHeaderValue(asAttachment ? "attachment" : "inline");
        disposition.SetHttpFileName(job.PdfFileName ?? "cv.pdf");

        return new PdfResult(pdf, disposition.ToString());
    }

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: JobNotFoundDetail);

    /// <summary>PDF with an explicit Content-Disposition (inline or attachment, with <c>filename*</c> for Unicode).</summary>
    private sealed class PdfResult(byte[] pdf, string contentDisposition) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ContentDisposition = contentDisposition;
            return TypedResults.File(pdf, "application/pdf").ExecuteAsync(httpContext);
        }
    }
}
