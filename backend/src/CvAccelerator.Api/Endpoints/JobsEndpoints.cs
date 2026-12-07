using System.Text.Json;
using CvAccelerator.Adaptation;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace CvAccelerator.Api.Endpoints;

public static class JobsEndpoints
{
    public const string QueueFullDetail = "Очередь задач переполнена";
    public const string JobNotFoundDetail = "Задача не найдена";
    public const string JobInProgressDetail = "Задача ещё выполняется";
    public const string StepArtifactNotFoundDetail = "Результат шага недоступен";
    public const string NotAwaitingReviewDetail = "Задача не ожидает проверки";
    public const string NotAwaitingSkillsDetail = "Задача не ожидает выбора навыков";
    public const string JobFinishedDetail = "Задача уже завершена";
    public const string ApprovedMessage = "Подтверждено";
    public const string ApprovedWithEditsMessage = "Подтверждено с правками";
    public const string RefiningMessage = "Агент дорабатывает CV…";
    public const int MaxInstructionsLength = 4000;
    public const int MaxCompanyNameLength = 200;
    public const int MaxVacancyUrlLength = 1000;
    public const int MaxExtraPromptLength = 4000;

    public static string JobPath(JobId id) => $"/api/jobs/{id}";

    public static string PdfPath(JobId id) => $"/api/jobs/{id}/pdf";

    public static string ReviewPath(JobId id) => $"/api/jobs/{id}/review";

    public static string SkillsPath(JobId id) => $"/api/jobs/{id}/skills";

    public static string StepArtifactPath(JobId id, string step) => $"/api/jobs/{id}/steps/{Uri.EscapeDataString(step)}/artifact";

    public static RouteGroupBuilder MapJobsEndpoints(this RouteGroupBuilder api)
    {
        var jobs = api.MapGroup("/jobs");
        jobs.MapPost("/", CreateAsync);
        jobs.MapGet("/{id}", GetAsync);
        jobs.MapGet("/{id}/pdf", GetPdfAsync);
        jobs.MapGet("/{id}/steps/{step}/artifact", GetStepArtifactAsync);
        jobs.MapGet("/{id}/review", GetReviewAsync);
        jobs.MapPost("/{id}/approve", ApproveAsync);
        jobs.MapPost("/{id}/refine", RefineAsync);
        jobs.MapPost("/{id}/skills", SelectSkillsAsync);
        jobs.MapPost("/{id}/cancel", CancelAsync);
        return api;
    }

    private static async Task<IResult> CreateAsync(
        CreateJobRequest body,
        LlmProviderCatalog providers,
        IPipelineRunner pipeline,
        IJobStore store,
        IJobQueue queue,
        IOptions<CompressOptions> compress,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var providerId = body.ProviderId ?? "";
        var agentId = string.IsNullOrEmpty(body.AgentId) ? null : body.AgentId;
        var modelId = body.ModelId ?? "";
        if (await providers.ValidateAsync(providerId, agentId, modelId, ct).ConfigureAwait(false) is { } problem)
            throw new BadRequestException(problem);

        var baseCv = ParseCv(body.BaseCv, "baseCv");
        var companyName = ParseCompanyName(body.CompanyName);
        var vacancyUrl = ParseVacancyUrl(body.VacancyUrl);
        var extraPrompt = (body.ExtraPrompt ?? "").Trim();
        if (extraPrompt.Length > MaxExtraPromptLength)
            throw new BadRequestException($"extraPrompt: не длиннее {MaxExtraPromptLength} символов");

        var id = JobId.New();
        var review = body.Review ?? false;
        // Without a vacancy text the base CV is used as is: the "adapt" step does not call the LLM.
        var vacancyText = string.IsNullOrWhiteSpace(body.VacancyText) ? "" : body.VacancyText;
        var presetSkills = ParsePresetSkills(body.Skills, vacancyText, body.Invention);
        var request = new AdaptationRequest(
            vacancyText, baseCv, providerId, agentId, modelId, review, companyName, vacancyUrl,
            extraPrompt, body.Invention, body.OnePage ?? true, body.SelectSkills ?? false, presetSkills,
            body.Compress ?? true);
        // Without a review the "review" step passes instantly: it is not shown. The same for "compress" when it is off.
        var stepNames = pipeline.StepNames
            .Where(s => review || !string.Equals(s, ReviewStep.StepName, StringComparison.Ordinal))
            .Where(s => request.Compress || !string.Equals(s, CompressStep.StepName, StringComparison.Ordinal));
        // The limit is known up front, so the UI names it on the "compress" step before the CV is counted.
        var snapshot = JobSnapshot.CreateQueued(id, request, stepNames, timeProvider.GetUtcNow()) with
        {
            CvLengthLimit = request.OnePage ? compress.Value.MaxChars : null,
        };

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

    private static string? ParseCompanyName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        value = value.Trim();
        return value.Length <= MaxCompanyNameLength
            ? value
            : throw new BadRequestException($"companyName: не длиннее {MaxCompanyNameLength} символов");
    }

