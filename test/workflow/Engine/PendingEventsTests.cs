// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves which events a checkpoint says a workflow is waiting for: the names of its unanswered receives, none once it
/// has finished, and nothing known when no turn of the published execution ran.
/// </summary>
/// <remarks>
/// Each turn runs through a real <see cref="WorkflowDispatcher"/> over exactly the history the one before checkpointed.
/// Publishing the names records no history and takes no task id, which the history assertions here hold it to.
/// </remarks>
public sealed class PendingEventsTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReceive_IsPublishedWhileItWaits_AndNoneOnceItIsAnswered()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string approval = await context.ReceiveEvent<string>("approve").ConfigureAwait(true);
			return await context.ScheduleStep<string>("Apply", null, approval).ConfigureAwait(true);
		});

		WorkflowCheckpointRequest waiting = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Equal(["approve"], waiting.PendingEvents);
		Assert.Equal(["approve"], (await PublishAsync(waiting).ConfigureAwait(true)).PendingEvents);
		Assert.Equal([typeof(TurnStartedRecord), typeof(ExecutionStartedRecord)], waiting.ReplayState.NewEvents.Select(static recorded => recorded.GetType()));
		Assert.Empty(waiting.StepMessages);
		Assert.Empty(waiting.TimerMessages);

		WorkflowCheckpointRequest answered = await RunAsync(NextTurn(waiting, new EventRaisedRecord { EventId = -1, Name = "approve", Input = "\"yes\"" }), definition).ConfigureAwait(true);

		AssertNone(answered.PendingEvents);
		AssertNone((await PublishAsync(answered).ConfigureAwait(true)).PendingEvents);
		Assert.Equal([typeof(TurnStartedRecord), typeof(EventRaisedRecord), typeof(StepScheduledRecord)], answered.ReplayState.NewEvents.Select(static recorded => recorded.GetType()));
		Assert.Equal(0, Assert.Single(answered.ReplayState.NewEvents.OfType<StepScheduledRecord>()).EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Receives_AreListedOncePerName_InNameOrder_UntilTheyTimeOut()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> rejection = context.ReceiveEvent<string>("reject", TimeSpan.FromHours(1));
			Task<string> first = context.ReceiveEvent<string>("approve");
			Task<string> second = context.ReceiveEvent<string>("APPROVE");
			string[] received = await Task.WhenAll(rejection, first, second).ConfigureAwait(true);
			return string.Concat(received);
		});

		WorkflowCheckpointRequest waiting = await RunAsync(Start(), definition).ConfigureAwait(true);
		Assert.Equal(["approve", "reject"], waiting.PendingEvents);

		TimerCreatedRecord limit = Assert.Single(waiting.ReplayState.NewEvents.OfType<TimerCreatedRecord>());
		WorkflowCheckpointRequest timedOut = await RunAsync(NextTurn(waiting, new TimerFiredRecord { EventId = -1, TimerId = limit.EventId, FireAt = limit.FireAt }), definition).ConfigureAwait(true);

		Assert.Equal(["approve"], timedOut.PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASuspendedExecution_StillReportsWhatItWaitsFor()
	{
		ScriptedWorkflowDefinition definition = Waiting();
		WorkflowCheckpointRequest waiting = await RunAsync(Start(), definition).ConfigureAwait(true);

		WorkflowCheckpointRequest suspended = await RunAsync(NextTurn(waiting, new ExecutionSuspendedRecord { EventId = -1, Reason = "paused" }), definition).ConfigureAwait(true);

		WorkflowSnapshot published = await PublishAsync(suspended).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Suspended, published.Status);
		Assert.Equal(["approve"], published.PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnExecutionFinishedWithAReceiveUnanswered_PublishesNone()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(context.CurrentUtcDateTime.AddHours(1));
			return await context.ReceiveEvent<string>("approve").ConfigureAwait(true);
		});
		WorkflowCheckpointRequest waiting = await RunAsync(Start(), definition).ConfigureAwait(true);
		TimerCreatedRecord deadline = Assert.Single(waiting.ReplayState.NewEvents.OfType<TimerCreatedRecord>());

		WorkflowCheckpointRequest expired = await RunAsync(NextTurn(waiting, new TimerFiredRecord { EventId = -1, TimerId = deadline.EventId, FireAt = deadline.FireAt }), definition).ConfigureAwait(true);

		WorkflowSnapshot published = await PublishAsync(expired).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, published.Status);
		AssertNone(published.PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_PublishesWhatTheNewExecutionWaitsFor()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("again");
				return null;
			}

			return await context.ReceiveEvent<string>("next").ConfigureAwait(true);
		});

		WorkflowCheckpointRequest continued = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, continued.NewExecution!.Reason);
		Assert.Equal(["next"], (await PublishAsync(continued).ConfigureAwait(true)).PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARewind_PublishesNothingKnown_ThoughItReplaysTheBodyToReadTheHistory()
	{
		int bodyRuns = 0;
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			bodyRuns++;
			Task<string> approval = context.ReceiveEvent<string>("approve");
			try
			{
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			string b = await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return b + await approval.ConfigureAwait(true);
		});
		WorkflowCheckpointRequest turn = await RunAsync(Start(), definition).ConfigureAwait(true);
		turn = await RunAsync(NextTurn(turn, new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" }), definition).ConfigureAwait(true);
		turn = await RunAsync(NextTurn(turn, new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"ok\"" }), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(turn, new StepFailedRecord { EventId = -1, TaskScheduledId = 2, Reason = "boom" }), definition).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);
		int runsBefore = bodyRuns;

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.Rewind, rewound.NewExecution!.Reason);
		Assert.True(bodyRuns > runsBefore, "The rewind was expected to replay the body.");
		Assert.Null(rewound.PendingEvents);
		Assert.Null((await PublishAsync(rewound).ConfigureAwait(true)).PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABodyAMiddlewareDidNotRun_PublishesNothingKnown()
	{
		WorkflowCheckpointRequest request = await RunAsync(Start(), Waiting(), static dispatcher => dispatcher.Use(static (_, _) => Task.CompletedTask)).ConfigureAwait(true);

		Assert.Null(request.PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PendingEventNames_LeavesOutAReceiveThatWasCanceled()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource canceled = new();
		_ = context.ReceiveEvent<string>("abandoned", null, canceled.Token);
		Task<string> waiting = context.ReceiveEvent<string>("waiting", null, TestContext.Current.CancellationToken);

		await canceled.CancelAsync().ConfigureAwait(true);

		Assert.Equal(["waiting"], context.PendingEventNames);
		Assert.False(waiting.IsCompleted);
	}

	/// <summary>A workflow that waits for one event.</summary>
	private static ScriptedWorkflowDefinition Waiting()
		=> new(async (context, _) => await context.ReceiveEvent<string>("approve").ConfigureAwait(true));

	private static void AssertNone(IReadOnlyList<string>? pendingEvents)
	{
		Assert.NotNull(pendingEvents);
		Assert.Empty(pendingEvents);
	}

	private static WorkflowWorkItem Start()
		=> new()
		{
			InstanceId = _instance.InstanceId,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = _instance }, Instance = _instance }],
		};

	/// <summary>Builds the work item a store hands out once <paramref name="previous"/> is checkpointed and <paramref name="delivered"/> arrives.</summary>
	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, WorkflowEvent delivered)
		=> new()
		{
			InstanceId = _instance.InstanceId,
			ReplayState = new WorkflowReplayState(previous.ReplayState.Events),
			NewMessages = [new WorkflowMessage { Event = delivered, Instance = new WorkflowInstanceId { InstanceId = _instance.InstanceId } }],
		};

	private static async Task<WorkflowCheckpointRequest> RunAsync(WorkflowWorkItem workItem, WorkflowDefinition definition, Action<WorkflowDispatcher>? configure = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		int served = 0;
		using WorkflowDispatcher dispatcher = new(
			"pending-events",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog);
		configure?.Invoke(dispatcher);

		await dispatcher.StartAsync(ct).ConfigureAwait(false);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(false);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(false);

		return result;
	}

	/// <summary>Writes a batch through the binding and returns the state the store is handed.</summary>
	private static async Task<WorkflowSnapshot> PublishAsync(WorkflowCheckpointRequest request)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new();

		await new WorkflowStoreBinding(store).CheckpointAsync(request, ct).ConfigureAwait(false);

		return (await store.CheckpointFor(request.WorkItem.InstanceId).WaitAsync(_assertionTimeout, ct).ConfigureAwait(false)).State!;
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
