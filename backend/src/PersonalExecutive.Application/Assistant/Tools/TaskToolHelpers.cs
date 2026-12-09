using System.Globalization;
using System.Text.Json;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// Shared pieces of the task tools: the compact JSON the model sees, running an existing validator
/// and merging its errors, and mapping failures to sanitized results (never exception text).
/// </summary>
internal static class TaskToolHelpers
{
    /// <summary>
    /// The compact task item: id, title, status, priority, due date and category name only (data
    /// minimization: the model does not need descriptions or timestamps to answer).
    /// </summary>
    public static void WriteCompact(Utf8JsonWriter writer, TaskResponse task)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(task);

        writer.WriteStartObject();
        writer.WriteString("id", task.Id);
        writer.WriteString("title", task.Title);
        writer.WriteString("status", EnumText.ToWireName(task.Status));
        writer.WriteString("priority", EnumText.ToWireName(task.Priority));
        if (task.DueDate is { } dueDate)
        {
            writer.WriteString("dueDate", dueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull("dueDate");
        }

        if (task.CategoryName is { } categoryName)
        {
            writer.WriteString("categoryName", categoryName);
        }
        else
        {
            writer.WriteNull("categoryName");
        }

        writer.WriteEndObject();
    }

    /// <summary>The compact task as a detached JSON element.</summary>
    public static JsonElement Compact(TaskResponse task) => Element(ToJson(writer => WriteCompact(writer, task)));

    /// <summary>Builds a JSON payload with a writer (the document is not kept alive).</summary>
    public static string ToJson(Action<Utf8JsonWriter> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>A detached JSON element from text.</summary>
    public static JsonElement Element(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Runs an existing validator. A <see cref="Common.ValidationException"/> is added to
    /// <paramref name="arguments"/> so every field error is reported together.
    /// </summary>
    public static void Validate(ToolArguments arguments, Action validate)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(validate);

        try
        {
            validate();
        }
        catch (Common.ValidationException exception)
        {
            arguments.AddRange(exception.Errors);
        }
    }

    /// <summary>
    /// Runs a tool body and maps failures: argument errors become a failed result with all errors,
    /// a <see cref="ToolFailureException"/> keeps its clear message, and any other exception becomes
    /// the fixed internal error (its text is never sent to the model).
    /// </summary>
    /// <param name="serviceMergesArgumentErrors">
    /// True when <paramref name="body"/> passes the argument errors to a service as binding errors;
    /// the service then reports them together with its semantic errors and writes nothing. Without
    /// it, argument errors end the call here (and semantic errors are not reported).
    /// </param>
    public static async Task<ToolResult> RunAsync(
        ToolArguments arguments,
        Func<Task<ToolResult>> body,
        bool serviceMergesArgumentErrors = false)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(body);

        if (arguments.HasErrors && !serviceMergesArgumentErrors)
        {
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        try
        {
            return await body();
        }
        catch (Common.ValidationException exception)
        {
            return ToolResult.Failed("The arguments are invalid.", exception.Errors);
        }
        catch (ToolFailureException exception)
        {
            return exception.Result;
        }
        catch (Exception)
        {
            // Deliberately swallowed: an exception message could contain anything (a connection
            // string, SQL, a path) and must never reach the model or the stored result.
            return ToolResult.Failed(ToolJson.InternalErrorMessage);
        }
    }

    /// <summary>The allowed values notes shared by the status/priority schemas.</summary>
    public static string StatusValues => EnumText.AllowedValuesMessage<TaskStatus>();

    public static string PriorityValues => EnumText.AllowedValuesMessage<TaskPriority>();

    /// <summary>The allowed memory categories, in their logical order.</summary>
    public static string MemoryCategoryValues =>
        EnumText.AllowedValuesMessage<PersonalExecutive.Domain.Memory.MemoryCategory>();

    public static string TaskNotFound(Guid id) => $"No task with id '{id}' exists.";
}
