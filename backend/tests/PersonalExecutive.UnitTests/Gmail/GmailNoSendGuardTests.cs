namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The no-send guard of D-009: it scans every <c>.cs</c> file under <c>backend/src</c> and fails if
/// one contains a forbidden Gmail operation (send, modify, trash, batch) or an HTTP DELETE aimed at
/// Gmail. The forbidden list lives in <see cref="ForbiddenGmailOperations"/> so S3-03 can reuse it.
/// <para>
/// A guard that never fires proves nothing, so the matcher itself is checked on an in-memory
/// sample containing <c>messages/send</c>.
/// </para>
/// </summary>
public sealed class GmailNoSendGuardTests
{
    [Fact]
    public void No_source_file_contains_a_forbidden_gmail_operation()
    {
        var root = SourceRoot();
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).ToArray();

        // The scan must actually see the Gmail code, or a broken path would make it pass vacuously.
        Assert.Contains(files, file => file.Contains("GmailClient.cs", StringComparison.Ordinal));

        var violations = files
            .Select(file => (File: file, Violation: ForbiddenGmailOperations.FirstViolation(File.ReadAllText(file))))
            .Where(result => result.Violation is not null)
            .Select(result => $"{Path.GetRelativePath(root, result.File)}: '{result.Violation}'")
            .ToArray();

        Assert.True(
            violations.Length == 0,
            $"Forbidden Gmail operations found:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void The_matcher_catches_a_sample_with_messages_send()
    {
        const string sample = """var path = "messages/send"; await client.PostAsync(path, content);""";

        Assert.NotNull(ForbiddenGmailOperations.FirstViolation(sample));
        Assert.True(ForbiddenGmailOperations.ContainsForbiddenPath(sample));
    }

    [Theory]
    [InlineData("""await http.PostAsync("drafts/send", content);""")]
    [InlineData("""var url = baseUrl + "/messages/" + id + "/modify";""")]
    [InlineData("""await http.PostAsync("messages/batchDelete", content);""")]
    [InlineData("""await http.PostAsync(baseUrl + "/trash", content);""")]
    [InlineData("""var request = new HttpRequestMessage(HttpMethod.Delete, gmailUrl);""")]
    public void The_matcher_catches_every_forbidden_form(string sample)
    {
        Assert.NotNull(ForbiddenGmailOperations.FirstViolation(sample));
    }

    [Fact]
    public void The_matcher_accepts_the_read_paths()
    {
        const string sample = """
            await GetAsync(GmailClient.BuildMetadataPath(id));
            await GetAsync($"/messages/{id}?format=full");
            await GetAsync($"/threads/{id}?format=full");
            """;

        Assert.Null(ForbiddenGmailOperations.FirstViolation(sample));
    }

    [Fact]
    public void The_matcher_accepts_the_one_allowed_write_the_draft_creation()
    {
        const string sample = """
            using var request = new HttpRequestMessage(HttpMethod.Post, "drafts") { Content = content };
            """;

        Assert.Null(ForbiddenGmailOperations.FirstViolation(sample));
    }

    /// <summary>
    /// S3-03: the draft creation is the ONLY write. Every non-GET request in the live Gmail client
    /// is checked here: it must be the POST to "drafts" (never another path, and never a PUT, PATCH
    /// or DELETE).
    /// </summary>
    [Fact]
    public void The_only_non_get_request_of_the_gmail_client_is_the_post_to_drafts()
    {
        var file = Path.Combine(SourceRoot(), "PersonalExecutive.Infrastructure", "Gmail", "GmailClient.cs");
        var lines = File.ReadAllLines(file);

        // Every line that names an HTTP method or a sending shortcut.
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

        var write = Assert.Single(writes);
        Assert.Contains("HttpMethod.Post", write, StringComparison.Ordinal);
        Assert.Contains("\"drafts\"", write, StringComparison.Ordinal);
        Assert.Contains(requests, line => line.Contains("HttpMethod.Get", StringComparison.Ordinal));
    }

    /// <summary>
    /// Walks up from the test binary to the repository root (<c>backend/src</c> must exist).
    /// </summary>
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
