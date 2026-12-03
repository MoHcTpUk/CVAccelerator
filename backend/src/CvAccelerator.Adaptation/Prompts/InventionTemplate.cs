using System.Text.RegularExpressions;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Adaptation.Prompts;

/// <summary>
/// The conditional blocks of the "invention" prompt: <c>{{#if SKILLS}}allowed{{else}}forbidden{{/if}}</c>, one per
/// <see cref="InventionPolicy"/> category; <c>{{else}}</c> is optional. Blocks are not nested.
/// </summary>
public static partial class InventionTemplate
{
    public const string Skills = "SKILLS";
    public const string Metrics = "METRICS";
    public const string Achievements = "ACHIEVEMENTS";

    private static readonly string[] Conditions = [Skills, Metrics, Achievements];

    /// <summary>Keeps the branch of each block that matches <paramref name="policy"/>.</summary>
    public static string Render(string text, InventionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(policy);

        return Block().Replace(text, m =>
        {
            var allowed = m.Groups["name"].Value switch
            {
                Skills => policy.Skills,
                Metrics => policy.Metrics,
                Achievements => policy.Achievements,
                _ => false,
            };
            return allowed ? m.Groups["then"].Value : m.Groups["else"].Value;
        });
    }

    /// <summary>A message for the UI (Russian) when the blocks are malformed; <c>null</c> when the text is valid.</summary>
    public static string? Validate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (Match m in Block().Matches(text))
        {
            var name = m.Groups["name"].Value;
            if (!Conditions.Contains(name, StringComparer.Ordinal))
                return $"неизвестное условие {{{{#if {name}}}}}, допустимы: {string.Join(", ", Conditions)}";
            if (Tag().IsMatch(m.Groups["then"].Value) || Tag().IsMatch(m.Groups["else"].Value))
                return $"блок {{{{#if {name}}}}} содержит вложенный или лишний тег; вложенные блоки не поддерживаются";
        }

        return Tag().IsMatch(Block().Replace(text, ""))
            ? "у каждого {{#if …}} должен быть закрывающий {{/if}}, а {{else}} и {{/if}} — только внутри блока"
            : null;
    }

    [GeneratedRegex(@"\{\{#if\s+(?<name>[A-Za-z_]+)\s*\}\}(?<then>.*?)(?:\{\{else\}\}(?<else>.*?))?\{\{/if\}\}", RegexOptions.Singleline)]
    private static partial Regex Block();

    [GeneratedRegex(@"\{\{(#if\b|else\}\}|/if\}\})")]
    private static partial Regex Tag();
}
