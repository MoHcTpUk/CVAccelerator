using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;

namespace CvAccelerator.Api.Endpoints;

/// <summary>AI prompts edited in the UI («Промпты»); a new text is used by the jobs started after it is saved.</summary>
public static class PromptsEndpoints
{
    public const string PromptNotFoundDetail = "Промпт не найден";

    public const int MaxTextLength = 100_000;

    public static RouteGroupBuilder MapPromptsEndpoints(this RouteGroupBuilder api)
    {
        var prompts = api.MapGroup("/prompts");
        prompts.MapGet("/", ListAsync);
        prompts.MapGet("/{id}", GetAsync);
        prompts.MapPut("/{id}", UpdateAsync);
        prompts.MapPost("/{id}/reset", ResetAsync);
        return api;
    }

    private static async Task<IResult> ListAsync(PromptLibrary library, CancellationToken ct)
    {
        var prompts = new List<PromptDto>(library.Definitions.Count);
        foreach (var definition in library.Definitions)
            prompts.Add(PromptDto.From(await library.GetAsync(definition, ct).ConfigureAwait(false)));
        return TypedResults.Ok(prompts);
    }

    private static async Task<IResult> GetAsync(string id, PromptLibrary library, CancellationToken ct) =>
        library.Find(id) is { } definition
            ? TypedResults.Ok(PromptDto.From(await library.GetAsync(definition, ct).ConfigureAwait(false)))
            : NotFound();

    /// <summary>Saves the user's text; the default text is the same as a reset. Returns the prompt.</summary>
    private static async Task<IResult> UpdateAsync(string id, UpdatePromptRequest body, PromptLibrary library, CancellationToken ct)
    {
        if (library.Find(id) is not { } definition)
            return NotFound();
        if (string.IsNullOrWhiteSpace(body.Text))
            throw new BadRequestException("text: промпт не может быть пустым");
        if (body.Text.Length > MaxTextLength)
            throw new BadRequestException($"text: не длиннее {MaxTextLength} символов");
        if (definition.Validate?.Invoke(body.Text) is { } error)
            throw new BadRequestException($"text: {error}");

        return TypedResults.Ok(PromptDto.From(await library.SaveAsync(definition, body.Text, ct).ConfigureAwait(false)));
    }

    /// <summary>Goes back to the built-in text; returns the prompt.</summary>
    private static async Task<IResult> ResetAsync(string id, PromptLibrary library, CancellationToken ct) =>
        library.Find(id) is { } definition
            ? TypedResults.Ok(PromptDto.From(await library.ResetAsync(definition, ct).ConfigureAwait(false)))
            : NotFound();

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: PromptNotFoundDetail);
}
