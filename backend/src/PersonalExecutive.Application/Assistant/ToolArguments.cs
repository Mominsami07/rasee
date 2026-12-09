using System.Text.Json;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Typed, error-collecting access to the arguments object of one tool call. The model sends the
/// arguments as free JSON text, so every value is checked here (type errors) while semantic rules
/// stay in the existing validators of the module that owns the data (for example
/// <c>TaskValidators</c>): a tool never duplicates validation.
/// <para>
/// Reads never throw on a bad value: they record a field error and return the default, so a call
/// with several bad fields reports all of them at once (a project rule). <see cref="ThrowIfAny"/> turns
/// the collected errors into one <see cref="Common.ValidationException"/>.
/// </para>
/// </summary>
public sealed class ToolArguments
{
    private readonly JsonElement _root;
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    private ToolArguments(JsonElement root) => _root = root;

    /// <summary>
    /// Wraps parsed arguments. Strict-mode tools always send an object; anything else is reported
    /// as a <c>arguments</c> error so the call fails cleanly instead of throwing.
    /// </summary>
    public static ToolArguments From(JsonElement arguments)
    {
        var instance = new ToolArguments(arguments);
        if (arguments.ValueKind != JsonValueKind.Object)
        {
            instance.Add("arguments", "Arguments must be a JSON object.");
        }

        return instance;
    }

    public bool HasErrors => _errors.Count > 0;

    public bool HasErrorFor(string field) => _errors.ContainsKey(field);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            messages = [];
            _errors[field] = messages;
        }

        messages.Add(message);
    }

    /// <summary>Merges field errors found elsewhere (for example a validator's exception).</summary>
    public void AddRange(IReadOnlyDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        foreach (var (field, messages) in errors)
        {
            foreach (var message in messages)
            {
                Add(field, message);
            }
        }
    }

    public IReadOnlyDictionary<string, string[]> ToDictionary() =>
        _errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);

    public void ThrowIfAny()
    {
        if (HasErrors)
        {
            throw new Common.ValidationException(ToDictionary());
        }
    }

    /// <summary>A required non-blank string (trimmed); missing, null or blank is an error.</summary>
    public string? RequiredString(string name)
    {
        var value = ReadString(name);
        if (!HasErrorFor(name) && string.IsNullOrWhiteSpace(value))
        {
            Add(name, "Is required.");
        }

        return value;
    }

    /// <summary>An optional string: a JSON null (or an absent property) is null.</summary>
    public string? OptionalString(string name) => ReadString(name);

    /// <summary>A required GUID string.</summary>
    public Guid? RequiredGuid(string name)
    {
        var raw = RequiredString(name);
        if (raw is null || HasErrorFor(name))
        {
            return null;
        }

        if (!Guid.TryParse(raw, out var id))
        {
            Add(name, "Must be a valid GUID.");
            return null;
        }

        return id;
    }

    /// <summary>An optional GUID string: a JSON null (or an absent property) is null.</summary>
    public Guid? OptionalGuid(string name)
    {
        var raw = ReadString(name);
        if (raw is null || HasErrorFor(name))
        {
            return null;
        }

        if (!Guid.TryParse(raw, out var id))
        {
            Add(name, "Must be a valid GUID.");
            return null;
        }

        return id;
    }

    /// <summary>An optional boolean.</summary>
    public bool? OptionalBool(string name)
    {
        if (!TryGet(name, out var element))
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return element.GetBoolean();
        }

        Add(name, "Must be true, false or null.");
        return null;
    }

    /// <summary>
    /// An optional integer. Only used where a number is meaningful; the current tools have none,
    /// but the reader is complete for later ones.
    /// </summary>
    public int? OptionalInt(string name)
    {
        if (!TryGet(name, out var element))
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
        {
            return number;
        }

        Add(name, "Must be a whole number or null.");
        return null;
    }

    private string? ReadString(string name)
    {
        if (!TryGet(name, out var element))
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            Add(name, "Must be a string or null.");
            return null;
        }

        return element.GetString();
    }

    /// <summary>Reads one property of the object; a non-object root has nothing to read.</summary>
    private bool TryGet(string name, out JsonElement element)
    {
        element = default;
        return _root.ValueKind == JsonValueKind.Object
            && _root.TryGetProperty(name, out element);
    }
}
