using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CvAccelerator.Core.UserTexts;

namespace CvAccelerator.Adaptation.Prompts;

/// <summary>A placeholder the prompt text may use; replaced with <see cref="Value"/> when the prompt is built.</summary>
/// <param name="Name">As written in the text, e.g. "{{OUTPUT_FILE}}".</param>
/// <param name="Description">What it stands for, for the UI (Russian).</param>
public sealed record PromptPlaceholder(string Name, string Value, string Description);

/// <summary>An AI prompt the user can edit in the UI; <see cref="DefaultText"/> is versioned with the code.</summary>
/// <param name="Title">For the UI (Russian), as is <paramref name="Description"/>.</param>
/// <param name="DefaultVersion">From the template's version line, e.g. "adapt-cv v4".</param>
/// <param name="DefaultText">The template without its version line.</param>
/// <param name="Validate">Checks the user's text before it is saved: a message for the UI (Russian), <c>null</c> if valid.</param>
public sealed record PromptDefinition(
    string Id,
    string Title,
    string Description,
    string DefaultVersion,
    string DefaultText,
    IReadOnlyList<PromptPlaceholder> Placeholders,
    Func<string, string?>? Validate = null);

/// <summary>A prompt as used now: the user's text or, if there is none, the default.</summary>
/// <param name="Version">"adapt-cv v4" for the default text, "adapt-cv custom-1a2b3c4d" (text hash) for the user's one.</param>
public sealed record PromptState(PromptDefinition Definition, string Text, string Version, bool IsCustomized);

/// <summary>
/// The editable prompts: built-in texts from embedded templates (<c>Prompts/*.md</c>, a version line first) and the
/// user's edits of them in <see cref="IUserTextStore"/> (<see cref="UserTextKeys.Prompt"/>). Saving the default text back
/// is the same as a reset.
/// </summary>
public sealed partial class PromptLibrary
{
    public const string AdaptCvId = "adapt-cv";
    public const string AdaptCvResourceName = "CvAccelerator.Adaptation.Prompts.adapt-cv.md";
    public const string RefineCvId = "refine-cv";
    public const string RefineCvResourceName = "CvAccelerator.Adaptation.Prompts.refine-cv.md";
    public const string ExtractJobKeywordsId = "extract-job-keywords";
    public const string ExtractJobKeywordsResourceName = "CvAccelerator.Adaptation.Prompts.extract-job-keywords.md";
    public const string CompressCvId = "compress-cv";
    public const string CompressCvResourceName = "CvAccelerator.Adaptation.Prompts.compress-cv.md";
    public const string InventionId = "invention";
    public const string InventionResourceName = "CvAccelerator.Adaptation.Prompts.invention.md";

    private readonly IUserTextStore _store;

    public PromptLibrary(IUserTextStore store)
        : this(
            store,
            LoadEmbeddedTemplate(AdaptCvResourceName),
            LoadEmbeddedTemplate(RefineCvResourceName),
            LoadEmbeddedTemplate(ExtractJobKeywordsResourceName),
            LoadEmbeddedTemplate(CompressCvResourceName),
            LoadEmbeddedTemplate(InventionResourceName))
    {
    }

    internal PromptLibrary(
        IUserTextStore store,
        string adaptCvTemplate,
        string refineCvTemplate,
        string extractJobKeywordsTemplate,
        string compressCvTemplate,
        string inventionTemplate)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;

