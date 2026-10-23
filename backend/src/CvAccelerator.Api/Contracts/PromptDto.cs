using CvAccelerator.Adaptation.Prompts;

namespace CvAccelerator.Api.Contracts;

/// <summary>Body of <c>PUT /api/prompts/{id}</c>.</summary>
public sealed record UpdatePromptRequest(string? Text);

public sealed record PromptPlaceholderDto(string Name, string Value, string Description);

/// <summary>An editable AI prompt: its current text, the built-in default and the placeholders it may use.</summary>
public sealed record PromptDto(
    string Id,
    string Title,
    string Description,
    string Text,
    string DefaultText,
    bool IsCustomized,
    string Version,
    IReadOnlyList<PromptPlaceholderDto> Placeholders)
{
    public static PromptDto From(PromptState state) => new(
        state.Definition.Id,
        state.Definition.Title,
        state.Definition.Description,
        state.Text,
        state.Definition.DefaultText,
        state.IsCustomized,
        state.Version,
        [.. state.Definition.Placeholders.Select(p => new PromptPlaceholderDto(p.Name, p.Value, p.Description))]);
}