    private static string? ParseVacancyUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        value = value.Trim();
        // Free text: usually a link, but may be an email or a note.
        return value.Length <= MaxVacancyUrlLength
            ? value
            : throw new BadRequestException($"vacancyUrl: не длиннее {MaxVacancyUrlLength} символов");
    }

    /// <summary>A JSON Resume object or a string containing it; 400 (<see cref="BadRequestException"/>) otherwise.</summary>
    internal static CvDocument ParseCv(JsonElement? element, string field)
    {
        try
        {
            return element switch
            {
                null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } =>
                    throw new BadRequestException($"{field}: поле обязательно"),
                { ValueKind: JsonValueKind.Object } cv => CvJson.Parse(cv),
                { ValueKind: JsonValueKind.String } text => CvJson.Parse(text.GetString()!),
                { } other => throw new BadRequestException(
                    $"{field}: ожидается JSON-объект или строка с JSON, получено: {other.ValueKind}"),
            };
        }
        catch (CvJsonException ex)
        {
            throw new BadRequestException($"{field}: " + ex.Message);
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
            case JobStatus.Queued or JobStatus.Running or JobStatus.AwaitingSkills:
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: JobInProgressDetail);
        }

        var pdf = await store.GetPdfAsync(jobId, ct).ConfigureAwait(false);
        if (pdf is null)
            return NotFound();

        var asAttachment = download is "1" || string.Equals(download, "true", StringComparison.OrdinalIgnoreCase);
        var disposition = new ContentDispositionHeaderValue(asAttachment ? "attachment" : "inline");
        disposition.SetHttpFileName(job.PdfFileName ?? "cv.pdf");

        return new FileWithDispositionResult(pdf, "application/pdf", disposition.ToString());
    }

    private static async Task<IResult> GetStepArtifactAsync(string id, string step, IJobStore store, CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();

        // Only steps shown to the user offer a download (a skipped review step saves a result too).
        var artifact = job.Steps.Any(s => s.Name == step && s.ArtifactFileName is not null)
            ? await store.GetStepArtifactAsync(jobId, step, ct).ConfigureAwait(false)
            : null;
        if (artifact is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: StepArtifactNotFoundDetail);

        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(artifact.FileName);
        return new FileWithDispositionResult(artifact.Content, artifact.ContentType, disposition.ToString());
    }

    private static async Task<IResult> GetReviewAsync(string id, IJobStore store, CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();
        if (!CanReview(job))
            return NotAwaitingReview();

        var request = await store.GetRequestAsync(jobId, ct).ConfigureAwait(false);
        // A succeeded job is checked again from the CV its PDF was built from.
        var proposed = job.Status == JobStatus.Succeeded
            ? await store.GetResultCvAsync(jobId, ct).ConfigureAwait(false)
            : await store.GetProposedCvAsync(jobId, ct).ConfigureAwait(false);
        if (request is null || proposed is null)
            return NotFound();

        return TypedResults.Ok(new JobReviewDto(CvJson.Serialize(request.BaseCv), CvJson.Serialize(proposed)));
    }

    private static Task<IResult> ApproveAsync(
        string id,
        ApproveJobRequest body,
        IJobStore store,
        IJobQueue queue,
        TimeProvider timeProvider,
        CancellationToken ct) =>
        SubmitReviewAsync(id, body.Cv, instructions: null, store, queue, timeProvider, ct);

    /// <summary>Sends the CV to an agent with the «Описание правок»; the job goes back to review when it is done.</summary>
    private static async Task<IResult> RefineAsync(
        string id,
        RefineJobRequest body,
        IJobStore store,
        IJobQueue queue,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var instructions = ParseInstructions(body.Instructions);
        return await SubmitReviewAsync(id, body.Cv, instructions, store, queue, timeProvider, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves the CV the user left on review and queues the job: it goes on to the PDF, or — with
    /// <paramref name="instructions"/> — to an agent that refines the CV first.
    /// </summary>
    private static async Task<IResult> SubmitReviewAsync(
        string id,
        JsonElement? cv,
        string? instructions,
        IJobStore store,
        IJobQueue queue,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();
        if (!CanReview(job))
            return NotAwaitingReview();

        var approved = ParseCv(cv, "cv");
        // A succeeded job is compared with the CV its PDF was built from.
        var proposed = job.Status == JobStatus.Succeeded
            ? await store.GetResultCvAsync(jobId, ct).ConfigureAwait(false)
            : await store.GetProposedCvAsync(jobId, ct).ConfigureAwait(false);
        var edited = proposed is null || CvJson.Serialize(proposed) != CvJson.Serialize(approved);
        var step = job.PausedAtStep ?? ReviewStep.StepName;

        // The status guard comes first, so a concurrent second approval cannot replace the CV; the processor
        // sees the job only after it is enqueued below.
        try
        {
            await store.UpdateAsync(
                jobId,
                s => CanReview(s)
                    ? instructions is null
                        ? ApproveReview(s, step, edited, timeProvider.GetUtcNow())
                        : RefineReview(s, step, instructions, timeProvider.GetUtcNow())
                    : throw new ReviewConflictException(),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (ReviewConflictException)
        {
            return NotAwaitingReview();
        }

        await store.SaveApprovedCvAsync(jobId, approved, CancellationToken.None).ConfigureAwait(false);
        if (!queue.TryEnqueue(jobId))
        {
            // Back to review: the user can approve again later.
            await store.UpdateAsync(
                jobId,
                s => s with
                {
                    Status = JobStatus.AwaitingReview,
                    PausedAt = timeProvider.GetUtcNow(),
                    RefinementPrompt = null,
                    Steps = [.. s.Steps.Select(x => x.Name == step
                        ? x with { Status = JobStepStatus.Running, FinishedAt = null, Message = ReviewStep.AwaitingMessage }
                        : x)],
                    CurrentStep = step,
                },
                CancellationToken.None).ConfigureAwait(false);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: QueueFullDetail);
        }

        return TypedResults.Accepted(JobPath(jobId), new CreateJobResponse(jobId.ToString()));
    }

    /// <summary>
    /// Confirms the user's choice of vacancy skills (selected, excluded, the rest unselected) and queues the job: it resumes
    /// with the adaptation. Whether unselected skills may still be used is fixed now, from the job's invention policy;
    /// excluded ones are never used.
    /// </summary>
    private static async Task<IResult> SelectSkillsAsync(
        string id,
        SelectSkillsRequest body,
        IJobStore store,
        IJobQueue queue,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();
        if (job.Status != JobStatus.AwaitingSkills || job.JobKeywords is null)
            return Conflict(NotAwaitingSkillsDetail);
        if (body.Selected is null)
            throw new BadRequestException("selected: поле обязательно");

        var request = await store.GetRequestAsync(jobId, ct).ConfigureAwait(false);
        if (request is null)
            return NotFound();

        var selection = CreateSelection(job.JobKeywords, body.Selected, request.Invention?.Skills ?? false, body.Excluded, "");

        var step = job.PausedAtStep ?? ExtractKeywordsStep.StepName;
        var message = ExtractKeywordsStep.DescribeChoice(selection);
        // The status guard makes the transition atomic: a second confirmation gets a conflict.
        try
        {
            await store.UpdateAsync(
                jobId,
                s => s.Status == JobStatus.AwaitingSkills
                    ? s.Apply(new StepProgress(step, StepState.Succeeded, message), timeProvider.GetUtcNow()) with
                    {
                        Status = JobStatus.Queued,
                        PausedAt = null,
                        SkillSelection = selection,
                    }
                    : throw new ReviewConflictException(),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (ReviewConflictException)
        {
            return Conflict(NotAwaitingSkillsDetail);
        }

        if (!queue.TryEnqueue(jobId))
        {
            // Back to the choice: the user can confirm again later.
            await store.UpdateAsync(
                jobId,
                s => s with
                {
                    Status = JobStatus.AwaitingSkills,
                    PausedAt = timeProvider.GetUtcNow(),
                    SkillSelection = null,
                    Steps = [.. s.Steps.Select(x => x.Name == step
                        ? x with { Status = JobStepStatus.Running, FinishedAt = null, Message = ExtractKeywordsStep.AwaitingMessage }
                        : x)],
                    CurrentStep = step,
                },
                CancellationToken.None).ConfigureAwait(false);
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: QueueFullDetail);
        }

        return TypedResults.Accepted(JobPath(jobId), new CreateJobResponse(jobId.ToString()));
    }

    /// <summary><see cref="SkillSelection.Create"/> with its errors as 400; <paramref name="prefix"/> goes before the field names.</summary>
    private static SkillSelection CreateSelection(
        JobKeywords keywords, IReadOnlyList<string> selected, bool unselectedAllowed, IReadOnlyList<string>? excluded, string prefix)
    {
        try
        {
            return SkillSelection.Create(keywords, selected, unselectedAllowed, excluded);
        }
        catch (SkillSelectionConflictException)
        {
            throw new BadRequestException($"{prefix}excluded: навык не может быть одновременно выбран и исключён");
        }
        catch (ArgumentException e) when (e.ParamName == "excluded")
        {
            throw new BadRequestException($"{prefix}excluded: можно исключить только навыки, извлечённые из вакансии");
        }
        catch (ArgumentException)
        {
            throw new BadRequestException($"{prefix}selected: можно выбрать только навыки, извлечённые из вакансии");
        }
    }

    /// <summary>
    /// The terms and the choice of an earlier job (<see cref="CreateJobRequest.Skills"/>); <c>null</c> when not given.
    /// The terms are sanitized as for a choice in the pause; the selected and excluded ones must be among them. The
    /// "in CV" marks carry over without a new match against the CV; marks for other terms or with unsafe text are dropped.
    /// </summary>
    private static PresetSkills? ParsePresetSkills(PresetSkillsRequest? skills, string vacancyText, InventionPolicy? invention)
    {
        if (skills is null)
            return null;
        if (vacancyText.Length == 0)
            throw new BadRequestException("skills: без текста вакансии навыки не выбираются");
        if (skills.Keywords is null)
            throw new BadRequestException("skills.keywords: поле обязательно");
        if (skills.Selected is null)
            throw new BadRequestException("skills.selected: поле обязательно");

        var keywords = new JobKeywords
        {
            Role = skills.Keywords.Role,
            RequiredSkills = skills.Keywords.RequiredSkills ?? [],
            PreferredSkills = skills.Keywords.PreferredSkills ?? [],
            Keywords = skills.Keywords.Keywords ?? [],
            InCv = skills.Keywords.InCv is { } inCv
                ? [.. inCv.Where(m => m is { Term: not null, Evidence: not null }).Select(m => new SkillInCv(m!.Term, m.Evidence))]
                : null,
        }.Sanitized().WithCheckedInCv(null);
        if (keywords.AllTerms().Count == 0)
            throw new BadRequestException("skills.keywords: нет ни одного навыка");

        var selection = CreateSelection(keywords, skills.Selected, invention?.Skills ?? false, skills.Excluded, "skills.");
        return new PresetSkills(keywords, selection);
    }

    private static async Task<IResult> CancelAsync(
        string id,
        IJobStore store,
        IJobCanceller canceller,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var job = JobId.TryParse(id, out var jobId) ? await store.GetAsync(jobId, ct).ConfigureAwait(false) : null;
        if (job is null)
            return NotFound();

        // A queued or paused job is cancelled here (the processor skips it when dequeued); a running one is stopped by
        // the processor, which then marks it cancelled.
        job = await store.UpdateAsync(
            jobId,
            s => s.Status is JobStatus.Queued or JobStatus.AwaitingReview or JobStatus.AwaitingSkills ? s.Cancel(timeProvider.GetUtcNow()) : s,
            CancellationToken.None).ConfigureAwait(false);

        if (job.Status == JobStatus.Running)
            canceller.Cancel(jobId);
        else if (job.Status != JobStatus.Cancelled)
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: JobFinishedDetail);

        return TypedResults.Accepted(JobPath(jobId), new CreateJobResponse(jobId.ToString()));
    }

    /// <summary>
    /// A job whose CV can be checked and approved: one awaiting the review, or a succeeded one not yet marked as sent
    /// (its CV is checked again and the PDF rebuilt).
    /// </summary>
    public static bool CanReview(JobSnapshot job) =>
        job.Status == JobStatus.AwaitingReview
        || job.Status == JobStatus.Succeeded && job.ApplicationId is null && job.Steps.Any(s => s.Name == ReviewStep.StepName);

    /// <summary>Approves the review and queues the job; a succeeded job first goes back to the review checkpoint.</summary>
    private static JobSnapshot ApproveReview(JobSnapshot job, string step, bool edited, DateTimeOffset now)
    {
        var reviewing = job.Status == JobStatus.Succeeded ? job.ReopenReview(step, ReviewStep.AwaitingMessage, now) : job;
        return reviewing.Apply(
            new StepProgress(step, StepState.Succeeded, edited ? ApprovedWithEditsMessage : ApprovedMessage),
            now) with
        {
            Status = JobStatus.Queued,
            PausedAt = null,
            RefinementPrompt = null,
        };
    }

    /// <summary>Queues the job for an agent that refines the approved CV; the review step waits for it.</summary>
    private static JobSnapshot RefineReview(JobSnapshot job, string step, string instructions, DateTimeOffset now)
    {
        var reviewing = job.Status == JobStatus.Succeeded ? job.ReopenReview(step, RefiningMessage, now) : job;
        return reviewing.Apply(new StepProgress(step, StepState.Running, RefiningMessage), now) with
        {
            Status = JobStatus.Queued,
            PausedAt = null,
            RefinementPrompt = instructions,
        };
    }

    private static string ParseInstructions(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new BadRequestException("instructions: опишите правки для агента");

        value = value.Trim();
        return value.Length <= MaxInstructionsLength
            ? value
            : throw new BadRequestException($"instructions: не длиннее {MaxInstructionsLength} символов");
    }

    private static IResult NotAwaitingReview() => Conflict(NotAwaitingReviewDetail);

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: detail);

    private sealed class ReviewConflictException : Exception;

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: JobNotFoundDetail);
}
