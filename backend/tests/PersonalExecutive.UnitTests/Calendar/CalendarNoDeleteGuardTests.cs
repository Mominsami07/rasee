namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// The no-change/no-delete guard of D-012: it scans every <c>.cs</c> file under <c>backend/src</c>
/// and fails if one contains a forbidden Calendar operation (quickAdd, import, move, watch,
/// instances, calendarList, acl) or an HTTP PUT/PATCH/DELETE aimed at the Calendar.
/// <para>
/// A guard that never fires proves nothing, so the matcher itself is checked on an in-memory
/// sample with <c>events/{id}/move</c>.
/// </para>
/// </summary>
public sealed class CalendarNoDeleteGuardTests
{
    [Fact]
    public void No_source_file_contains_a_forbidden_calendar_operation()
    {
        var root = SourceRoot();
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).ToArray();

        // The scan must actually see the Calendar code, or a broken path would make it pass vacuously.
        Assert.Contains(files, file => file.Contains("CalendarClient.cs", StringComparison.Ordinal));

        var violations = files
            .Select(file => (File: file, Violation: ForbiddenCalendarOperations.FirstViolation(File.ReadAllText(file))))
            .Where(result => result.Violation is not null)
            .Select(result => $"{Path.GetRelativePath(root, result.File)}: '{result.Violation}'")
            .ToArray();

        Assert.True(
            violations.Length == 0,
            $"Forbidden Calendar operations found:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void The_matcher_catches_a_sample_with_move()
    {
        const string sample = """await client.PostAsync($"{baseUrl}/calendars/primary/events/{id}/move?destination=x", null);""";

        Assert.NotNull(ForbiddenCalendarOperations.FirstViolation(sample));
        Assert.True(ForbiddenCalendarOperations.ContainsForbiddenPath(sample));
    }

    [Theory]
    [InlineData("""using var request = new HttpRequestMessage(HttpMethod.Put, baseUrl + "/calendars/primary/events/1") { Content = content };""")]
    [InlineData("""using var request = new HttpRequestMessage(HttpMethod.Patch, baseUrl + "/calendars/primary/events/1") { Content = content };""")]
    [InlineData("""using var request = new HttpRequestMessage(HttpMethod.Delete, $"{baseUrl}/calendars/primary/events/{id}");""")]
    [InlineData("""await client.PostAsync(baseUrl + "/calendars/primary/events/quickAdd?text=x", null);""")]
    [InlineData("""await client.GetAsync(baseUrl + "/users/me/calendarList");""")]
    [InlineData("""await client.PostAsync(baseUrl + "/calendars/primary/events/watch", null);""")]
    [InlineData("""await client.GetAsync(baseUrl + "/calendars/primary/events/instances");""")]
    [InlineData("""await client.PostAsync(baseUrl + "/calendars/primary/acl", null);""")]
    [InlineData("""await client.PostAsync(baseUrl + "/calendars/primary/events/import", null);""")]
    public void The_matcher_catches_every_forbidden_form(string sample)
    {
        Assert.NotNull(ForbiddenCalendarOperations.FirstViolation(sample));
    }

    [Fact]
    public void The_matcher_accepts_the_read_paths_and_the_one_allowed_write()
    {
        const string sample = """
            using var list = new HttpRequestMessage(HttpMethod.Get, "calendars/primary/events?singleEvents=true");
            using var get = new HttpRequestMessage(HttpMethod.Get, $"calendars/primary/events/{id}");
            using var insert = new HttpRequestMessage(HttpMethod.Post, "calendars/primary/events?sendUpdates=none&conferenceDataVersion=0") { Content = content };
            """;

        Assert.Null(ForbiddenCalendarOperations.FirstViolation(sample));
    }

    /// <summary>
    /// The event creation is the ONLY write. Every non-GET request in the live Calendar client is
    /// checked here: it must be the POST to the events collection (never another path, and never a
    /// PUT, PATCH or DELETE).
    /// </summary>
    [Fact]
    public void The_only_non_get_request_of_the_calendar_client_is_the_post_to_the_events_collection()
    {
        var file = Path.Combine(SourceRoot(), "PersonalExecutive.Infrastructure", "Calendar", "CalendarClient.cs");
        var lines = File.ReadAllLines(file);

        var requests = lines
            .Where(line =>
                line.Contains("HttpMethod.", StringComparison.Ordinal)
                || line.Contains("PostAsync", StringComparison.Ordinal)
                || line.Contains("PutAsync", StringComparison.Ordinal)
                || line.Contains("PatchAsync", StringComparison.Ordinal)
                || line.Contains("DeleteAsync", StringComparison.Ordinal))
            .ToArray();

        var writes = requests
            .Where(line => !line.Contains("HttpMethod.Get", StringComparison.Ordinal))
            .ToArray();

        // One POST call site (the insert sends it twice: once, and once after a 401 refresh).
        Assert.NotEmpty(writes);
        Assert.All(writes, write => Assert.Contains("HttpMethod.Post", write, StringComparison.Ordinal));
        Assert.Contains(requests, line => line.Contains("HttpMethod.Get", StringComparison.Ordinal));

        // And the POST path is the events collection with the fixed query, never another operation.
        var source = File.ReadAllText(file);
        Assert.Contains("HttpMethod.Post, InsertPath()", source, StringComparison.Ordinal);
        Assert.Contains("$\"{PrimaryEventsPath}?sendUpdates=none&conferenceDataVersion=0\"", source, StringComparison.Ordinal);
    }

    /// <summary>Walks up from the test binary to the repository root (<c>backend/src</c> must exist).</summary>
    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "backend", "src");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find 'backend/src' above the test binary.");
    }
}
