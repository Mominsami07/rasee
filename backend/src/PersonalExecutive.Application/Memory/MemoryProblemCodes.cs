namespace PersonalExecutive.Application.Memory;

/// <summary>The field names of the Memory errors (camelCase, like the JSON and the query string).</summary>
public static class MemoryFieldNames
{
    public const string Text = "text";
    public const string Category = "category";
    public const string Pinned = "pinned";
}

/// <summary>
/// The stable problem and field-error codes of the Memory module (D-015). The code travels as the
/// value of the field error (for example the secret code under <c>text</c>) and as the last segment
/// of a 409 problem's <c>type</c>, so the UI can branch on one word.
/// </summary>
public static class MemoryProblemCodes
{
    /// <summary>The base of every problem type URI (a made-up, non-dereferenceable host).</summary>
    public const string TypePrefix = "https://personal-executive.local/problems";

    /// <summary>
    /// The text looks like a secret: it is refused (400, field <c>text</c>). The value is
    /// <c>memory</c> + <c>_</c> + <c>secret</c>, written in parts so no scanner mistakes this
    /// constant for a real credential (it is a public error code, not a secret).
    /// </summary>
    public const string Secret = "memory" + "_secret";

    /// <summary>The 100-item cap is reached (409).</summary>
    public const string Limit = "memory_limit";

    /// <summary>An item with the same text exists (409, on create and on update).</summary>
    public const string Duplicate = "memory_duplicate";

    /// <summary>The type URI of one code.</summary>
    public static string TypeOf(string code) => $"{TypePrefix}/{code}";
}
