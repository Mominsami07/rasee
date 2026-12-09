using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.Api.Modules.Dashboard;

/// <summary>The stable problem-details codes of the Dashboard module (D-014).</summary>
public static class DashboardProblemCodes
{
    /// <summary>The base of every problem type URI (a made-up, non-dereferenceable host).</summary>
    public const string TypePrefix = CalendarProblemCodes.TypePrefix;

    /// <summary>A newer plan exists for the date of this one; its blocks are no longer actionable (409).</summary>
    public const string PlanSuperseded = "plan_superseded";

    /// <summary>The plan block already has a calendar proposal (409, with its id in the body).</summary>
    public const string BlockAlreadyProposed = "block_already_proposed";

    /// <summary>The type URI of one code.</summary>
    public static string TypeOf(string code) => $"{TypePrefix}/{code}";
}
