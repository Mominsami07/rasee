using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Assistant.Tools;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.Memory;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// <see cref="AssistantToolCatalog"/> (unique names, strict schemas of the real definitions) and the
/// scoped <see cref="ToolRegistry"/> that resolves the executable tools by name.
/// </summary>
public sealed class ToolRegistryTests
{
    private static IEnumerable<IAssistantTool> AllTools()
    {
        var tasks = new TaskService(new FakeTaskRepository(), new FakeCategoryRepository(), new FakeClock(DateTimeOffset.UnixEpoch, DateOnly.FromDateTime(DateTime.UnixEpoch)));
        var categories = new CategoryService(new FakeCategoryRepository(), new FakeClock(DateTimeOffset.UnixEpoch, DateOnly.FromDateTime(DateTime.UnixEpoch)));

        yield return new ListTasksTool(tasks);
        yield return new GetTaskTool(tasks);
        yield return new ListCategoriesTool(categories);
        yield return new CreateTaskTool(tasks, categories);
        yield return new UpdateTaskTool(tasks, categories);
        yield return new SetTaskStatusTool(tasks);
        yield return new DeleteTaskTool(tasks);
        yield return new GetBusyTimesTool(
            new StubCalendarClient(),
            new FakeGoogleConnectionRepository(),
            new GoogleOptions(),
            new CalendarOptions());
        yield return new ProposeCalendarEventTool(
            StubCalendarProposalService.Create(),
            new FakeGoogleConnectionRepository(),
            new GoogleOptions(),
            new CalendarOptions());
        yield return new RememberTool(MemoryTestSetup.Create().Service);
    }

    [Fact]
    public void Every_tool_schema_obeys_the_strict_rules()
    {
        var registry = TestToolRegistry.Create(AllTools());

        Assert.Equal(10, registry.All.Count);
        foreach (var tool in registry.All)
        {
            Assert.Empty(AssistantToolCatalog.ValidateStrictSchema(tool.ParametersJson));
        }
    }

    [Fact]
    public void Tool_names_are_unique_and_the_expected_set_is_registered()
    {
        var registry = TestToolRegistry.Create(AllTools());

        Assert.Equal(
            ["create_task", "delete_task", "get_busy_times", "get_task", "list_categories", "list_tasks", "propose_calendar_event", "remember", "set_task_status", "update_task"],
            registry.All.Select(tool => tool.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Null(registry.Find("no_such_tool"));
        Assert.Equal(ToolRisk.RequiresApproval, registry.Find("delete_task")!.Risk);
        Assert.Equal(ToolRisk.Read, registry.Find("list_tasks")!.Risk);
        Assert.Equal(ToolRisk.Write, registry.Find("create_task")!.Risk);
        Assert.Equal(ToolRisk.Read, registry.Find("get_busy_times")!.Risk);
        Assert.Equal(ToolRisk.Write, registry.Find("propose_calendar_event")!.Risk);
        Assert.Equal(ToolRisk.RequiresApproval, registry.Find("remember")!.Risk);
    }

    [Fact]
    public void The_definitions_carry_name_description_and_schema()
    {
        var registry = TestToolRegistry.Create(AllTools());

        var definitions = registry.ToDefinitions();

        Assert.Equal(10, definitions.Count);
        Assert.All(definitions, definition =>
        {
            Assert.False(string.IsNullOrWhiteSpace(definition.Name));
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
            Assert.False(string.IsNullOrWhiteSpace(definition.ParametersJson));
        });
    }

    [Fact]
    public void The_static_definitions_are_exactly_the_registered_tools()
    {
        // The singleton catalogue is built from AssistantToolDefinitions.All while the executable
        // tools are registered in DI: this keeps both lists identical.
        Assert.Equal(
            AllTools().Select(tool => tool.Name).Order(StringComparer.Ordinal).ToArray(),
            AssistantToolDefinitions.All.Select(definition => definition.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void A_duplicate_tool_name_is_rejected_at_startup()
    {
        var definitions = new[] { Definition("same"), Definition("same") };

        var exception = Assert.Throws<InvalidOperationException>(() => new AssistantToolCatalog(definitions));

        Assert.Contains("same", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_schema_that_is_not_strict_is_rejected_at_startup()
    {
        // additionalProperties missing, and a property that is not required.
        const string notStrict = """{"type":"object","properties":{"a":{"type":"string"}}}""";

        var exception = Assert.Throws<InvalidOperationException>(
            () => new AssistantToolCatalog([Definition("bad", notStrict)]));

        Assert.Contains("bad", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"}},"required":["a"],"additionalProperties":false}""", 0)]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"}},"required":["a"]}""", 1)]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"}},"additionalProperties":false}""", 1)]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"}},"required":["a","b"],"additionalProperties":false}""", 1)]
    [InlineData("""{"type":"object","properties":{"a":{"type":["string","null"]}},"required":["a"],"additionalProperties":false}""", 0)]
    [InlineData("""{"type":"array"}""", 2)]
    [InlineData("""not json""", 1)]
    public void ValidateStrictSchema_reports_exactly_the_broken_rule(string schema, int expectedErrors)
    {
        Assert.Equal(expectedErrors, AssistantToolCatalog.ValidateStrictSchema(schema).Count);
    }

    private static AssistantToolDefinition Definition(string name, string? schema = null) =>
        new(
            name,
            "A test tool.",
            schema ?? """{"type":"object","properties":{},"required":[],"additionalProperties":false}""",
            ToolRisk.Read);
}
