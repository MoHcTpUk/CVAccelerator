using System.Text;
using System.Text.Json;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Extracts the vacancy's requirements with an LLM (the "extract-job-keywords" prompt). The same terms are given to the
/// adaptation prompt and used for the ATS score. Throws on a failed call or an unusable answer; callers decide whether
/// that stops the job.
/// </summary>
public sealed class JobKeywordExtractor(PromptBuilder promptBuilder, ILlmClient llmClient)
{
    /// <summary>Debug directory inside the job working directory: prompt, inputs and the raw answer.</summary>
    public const string DirectoryName = "extract-keywords";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <param name="stepName">The pipeline step the progress messages belong to.</param>
    public async Task<JobKeywords> ExtractAsync(PipelineContext context, string stepName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        var prompt = await promptBuilder.BuildExtractKeywordsAsync(request.VacancyText, request.BaseCv, ct).ConfigureAwait(false);

        var directory = Directory.CreateDirectory(Path.Combine(context.WorkDir.FullName, DirectoryName));
        await WriteAsync(directory, CvAdaptationStep.PromptFileName, prompt.Text, ct).ConfigureAwait(false);
        foreach (var attachment in prompt.Attachments)
            await WriteAsync(directory, attachment.FileName, attachment.Content, ct).ConfigureAwait(false);

        context.Progress.Report(new StepProgress(stepName, StepState.Running, "Извлекаю требования из вакансии…"));
        var response = await llmClient.CompleteAsync(
            new LlmRequest
            {
                Prompt = prompt.Text,
                Attachments = prompt.Attachments,
                OutputFileName = prompt.OutputFileName,
                ProviderId = request.ProviderId,
                AgentId = request.AgentId,
                ModelId = request.ModelId,
                CorrelationId = context.JobId.ToString(),
                Progress = new StepMessageProgress(context.Progress, stepName),
            },
            ct).ConfigureAwait(false);

        await WriteAsync(directory, prompt.OutputFileName, response.Content, ct).ConfigureAwait(false);
        return Parse(response.Content);
    }

    internal static JobKeywords Parse(string answer)
    {
        var keywords = JsonSerializer.Deserialize<JobKeywords>(
            CvAdaptationStep.StripFence(answer.Trim().TrimStart('﻿').Trim()))
            ?? throw new InvalidDataException("модель вернула пустой ответ");

        return (keywords.RequiredSkills?.Count ?? 0) + (keywords.PreferredSkills?.Count ?? 0) + (keywords.Keywords?.Count ?? 0) > 0
            ? keywords
            : throw new InvalidDataException("модель не нашла в вакансии ключевых слов");
    }

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);

    /// <summary>Forwards LLM client statuses as <see cref="StepState.Running"/> progress of the step.</summary>
    private sealed class StepMessageProgress(IProgress<StepProgress> progress, string stepName) : IProgress<string>
    {
        public void Report(string value) => progress.Report(new StepProgress(stepName, StepState.Running, value));
    }
}
