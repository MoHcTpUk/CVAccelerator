using System.Text;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Refines an already adapted CV by an LLM agent according to the user's «Описание правок». Unlike
/// <see cref="CvAdaptationStep"/>, the input is the CV as the user left it on review, not the base CV. A one-page result
/// longer than the limit is compressed (<see cref="CvCompressor"/>) and the two reports are joined. With the user's
/// skill choice the result is then checked against it (<see cref="SkillSelectionGuard"/>).
/// </summary>
public sealed class CvRefinementService(PromptBuilder promptBuilder, ILlmClient llmClient, CvCompressor compressor) : ICvRefiner
{
    /// <summary>Debug directory inside the job working directory: prompt, inputs and the raw answer.</summary>
    public const string DirectoryName = "refine";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<CvRefinement> RefineAsync(
        AdaptationRequest request,
        CvDocument currentCv,
        string instructions,
        JobKeywords? keywords,
        SkillSelection? selection,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(workDir);

        var prompt = await promptBuilder
            .BuildRefineAsync(
                request.VacancyText, currentCv, instructions, request.OnePage, selection, cancellationToken)
            .ConfigureAwait(false);

        var directory = Directory.CreateDirectory(Path.Combine(workDir.FullName, DirectoryName));
        await WriteAsync(directory, CvAdaptationStep.PromptFileName, prompt.Text, cancellationToken).ConfigureAwait(false);
        foreach (var attachment in prompt.Attachments)
            await WriteAsync(directory, attachment.FileName, attachment.Content, cancellationToken).ConfigureAwait(false);

        var response = await llmClient.CompleteAsync(
            new LlmRequest
            {
                Prompt = prompt.Text,
                Attachments = prompt.Attachments,
                OutputFileName = prompt.OutputFileName,
                SummaryFileName = prompt.SummaryFileName,
                ProviderId = request.ProviderId,
                AgentId = request.AgentId,
                ModelId = request.ModelId,
                CorrelationId = correlationId,
                Progress = progress,
            },
            cancellationToken).ConfigureAwait(false);

        await WriteAsync(directory, CvAdaptationStep.RawOutputFileName, response.Content, cancellationToken).ConfigureAwait(false);

        var refined = CvAdaptationStep.KeepMeta(CvAdaptationStep.Parse(response.Content), currentCv);
        var compression = await compressor
            .CompressAsync(request, refined, keywords, selection, workDir, correlationId, progress, cancellationToken)
            .ConfigureAwait(false);

        var summary = JoinReports(response.Summary, compression.Summary);
        if (selection is null)
            return new CvRefinement(compression.Cv, summary);

        var check = SkillSelectionGuard.Apply(compression.Cv, selection);
        return new CvRefinement(check.Cv, JoinReports(summary, check.Report), check.Violations);
    }

    /// <summary>The refinement's report, then the compression's one.</summary>
    public static string? JoinReports(string? refinement, string? compression)
    {
        string[] parts = [.. new[] { refinement, compression }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())];
        return parts.Length == 0 ? null : string.Join("\n\n", parts);
    }

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);
}
