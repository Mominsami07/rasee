namespace PersonalExecutive.Domain.Memory;

/// <summary>
/// What a saved note is about (D-015), stored as its camelCase wire name
/// (<c>preference</c>, <c>person</c>, <c>routine</c>, <c>other</c>). The order is the logical order
/// shown to the user, not alphabetical.
/// </summary>
public enum MemoryCategory
{
    /// <summary>How the user likes to work ("deep work before noon").</summary>
    Preference,

    /// <summary>A person around the user ("Dana Lee is my manager").</summary>
    Person,

    /// <summary>A recurring habit or constraint ("no meetings on Friday afternoons").</summary>
    Routine,

    /// <summary>Anything else the user wants kept.</summary>
    Other,
}
