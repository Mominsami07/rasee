using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace PersonalExecutive.Api.Modules;

/// <summary>
/// Reads a JSON request body field by field so that <em>every</em> wrong JSON type is reported at
/// once (project rule: all field errors in one response) instead of stopping at the first
/// <see cref="JsonException"/>. Errors are keyed by camelCase field name and say what was
/// expected ("title must be a string."). Unknown properties are ignored. Malformed JSON is a
/// <c>body</c> error.
/// </summary>
public static class JsonBodyReader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Reads <typeparamref name="T"/>; on failure <see cref="JsonBodyResult{T}.Errors"/> holds every field error.</summary>
    public static async Task<JsonBodyResult<T>> ReadAsync<T>(HttpRequest request, CancellationToken cancellationToken)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(request);

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return JsonBodyResult<T>.Failure(
                new Dictionary<string, string[]> { ["body"] = ["Request body must be valid JSON."] });
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return JsonBodyResult<T>.Failure(
                    new Dictionary<string, string[]> { ["body"] = ["Request body must be a JSON object."] });
            }

            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            object? instance;
            try
            {
                instance = Bind(document.RootElement, typeof(T), errors);
            }
            catch (JsonException)
            {
                return JsonBodyResult<T>.Failure(
                    new Dictionary<string, string[]> { ["body"] = ["Request body must be valid JSON."] });
            }

            return errors.Count > 0
                ? new JsonBodyResult<T>((T)instance!, errors)
                : JsonBodyResult<T>.Success((T)instance!);
        }
    }

    /// <summary>
    /// Creates an instance of <paramref name="type"/> and binds every known property, collecting a
    /// field error for each value of a wrong JSON type. Missing properties stay at their default
    /// value (null for the request DTOs), so the semantic validators decide what is required.
    /// </summary>
    private static object Bind(JsonElement element, Type type, Dictionary<string, string[]> errors)
    {
        var instance = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Cannot create an instance of {type.Name}.");

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var setter = property.GetSetMethod(nonPublic: false) ?? property.GetSetMethod(nonPublic: true);
            if (setter is null || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            var jsonName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (property.GetCustomAttribute<JsonPropertyNameAttribute>() is { } attribute)
            {
                jsonName = attribute.Name;
            }

            if (!element.TryGetProperty(jsonName, out var value))
            {
                continue;
            }

            if (TryReadValue(value, property.PropertyType, out var converted))
            {
                setter.Invoke(instance, [converted]);
            }
            else
            {
                errors[jsonName] = [ExpectedMessage(jsonName, property.PropertyType)];
            }
        }

        return instance;
    }

    /// <summary>
    /// Binds one JSON value to <paramref name="targetType"/>. <c>null</c> is allowed only for
    /// nullable types (reference types, <c>Nullable&lt;T&gt;</c>).
    /// </summary>
    private static bool TryReadValue(JsonElement element, Type targetType, out object? value)
    {
        value = null;
        var underlying = Nullable.GetUnderlyingType(targetType);
        var isNullableValueType = underlying is not null;
        var effectiveType = underlying ?? targetType;

        if (element.ValueKind == JsonValueKind.Null)
        {
            if (targetType.IsValueType && !isNullableValueType)
            {
                return false;
            }

            return true;
        }

        if (element.ValueKind == JsonValueKind.Object || element.ValueKind == JsonValueKind.Array)
        {
            // Only the nested types the DTOs actually use would be handled here; none exist yet.
            return false;
        }

        if (effectiveType == typeof(string))
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            value = element.GetString();
            return true;
        }

        if (effectiveType == typeof(Guid))
        {
            if (element.ValueKind != JsonValueKind.String || !Guid.TryParse(element.GetString(), out var guid))
            {
                return false;
            }

            value = guid;
            return true;
        }

        if (effectiveType.IsEnum)
        {
            if (element.ValueKind != JsonValueKind.String || !Enum.TryParse(effectiveType, element.GetString(), ignoreCase: true, out var parsed))
            {
                return false;
            }

            value = parsed;
            return true;
        }

        // Everything else (numbers, booleans, dates) uses the shared serializer for one value.
        try
        {
            value = element.Deserialize(targetType, SerializerOptions);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The expected-type message shown for a field ("dueDate must be a string in the format
    /// yyyy-MM-dd or null."). A JSON <c>null</c> is accepted for strings even without the suffix,
    /// because a string property is a reference type.
    /// </summary>
    public static string ExpectedMessage(string field, Type targetType)
    {
        ArgumentNullException.ThrowIfNull(targetType);

        var underlying = Nullable.GetUnderlyingType(targetType);
        var isNullable = underlying is not null || (!targetType.IsValueType && targetType != typeof(string));
        var effectiveType = underlying ?? targetType;

        var expectation = effectiveType switch
        {
            _ when effectiveType == typeof(string) => "a string",
            _ when effectiveType == typeof(Guid) => "a GUID string",
            _ when effectiveType.IsEnum => "a string",
            _ when effectiveType == typeof(DateOnly) => "a string in the format yyyy-MM-dd",
            _ when effectiveType == typeof(DateTimeOffset) || effectiveType == typeof(DateTime) => "an ISO 8601 date-time string",
            _ when effectiveType == typeof(int) || effectiveType == typeof(long) => "a whole number",
            _ when effectiveType == typeof(bool) => "a boolean",
            _ => $"a valid {effectiveType.Name}",
        };

        return isNullable
            ? $"{field} must be {expectation} or null."
            : $"{field} must be {expectation}.";
    }
}

/// <summary>
/// Result of <see cref="JsonBodyReader"/>: a value plus field errors. <see cref="Value"/> is null
/// only when the body could not be read at all (malformed JSON or not an object); with wrong-type
/// errors it holds the partially bound instance so semantic validation can still run.
/// </summary>
public sealed record JsonBodyResult<T>(T? Value, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool IsValid => Errors.Count == 0;

    public static JsonBodyResult<T> Success(T value) =>
        new(value, new Dictionary<string, string[]>());

    public static JsonBodyResult<T> Failure(Dictionary<string, string[]> errors) =>
        new(default, errors);
}
