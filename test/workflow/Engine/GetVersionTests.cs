// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="ReplayWorkflowRunContext.GetVersion"/>: a first evaluation pins and records a value that
/// every later call — this turn or any future replay — returns unchanged regardless of the default it is called
/// with, independent keys are tracked independently, and pinned values carry across a <c>ContinueAsNew</c> only
/// when the caller opts in, where the next generation sees them from its first turn. Also proves that a replay gives
/// everything scheduled after the call the task id history recorded for it, both for histories that say whether the
/// call took an id and for older ones that do not.
/// </summary>
public sealed class GetVersionTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };
	private static readonly DateTime _fireAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetVersion_FirstEvaluation_PinsAndRecordsTheDefault()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		string result = context.GetVersion("feature-x", "v2");

		Assert.Equal("v2", result);
		RecordVersionAction action = Assert.IsType<RecordVersionAction>(Assert.Single(context.PendingActions));
		Assert.Equal("feature-x", action.VersionKey);
		Assert.Equal("v2", action.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetVersion_CalledAgainInTheSameTurn_ReturnsThePinnedValueAndIgnoresTheNewDefault()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		string first = context.GetVersion("feature-x", "v2");
		string second = context.GetVersion("feature-x", "v3");

		Assert.Equal("v2", first);
		Assert.Equal("v2", second);
		Assert.Single(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetVersion_IndependentKeys_AreTrackedIndependently()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		string a = context.GetVersion("feature-a", "1");
		string b = context.GetVersion("feature-b", "2");

		Assert.Equal("1", a);
		Assert.Equal("2", b);
		Assert.Equal(2, context.PendingActions.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayingAPinnedVersion_ReturnsTheOriginallyRecordedValueRegardlessOfANewDefault()
	{
		WorkflowReplayState state = StartedState(new VersionRecordedRecord { EventId = -1, VersionKey = "feature-x", Value = "v1" });

		string? observed = null;
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			observed = context.GetVersion("feature-x", "v3");
			return Task.FromResult<string?>("done");
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		Assert.Equal("v1", observed);

		// Already pinned before this execution's body ever ran -- replaying it records nothing new.
		Assert.DoesNotContain(actions, action => action is RecordVersionAction);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewByDefault_DoesNotCarryThePinnedVersionOver()
	{
		WorkflowReplayState state = StartedState();

		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.GetVersion("feature-x", "v1");
			context.ContinueAsNew("next");
			return Task.FromResult<string?>("done");
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions, action => action is CompleteWorkflowAction));
		Assert.DoesNotContain(completion.CarryoverEvents, e => e is VersionRecordedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewWithCarryVersions_CarriesThePinnedVersionOver()
	{
		WorkflowReplayState state = StartedState();

		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.GetVersion("feature-x", "v1");
			context.ContinueAsNew("next", carryVersions: true);
			return Task.FromResult<string?>("done");
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions, action => action is CompleteWorkflowAction));
		VersionRecordedRecord carried = Assert.IsType<VersionRecordedRecord>(Assert.Single(completion.CarryoverEvents));
		Assert.Equal("feature-x", carried.VersionKey);
		Assert.Equal("v1", carried.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayingARecordedVersionFollowedByAStep_ReplaysWithoutNonDeterminism()
	{
		// As persisted by a turn that pinned a version and then scheduled a step: the version took task id 0, so the
		// step sits at id 1, and a replay has to skip id 0 to find it there.
		WorkflowReplayState state = StartedState(
			new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v1" },
			new StepScheduledRecord { EventId = 1, Name = "A" });
		state.AddEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"a\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.GetVersion("feature-x", "v2");
			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		CompleteWorkflowAction completion = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Single(actions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_VersionThenStep_TheNextTurnReplaysTheStoredHistory()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.GetVersion("feature-x", "v1");
			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});

		WorkflowCheckpointRequest first = await DispatchAsync(definition, new WorkflowReplayState(), StartedMessage(), ct).ConfigureAwait(true);

		// Through the serializer and back, as a store would hand the history to the next turn.
		WorkflowReplayState stored = new(first.ReplayState.NewEvents.Select(RoundTrip));
		int stepId = Assert.Single(first.ReplayState.NewEvents.OfType<StepScheduledRecord>()).EventId;
		WorkflowCheckpointRequest second = await DispatchAsync(definition, stored, new StepCompletedRecord { EventId = -1, TaskScheduledId = stepId, Result = "\"a\"" }, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(second.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.True(Assert.Single(stored.PastEvents.OfType<VersionRecordedRecord>()).ConsumesTaskId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_PinnedFirstCall_TakesOneTaskIdAndARepeatCallTakesNone()
	{
		// The pinning turn scheduled nothing, so only the record itself says that the call took a task id.
		WorkflowReplayState state = StartedState(new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v1", ConsumesTaskId = true });

		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.GetVersion("feature-x", "v2");
			context.GetVersion("feature-x", "v2");
			context.SendEvent("other", "ping", null);
			return Task.FromResult<string?>("done");
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		Assert.Equal(1, Assert.Single(actions.OfType<SendEventAction>()).Id);
		Assert.DoesNotContain(actions, action => action is RecordVersionAction);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_VersionWhoseTaskIdALaterStepReused_LeavesItReused(bool consumesTaskId)
	{
		// The pinning turn only waited for an event, and a replay that skips the version's task id ran the next turn,
		// so the step there reused id 0. Such a history has to keep replaying, whether the record is one persisted
		// before it could say that it took the id, or one that says so and was then replayed by an older worker.
		WorkflowReplayState state = StartedState(
			new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v1", ConsumesTaskId = consumesTaskId },
			new TurnStartedRecord { EventId = -1 },
			new EventRaisedRecord { EventId = -1, Name = "go" },
			new StepScheduledRecord { EventId = 0, Name = "A" });
		state.AddEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.GetVersion("feature-x", "v2");
			await context.ReceiveEvent<string>("go").ConfigureAwait(true);
			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		Assert.Equal(WorkflowStatus.Completed, Assert.Single(actions.OfType<CompleteWorkflowAction>()).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_UnmarkedVersionWhoseTaskIdHistoryReused_LeavesItReused()
	{
		// A replay that skipped id 0 can survive a pinning turn that did schedule something: the record at id 1 is
		// excused by the timer canceled in the same turn, and the next turn records the kept timer again, at id 0.
		WorkflowReplayState state = StartedState(
			new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v1" },
			new TimerCreatedRecord { EventId = 1, FireAt = _fireAt },
			new TurnStartedRecord { EventId = -1 },
			new TimerCreatedRecord { EventId = 0, FireAt = _fireAt });
		state.AddEvent(new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = _fireAt });

		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			context.GetVersion("feature-x", "v2");
			Task<bool> kept = context.CreateTimer(_fireAt, true);
			_ = context.CreateTimer(_fireAt, true, new CancellationToken(canceled: true));
			await kept.ConfigureAwait(true);
			return "done";
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		Assert.Equal(WorkflowStatus.Completed, Assert.Single(actions.OfType<CompleteWorkflowAction>()).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_ContinueAsNewWithCarryVersions_TheNextGenerationSeesTheCarriedValue()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			// The default differs between the generations, as it does when new code is deployed between them.
			string version = context.GetVersion("feature-x", input is null ? "v1" : "v2");
			if (input is null)
			{
				context.ContinueAsNew("next", carryVersions: true);
			}

			return Task.FromResult<string?>(version);
		});

		WorkflowCheckpointRequest request = await DispatchAsync(definition, new WorkflowReplayState(), StartedMessage(), ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		ExecutionCompletedRecord completed = Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal("v1", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_ContinueAsNewWithCarryVersions_TheCarriedKeyTakesNoTaskIdInTheNextGeneration()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			string version = context.GetVersion("feature-x", input is null ? "v1" : "v2");
			if (input is null)
			{
				context.ContinueAsNew("next", carryVersions: true);
				return version;
			}

			return version + await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});

		WorkflowCheckpointRequest first = await DispatchAsync(definition, new WorkflowReplayState(), StartedMessage(), ct).ConfigureAwait(true);

		Assert.NotNull(first.NewExecution);
		IReadOnlyList<WorkflowEvent> seedEvents = first.NewExecution.SeedState.NewEvents;
		Assert.Single(seedEvents.OfType<VersionRecordedRecord>());
		Assert.Equal(0, Assert.Single(seedEvents.OfType<StepScheduledRecord>()).EventId);

		WorkflowReplayState stored = new(seedEvents.Select(RoundTrip));
		WorkflowCheckpointRequest second = await DispatchAsync(definition, stored, new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" }, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(second.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("v1a", completed.Result);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_HistoryThatPinnedACarriedKeyAgain_KeepsTheLaterValueAndItsTaskId(bool consumesTaskId)
	{
		// As persisted by a generation whose first turn did not see the carried value: it pinned the key again, which
		// took id 0, and scheduled the step at id 1.
		WorkflowReplayState state = StartedState(
			new VersionRecordedRecord { EventId = -1, VersionKey = "feature-x", Value = "v1" },
			new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v2", ConsumesTaskId = consumesTaskId },
			new StepScheduledRecord { EventId = 1, Name = "A" });
		state.AddEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"a\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string version = context.GetVersion("feature-x", "v3");
			return version + await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		CompleteWorkflowAction completion = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal("v2a", completion.Result);
	}

	private static ExecutionStartedRecord StartedMessage() => new() { EventId = -1, Name = "TestWorkflow", Instance = _instance };

	private static WorkflowEvent RoundTrip(WorkflowEvent workflowEvent)
	{
		string payload = JsonPayloadSerializer.Default.Serialize(workflowEvent)!;
		return (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(payload, typeof(WorkflowEvent))!;
	}

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowDefinition definition, WorkflowReplayState history, WorkflowEvent message, CancellationToken cancellationToken)
	{
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));

		WorkflowWorkItem? workItem = new()
		{
			InstanceId = _instance.InstanceId,
			ReplayState = history,
			NewMessages = [new WorkflowMessage { Event = message, Instance = history.Instance ?? _instance }],
		};
		TaskCompletionSource<WorkflowCheckpointRequest> checkpoint = new(TaskCreationOptions.RunContinuationsAsynchronously);

		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref workItem, null)),
			request =>
			{
				checkpoint.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog);

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
		WorkflowCheckpointRequest result = await checkpoint.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);

		return result;
	}

	private static WorkflowReplayState StartedState(params WorkflowEvent[] additionalPastEvents)
	{
		List<WorkflowEvent> events =
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance },
			.. additionalPastEvents,
		];

		return new WorkflowReplayState(events);
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
