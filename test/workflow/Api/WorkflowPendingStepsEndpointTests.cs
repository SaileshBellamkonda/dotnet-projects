// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

using WorkflowPendingStepResponse = GoldBull.Workflow.Api.Client.WorkflowPendingStepResponse;
using WorkflowPendingStepsResponse = GoldBull.Workflow.Api.Client.WorkflowPendingStepsResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the read of queued and running steps: which queue entries belong to the current execution, how each reads,
/// and that a store which cannot read its queue reports unknown rather than failing.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowPendingStepsEndpointTests
{
	private const string ROUTE = "/v1/api/default/workflows/inst-1/pending/steps";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_ReportsTheStepsOfTheCurrentExecution_AndOfWhatItWasRewoundFrom()
	{
		FakeStepQueueWorkflowStore store = new()
		{
			Snapshot = Snapshot(),
			History = History(rewoundFrom: ["e-1"]),
			StepQueue =
			[
				Queued("e-2", taskId: 3, "Ship", isRunning: false),
				Queued("e-1", taskId: 1, "Charge", isRunning: true),
				Queued("e-0", taskId: 0, "LeftBehind", isRunning: true),
				new WorkflowStepQueueEntry { ExecutionId = "e-2", IsRunning = false, Payload = "not a message" },
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<WorkflowPendingStepsResponse> response = await api
			.GetWorkflowPendingStepsAsync("default", "inst-1", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		WorkflowPendingStepResponse[] expected =
		[
			new() { TaskId = 1, Name = "Charge", State = "Running" },
			new() { TaskId = 3, Name = "Ship", State = "Queued" },
		];
		Assert.Equal(expected, response.Content!.Steps);
		Assert.Equal("inst-1", store.LastStepQueueInstanceId);
	}

	// The queue entry says whether a limit, cap or rate holds the step back; that is not the same as waiting for a worker.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_HeldBackByALimit_AreReportedWaiting()
	{
		FakeStepQueueWorkflowStore store = new() { Snapshot = Snapshot(), StepQueue = [Queued("e-2", taskId: 0, "Charge", isRunning: false) with { IsWaiting = true }] };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		JsonElement step = Assert.Single(document.RootElement.GetProperty("steps").EnumerateArray());
		Assert.Equal("Waiting", step.GetProperty("state").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_OfTheCurrentExecutionOnly_ReadNoHistory()
	{
		FakeStepQueueWorkflowStore store = new() { Snapshot = Snapshot(), StepQueue = [Queued("e-2", taskId: 0, "Charge", isRunning: false)] };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Single(document.RootElement.GetProperty("steps").EnumerateArray());
		Assert.Null(store.LastHistoryExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_WithNothingQueued_IsAnEmptyList()
	{
		using JsonDocument document = await ReadAsync(new FakeStepQueueWorkflowStore { Snapshot = Snapshot() }).ConfigureAwait(true);

		Assert.Equal(0, document.RootElement.GetProperty("steps").GetArrayLength());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_OfAStoreThatCannotReadItsQueue_AreWrittenAsNull(bool declaresTheFacet)
	{
		// A store without the facet, and a proxy that has it but fronts one without.
		FakeWorkflowStore store = declaresTheFacet
			? new FakeStepQueueWorkflowStore { Snapshot = Snapshot(), StepQueue = null }
			: new FakeWorkflowStore { Snapshot = Snapshot() };

		using JsonDocument document = await ReadAsync(store).ConfigureAwait(true);

		Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("steps").ValueKind);
	}

	[Theory]
	[InlineData(ROUTE)]
	[InlineData("/v1/api/nowhere/workflows/inst-1/pending/steps")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingSteps_ForAnUnknownInstanceOrHub_Is404(string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeStepQueueWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsWhetherStepStatesAreKnown(bool declaresTheFacet)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(declaresTheFacet ? new FakeStepQueueWorkflowStore() : new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(declaresTheFacet, document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_STEP_STATES).GetBoolean());

		// The client's copy is what a UI looks the flag up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_STEP_STATES, WorkflowApiFeatureNames.WORKFLOW_STEP_STATES);
	}

	/// <summary>Reads the pending steps of the one instance as raw JSON.</summary>
	private static async Task<JsonDocument> ReadAsync(FakeWorkflowStore store)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private static WorkflowSnapshot Snapshot() => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-2" },
		Name = "Payroll",
		Status = WorkflowStatus.Running,
	};

	private static WorkflowHistoryEnvelope[] History(string[] rewoundFrom)
	{
		ExecutionStartedRecord started = new()
		{
			EventId = -1,
			Name = "Payroll",
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-2" },
			RewoundFromExecutionIds = rewoundFrom,
		};

		return [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = JsonPayloadSerializer.Default.Serialize(started)! }];
	}

	private static WorkflowStepQueueEntry Queued(string executionId, int taskId, string name, bool isRunning) => new()
	{
		ExecutionId = executionId,
		IsRunning = isRunning,
		Payload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage
		{
			Event = new StepScheduledRecord { EventId = taskId, Name = name },
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = executionId },
		})!,
	};
}
