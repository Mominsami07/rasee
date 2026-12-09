using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Infrastructure.Assistant;

/// <summary>
/// The SubQ implementation of <see cref="IAiProvider"/>: OpenAI-compatible Chat Completions over a
/// typed <see cref="HttpClient"/> (see <c>docs/SUBQ_API.md</c>, verified live).
/// <para>
/// Rules: <c>temperature</c> is never sent, <c>max_tokens</c> (not <c>max_completion_tokens</c>),
/// <c>reasoning_effort</c>, and <c>tools</c>/<c>tool_choice</c> only when tools are given. The
/// response's <c>message.reasoning</c> is ignored entirely. Retries follow the documented error
/// table; 400/401/402/403 are never retried. A <c>length</c> finish with null content is retried
/// once with double <c>max_tokens</c>.
/// </para>
/// <para>
/// Logging: one Information line per attempt with model, duration, status, token usage and
/// <c>x-request-id</c> only. Prompt and response content, the key and headers are never logged.
/// </para>
/// </summary>
public sealed class SubqAiProvider : IAiProvider
{
    public const string HttpClientName = "Subq";

    public const string RequestIdHeaderName = "x-request-id";

    private const string ChatCompletionsPath = "/chat/completions";

    private readonly HttpClient _httpClient;
    private readonly AiOptions _options;
    private readonly ILogger<SubqAiProvider> _logger;
    private readonly TimeProvider _timeProvider;

    public SubqAiProvider(
        HttpClient httpClient,
        AiOptions options,
        ILogger<SubqAiProvider> logger,
        TimeProvider timeProvider)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public AiProviderStatus Status =>
        IsConfigured
            ? new AiProviderStatus(true, _options.Model, null)
            : new AiProviderStatus(false, _options.Model, "The AI assistant is not configured: Ai:ApiKey is missing.");

    private bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

