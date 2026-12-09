using System.Net;
using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Infrastructure.Assistant;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// <see cref="SubqAiProvider"/> against a stub HTTP handler (never the network): request shape,
/// response parsing, error mapping and retry behaviour.
/// </summary>
public sealed class SubqAiProviderTests
{
    private const string ApiKey = "sk-test-secret-key-123";

    private static readonly AiRequest SimpleRequest = new(
        [AiMessage.System("You are helpful."), AiMessage.User("Hello")],
        [],
        100);

    private const string ContentResponse = """
        { "id": "cmpl-1", "object": "chat.completion", "created": 0, "model": "subq-savant-1.4",
          "choices": [ { "index": 0, "finish_reason": "stop",
            "message": { "role": "assistant", "content": "Hi there", "reasoning": "SECRET-REASONING", "refusal": null } } ],
          "usage": { "prompt_tokens": 12, "completion_tokens": 4, "total_tokens": 16,
            "prompt_tokens_details": { "cached_tokens": 3 }, "completion_tokens_details": { "reasoning_tokens": 1 } } }
        """;

    private static SubqAiProvider CreateProvider(
        StubHttpMessageHandler handler,
        TestLogger<SubqAiProvider>? logger = null,
        string? apiKey = ApiKey,
        int maxRetries = 0,
        int requestTimeoutSeconds = 30,
        int maxTokens = 100)
    {
        var options = new AiOptions
        {
            BaseUrl = "https://api.subq.ai/v1",
            ApiKey = apiKey,
            Model = "subq-savant-1.4",
            ReasoningEffort = "low",
            MaxTokens = maxTokens,
            MaxRetries = maxRetries,
            RequestTimeoutSeconds = requestTimeoutSeconds,
        };

        return new SubqAiProvider(
            new HttpClient(handler),
            options,
            logger ?? new TestLogger<SubqAiProvider>(),
            TimeProvider.System);
    }

    private static JsonDocument ParseBody(RecordedRequest request) => JsonDocument.Parse(request.Body);

    // --- request shape -------------------------------------------------------------------

