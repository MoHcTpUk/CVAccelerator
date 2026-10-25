using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.OpenRouter;

/// <summary>Configuration section "OpenRouter" (https://openrouter.ai/docs).</summary>
public sealed class OpenRouterOptions
{
    public const string SectionName = "OpenRouter";

    /// <summary>Used when <see cref="ApiKey"/> is empty (applied by PostConfigure).</summary>
    public const string ApiKeyEnvironmentVariable = "OPENROUTER_API_KEY";

    public const string HttpClientName = "openrouter";

    /// <summary>API root; a trailing slash is added by PostConfigure.</summary>
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1/";

    /// <summary>API key. Not kept in appsettings.json: set OPENROUTER_API_KEY or OpenRouter__ApiKey.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Model preselected in the UI; empty — the first one of the catalog.</summary>
    public string DefaultModel { get; set; } = "anthropic/claude-sonnet-5.5";

    /// <summary>Deadline of one completion (when <c>LlmRequest.Timeout</c> is not set).</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// <c>max_tokens</c> of a completion. Also bounds the credits OpenRouter holds while the request runs: without it a
    /// large default cap is held.
    /// </summary>
    public int MaxTokens { get; set; } = 16000;

    /// <summary>The "response-healing" plugin: OpenRouter repairs malformed JSON answers.</summary>
    public bool ResponseHealing { get; set; } = true;

    /// <summary>How long the model catalog is reused before it is loaded again.</summary>
    public TimeSpan ModelsCacheDuration { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Deadline of catalog and key requests (UI lists, health check).</summary>
    public TimeSpan CatalogTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>App name for OpenRouter's statistics (header X-OpenRouter-Title); empty — not sent.</summary>
    public string AppTitle { get; set; } = "CV Accelerator";
}

/// <summary>Validates value formats only; a missing API key is reported by the health check and the job.</summary>
public sealed class OpenRouterOptionsValidator : IValidateOptions<OpenRouterOptions>
{
    public ValidateOptionsResult Validate(string? name, OpenRouterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUrl) || baseUrl.Scheme is not ("https" or "http"))
            errors.Add("OpenRouter:BaseUrl must be an absolute http(s) URL.");
        if (options.MaxTokens <= 0)
            errors.Add("OpenRouter:MaxTokens must be positive.");

        RequirePositive(errors, nameof(options.RequestTimeout), options.RequestTimeout);
        RequirePositive(errors, nameof(options.ModelsCacheDuration), options.ModelsCacheDuration);
        RequirePositive(errors, nameof(options.CatalogTimeout), options.CatalogTimeout);

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static void RequirePositive(List<string> errors, string name, TimeSpan value)
    {
        if (value <= TimeSpan.Zero)
            errors.Add($"OpenRouter:{name} must be positive.");
    }
}
