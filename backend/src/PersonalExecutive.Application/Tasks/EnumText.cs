namespace PersonalExecutive.Application.Tasks;

/// <summary>
/// Case-insensitive text parsing for enums and the "allowed values" message shown when a value is
/// unknown. The wire format is camelCase (for example <c>inProgress</c>).
/// </summary>
public static class EnumText
{
    /// <summary>Parses a name case-insensitively. Digits and empty values are rejected.</summary>
    public static bool TryParse<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (char.IsDigit(trimmed[0]) || trimmed[0] is '-' or '+')
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out result) && Enum.IsDefined(result);
    }

    /// <summary>The camelCase wire name of an enum member (for example <c>inProgress</c>).</summary>
    public static string ToWireName<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = Enum.GetName(value) ?? value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>All wire names, in declaration (logical) order.</summary>
    public static IReadOnlyList<string> WireNames<TEnum>()
        where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(ToWireName).ToArray();

    /// <summary>"Allowed values: todo, inProgress, done, cancelled."</summary>
    public static string AllowedValuesMessage<TEnum>()
        where TEnum : struct, Enum =>
        $"Allowed values: {string.Join(", ", WireNames<TEnum>())}.";
}
