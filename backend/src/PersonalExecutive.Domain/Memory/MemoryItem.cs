namespace PersonalExecutive.Domain.Memory;

/// <summary>
/// One short note the user wants the assistant to keep across conversations (D-015): a preference,
/// a person, a routine or something else. It is not a document and not a chat log, and there are
/// no vectors or embeddings: the note is plain text in plain PostgreSQL.
/// <para>
/// <see cref="Text"/> is the trimmed one-line text (3..300 characters) and is unique
/// case-insensitively (the database has a unique index on <c>lower(trim(text))</c>).
/// <see cref="Source"/> says who wrote it: the user through the API, or the assistant through the
/// approved <c>remember</c> tool. Deleting an item is a real delete.
/// </para>
/// </summary>
public sealed class MemoryItem
{
    public const int TextMinLength = 3;

    public const int TextMaxLength = 300;

    /// <summary>At most this many items exist; creating one more is refused (409 <c>memory_limit</c>).</summary>
    public const int MaxItems = 100;

    public Guid Id { get; set; }

    public string Text { get; set; } = string.Empty;

    public MemoryCategory Category { get; set; }

    public MemorySource Source { get; set; }

    public bool Pinned { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// The value the unique index compares on: lower-cased, trimmed text. Pure, so the service and
    /// the tool check a duplicate exactly the way the database does.
    /// </summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Trim().ToLowerInvariant();
    }
}
