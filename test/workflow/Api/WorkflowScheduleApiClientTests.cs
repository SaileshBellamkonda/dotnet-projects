// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Drives <see cref="IWorkflowScheduleApiClient"/> against the hosted schedule routes, so that its contracts are proven
/// to read what the API writes, and the other way round.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleApiClientTests
{
	private static readonly DateTime _start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CreateGetAndList_CarryEveryMemberOfADefinition()
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);
		WorkflowScheduleDefinitionModel definition = new()
		{
			Id = "nightly",
			WorkflowName = "Order",
			WorkflowVersion = "V2",
			Input = """{"a":1}""",
			Tags = new Dictionary<string, string> { ["Team"] = "Network" },
			IsHidden = true,
			Interval = TimeSpan.FromMinutes(5),
			TimeZoneId = "Europe/Berlin",
			StartAt = _start,
			EndAt = _start.AddYears(20),
			Overlap = "BufferOne",
			CatchUpWindow = TimeSpan.FromHours(2),
			Note = "nightly run",
		};

		ApiResponse<WorkflowScheduleResponse> created = await client.CreateScheduleAsync("default", definition, Ct).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		WorkflowScheduleDefinition stored = store.Schedules["nightly"].Definition;
		Assert.Equal("Network", stored.Tags!["Team"]);
		Assert.Equal(WorkflowScheduleOverlapPolicy.BufferOne, stored.Overlap);
		Assert.Equal(DateTimeKind.Utc, stored.StartAt!.Value.Kind);

		ApiResponse<WorkflowScheduleResponse> read = await client.GetScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);
		WorkflowScheduleResponse schedule = read.Content!;
		Assert.Equivalent(definition, schedule.Definition, strict: true);
		Assert.Equal(1, schedule.Revision);
		Assert.False(schedule.Paused);
		Assert.Equal(store.Schedules["nightly"].NextDueAt, schedule.NextDueAt);
		Assert.Equal(store.Schedules["nightly"].CreatedAt, schedule.CreatedAt);
		Assert.Empty(schedule.RecentInstanceIds);

		store.NextContinuationToken = "next";
		ApiResponse<WorkflowSchedulePageResponse> page = await client.ListSchedulesAsync("default", name: "Order", pageSize: 3, continuationToken: "here", cancellationToken: Ct).ConfigureAwait(true);

		Assert.Equal("nightly", Assert.Single(page.Content!.Schedules).Definition.Id);
		Assert.Equal("next", page.Content.ContinuationToken);
		Assert.Equal("Order", store.LastScheduleQuery!.WorkflowNamePattern);
		Assert.Equal(3, store.LastScheduleQuery.PageSize);
		Assert.Equal("here", store.LastScheduleQuery.ContinuationToken);
	}

	[Fact]
	public async Task ADefinitionWithOnlyWhatItNeeds_GetsTheServersDefaults()
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);

		ApiResponse<WorkflowScheduleResponse> created = await client
			.CreateScheduleAsync("default", new WorkflowScheduleDefinitionModel { Id = "nightly", WorkflowName = "Order", Cron = "@daily" }, Ct)
			.ConfigureAwait(true);

		Assert.Equal("UTC", created.Content!.Definition.TimeZoneId);
		Assert.Equal("Skip", created.Content.Definition.Overlap);
		Assert.Equal(TimeSpan.FromHours(1), created.Content.Definition.CatchUpWindow);
	}

	[Fact]
	public async Task UpdatePauseResumeAndDelete_ChangeTheSchedule()
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);
		ApiResponse<WorkflowScheduleResponse> read = await client.GetScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);
		UpdateWorkflowScheduleRequest update = new() { Revision = read.Content!.Revision, Definition = read.Content.Definition with { Note = "changed" } };

		ApiResponse<WorkflowScheduleResponse> updated = await client.UpdateScheduleAsync("default", "nightly", update, Ct).ConfigureAwait(true);
		ApiResponse<WorkflowScheduleResponse> stale = await client.UpdateScheduleAsync("default", "nightly", update, Ct).ConfigureAwait(true);
		ApiResponse<WorkflowScheduleResponse> paused = await client.PauseScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);
		ApiResponse<WorkflowScheduleResponse> resumed = await client.ResumeScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);
		ApiResponse<string> deleted = await client.DeleteScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);
		ApiResponse<WorkflowScheduleResponse> gone = await client.GetScheduleAsync("default", "nightly", Ct).ConfigureAwait(true);

		Assert.Equal("changed", updated.Content!.Definition.Note);
		Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
		Assert.True(paused.Content!.Paused);
		Assert.Null(paused.Content.NextDueAt);
		Assert.False(resumed.Content!.Paused);
		Assert.NotNull(resumed.Content.NextDueAt);
		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("once")]
	public async Task Trigger_SendsTheRequestId_AndReadsTheOutcome(string? requestId)
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);

		ApiResponse<WorkflowScheduleStartResponse> started = await client
			.TriggerScheduleAsync("default", "nightly", requestId is null ? null : new TriggerWorkflowScheduleRequest { RequestId = requestId }, Ct)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, started.StatusCode);
		Assert.Equal("Created", started.Content!.Status);
		Assert.Equal(Assert.Single(store.Started).InstanceId, started.Content.InstanceId);
		if (requestId is not null)
		{
			Assert.EndsWith($":manual-{requestId}", started.Content.InstanceId, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task Backfill_StartsTheDueTimesOfTheRange()
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);

		ApiResponse<WorkflowScheduleBackfillResponse> filled = await client
			.BackfillScheduleAsync("default", "nightly", new BackfillWorkflowScheduleRequest { From = _start, To = _start.AddDays(2) }, Ct)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, filled.StatusCode);
		Assert.Equal(2, filled.Content!.Starts.Count);
		Assert.All(filled.Content.Starts, static start => Assert.Equal("Created", start.Status));
		Assert.Equal(store.Started.Select(static request => request.InstanceId), filled.Content.Starts.Select(static start => start.InstanceId));
	}

	[Fact]
	public async Task BothPreviews_ReadTheDueTimes()
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowScheduleApiClient client = WorkflowApiClientFactory.CreateSchedules(http);

		ApiResponse<WorkflowSchedulePreviewResponse> stored = await client.PreviewScheduleAsync("default", "nightly", 3, Ct).ConfigureAwait(true);
		ApiResponse<WorkflowSchedulePreviewResponse> unsaved = await client
			.PreviewScheduleDefinitionAsync(
				"default",
				new PreviewWorkflowScheduleRequest { Definition = new WorkflowScheduleDefinitionModel { Id = "new", WorkflowName = "Order", Cron = "0 2 * * *" }, Count = 3 },
				Ct)
			.ConfigureAwait(true);

		Assert.Equal(3, stored.Content!.DueTimes.Count);
		Assert.Equal(stored.Content.DueTimes, unsaved.Content!.DueTimes);
		Assert.All(stored.Content.DueTimes, static due => Assert.Equal(DateTimeKind.Utc, due.Kind));
	}

	[Fact]
	public void AddWorkflowScheduleApiClient_RegistersTheClient()
	{
		ServiceCollection services = new();
		services.AddWorkflowScheduleApiClient(new Uri("https://workflow.test"));

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<IWorkflowScheduleApiClient>());
		Assert.Null(provider.GetService<IWorkflowApiClient>());
	}

	private static Dictionary<string, string?> ScheduleSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableSchedules"] = "true";
		return settings;
	}
}
