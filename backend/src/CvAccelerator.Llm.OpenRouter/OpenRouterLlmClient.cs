using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Adaptation.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.OpenRouter;

/// <summary>
/// Provider "openrouter": one chat completion per request (<c>POST chat/completions</c>), no agents, no retries.
/// There are no files on this path: the attachments go inline in the user message, and "writing" the output and
/// summary files means returning them as keys of one JSON object (see <see cref="BuildSystemMessage"/>), so the
/// file-based prompt works unchanged.
/// </summary>
public sealed partial class OpenRouterLlmClient(
    IHttpClientFactory httpClientFactory,
    OpenRouterModelCatalog catalog,
    IOptions<OpenRouterOptions> options,
    TimeProvider timeProvider,
    ILogger<OpenRouterLlmClient> logger) : ILlmProvider
{
    public const string ProviderId = "openrouter";

    public const string NoApiKeyMessage =
        "Не задан API-ключ OpenRouter: задайте переменную окружения OPENROUTER_API_KEY (или OpenRouter__ApiKey) " +
        "и перезапустите сервис";

    /// <summary>How much of an API answer goes to <see cref="Core.Pipeline.PipelineException.Details"/>.</summary>
    public const int MaxDetailsLength = 4000;

    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions OutputJson = new()
    {
        WriteIndented = true,
        // Keeps Cyrillic and quotes readable in the debug llm-output.json.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Id => ProviderId;

    public string DisplayName => "OpenRouter";

    public IReadOnlyList<LlmAgentInfo>? Agents => null;

    public string? DefaultModelId =>
        string.IsNullOrWhiteSpace(options.Value.DefaultModel) ? null : options.Value.DefaultModel;

    public Task<IReadOnlyList<LlmModelInfo>> GetModelsAsync(CancellationToken ct) => catalog.GetModelsAsync(ct);

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
            throw new OpenRouterException(NoApiKeyMessage);

        var timeout = request.Timeout ?? o.RequestTimeout;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        // A string body is sent with Content-Length (JsonContent would stream it chunked).
        using var message = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = new StringContent(BuildBody(o, request).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiKey);

        var started = timeProvider.GetTimestamp();
        request.Progress?.Report("Запрос отправлен в OpenRouter");
        using var ticker = request.Progress is { } progress
            ? timeProvider.CreateTimer(
                _ => progress.Report(
                    $"Модель отвечает: {Math.Round(timeProvider.GetElapsedTime(started).TotalMinutes).ToString(CultureInfo.InvariantCulture)} мин"),
                null, ProgressInterval, ProgressInterval)
            : null;

        HttpStatusCode status;
        string body;
        try
        {
            var client = httpClientFactory.CreateClient(OpenRouterOptions.HttpClientName);
            using var response = await client.SendAsync(message, cts.Token).ConfigureAwait(false);
            status = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new OpenRouterException(
                $"OpenRouter не ответил за {FormatDuration(timeout)}; задача остановлена", innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new OpenRouterException($"Не удалось связаться с OpenRouter: {ex.Message}", innerException: ex);
        }

        var elapsedMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
        if (status != HttpStatusCode.OK)
        {
            LogFailed((int)status, elapsedMs);
            throw HttpError(status, body, request.ModelId);
        }

        return ParseCompletion(body, request, elapsedMs);
    }

    private static JsonObject BuildBody(OpenRouterOptions o, LlmRequest request)
    {
        var body = new JsonObject
        {
            ["model"] = request.ModelId,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = BuildSystemMessage(request) },
                new JsonObject { ["role"] = "user", ["content"] = BuildUserMessage(request) },
            },
            ["max_tokens"] = o.MaxTokens,
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
        };
        if (o.ResponseHealing)
            body["plugins"] = new JsonArray { new JsonObject { ["id"] = "response-healing" } };
        return body;
    }

    /// <summary>Maps the prompt's file protocol (read inputs, write output files) onto one JSON answer.</summary>
    internal static string BuildSystemMessage(LlmRequest request)
    {
        var text = new StringBuilder()
            .Append("You work through an API, without a file system or a shell: do not try to read or write files ")
            .Append("or run commands, and skip any step of the instructions that needs them (just make sure the JSON ")
            .Append("you return is valid).\n")
            .Append("The input files mentioned in the instructions are given in the user message, each inside ")
            .Append("<file name=\"...\"> ... </file>.\n")
            .Append("Writing a file means returning its content: reply with ONE JSON object and nothing else, ")
            .Append("whose keys are the names of the files to write:\n");
        foreach (var fileName in OutputFileNames(request))
        {
            text.Append("- \"").Append(fileName).Append("\": ")
                .Append(IsJsonFile(fileName)
                    ? "the file content as a JSON value (an object, not a string)"
                    : "the file content as a string")
                .Append('\n');
        }

        return text.ToString();
    }

    private static string BuildUserMessage(LlmRequest request)
    {
        var text = new StringBuilder(request.Prompt);
        foreach (var attachment in request.Attachments)
        {
            text.Append("\n\n<file name=\"").Append(attachment.FileName).Append("\">\n")
                .Append(attachment.Content)
                .Append("\n</file>");
        }

        return text.ToString();
    }

    private LlmResponse ParseCompletion(string body, LlmRequest request, long elapsedMs)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new OpenRouterException("OpenRouter вернул ответ не в формате JSON", Truncate(body), ex);
        }

        // An error raised while the model was generating comes with HTTP 200.
        if (root?["error"] is JsonObject error)
            throw new OpenRouterException($"Модель вернула ошибку: {ErrorMessage(error)}", Truncate(body));

        var choice = root?["choices"]?[0];
        if (choice?["error"] is JsonObject choiceError)
            throw new OpenRouterException($"Модель вернула ошибку: {ErrorMessage(choiceError)}", Truncate(body));

        var finishReason = StringOf(choice?["finish_reason"]);
        var content = StringOf(choice?["message"]?["content"]);
        var usage = root?["usage"];
        LogCompleted(
            StringOf(root?["model"]) ?? request.ModelId,
            StringOf(root?["provider"]) ?? "?",
            finishReason ?? "?",
            NumberOf(usage?["prompt_tokens"]),
            NumberOf(usage?["completion_tokens"]),
            NumberOf(usage?["cost"]),
            elapsedMs);

        if (finishReason == "length")
        {
            throw new OpenRouterException(
                $"Ответ модели обрезан: достигнут лимит OpenRouter:MaxTokens ({options.Value.MaxTokens.ToString(CultureInfo.InvariantCulture)}). " +
                "Увеличьте лимит или выберите другую модель",
                Truncate(content ?? body));
        }

        if (string.IsNullOrWhiteSpace(content))
            throw new OpenRouterException("Модель вернула пустой ответ", Truncate(body));

        var files = ParseFiles(content);
        var output = FileContent(files, request.OutputFileName)
            ?? throw new OpenRouterException($"В ответе модели нет файла {request.OutputFileName}", Truncate(content));
        var summary = request.SummaryFileName is { } summaryFile ? FileContent(files, summaryFile)?.Trim() : null;

        return new LlmResponse(output, string.IsNullOrEmpty(summary) ? null : summary);
    }

    /// <summary>The answer's JSON object; text around it (a Markdown fence, a preface) is ignored.</summary>
    private static JsonObject ParseFiles(string content)
    {
        var start = content.IndexOf('{', StringComparison.Ordinal);
        var end = content.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            try
            {
                if (JsonNode.Parse(content[start..(end + 1)]) is JsonObject files)
                    return files;
            }
            catch (JsonException ex)
            {
                throw new OpenRouterException(
                    $"Ответ модели не является корректным JSON: {ex.Message}", Truncate(content), ex);
            }
        }

        throw new OpenRouterException("Ответ модели не является JSON-объектом с файлами", Truncate(content));
    }

    /// <summary>A string as is; a JSON value (the model put the object itself) serialized.</summary>
    private static string? FileContent(JsonObject files, string fileName) =>
        files[fileName] switch
        {
            null => null,
            JsonValue value when value.TryGetValue<string>(out var text) => text,
            var node => node.ToJsonString(OutputJson),
        };

    private static OpenRouterException HttpError(HttpStatusCode status, string body, string modelId)
    {
        var code = ((int)status).ToString(CultureInfo.InvariantCulture);
        var detail = TryParseError(body) ?? status.ToString();
        var message = status switch
        {
            HttpStatusCode.BadRequest => $"OpenRouter отклонил запрос (400): {detail}",
            HttpStatusCode.Unauthorized => "OpenRouter отклонил API-ключ (401): проверьте OPENROUTER_API_KEY",
            HttpStatusCode.PaymentRequired => $"Недостаточно кредитов OpenRouter (402): {detail}",
            HttpStatusCode.Forbidden => $"OpenRouter запретил запрос (403): {detail}",
            HttpStatusCode.RequestTimeout => $"OpenRouter прервал запрос по таймауту (408): {detail}",
            HttpStatusCode.TooManyRequests => $"Превышен лимит запросов OpenRouter (429): повторите позже. {detail}",
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable =>
                $"Модель '{modelId}' сейчас недоступна в OpenRouter ({code}): {detail}",
            _ => $"OpenRouter вернул ошибку {code}: {detail}",
        };
        return new OpenRouterException(message, Truncate(body));
    }

    /// <summary><c>error.message</c> of an OpenRouter error answer, if the body is one.</summary>
    internal static string? TryParseError(string body)
    {
        try
        {
            return JsonNode.Parse(body)?["error"] is JsonObject error ? ErrorMessage(error) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ErrorMessage(JsonObject error) =>
        StringOf(error["message"]) ?? error.ToJsonString();

    private static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string NumberOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<decimal>(out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : "?";

    private static IEnumerable<string> OutputFileNames(LlmRequest request) =>
        request.SummaryFileName is { } summary ? [request.OutputFileName, summary] : [request.OutputFileName];

    private static bool IsJsonFile(string fileName) =>
        fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    private static string Truncate(string text) => text.Length > MaxDetailsLength ? text[..MaxDetailsLength] : text;

    /// <summary>"5 мин"; timeouts under a minute — "30 с".</summary>
    private static string FormatDuration(TimeSpan value) =>
        value >= TimeSpan.FromMinutes(1)
            ? $"{Math.Round(value.TotalMinutes).ToString(CultureInfo.InvariantCulture)} мин"
            : $"{Math.Ceiling(value.TotalSeconds).ToString(CultureInfo.InvariantCulture)} с";

    [LoggerMessage(Level = LogLevel.Information, Message = "OpenRouter completion: model {Model}, upstream {Upstream}, finish {FinishReason}, {PromptTokens} prompt + {CompletionTokens} completion tokens, cost {Cost}, after {ElapsedMs} ms")]
    private partial void LogCompleted(string model, string upstream, string finishReason, string promptTokens, string completionTokens, string cost, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "OpenRouter completion failed with HTTP {Status} after {ElapsedMs} ms")]
    private partial void LogFailed(int status, long elapsedMs);
}
