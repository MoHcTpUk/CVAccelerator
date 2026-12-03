using System.Text;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Refines an already adapted CV by an LLM agent according to the user's «Описание правок». Unlike
/// <see cref="CvAdaptationStep"/>, the input is the CV as the user left it on review, not the base CV.
/// </summary>
public sealed class CvRefinementService(PromptBuilder promptBuilder, ILlmClient llmClient) : ICvRefiner
{
    /// <summary>Debug directory inside the job working directory: prompt, inputs and the raw answer.</summary>
    public const string DirectoryName = "refine";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<CvRefinement> RefineAsync(
        AdaptationRequest request,
        CvDocument currentCv,
        string instructions,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(workDir);

        var prompt = await promptBuilder
            .BuildRefineAsync(
                request.VacancyText, currentCv, instructions, request.Achievements, request.OnePage, cancellationToken)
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

        return new CvRefinement(CvAdaptationStep.Parse(response.Content), response.Summary);
    }

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);
}
