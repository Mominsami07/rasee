# SubQ API: verified facts for this project

Sources: https://docs.subq.ai (checked 2026-12-06), and a **live check on 2026-12-08** (plain completion, strict tool call, tool-result round trip,
unsupported parameter, bad key). Only what is listed here is verified. Anything else must be treated
as unknown, not guessed.

## Endpoint
- `POST https://api.subq.ai/v1/chat/completions`, OpenAI-compatible shapes.
- Header `Authorization: Bearer <key>`. The key lives only in user-secrets or the environment, and
  must never appear in logs, prompts or responses.
- Model: pin **`subq-savant-1.4`**. Do not use `subq-savant-latest`. `subq-snap-*` is not a chat
  model (it uses another protocol) and must be rejected.

## Request rules
- **Omit `temperature`.** Live: `temperature: 0.2` → `400 {"error":{"code":"unsupported_value","param":"temperature",…}}`.
- Use `max_tokens`, not `max_completion_tokens`. It covers reasoning plus the answer.
- `reasoning_effort`: `low` | `high` (default) | `max`. `low` gave answers in about 0.6 s plain and about 4–6 s with tools.
- `tools`: `[{ "type": "function", "function": { "name", "description", "strict": true, "parameters": <JSON schema> } }]`.
  - **Strict mode:** every object has `"additionalProperties": false`. **Every** property is listed
    in `required`. An optional field is a nullable type that is still required, for example
    `"dueDate": { "type": ["string","null"] }`.
- `tool_choice`: only `"auto"` or `"none"`. You cannot force a specific tool.
- Not supported (400 `unsupported_parameter`): `logprobs`, `top_logprobs`, `logit_bias`,
  `functions`/`function_call`, audio, HTTP image URLs, `web_search_options`.

## Response (verified live)
```json
{ "id": "...", "object": "chat.completion", "created": 0, "model": "subq-savant-1.4",
  "choices": [ { "index": 0, "finish_reason": "stop | tool_calls | length",
    "message": { "role": "assistant", "content": "text or null", "reasoning": "string",
      "tool_calls": [ { "id": "call_…", "type": "function",
        "function": { "name": "create_task", "arguments": "{\"title\": \"Pay rent\", …}" } } ],
      "refusal": null } } ],
  "usage": { "prompt_tokens": 0, "completion_tokens": 0, "total_tokens": 0,
    "prompt_tokens_details": { "cached_tokens": 0 }, "completion_tokens_details": { "reasoning_tokens": 0 } } }
```
- With tool calls: `content` is `null` and `finish_reason` is `"tool_calls"`. **There can be several
  calls in one response.** `arguments` is a JSON **string**; parse and validate it before use.
- Send results back as one message per call: `{ "role": "tool", "tool_call_id": "<id>", "content": "<string>" }`.
  Before them, resend the assistant message with its `tool_calls`.
- `message.reasoning` is a SubQ extension. **Do not store it, log it or resend it.**
- `finish_reason: "length"` with `content: null` means reasoning used up the budget. Retry once with a
  higher `max_tokens`. Handle unknown `finish_reason` values defensively.
- Response header `x-request-id` is present. **There are no `Retry-After` or rate-limit headers**, so the
  client times its own retries.

## Errors: body `{"error":{"message","type","code","param"?}}`; branch on `code`
| HTTP | code | Action |
|---|---|---|
| 400 | `validation_error`, `unsupported_value`, `unsupported_parameter` | Do not retry (bug in our request) |
| 400 | `context_length_exceeded` | Do not retry unchanged; shorten the history, then retry once |
| 401 | `invalid_api_key` | Stop. "AI key is invalid" (verified live) |
| 402 | `insufficient_credits` | Stop |
| 403 | `model_not_allowed` | Stop |
| 429 | `rate_limit_exceeded` or `model_rejected_request` | Back off with jitter, then retry |
| 502 / 504 / 529 / other 5xx | any | Temporary: back off with jitter, then retry |
| 503 | `authorization_failed` | **Retry.** Key lookup is temporarily unavailable; this is not an auth failure |
| network error, timeout, truncated stream | none | Back off with jitter, then retry |

## Limits (defaults per organization)
250 requests/min · 10 concurrent requests · 5M input tokens/min. A model step can take tens of
seconds, so HTTP timeouts must allow for that: never use a 10 s client timeout for chat.

## Pricing (USD per 1M tokens)
Input 0.10, cached input 0.01, output 0.50 (reasoning is billed as output).
