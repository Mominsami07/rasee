namespace PersonalExecutive.Domain.Dashboard;

/// <summary>
/// One AI daily plan for one date (D-014): the model's summary, its time blocks and assumptions
/// as JSON text, and how many of its items were dropped by the strict parser. The plan is advice
/// only: nothing in the app acts because of it. Every effect comes from a
/// <see cref="PlanSuggestion"/> the user approves.
/// <para>
/// <see cref="BlocksJson"/> and <see cref="AssumptionsJson"/> are stored as text because the shape
/// is the model's output, not something the database queries: the api reads them back as the
/// parsed items. <see cref="DroppedCount"/> is the number of items the parser refused (an unknown
/// task reference, a bad value, a block outside the free slots, ...).
/// </para>
/// </summary>
public sealed class DailyPlan
{
    public Guid Id { get; set; }

    /// <summary>The planned day (in the planning zone).</summary>
    public DateOnly Date { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>The AI model id that wrote the plan.</summary>
    public string Model { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    /// <summary>The kept time blocks, as a JSON array (each one carries the task reference).</summary>
    public string BlocksJson { get; set; } = "[]";

    /// <summary>The model's assumptions (things it was not given), as a JSON array of strings.</summary>
    public string AssumptionsJson { get; set; } = "[]";

    /// <summary>How many model items were dropped as invalid.</summary>
    public int DroppedCount { get; set; }

    /// <summary>The suggestions of this plan (proposed changes waiting for the user).</summary>
    public List<PlanSuggestion> Suggestions { get; } = [];
}