    [Fact]
    public async Task Request_has_the_documented_shape_and_never_sends_temperature()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse, "req-1");
        var provider = CreateProvider(handler);

        await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.subq.ai/v1/chat/completions", request.Uri.ToString());
        Assert.Equal($"Bearer {ApiKey}", request.Authorization);

        using var body = ParseBody(request);
        var root = body.RootElement;
        Assert.Equal("subq-savant-1.4", root.GetProperty("model").GetString());
        Assert.Equal(100, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal("low", root.GetProperty("reasoning_effort").GetString());
        Assert.False(root.TryGetProperty("temperature", out _), "temperature must never be sent");
        Assert.False(root.TryGetProperty("max_completion_tokens", out _));
        Assert.False(root.TryGetProperty("tools", out _), "no tools key without tools");
        Assert.False(root.TryGetProperty("tool_choice", out _), "no tool_choice without tools");

        var messages = root.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("You are helpful.", messages[0].GetProperty("content").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("Hello", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task Tools_are_sent_strict_with_tool_choice_auto()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler);
        var tools = new[]
        {
            new AiToolDefinition(
                "list_tasks",
                "Lists tasks.",
                """{"type":"object","properties":{"status":{"type":["string","null"]}},"required":["status"],"additionalProperties":false}"""),
        };

        await provider.CompleteAsync(SimpleRequest with { Tools = tools }, CancellationToken.None);

        using var body = ParseBody(Assert.Single(handler.Requests));
        var root = body.RootElement;
        Assert.Equal("auto", root.GetProperty("tool_choice").GetString());
        var tool = root.GetProperty("tools")[0];
        Assert.Equal("function", tool.GetProperty("type").GetString());
        var function = tool.GetProperty("function");
        Assert.Equal("list_tasks", function.GetProperty("name").GetString());
        Assert.Equal("Lists tasks.", function.GetProperty("description").GetString());
        Assert.True(function.GetProperty("strict").GetBoolean());
        Assert.Equal("object", function.GetProperty("parameters").GetProperty("type").GetString());
        Assert.False(function.GetProperty("parameters").GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public async Task Assistant_tool_calls_and_tool_results_are_written_as_a_pair()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler);
        var call = new AiToolCall("call_1", "list_tasks", """{"status":null}""");
        var request = SimpleRequest with
        {
            Messages =
            [
                AiMessage.User("What are my tasks?"),
                AiMessage.Assistant(null, [call]),
                AiMessage.Tool("call_1", """{"status":"succeeded"}"""),
            ],
        };

        await provider.CompleteAsync(request, CancellationToken.None);

        using var body = ParseBody(Assert.Single(handler.Requests));
        var messages = body.RootElement.GetProperty("messages");
        var assistant = messages[1];
        Assert.Equal("assistant", assistant.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("content").ValueKind);
        var writtenCall = assistant.GetProperty("tool_calls")[0];
        Assert.Equal("call_1", writtenCall.GetProperty("id").GetString());
        Assert.Equal("list_tasks", writtenCall.GetProperty("function").GetProperty("name").GetString());

        var tool = messages[2];
        Assert.Equal("tool", tool.GetProperty("role").GetString());
        Assert.Equal("call_1", tool.GetProperty("tool_call_id").GetString());
    }

    // --- response parsing ----------------------------------------------------------------

    [Fact]
    public async Task Response_content_and_usage_are_parsed_and_reasoning_is_ignored()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal("Hi there", response.Content);
        Assert.Empty(response.ToolCalls);
        Assert.Equal("stop", response.FinishReason);
        Assert.Equal(new AiUsage(12, 4, 3), response.Usage);
        Assert.DoesNotContain("SECRET-REASONING", response.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_tool_calls_with_string_arguments_are_parsed()
    {
        const string body = """
            { "choices": [ { "index": 0, "finish_reason": "tool_calls",
              "message": { "role": "assistant", "content": null, "reasoning": "r",
                "tool_calls": [
                  { "id": "call_a", "type": "function", "function": { "name": "list_tasks", "arguments": "{\"status\":\"todo\"}" } },
                  { "id": "call_b", "type": "function", "function": { "name": "get_task", "arguments": "{\"id\":\"x\"}" } } ] } } ],
              "usage": { "prompt_tokens": 5, "completion_tokens": 2 } }
            """;
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, body);
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Null(response.Content);
        Assert.Equal("tool_calls", response.FinishReason);
        Assert.Equal(2, response.ToolCalls.Count);
        Assert.Equal(new AiToolCall("call_a", "list_tasks", """{"status":"todo"}"""), response.ToolCalls[0]);
        Assert.Equal("call_b", response.ToolCalls[1].Id);
        Assert.Equal(0, response.Usage.CachedPromptTokens);
    }

    [Fact]
    public async Task An_unexpected_response_shape_is_a_safe_provider_error()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, """{ "unexpected": true }""");
        var provider = CreateProvider(handler);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => provider.CompleteAsync(SimpleRequest, CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.Unavailable, exception.Kind);
        Assert.DoesNotContain("unexpected", exception.Message, StringComparison.Ordinal);
    }

    // --- errors and retries --------------------------------------------------------------

    [Theory]
    [InlineData(400, "validation_error", AiProviderFailureKind.BadRequest)]
    [InlineData(400, "context_length_exceeded", AiProviderFailureKind.ContextTooLong)]
    [InlineData(401, "invalid_api_key", AiProviderFailureKind.InvalidKey)]
    [InlineData(402, "insufficient_credits", AiProviderFailureKind.InsufficientCredits)]
    [InlineData(403, "model_not_allowed", AiProviderFailureKind.ModelNotAllowed)]
    [InlineData(502, null, AiProviderFailureKind.Unavailable)]
    public async Task Error_codes_map_to_kinds_and_are_retried_only_when_temporary(
        int status,
        string? code,
        AiProviderFailureKind expectedKind)
    {
        var handler = new StubHttpMessageHandler().Enqueue(
            (HttpStatusCode)status,
            ErrorBody(code),
            "req-err");
        if (SubqAiProvider.IsRetryable(expectedKind))
        {
            handler.Enqueue(HttpStatusCode.OK, ContentResponse);
        }

        // MaxRetries 1: a retried failure makes two calls (then succeeds), a final one exactly one.
        var provider = CreateProvider(handler, maxRetries: 1);

        AiProviderException? exception = null;
        try
        {
            await provider.CompleteAsync(SimpleRequest, CancellationToken.None);
        }
        catch (AiProviderException caught)
        {
            exception = caught;
        }

        var expectedAttempts = SubqAiProvider.IsRetryable(expectedKind) ? 2 : 1;
        Assert.Equal(expectedAttempts, handler.CallCount);

        if (SubqAiProvider.IsRetryable(expectedKind))
        {
            // Retried once, then the queued success is returned: the failure never reaches the caller.
            Assert.Null(exception);
        }
        else
        {
            Assert.NotNull(exception);
            Assert.Equal(expectedKind, exception.Kind);
        }
    }

    [Fact]
    public async Task Rate_limited_is_retried_and_then_succeeds()
    {
        var handler = new StubHttpMessageHandler()
            .Enqueue((HttpStatusCode)429, ErrorBody("rate_limit_exceeded"))
            .Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler, maxRetries: 1);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal("Hi there", response.Content);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task A_503_authorization_failed_is_retried()
    {
        var handler = new StubHttpMessageHandler()
            .Enqueue(HttpStatusCode.ServiceUnavailable, ErrorBody("authorization_failed"))
            .Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler, maxRetries: 1);

        await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task A_rate_limit_is_final_after_the_configured_retries()
    {
        var handler = new StubHttpMessageHandler()
            .Enqueue((HttpStatusCode)429, ErrorBody("rate_limit_exceeded"))
            .Enqueue((HttpStatusCode)429, ErrorBody("rate_limit_exceeded"));
        var provider = CreateProvider(handler, maxRetries: 1);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => provider.CompleteAsync(SimpleRequest, CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.RateLimited, exception.Kind);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task A_network_error_is_unavailable_and_retried()
    {
        var handler = new StubHttpMessageHandler()
            .EnqueueException(new HttpRequestException("connection refused"))
            .Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler, maxRetries: 1);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal("Hi there", response.Content);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task A_timeout_is_reported_as_timeout()
    {
        // HttpClient signals its own timeout with a TaskCanceledException that is not caller cancellation.
        var handler = new StubHttpMessageHandler().EnqueueException(new TaskCanceledException());
        var provider = CreateProvider(handler);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => provider.CompleteAsync(SimpleRequest, CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.Timeout, exception.Kind);
    }

    [Fact]
    public async Task Length_with_null_content_is_retried_once_with_double_max_tokens()
    {
        const string lengthResponse = """
            { "choices": [ { "index": 0, "finish_reason": "length",
              "message": { "role": "assistant", "content": null, "reasoning": "long reasoning" } } ],
              "usage": { "prompt_tokens": 5, "completion_tokens": 100 } }
            """;
        var handler = new StubHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, lengthResponse)
            .Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal("Hi there", response.Content);
        Assert.Equal(2, handler.CallCount);

        using var first = ParseBody(handler.Requests[0]);
        using var second = ParseBody(handler.Requests[1]);
        Assert.Equal(100, first.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal(200, second.RootElement.GetProperty("max_tokens").GetInt32());
    }

    [Fact]
    public async Task Length_is_retried_only_once()
    {
        const string lengthResponse = """
            { "choices": [ { "index": 0, "finish_reason": "length",
              "message": { "role": "assistant", "content": null } } ] }
            """;
        var handler = new StubHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, lengthResponse)
            .Enqueue(HttpStatusCode.OK, lengthResponse);
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        Assert.Equal("length", response.FinishReason);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task Without_a_key_the_provider_is_not_configured_and_makes_no_request()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse);
        var provider = CreateProvider(handler, apiKey: null);

        Assert.False(provider.Status.Configured);
        Assert.NotNull(provider.Status.Reason);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => provider.CompleteAsync(SimpleRequest, CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.NotConfigured, exception.Kind);
        Assert.Empty(handler.Requests);
    }

    // --- secrets and logging -------------------------------------------------------------

    [Fact]
    public async Task The_key_never_appears_in_exception_messages_or_logs()
    {
        var handler = new StubHttpMessageHandler().Enqueue(
            HttpStatusCode.Unauthorized,
            """{ "error": { "message": "Incorrect API key provided: test-key-not-a-secret", "type": "invalid_request_error", "code": "invalid_api_key" } }""");
        var logger = new TestLogger<SubqAiProvider>();
        var provider = CreateProvider(handler, logger, maxRetries: 2);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => provider.CompleteAsync(SimpleRequest, CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.InvalidKey, exception.Kind);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Incorrect API key", exception.Message, StringComparison.Ordinal);

        Assert.NotEmpty(logger.Messages);
        foreach (var message in logger.Messages)
        {
            Assert.DoesNotContain(ApiKey, message, StringComparison.Ordinal);
            Assert.DoesNotContain("Hello", message, StringComparison.Ordinal);
            Assert.DoesNotContain("You are helpful", message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_successful_call_logs_model_status_usage_and_request_id_only()
    {
        var handler = new StubHttpMessageHandler().Enqueue(HttpStatusCode.OK, ContentResponse, "req-42");
        var logger = new TestLogger<SubqAiProvider>();
        var provider = CreateProvider(handler, logger);

        await provider.CompleteAsync(SimpleRequest, CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Information, entry.Level);
        Assert.Contains("subq-savant-1.4", entry.Message, StringComparison.Ordinal);
        Assert.Contains("req-42", entry.Message, StringComparison.Ordinal);
        Assert.Contains("prompt tokens 12", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Hi there", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Hello", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiKey, entry.Message, StringComparison.Ordinal);
    }

    // --- error mapping details ------------------------------------------------------------

    [Fact]
    public void Error_code_is_read_from_the_documented_body_only()
    {
        Assert.Equal("context_length_exceeded", SubqAiProvider.ReadErrorCode(ErrorBody("context_length_exceeded")));
        Assert.Null(SubqAiProvider.ReadErrorCode("not json"));
        Assert.Null(SubqAiProvider.ReadErrorCode("""{ "message": "no error object" }"""));
    }

    private static string ErrorBody(string? code) =>
        code is null
            ? """{ "error": { "message": "boom", "type": "server_error" } }"""
            : $$"""{ "error": { "message": "boom", "type": "error", "code": "{{code}}" } }""";
}
