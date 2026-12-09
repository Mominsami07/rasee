using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Application.Memory;

// Request and response DTOs of the Memory module, deliberately separate from the entity.

/// <summary>Body of <c>POST /api/memory</c>. Enum-like values are strings so a bad one is a field error.</summary>
public sealed class CreateMemoryItemRequest
{
    public string? Text { get; init; }

    public string? Category { get; init; }

    public bool? Pinned { get; init; }
}

/// <summary>Body of <c>PUT /api/memory/{id}</c>: the editable fields, latest value wins.</summary>
public sealed class UpdateMemoryItemRequest
{
    public string? Text { get; init; }

    public string? Category { get; init; }

    public bool? Pinned { get; init; }
}

/// <summary>Raw query string of <c>GET /api/memory</c>; parsed and validated by <see cref="MemoryValidators"/>.</summary>
public sealed record MemoryListQuery(string? Category);

/// <summary>An item as the API returns it (the source is set by the server, never by the client).</summary>
public sealed record MemoryItemResponse(
    Guid Id,
    string Text,
    MemoryCategory Category,
    MemorySource Source,
    bool Pinned,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