        var (adaptVersion, adaptText) = ParseTemplate(adaptCvTemplate);
        AdaptCv = new PromptDefinition(
            AdaptCvId,
            "Адаптация CV под вакансию",
            "Инструкции агенту: как переписать базовое CV под вакансию и какой отчёт об изменениях написать. " +
            "Вакансия, CV и достижения передаются агенту отдельными файлами, в текст промпта они не вставляются — " +
            "ссылайтесь на них плейсхолдерами.",
            adaptVersion,
            adaptText,
            [
                new("{{VACANCY_FILE}}", PromptBuilder.VacancyFileName, "файл с текстом вакансии"),
                new("{{BASE_CV_FILE}}", PromptBuilder.BaseCvFileName, "базовое CV в формате JSON Resume"),
                new("{{ACHIEVEMENTS_FILE}}", PromptBuilder.AchievementsFileName, "достижения по работе (может быть пустым)"),
                new("{{OUTPUT_FILE}}", PromptBuilder.OutputFileName, "файл, в который агент пишет адаптированное CV"),
                new("{{SUMMARY_FILE}}", PromptBuilder.SummaryFileName, "файл с отчётом об изменениях для UI"),
            ]);

        var (refineVersion, refineText) = ParseTemplate(refineCvTemplate);
        RefineCv = new PromptDefinition(
            RefineCvId,
            "Доработка CV по описанию правок",
            "Инструкции агенту, который дорабатывает уже отредактированное CV по «Описанию правок» на шаге проверки. " +
            "Вакансия, текущее CV, описание и достижения передаются отдельными файлами — ссылайтесь на них " +
            "плейсхолдерами.",
            refineVersion,
            refineText,
            [
                new("{{VACANCY_FILE}}", PromptBuilder.VacancyFileName, "файл с текстом вакансии"),
                new("{{CURRENT_CV_FILE}}", PromptBuilder.CurrentCvFileName, "текущее CV в формате JSON Resume"),
                new("{{INSTRUCTIONS_FILE}}", PromptBuilder.InstructionsFileName, "файл с описанием правок"),
                new("{{ACHIEVEMENTS_FILE}}", PromptBuilder.AchievementsFileName, "достижения по работе (может быть пустым)"),
                new("{{OUTPUT_FILE}}", PromptBuilder.RefinedCvFileName, "файл, в который агент пишет доработанное CV"),
                new("{{SUMMARY_FILE}}", PromptBuilder.SummaryFileName, "файл с отчётом об изменениях для UI"),
            ]);

        var (extractVersion, extractText) = ParseTemplate(extractJobKeywordsTemplate);
        ExtractJobKeywords = new PromptDefinition(
            ExtractJobKeywordsId,
            "Извлечение требований для ATS score",
            "Инструкции агенту: какие требования и ключевые слова взять из вакансии для расчёта ATS score. " +
            "Результат должен оставаться JSON с полями role, required_skills, preferred_skills и keywords.",
            extractVersion,
            extractText,
            [
                new("{{VACANCY_FILE}}", PromptBuilder.VacancyFileName, "файл с текстом вакансии"),
                new("{{OUTPUT_FILE}}", PromptBuilder.JobKeywordsFileName, "файл, в который агент пишет JSON с требованиями"),
            ]);

        var (compressVersion, compressText) = ParseTemplate(compressCvTemplate);
        CompressCv = new PromptDefinition(
            CompressCvId,
            "Сжатие CV до лимита символов",
            "Инструкции агенту, который сокращает CV длиннее лимита одной страницы: сначала навыки, затем достижения, " +
            "в последнюю очередь summary. Текущая длина, лимит и обязательные термины вакансии добавляются к промпту " +
            "автоматически. CV и вакансия передаются отдельными файлами — ссылайтесь на них плейсхолдерами.",
            compressVersion,
            compressText,
            [
                new("{{CURRENT_CV_FILE}}", PromptBuilder.CurrentCvFileName, "CV, которое нужно сократить, в формате JSON Resume"),
                new("{{VACANCY_FILE}}", PromptBuilder.VacancyFileName, "файл с текстом вакансии (может быть пустым)"),
                new("{{OUTPUT_FILE}}", PromptBuilder.CompressedCvFileName, "файл, в который агент пишет сокращённое CV"),
                new("{{SUMMARY_FILE}}", PromptBuilder.SummaryFileName, "файл с отчётом о сокращениях для UI"),
            ]);