    public async Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsConfigured)
        {
            throw new AiProviderException(
                AiProviderFailureKind.NotConfigured,
                AiProviderException.MessageFor(AiProviderFailureKind.NotConfigured));
        }

        var maxTokens = request.MaxTokens;
        var lengthRetried = false;
        var retries = 0;

        while (true)
        {
            try
            {
                var response = await SendOnceAsync(request, maxTokens, cancellationToken).ConfigureAwait(false);

                // "length" with null content means reasoning used the whole budget: one retry with
                // a bigger budget (docs/SUBQ_API.md).
                if (response.FinishReason == "length" && response.Content is null && !lengthRetried)
                {
                    lengthRetried = true;
                    maxTokens *= 2;
                    continue;
                }

                return response;
            }
            catch (AiProviderException exception)
                when (IsRetryable(exception.Kind) && retries < _options.MaxRetries)
            {
                await DelayAsync(retries, cancellationToken).ConfigureAwait(false);
                retries++;
            }
        }
    }

    /// <summary>Rate limits, temporary failures and timeouts are retried; everything else is final.</summary>
    public static bool IsRetryable(AiProviderFailureKind kind) =>
        kind is AiProviderFailureKind.RateLimited or AiProviderFailureKind.Unavailable or AiProviderFailureKind.Timeout;

    /// <summary>Exponential backoff with jitter: about 1 s, 2 s, 4 s … (capped) after attempt n.</summary>
    private Task DelayAsync(int retries, CancellationToken cancellationToken)
    {
        var baseDelayMs = 1000 * Math.Pow(2, retries);
        var jitterMs = Random.Shared.Next(0, 250);
        return Task.Delay(TimeSpan.FromMilliseconds(baseDelayMs + jitterMs), _timeProvider, cancellationToken);
    }

    private async Task<AiResponse> SendOnceAsync(AiRequest request, int maxTokens, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));

        using var httpRequest = BuildHttpRequest(request, maxTokens);
        var stopwatch = Stopwatch.StartNew();
        HttpResponseMessage? httpResponse = null;
        string? requestId = null;
        int? status = null;

        try
        {
            httpResponse = await _httpClient
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            status = (int)httpResponse.StatusCode;
            requestId = httpResponse.Headers.TryGetValues(RequestIdHeaderName, out var values)
                ? values.FirstOrDefault()
                : null;

            var body = await httpResponse.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

            if (!httpResponse.IsSuccessStatusCode)
            {
                var exception = MapError(httpResponse.StatusCode, body);
                LogAttempt(stopwatch, status, requestId, usage: null, outcome: exception.Kind.ToString());
                throw exception;
            }

            var response = ParseResponse(body);
            LogAttempt(stopwatch, status, requestId, response.Usage, outcome: response.FinishReason);
            return response;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The per-attempt timeout fired (not the caller's cancellation).
            LogAttempt(stopwatch, status, requestId, usage: null, outcome: "Timeout");
            throw new AiProviderException(
                AiProviderFailureKind.Timeout,
                AiProviderException.MessageFor(AiProviderFailureKind.Timeout));
        }
        catch (HttpRequestException)
        {
            LogAttempt(stopwatch, status, requestId, usage: null, outcome: "Unavailable");
            throw new AiProviderException(
                AiProviderFailureKind.Unavailable,
                AiProviderException.MessageFor(AiProviderFailureKind.Unavailable));
        }
        finally
        {
            httpResponse?.Dispose();
        }
    }

    /// <summary>The exact request body: model, messages, max_tokens, reasoning_effort and tools only when present.</summary>
    internal HttpRequestMessage BuildHttpRequest(AiRequest request, int maxTokens)
    {
        var httpRequest = new HttpRequestMessage(HttpMethod.Post, BuildUri())
        {
            Content = new StringContent(BuildRequestBody(request, maxTokens), Encoding.UTF8, "application/json"),
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        return httpRequest;
    }

    private Uri BuildUri()
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        return new Uri(baseUrl + ChatCompletionsPath, UriKind.Absolute);
    }

    /// <summary>
    /// The JSON request body. <c>temperature</c> is deliberately absent (SubQ rejects it); the
    /// <c>tools</c> and <c>tool_choice</c> properties only appear when tools are offered.
    /// </summary>
    public string BuildRequestBody(AiRequest request, int maxTokens)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model", _options.Model);
            writer.WriteNumber("max_tokens", maxTokens);
            writer.WriteString("reasoning_effort", _options.ReasoningEffort);

            writer.WriteStartArray("messages");
            foreach (var message in request.Messages)
            {
                WriteMessage(writer, message);
            }

            writer.WriteEndArray();

            if (request.Tools.Count > 0)
            {
                writer.WriteStartArray("tools");
                foreach (var tool in request.Tools)
                {
                    writer.WriteStartObject();
                    writer.WriteString("type", "function");
                    writer.WriteStartObject("function");
                    writer.WriteString("name", tool.Name);
                    writer.WriteString("description", tool.Description);
                    writer.WriteBoolean("strict", true);
                    writer.WritePropertyName("parameters");
                    writer.WriteRawValue(tool.ParametersJson, skipInputValidation: true);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteString("tool_choice", "auto");
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteMessage(Utf8JsonWriter writer, AiMessage message)
    {
        writer.WriteStartObject();
        writer.WriteString("role", message.Role switch
        {
            AiRole.System => "system",
            AiRole.User => "user",
            AiRole.Assistant => "assistant",
            AiRole.Tool => "tool",
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Role, "Unknown AI message role."),
        });

        if (message.Role == AiRole.Tool)
        {
            writer.WriteString("tool_call_id", message.ToolCallId);
            writer.WriteString("content", message.Content);
        }
        else
        {
            if (message.Content is null)
            {
                writer.WriteNull("content");
            }
            else
            {
                writer.WriteString("content", message.Content);
            }

            if (message.ToolCalls is { Count: > 0 } toolCalls)
            {
                writer.WriteStartArray("tool_calls");
                foreach (var call in toolCalls)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", call.Id);
                    writer.WriteString("type", "function");
                    writer.WriteStartObject("function");
                    writer.WriteString("name", call.Name);
                    writer.WriteString("arguments", call.ArgumentsJson);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>Parses the verified response shape; <c>message.reasoning</c> is ignored.</summary>
    public static AiResponse ParseResponse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var choice = root.GetProperty("choices")[0];
            var message = choice.GetProperty("message");

            var content = message.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.String
                ? contentElement.GetString()
                : null;

            var toolCalls = new List<AiToolCall>();
            if (message.TryGetProperty("tool_calls", out var toolCallsElement) && toolCallsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var call in toolCallsElement.EnumerateArray())
                {
                    var function = call.GetProperty("function");
                    toolCalls.Add(new AiToolCall(
                        call.GetProperty("id").GetString() ?? string.Empty,
                        function.GetProperty("name").GetString() ?? string.Empty,
                        function.TryGetProperty("arguments", out var arguments) && arguments.ValueKind == JsonValueKind.String
                            ? arguments.GetString() ?? "{}"
                            : "{}"));
                }
            }

            var finishReason = choice.TryGetProperty("finish_reason", out var finishElement) && finishElement.ValueKind == JsonValueKind.String
                ? finishElement.GetString() ?? "stop"
                : "stop";

            var usage = new AiUsage(0, 0, 0);
            if (root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object)
            {
                usage = new AiUsage(
                    GetInt(usageElement, "prompt_tokens"),
                    GetInt(usageElement, "completion_tokens"),
                    usageElement.TryGetProperty("prompt_tokens_details", out var details) ? GetInt(details, "cached_tokens") : 0);
            }

            return new AiResponse(content, toolCalls, finishReason, usage);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // An unexpected response shape is a provider problem, never a 500 with parser text.
            throw new AiProviderException(
                AiProviderFailureKind.Unavailable,
                AiProviderException.MessageFor(AiProviderFailureKind.Unavailable));
        }
    }

    private static int GetInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;

    /// <summary>
    /// Maps an HTTP error to a kind by status and, for 400/503, by the documented <c>code</c>.
    /// The raw body is never part of the exception message.
    /// </summary>
    public static AiProviderException MapError(HttpStatusCode statusCode, string body)
    {
        var code = ReadErrorCode(body);

        return (int)statusCode switch
        {
            400 when code == "context_length_exceeded" => new AiProviderException(
                AiProviderFailureKind.ContextTooLong, AiProviderException.MessageFor(AiProviderFailureKind.ContextTooLong)),
            400 => new AiProviderException(
                AiProviderFailureKind.BadRequest, AiProviderException.MessageFor(AiProviderFailureKind.BadRequest)),
            401 => new AiProviderException(
                AiProviderFailureKind.InvalidKey, AiProviderException.MessageFor(AiProviderFailureKind.InvalidKey)),
            402 => new AiProviderException(
                AiProviderFailureKind.InsufficientCredits, AiProviderException.MessageFor(AiProviderFailureKind.InsufficientCredits)),
            403 => new AiProviderException(
                AiProviderFailureKind.ModelNotAllowed, AiProviderException.MessageFor(AiProviderFailureKind.ModelNotAllowed)),
            429 => new AiProviderException(
                AiProviderFailureKind.RateLimited, AiProviderException.MessageFor(AiProviderFailureKind.RateLimited)),
            _ when (int)statusCode >= 500 => new AiProviderException(
                AiProviderFailureKind.Unavailable, AiProviderException.MessageFor(AiProviderFailureKind.Unavailable)),
            _ => new AiProviderException(
                AiProviderFailureKind.BadRequest, AiProviderException.MessageFor(AiProviderFailureKind.BadRequest)),
        };
    }

    /// <summary>The documented error <c>code</c> (<c>{"error":{"code":...}}</c>), or null.</summary>
    public static string? ReadErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("error", out var error)
                   && error.ValueKind == JsonValueKind.Object
                   && error.TryGetProperty("code", out var code)
                   && code.ValueKind == JsonValueKind.String
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One Information line per attempt: metadata only, never content or the key.</summary>
    private void LogAttempt(Stopwatch stopwatch, int? status, string? requestId, AiUsage? usage, string outcome)
    {
        stopwatch.Stop();
        _logger.LogInformation(
            "SubQ completion: model {Model}, status {Status}, outcome {Outcome}, duration {DurationMs} ms, prompt tokens {PromptTokens}, completion tokens {CompletionTokens}, cached tokens {CachedTokens}, request id {RequestId}",
            _options.Model,
            status?.ToString(CultureInfo.InvariantCulture) ?? "none",
            outcome,
            (long)stopwatch.Elapsed.TotalMilliseconds,
            usage?.PromptTokens ?? 0,
            usage?.CompletionTokens ?? 0,
            usage?.CachedPromptTokens ?? 0,
            requestId ?? "none");
    }
}
