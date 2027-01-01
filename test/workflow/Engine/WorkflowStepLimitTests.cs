// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves that the limit, priority and fairness key of a step call reach history and the step message, and that a store
/// that does not enforce them has the checkpoint refused rather than running the step without them.
/// </summary>
/// <remarks>The turns run a real <see cref="WorkflowWorker"/> over a scripted store.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowStepLimitTests
{
	private const string KEY = "tenant-1";

	private static readonly DateTime _now = new(2026, 3, 10, 12, 0, 5, DateTimeKind.Utc);

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private static readonly WorkflowStepLimit _limit = new("api", "eu");

	[Fact]
	public async Task AStepWithOptions_CarriesThemIntoHistoryAndTheMessage()
	{
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { Limit = _limit, Priority = WorkflowStepPriority.High, FairnessKey = KEY }).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition).ConfigureAwait(true);

		AssertStep(checkpoint, WorkflowStepPriority.High);
	}

	// Normal is the level of a step that names none, so history leaves it out.
	[Fact]
	public async Task AStepWithoutOptions_HasNoLimitAndTheNormalLevel()
	{
		ScriptedWorkflow definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition).ConfigureAwait(true);

		WorkflowOutboundMessage message = Assert.Single(checkpoint.StepMessages);
		Assert.Null(message.Limit);
		Assert.Equal(WorkflowStepPriority.Normal, message.Priority);
		StepScheduledRecord recorded = Assert.Single(History(checkpoint).OfType<StepScheduledRecord>());
		Assert.Null(recorded.Limit);
		Assert.Null(recorded.Priority);
	}

	// The lengths are those of the contract and the levels those of the enum, so a store would refuse the whole checkpoint.
	[Theory]
	[InlineData(" ", WorkflowStepPriority.Normal)]
	[InlineData("api", (WorkflowStepPriority)0)]
	public async Task AStepWithOptionsNoStoreCanKeep_IsRefusedInTheWorkflow(string name, WorkflowStepPriority priority)
	{
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { Limit = new WorkflowStepLimit(name), Priority = priority }).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, checkpoint.State!.Status);
		Assert.Empty(checkpoint.StepMessages);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AStepClient_CarriesItsCallOptions(bool withTimeouts)
	{
		StepCallOptions options = new()
		{
			Limit = _limit,
			Priority = WorkflowStepPriority.Low,
			FairnessKey = KEY,
			AttemptTimeout = withTimeouts ? TimeSpan.FromMinutes(1) : null,
			TotalTimeout = withTimeouts ? TimeSpan.FromHours(1) : null,
		};
		ScriptedWorkflow definition = new(async (context, _) => await context.CreateClient<ICharge>(options).ChargeAsync().ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition).ConfigureAwait(true);

		AssertStep(checkpoint, WorkflowStepPriority.Low);
	}

	[Fact]
	public async Task ARetriedStepClient_CarriesItsCallOptionsOnEveryAttempt()
	{
		StepCallOptions options = new() { Limit = _limit, Priority = WorkflowStepPriority.High, FairnessKey = KEY, Retry = new StepRetryPolicy(TimeSpan.FromSeconds(1), 2) };
		ScriptedWorkflow definition = new(async (context, _) => await context.CreateClient<ICharge>(options).ChargeAsync().ConfigureAwait(true));

		WorkflowStoreCheckpoint first = await StartAsync(definition).ConfigureAwait(true);
		WorkflowStoreCheckpoint delayed = await RunTurnAsync(definition, History(first), Failure()).ConfigureAwait(true);
		TimerCreatedRecord timer = Assert.Single(History(delayed).OfType<TimerCreatedRecord>());
		WorkflowStoreCheckpoint second = await RunTurnAsync(
			definition,
			[.. History(first), .. History(delayed)],
			new TimerFiredRecord { EventId = -1, TimerId = timer.EventId, FireAt = timer.FireAt }).ConfigureAwait(true);

		AssertStep(first, WorkflowStepPriority.High);
		AssertStep(second, WorkflowStepPriority.High);
	}

	// A rewind removes the failed step from history, and the replay schedules it again from the workflow code.
	[Fact]
	public async Task AStepRebuiltByARewind_KeepsItsOptions()
	{
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { Limit = _limit, Priority = WorkflowStepPriority.High, FairnessKey = KEY }).ConfigureAwait(true));
		WorkflowStoreCheckpoint scheduled = await StartAsync(definition).ConfigureAwait(true);
		WorkflowStoreCheckpoint failed = await RunTurnAsync(definition, History(scheduled), Failure()).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.State!.Status);

		WorkflowStoreCheckpoint rewound = await RunTurnAsync(
			definition,
			[.. History(scheduled), .. History(failed)],
			new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }).ConfigureAwait(true);

		// The rewind starts a new execution, which schedules its steps in the turn its own start message begins.
		WorkflowOutboundMessage start = Assert.Single(rewound.WorkflowMessages);
		WorkflowMessage payload = (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(start.Payload, typeof(WorkflowMessage))!;
		WorkflowStoreCheckpoint rescheduled = await RunTurnAsync(definition, History(rewound), payload.Event).ConfigureAwait(true);

		AssertStep(rescheduled, WorkflowStepPriority.High);
	}

	// Replay compares steps by name, so a history written before the code set any option still matches.
	[Fact]
	public async Task AHistoryWithoutOptions_ReplaysWhenTheCodeNowSetsThem()
	{
		ScriptedWorkflow before = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		ScriptedWorkflow after = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { Limit = _limit, Priority = WorkflowStepPriority.Low }).ConfigureAwait(true));
		WorkflowStoreCheckpoint scheduled = await StartAsync(before).ConfigureAwait(true);

		WorkflowStoreCheckpoint completed = await RunTurnAsync(
			after,
			History(scheduled),
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" }).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, completed.State!.Status);
		Assert.Empty(completed.StepMessages);
	}

	[Theory]
	[InlineData("api", WorkflowStepPriority.Normal, null)]
	[InlineData(null, WorkflowStepPriority.High, null)]
	[InlineData(null, WorkflowStepPriority.Normal, KEY)]
	public async Task AStoreWithoutStepLimits_RefusesTheCheckpoint(string? limit, WorkflowStepPriority priority, string? key)
	{
		PlainStore store = new();
		WorkflowStoreBinding binding = new(store);
		StepScheduledRecord step = new() { EventId = 0, Name = "A", Limit = limit is null ? null : new WorkflowStepLimit(limit), Priority = priority, FairnessKey = key };

		_ = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => binding.CheckpointAsync(Request(step), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.False(store.CheckpointFor(Instance().InstanceId).IsCompleted);
	}

	[Fact]
	public async Task AStoreWithoutStepLimits_TakesAStepThatAsksForNone()
	{
		PlainStore store = new();
		WorkflowStoreBinding binding = new(store);

		await binding.CheckpointAsync(Request(new StepScheduledRecord { EventId = 0, Name = "A", Priority = WorkflowStepPriority.Normal }), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(store.CheckpointFor(Instance().InstanceId).IsCompleted);
	}

	// A poisoned workflow would be written as failed, and configuring the store is all that is wrong with this one.
	[Fact]
	public async Task ARefusedCheckpoint_DoesNotPoisonTheWorkflow()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { Limit = _limit }).ConfigureAwait(true));
		PlainStore store = new();
		store.EnqueueWorkflow(Claim(new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = Instance() }, dequeueCount: 100));

		WorkflowWorker worker = new(store) { CaptureLogs = false };
		await using (worker.ConfigureAwait(false))
		{
			worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
			await worker.StartAsync(cancellationToken).ConfigureAwait(true);
			await store.Abandoned.WaitAsync(_timeout, cancellationToken).ConfigureAwait(true);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		}

		Assert.False(store.CheckpointFor(Instance().InstanceId).IsCompleted);
	}

	private static WorkflowInstanceId Instance() => new() { InstanceId = "limited-1", ExecutionId = "limited-exec" };

	private static StepFailedRecord Failure()
		=> new() { EventId = -1, TaskScheduledId = 0, FailureDetails = new FailureDetails("System.InvalidOperationException", "boom", stackTrace: null, innerFailure: null, isNonRetriable: false) };

	private static WorkflowClaim Claim(WorkflowEvent arrived, int dequeueCount = 0) => new()
	{
		InstanceId = Instance().InstanceId,
		ExecutionId = Instance().ExecutionId!,
		ExecutionCreatedAt = _now,
		LockToken = "lock-1",
		LockedUntil = DateTime.UtcNow.AddMinutes(10),
		DequeueCount = dequeueCount,
		Messages = [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage { Event = arrived, Instance = Instance() })! }],
	};

	private static WorkflowCheckpointRequest Request(StepScheduledRecord step)
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = Instance() });

		return new WorkflowCheckpointRequest
		{
			WorkItem = new WorkflowWorkItem
			{
				InstanceId = Instance().InstanceId,
				ExecutionId = Instance().ExecutionId!,
				ExecutionCreatedAt = _now,
				LockToken = "lock-1",
				ReplayState = state,
				NewMessages = [],
			},
			ReplayState = state,
			StepMessages = [new WorkflowMessage { Event = step, Instance = Instance() }],
			TimerMessages = [],
			WorkflowMessages = [],
		};
	}

	private static Task<WorkflowStoreCheckpoint> StartAsync(WorkflowDefinition definition)
		=> RunTurnAsync(definition, [], new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = Instance() });

	private static async Task<WorkflowStoreCheckpoint> RunTurnAsync(WorkflowDefinition definition, IReadOnlyList<WorkflowEvent> history, WorkflowEvent arrived)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		LimitingStore store = new()
		{
			History = [.. history.Select((recorded, index) => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = JsonPayloadSerializer.Default.Serialize(recorded)! })],
		};
		store.EnqueueWorkflow(Claim(arrived));

		WorkflowWorker worker = new(store) { CaptureLogs = false };
		await using (worker.ConfigureAwait(false))
		{
			worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
			await worker.StartAsync(cancellationToken).ConfigureAwait(false);
			WorkflowStoreCheckpoint checkpoint = await store.CheckpointFor(Instance().InstanceId).WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);

			return checkpoint;
		}
	}

	// The step dispatcher reads the event in the message, replay reads the history and the store reads the message itself.
	private static void AssertStep(WorkflowStoreCheckpoint checkpoint, WorkflowStepPriority priority)
	{
		WorkflowOutboundMessage message = Assert.Single(checkpoint.StepMessages);
		Assert.Equal(_limit, message.Limit);
		Assert.Equal(priority, message.Priority);
		Assert.Equal(KEY, message.FairnessKey);

		WorkflowMessage payload = (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(message.Payload, typeof(WorkflowMessage))!;
		StepScheduledRecord[] recordings = [Assert.IsType<StepScheduledRecord>(payload.Event), Assert.Single(History(checkpoint).OfType<StepScheduledRecord>())];
		foreach (StepScheduledRecord recorded in recordings)
		{
			Assert.Equal(_limit, recorded.Limit);
			Assert.Equal(priority, recorded.Priority);
			Assert.Equal(KEY, recorded.FairnessKey);
		}
	}

	private static List<WorkflowEvent> History(WorkflowStoreCheckpoint checkpoint)
		=> [.. checkpoint.NewHistoryEvents.Select(envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)];

	/// <summary>A step with no arguments, called through a step client.</summary>
	private interface ICharge
	{
		/// <summary>Schedules the step.</summary>
		/// <returns>A <see cref="Task{TResult}"/> that returns the step's result.</returns>
		[Step(Name = "Charge", Version = "1")]
		Task<string> ChargeAsync();
	}

	private sealed class LimitingStore : ScriptedWorkflowStore, IWorkflowMessageTransport
	{
		public bool SupportsStepLimits => true;
	}

	// Leaves SupportsStepLimits at its default, as a provider written before limits does.
	private sealed class PlainStore : ScriptedWorkflowStore, IWorkflowMessageTransport
	{
		private readonly TaskCompletionSource _abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Abandoned => _abandoned.Task;

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		{
			_abandoned.TrySetResult();
			return Task.CompletedTask;
		}
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
