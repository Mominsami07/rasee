using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Application.Memory;

/// <summary>
/// Use cases of the Memory module (D-015): list, create, update and delete the user's saved notes,
/// and build the prompt block that a chat or a daily plan may carry.
/// </summary>
public interface IMemoryService
{
    /// <summary><c>GET /api/memory</c>: pinned first, then newest, optionally one category.</summary>
    Task<IReadOnlyList<MemoryItemResponse>> ListAsync(MemoryListQuery query, CancellationToken cancellationToken);

    /// <summary><c>POST /api/memory</c>: validates, enforces the cap and the duplicate rule, then stores.</summary>
    Task<MemoryItemResponse> CreateAsync(
        CreateMemoryItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary><c>PUT /api/memory/{id}</c>: null when no item has that id.</summary>
    Task<MemoryItemResponse?> UpdateAsync(
        Guid id,
        UpdateMemoryItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary>
    /// Creates with an already validated input and an explicit source: <c>User</c> for the REST API,
    /// <c>Assistant</c> for the approved <c>remember</c> tool. Re-checks the cap and the duplicate
    /// rule, so an approved action that lost a race fails instead of writing twice.
    /// </summary>
    Task<MemoryItemResponse> CreateAsync(
        ValidatedMemoryInput input,
        MemorySource source,
        CancellationToken cancellationToken);

    /// <summary>The cap and duplicate checks without writing anything (the tool's preparation).</summary>
    Task EnsureCanRememberAsync(string text, CancellationToken cancellationToken);

    /// <summary>
    /// Every item, pinned first then newest: the input of a prompt block (a chat turn or a plan).
    /// Loaded once per request by the caller; the service never caches it.
    /// </summary>
    Task<IReadOnlyList<MemoryItem>> ListAllAsync(CancellationToken cancellationToken);

    /// <summary><c>DELETE /api/memory/{id}</c>: a real delete; false when no item has that id.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// The <see cref="IMemoryService"/> implementation. Every write is validated first (all field
/// errors at once), then checked against the 100-item cap (<c>memory_limit</c>) and the
/// case-insensitive duplicate rule (<c>memory_duplicate</c>); the unique index is the last line of
/// defence for two concurrent requests. Logging is ids and counts only: the text is user content
/// and is never logged.
/// </summary>
public sealed class MemoryService(
    IMemoryRepository items,
    IClock clock,
    ILogger<MemoryService> logger) : IMemoryService
{
    public async Task<IReadOnlyList<MemoryItemResponse>> ListAsync(MemoryListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var category = MemoryValidators.ValidateCategoryQuery(query.Category);
        return (await items.ListAsync(category, cancellationToken)).Select(ToResponse).ToArray();
    }

    public async Task<MemoryItemResponse> CreateAsync(
        CreateMemoryItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null) =>
        await CreateAsync(MemoryValidators.ValidateInput(request.Text, request.Category, request.Pinned, bindingErrors), MemorySource.User, cancellationToken);

    /// <summary>Create with an already validated input and an explicit source (REST: user, tool: assistant).</summary>
    public async Task<MemoryItemResponse> CreateAsync(
        ValidatedMemoryInput input,
        MemorySource source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        await EnsureCanRememberAsync(input.Text, cancellationToken);

        var now = clock.UtcNow;
        var item = new MemoryItem
        {
            Id = Guid.NewGuid(),
            Text = input.Text,
            Category = input.Category,
            Source = source,
            Pinned = input.Pinned,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await items.AddAsync(item, cancellationToken);
        await SaveAsync(cancellationToken);

        logger.LogInformation("Memory item {MemoryId} created (source {Source}).", item.Id, source);
        return ToResponse(item);
    }

    public async Task<MemoryItemResponse?> UpdateAsync(
        Guid id,
        UpdateMemoryItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var item = await items.GetByIdAsync(id, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var input = MemoryValidators.ValidateInput(request.Text, request.Category, request.Pinned, bindingErrors);
        await EnsureUniqueAsync(input.Text, excludingId: id, cancellationToken);

        item.Text = input.Text;
        item.Category = input.Category;
        item.Pinned = input.Pinned;
        item.UpdatedAtUtc = clock.UtcNow;
        await SaveAsync(cancellationToken);

        logger.LogInformation("Memory item {MemoryId} updated.", item.Id);
        return ToResponse(item);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await items.GetByIdAsync(id, cancellationToken);
        if (item is null)
        {
            return false;
        }

        items.Remove(item);
        await items.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Memory item {MemoryId} deleted.", id);
        return true;
    }

    /// <summary>Every item for a prompt block (pinned first, newest first).</summary>
    public async Task<IReadOnlyList<MemoryItem>> ListAllAsync(CancellationToken cancellationToken) =>
        await items.ListAllAsync(cancellationToken);

    /// <summary>The cap and the duplicate rule of a new item (also used before an approval executes).</summary>
    public async Task EnsureCanRememberAsync(string text, CancellationToken cancellationToken)
    {
        if (await items.CountAsync(cancellationToken) >= MemoryItem.MaxItems)
        {
            throw MemoryProblems.Limit();
        }

        await EnsureUniqueAsync(text, excludingId: null, cancellationToken);
    }

    /// <summary>Case-insensitive duplicate check, excluding the item being updated.</summary>
    public async Task EnsureUniqueAsync(string text, Guid? excludingId, CancellationToken cancellationToken)
    {
        if (await items.TextExistsAsync(text, excludingId, cancellationToken))
        {
            throw MemoryProblems.Duplicate();
        }
    }

    /// <summary>The unique index is the last line of defence: its violation is a duplicate, not a 500.</summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await items.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw MemoryProblems.Duplicate();
        }
    }

    private static MemoryItemResponse ToResponse(MemoryItem item) =>
        new(item.Id, item.Text, item.Category, item.Source, item.Pinned, item.CreatedAtUtc, item.UpdatedAtUtc);
}
