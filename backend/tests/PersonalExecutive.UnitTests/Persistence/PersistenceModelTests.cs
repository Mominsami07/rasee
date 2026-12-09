using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Gmail;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.UnitTests.Persistence;

/// <summary>
/// Guards the EF mapping of application-generated Guid keys. The model is built (Npgsql, never
/// opened) so these tests run without a database, but they still catch the class of bug where a
/// new entity with a pre-set key is discovered in a navigation collection and tracked as an
/// existing row (an UPDATE that affects 0 rows) instead of an INSERT.
/// <para>
/// Rule: <b>every Guid primary key is assigned by the application</b> (services create the id),
/// so every key property is configured <c>ValueGeneratedNever()</c>. A new entity with a key is
/// then always an INSERT, even when it is added through a tracked parent's collection.
/// </para>
/// </summary>
public sealed class PersistenceModelTests
{
    private const string NeverOpenedConnectionString =
        "Host=127.0.0.1;Port=1;Database=never_opened;Username=test;Pooling=false";

    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(NeverOpenedConnectionString).Options);

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Every_Guid_primary_key_is_generated_by_the_application()
    {
        using var context = CreateContext();

        var generatedByDatabase = context.Model.GetEntityTypes()
            .SelectMany(entityType => entityType.FindPrimaryKey()?.Properties ?? [])
            .Where(property => property.ClrType == typeof(Guid) && property.ValueGenerated != ValueGenerated.Never)
            .Select(property => $"{property.DeclaringType.DisplayName()}.{property.Name} ({property.ValueGenerated})")
            .ToArray();

        Assert.Empty(generatedByDatabase);
    }

    [Fact]
    public void A_message_added_to_a_tracked_conversation_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        // A conversation as it comes back from the database: tracked, Unchanged.
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            Title = "Loaded",
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };
        context.Attach(conversation);

        // What ConversationService.SendMessageAsync does: a new message with an application key
        // is added to the loaded conversation's collection.
        var message = new ConversationMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Sequence = 1,
            Role = ConversationRole.User,
            Content = "Hello",
            CreatedAtUtc = Now,
        };
        conversation.Messages.Add(message);
        conversation.Touch(Now.AddMinutes(1));

        context.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Added, context.Entry(message).State);
        Assert.Equal(EntityState.Modified, context.Entry(conversation).State);
    }

    [Fact]
    public void An_action_added_to_a_tracked_conversation_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            Title = "Loaded",
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };
        context.Attach(conversation);

        // What the tool execution does: a new action with an application key is added through the
        // loaded conversation's collection.
        var action = new AssistantAction
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            MessageId = Guid.NewGuid(),
            ToolCallId = "call_1",
            ToolName = "create_task",
            Arguments = """{"title":"x"}""",
            Risk = ToolRisk.Write,
            Status = AssistantActionStatus.Executed,
            CreatedAtUtc = Now,
        };
        conversation.Actions.Add(action);

        context.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Added, context.Entry(action).State);
    }

    [Fact]
    public void The_google_entities_are_mapped_with_application_generated_keys_and_encrypted_text_columns()
    {
        using var context = CreateContext();

        var connection = context.Model.FindEntityType(typeof(GoogleConnection));
        Assert.NotNull(connection);
        Assert.Equal("google_connections", connection.GetTableName());
        Assert.Equal(ValueGenerated.Never, connection.FindProperty(nameof(GoogleConnection.Id))!.ValueGenerated);
        Assert.Equal(
            "text",
            connection.FindProperty(nameof(GoogleConnection.EncryptedRefreshToken))!.GetColumnType());

        var state = context.Model.FindEntityType(typeof(OAuthState));
        Assert.NotNull(state);
        Assert.Equal("oauth_states", state.GetTableName());
        Assert.Equal(ValueGenerated.Never, state.FindProperty(nameof(OAuthState.Id))!.ValueGenerated);
        Assert.Contains(state.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == nameof(OAuthState.State)));
    }

    [Fact]
    public void A_new_oauth_state_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var state = new OAuthState
        {
            Id = Guid.NewGuid(),
            State = "random-state",
            EncryptedCodeVerifier = "ciphertext",
            CreatedAtUtc = Now,
            ExpiresAtUtc = Now.AddMinutes(10),
        };
        context.OAuthStates.Add(state);

        Assert.Equal(EntityState.Added, context.Entry(state).State);
    }

    [Fact]
    public void The_email_ai_entities_are_mapped_with_application_generated_keys_and_string_status()
    {
        using var context = CreateContext();

        var summary = context.Model.FindEntityType(typeof(EmailSummary));
        Assert.NotNull(summary);
        Assert.Equal("email_summaries", summary.GetTableName());
        Assert.Equal(ValueGenerated.Never, summary.FindProperty(nameof(EmailSummary.Id))!.ValueGenerated);
        Assert.Contains(
            summary.GetIndexes(),
            index => index.Properties.Select(property => property.Name).SequenceEqual([
                nameof(EmailSummary.GmailId), nameof(EmailSummary.Kind), nameof(EmailSummary.CreatedAtUtc)]));

        var draft = context.Model.FindEntityType(typeof(EmailDraft));
        Assert.NotNull(draft);
        Assert.Equal("email_drafts", draft.GetTableName());
        Assert.Equal(ValueGenerated.Never, draft.FindProperty(nameof(EmailDraft.Id))!.ValueGenerated);
        Assert.Equal(
            typeof(string),
            draft.FindProperty(nameof(EmailDraft.Status))!.GetProviderClrType());
        Assert.Equal("text", draft.FindProperty(nameof(EmailDraft.Body))!.GetColumnType());
    }

    [Fact]
    public void New_email_ai_rows_are_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var summary = new EmailSummary
        {
            Id = Guid.NewGuid(),
            GmailId = "m1",
            Kind = EmailSummaryKinds.Message,
            Text = "A summary.",
            Model = "subq-savant-1.4",
            CreatedAtUtc = Now,
        };
        var draft = new EmailDraft
        {
            Id = Guid.NewGuid(),
            ThreadId = "t1",
            InReplyToMessageId = "m1",
            To = "jane@example.com",
            Subject = "Re: Hello",
            Body = "Body",
            Status = EmailDraftStatus.Proposed,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        context.EmailSummaries.Add(summary);
        context.EmailDrafts.Add(draft);

        Assert.Equal(EntityState.Added, context.Entry(summary).State);
        Assert.Equal(EntityState.Added, context.Entry(draft).State);
    }

    [Fact]
    public void The_calendar_proposal_is_mapped_with_an_application_generated_key_and_a_string_status()
    {
        using var context = CreateContext();

        var proposal = context.Model.FindEntityType(typeof(CalendarEventProposal));
        Assert.NotNull(proposal);
        Assert.Equal("calendar_event_proposals", proposal.GetTableName());
        Assert.Equal(ValueGenerated.Never, proposal.FindProperty(nameof(CalendarEventProposal.Id))!.ValueGenerated);
        Assert.Equal(
            typeof(string),
            proposal.FindProperty(nameof(CalendarEventProposal.Status))!.GetProviderClrType());
        Assert.Equal("timestamptz", proposal.FindProperty(nameof(CalendarEventProposal.Start))!.GetColumnType());
        Assert.Equal("timestamptz", proposal.FindProperty(nameof(CalendarEventProposal.End))!.GetColumnType());
        Assert.Equal("text", proposal.FindProperty(nameof(CalendarEventProposal.Description))!.GetColumnType());

        // The Google event id is derived from Id: it must never become a column.
        Assert.Null(proposal.FindProperty(nameof(CalendarEventProposal.GoogleEventIdForInsert)));
    }

    [Fact]
    public void The_calendar_proposal_source_ref_is_mapped_with_a_unique_filtered_index()
    {
        using var context = CreateContext();

        var proposal = context.Model.FindEntityType(typeof(CalendarEventProposal));
        Assert.NotNull(proposal);

        var sourceRef = proposal.FindProperty(nameof(CalendarEventProposal.SourceRef));
        Assert.NotNull(sourceRef);
        Assert.True(sourceRef.IsNullable);
        Assert.Equal(CalendarEventProposal.SourceRefMaxLength, sourceRef.GetMaxLength());
        Assert.Equal("source_ref", sourceRef.GetColumnName());

        // Unique, but only over the non-null values: many proposals may have no source ref.
        var index = Assert.Single(
            proposal.GetIndexes(),
            index => index.Properties.Count == 1 && index.Properties[0].Name == nameof(CalendarEventProposal.SourceRef));
        Assert.True(index.IsUnique);
        Assert.Equal("ux_calendar_event_proposals_source_ref", index.GetDatabaseName());
        Assert.Equal("source_ref IS NOT NULL", index.GetFilter());
    }

    [Fact]
    public void A_new_calendar_proposal_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var proposal = new CalendarEventProposal
        {
            Id = Guid.NewGuid(),
            Summary = "Planning",
            Start = Now,
            End = Now.AddHours(1),
            TimeZone = "Europe/Berlin",
            Status = CalendarProposalStatus.Proposed,
            Source = CalendarProposalSources.User,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        context.CalendarEventProposals.Add(proposal);

        Assert.Equal(EntityState.Added, context.Entry(proposal).State);
    }

    [Fact]
    public void The_daily_plan_entities_are_mapped_with_application_generated_keys_and_string_statuses()
    {
        using var context = CreateContext();

        var plan = context.Model.FindEntityType(typeof(DailyPlan));
        Assert.NotNull(plan);
        Assert.Equal("daily_plans", plan.GetTableName());
        Assert.Equal(ValueGenerated.Never, plan.FindProperty(nameof(DailyPlan.Id))!.ValueGenerated);
        Assert.Equal("date", plan.FindProperty(nameof(DailyPlan.Date))!.GetColumnType());
        Assert.Equal("text", plan.FindProperty(nameof(DailyPlan.BlocksJson))!.GetColumnType());
        Assert.Equal("text", plan.FindProperty(nameof(DailyPlan.AssumptionsJson))!.GetColumnType());

        var suggestion = context.Model.FindEntityType(typeof(PlanSuggestion));
        Assert.NotNull(suggestion);
        Assert.Equal("plan_suggestions", suggestion.GetTableName());
        Assert.Equal(ValueGenerated.Never, suggestion.FindProperty(nameof(PlanSuggestion.Id))!.ValueGenerated);
        Assert.Equal(
            typeof(string),
            suggestion.FindProperty(nameof(PlanSuggestion.Status))!.GetProviderClrType());
        Assert.Contains(
            suggestion.GetForeignKeys(),
            key => key.PrincipalEntityType.ClrType == typeof(DailyPlan));
    }

    [Fact]
    public void The_memory_item_is_mapped_with_an_application_generated_key_and_string_enums()
    {
        using var context = CreateContext();

        var item = context.Model.FindEntityType(typeof(MemoryItem));
        Assert.NotNull(item);
        Assert.Equal("memory_items", item.GetTableName());
        Assert.Equal(ValueGenerated.Never, item.FindProperty(nameof(MemoryItem.Id))!.ValueGenerated);
        Assert.Equal(typeof(string), item.FindProperty(nameof(MemoryItem.Category))!.GetProviderClrType());
        Assert.Equal(typeof(string), item.FindProperty(nameof(MemoryItem.Source))!.GetProviderClrType());
        Assert.Equal(MemoryItem.TextMaxLength, item.FindProperty(nameof(MemoryItem.Text))!.GetMaxLength());
        Assert.Equal("timestamptz", item.FindProperty(nameof(MemoryItem.UpdatedAtUtc))!.GetColumnType());
    }

    [Fact]
    public void A_new_memory_item_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var item = new MemoryItem
        {
            Id = Guid.NewGuid(),
            Text = "I prefer deep work before noon",
            Category = MemoryCategory.Preference,
            Source = MemorySource.User,
            Pinned = true,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        context.MemoryItems.Add(item);

        Assert.Equal(EntityState.Added, context.Entry(item).State);
    }

    [Fact]
    public void A_new_daily_plan_with_its_suggestions_is_tracked_as_new_not_existing()
    {
        using var context = CreateContext();

        var plan = new DailyPlan
        {
            Id = Guid.NewGuid(),
            Date = new DateOnly(2026, 12, 8),
            CreatedAtUtc = Now,
            Model = "subq-savant-1.4",
            Summary = "Plan.",
            BlocksJson = "[]",
            AssumptionsJson = "[]",
            DroppedCount = 0,
        };
        plan.Suggestions.Add(new PlanSuggestion
        {
            Id = Guid.NewGuid(),
            PlanId = plan.Id,
            Kind = PlanSuggestionKinds.SetPriority,
            TaskId = Guid.NewGuid(),
            Value = "High",
            Reason = "Because.",
            Status = PlanSuggestionStatus.Proposed,
            CreatedAtUtc = Now,
        });

        context.DailyPlans.Add(plan);

        Assert.Equal(EntityState.Added, context.Entry(plan).State);
        Assert.Equal(EntityState.Added, context.Entry(plan.Suggestions[0]).State);
    }
}
