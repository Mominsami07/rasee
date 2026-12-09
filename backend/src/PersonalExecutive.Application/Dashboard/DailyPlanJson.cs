using System.Text.Json;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// One kept block as it is stored in <c>DailyPlan.BlocksJson</c>: the task it is for (the Guid the
/// model never saw), the wall-clock times and the reason. Stored as JSON text because the shape is
/// the model's output, not something the database queries.
/// </summary>
public sealed record StoredPlanBlock(Guid TaskId, string Start, string End, string Reason);

/// <summary>Reads and writes the JSON text columns of a stored plan.</summary>
public static class DailyPlanJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>The blocks as JSON (an empty array when there are none).</summary>
    public static string BlocksToJson(IEnumerable<StoredPlanBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return JsonSerializer.Serialize(blocks.ToArray(), Options);
    }

    /// <summary>The blocks of a stored plan; unreadable text is treated as no blocks (it is our own text).</summary>
    public static IReadOnlyList<StoredPlanBlock> BlocksFromJson(string? json) =>
        FromJson<StoredPlanBlock>(json);

    /// <summary>The assumptions as JSON.</summary>
    public static string AssumptionsToJson(IEnumerable<string> assumptions)
    {
        ArgumentNullException.ThrowIfNull(assumptions);
        return JsonSerializer.Serialize(assumptions.ToArray(), Options);
    }

    /// <summary>The assumptions of a stored plan.</summary>
    public static IReadOnlyList<string> AssumptionsFromJson(string? json) =>
        FromJson<string>(json);

    private static IReadOnlyList<T> FromJson<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<T[]>(json, Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
