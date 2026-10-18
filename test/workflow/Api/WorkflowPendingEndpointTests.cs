// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

using WorkflowPendingResponse = GoldBull.Workflow.Api.Client.WorkflowPendingResponse;
using WorkflowPendingTimerResponse = GoldBull.Workflow.Api.Client.WorkflowPendingTimerResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the pending read: the awaited events the store holds, the current execution's timers that have not fired, and
/// nothing once it has finished.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowPendingEndpointTests
{
	private const string ROUTE = "/v1/api/default/workflows/inst-1/pending";

	private static readonly DateTimeOffset _start = new(2030, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_ListsTheCurrentExecutionsUnfiredTimers_AndFlagsTheDeadline()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Snapshot(WorkflowStatus.Running),
			History = History(
				new TurnStartedRecord { EventId = -1 },
				CreatedTimer(0, minutes: 1),
				CreatedTimer(1, minutes: 2, eventName: "approve"),
				CreatedTimer(2, minutes: 3, isExecutionDeadline: true),
				CreatedTimer(3, minutes: 4),
				new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = _start.AddMinutes(1).UtcDateTime }),
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<WorkflowPendingResponse> response = await api
			.GetWorkflowPendingAsync("default", "inst-1", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		WorkflowPendingTimerResponse[] expected =
		[
			new() { TimerId = 1, FireAt = _start.AddMinutes(2), EventName = "approve", IsExecutionDeadline = false },
			new() { TimerId = 2, FireAt = _start.AddMinutes(3), IsExecutionDeadline = true },
			new() { TimerId = 3, FireAt = _start.AddMinutes(4), IsExecutionDeadline = false },
		];
		Assert.Equal(expected, response.Content!.Timers);
		Assert.Null(response.Content.Events);
		Assert.Equal("e-2", store.LastHistoryExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_WritesUnknownEventsAsNull_RatherThanLeavingThemOut()
	{
		FakeWorkflowStore store = new() { Snapshot = Snapshot(WorkflowStatus.Running) };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("events").ValueKind);
		Assert.Equal(0, document.RootElement.GetProperty("timers").GetArrayLength());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_ReportsTheAwaitedEventsTheStoreHolds()
	{
		FakeWorkflowStore store = new() { Snapshot = Snapshot(WorkflowStatus.Running) with { PendingEvents = ["approve", "reject"] } };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Equal(["approve", "reject"], document.RootElement.GetProperty("events").EnumerateArray().Select(static name => name.GetString()!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_WritesNoAwaitedEventsAsAnEmptyList()
	{
		FakeWorkflowStore store = new() { Snapshot = Snapshot(WorkflowStatus.Running) with { PendingEvents = [] } };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Equal(0, document.RootElement.GetProperty("events").GetArrayLength());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_LeavesOutADeadlineThatWasReplaced()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Snapshot(WorkflowStatus.Running),
			History = History(CreatedTimer(0, minutes: 10, isExecutionDeadline: true), CreatedTimer(1, minutes: 20, isExecutionDeadline: true)),
		};

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		JsonElement timer = Assert.Single(document.RootElement.GetProperty("timers").EnumerateArray());
		Assert.Equal(1, timer.GetProperty("timerId").GetInt32());
		Assert.True(timer.GetProperty("isExecutionDeadline").GetBoolean());
	}

	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Canceled)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_IsEmptyOnceTheInstanceHasFinished(WorkflowStatus status)
	{
		// Nothing was published for it, as when an older worker finished it: a finished instance still waits for nothing.
		FakeWorkflowStore store = new() { Snapshot = Snapshot(status), History = History(CreatedTimer(0, minutes: 1)) };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Equal(0, document.RootElement.GetProperty("events").GetArrayLength());
		Assert.Equal(0, document.RootElement.GetProperty("timers").GetArrayLength());
	}

	[Theory]
	[InlineData(ROUTE)]
	[InlineData("/v1/api/nowhere/workflows/inst-1/pending")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Pending_ForAnUnknownInstanceOrHub_Is404(string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsThePendingRead()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.True(document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_PENDING).GetBoolean());

		// The client's copy is what a UI looks the flag up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_PENDING, WorkflowApiFeatureNames.WORKFLOW_PENDING);
	}

	/// <summary>Reads the pending route of the one instance as raw JSON.</summary>
	private static async Task<JsonDocument> ReadAsync(FakeWorkflowStore store)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private static WorkflowSnapshot Snapshot(WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-2" },
		Name = "Payroll",
		Status = status,
	};

	private static TimerCreatedRecord CreatedTimer(int timerId, int minutes, string? eventName = null, bool isExecutionDeadline = false) => new()
	{
		EventId = timerId,
		FireAt = _start.AddMinutes(minutes).UtcDateTime,
		EventName = eventName,
		IsExecutionDeadline = isExecutionDeadline,
	};

	private static WorkflowHistoryEnvelope[] History(params WorkflowEvent[] records)
		=> [.. records.Select(static (record, index) => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = JsonPayloadSerializer.Default.Serialize(record)! })];
}