        var (inventionVersion, inventionText) = ParseTemplate(inventionTemplate);
        Invention = new PromptDefinition(
            InventionId,
            "Придумывание контента",
            "Секция, которая добавляется в конец промпта адаптации по галочкам «Придумывать» (навыки, метрики, " +
            "достижения). Блок {{#if SKILLS}}…{{else}}…{{/if}} оставляет первую часть, если категория разрешена, " +
            "и часть после {{else}}, если запрещена ({{else}} можно опустить). Условия: SKILLS, METRICS, ACHIEVEMENTS; " +
            "вложенные блоки не поддерживаются.",
            inventionVersion,
            inventionText,
            [
                new("{{ACHIEVEMENTS_FILE}}", PromptBuilder.AchievementsFileName, "достижения по работе (может быть пустым)"),
            ],
            InventionTemplate.Validate);

        Definitions = [AdaptCv, RefineCv, ExtractJobKeywords, CompressCv, Invention];
    }

    public PromptDefinition AdaptCv { get; }

    public PromptDefinition RefineCv { get; }

    public PromptDefinition ExtractJobKeywords { get; }

    public PromptDefinition CompressCv { get; }

    /// <summary>The "Invented content" section of the adaptation prompt, with a block per <c>InventionPolicy</c> category.</summary>
    public PromptDefinition Invention { get; }

    public IReadOnlyList<PromptDefinition> Definitions { get; }

    public PromptDefinition? Find(string promptId) =>
        Definitions.FirstOrDefault(d => string.Equals(d.Id, promptId, StringComparison.Ordinal));

    public async Task<PromptState> GetAsync(PromptDefinition definition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var custom = await _store.GetAsync(UserTextKeys.Prompt(definition.Id), ct).ConfigureAwait(false);
        return custom is null ? Default(definition) : Custom(definition, custom);
    }

    /// <summary>Saves the user's text (line endings normalized to LF); the default text removes the user's one instead.</summary>
    public async Task<PromptState> SaveAsync(PromptDefinition definition, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(text);

        text = NormalizeLineEndings(text);
        if (string.Equals(text, definition.DefaultText, StringComparison.Ordinal))
            return await ResetAsync(definition, ct).ConfigureAwait(false);

        await _store.SaveAsync(UserTextKeys.Prompt(definition.Id), text, ct).ConfigureAwait(false);
        return Custom(definition, text);
    }

    public async Task<PromptState> ResetAsync(PromptDefinition definition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);

        await _store.DeleteAsync(UserTextKeys.Prompt(definition.Id), ct).ConfigureAwait(false);
        return Default(definition);
    }

    /// <summary>Splits a template into the version from its first line <c>&lt;!-- prompt: adapt-cv v4 --&gt;</c> and the text after it.</summary>
    internal static (string Version, string Text) ParseTemplate(string template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var normalized = NormalizeLineEndings(template.TrimStart('﻿'));
        var newLine = normalized.IndexOf('\n', StringComparison.Ordinal);
        var firstLine = newLine >= 0 ? normalized[..newLine] : normalized;

        var match = VersionLine().Match(firstLine);
        return match.Success
            ? (match.Groups["version"].Value, newLine >= 0 ? normalized[(newLine + 1)..] : "")
            : throw new InvalidOperationException(
                "The prompt template must start with a version line like '<!-- prompt: adapt-cv v4 -->'.");
    }

    private static PromptState Default(PromptDefinition definition) =>
        new(definition, definition.DefaultText, definition.DefaultVersion, IsCustomized: false);

    private static PromptState Custom(PromptDefinition definition, string text)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];
        return new(definition, text, $"{definition.Id} custom-{hash}", IsCustomized: true);
    }

    private static string NormalizeLineEndings(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string LoadEmbeddedTemplate(string resourceName)
    {
        using var stream = typeof(PromptLibrary).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded prompt template '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"^\s*<!--\s*prompt:\s*(?<version>\S.*?)\s*-->\s*$")]
    private static partial Regex VersionLine();
}
