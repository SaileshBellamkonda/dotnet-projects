// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowReplayExecutor"/>/<see cref="ReplayWorkflowRunContext"/>'s determinism-critical replay
/// mechanics: the TCS/action-map bookkeeping that makes replay produce only genuinely-new actions,
/// non-determinism detection that never escapes <see cref="WorkflowReplayExecutor.Execute"/>, continue-as-new's
/// single-completion-action guarantee, the sub-workflow auto-id fallback, suspend/resume buffering, and
/// external-event delivery.
/// </summary>
public sealed class WorkflowReplayExecutorTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "golden-instance", ExecutionId = "golden-execution" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HandleStepCompletedEvent_ResumesTheBodyInline_SoTheNextScheduleIsVisibleImmediately()
	{
		// The sharpest unit-level proof of the whole design: SetResult (no RunContinuationsAsynchronously) must
		// resume the awaiting body synchronously, on the calling thread, before HandleStepCompletedEvent returns.
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = RunTwoSequentialSteps(context);
		// "A" (task id 0) is now pending; the body is suspended awaiting it.
		Assert.DoesNotContain(context.PendingActions, action => action is ScheduleStepAction { Name: "B" });

		context.HandleStepCompletedEvent(new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"a-result\"" });

		// Immediately after SetResult, above — no thread hop, no continuation left pending — the body has already
		// resumed and scheduled "B".
		Assert.Contains(context.PendingActions, action => action is ScheduleStepAction { Name: "B" });

		static async Task RunTwoSequentialSteps(WorkflowRunContext context)
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSequentialSteps_EmitsExactlyOneNewActionForTheSecond()
	{
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"a\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(actions));
		Assert.Equal("B", action.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayedStepScheduledWithNoMatchingAction_CompletesWithFailedStatus_WithoutThrowing()
	{
		WorkflowReplayState state = StartedState(new StepScheduledRecord { EventId = 0, Name = "OldStep" });

		// Current code no longer schedules anything at all — the workflow body just returns immediately.
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));
		WorkflowReplayExecutor executor = new(state, definition);

		// The call itself must not throw — NonDeterministicWorkflowException is caught internally.
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.NotNull(completion.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayedStepNameMismatch_CompletesWithFailedStatus()
	{
		WorkflowReplayState state = StartedState(new StepScheduledRecord { EventId = 0, Name = "OriginalStep" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("DifferentStep", null).ConfigureAwait(true);
			return "unreached";
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(actions.Single(a => a is CompleteWorkflowAction));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);

		// The mismatch is detected before the stale ScheduleStepAction
		// is removed from the pending-actions map, so it survives alongside the failure completion action.
		Assert.Equal(2, actions.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewThenReturn_EmitsExactlyOneCompletionAction()
	{
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.ContinueAsNew("next-input");
			return Task.FromResult<string?>("ignored-return-value");
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.ContinuedAsNew, completion.Status);
		Assert.Equal("\"next-input\"", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewThenThrow_CompletesAsFailedNotContinuedAsNew()
	{
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.ContinueAsNew("next-input");
			return Task.FromException<string?>(new InvalidOperationException("boom"));
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_UnhandledStepFailure_ReusesTheStepFailedExceptionsFailureDetails()
	{
		// Qualified: the test project sees both the first-party Model type and the package's same-named type.
		FailureDetails originalFailure = new("System.InvalidOperationException", "step boom");
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepFailedRecord { EventId = 1, TaskScheduledId = 0, Reason = "step boom", FailureDetails = originalFailure });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return "unreached";
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);

		// Reused by reference, not re-wrapped via FailureDetails.FromException — re-wrapping would flatten the
		// step's own type/stack trace into the exception's message, losing the InnerFailure chain.
		Assert.Same(originalFailure, completion.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_BodyAwaitsCanceledTimerUnobserved_FailsWithCanceledCategory()
	{
		// A directly-Canceled task (IsCanceled, not IsFaulted) is what an unobserved awaited-but-canceled timer or
		// step produces -- distinct from a caught-and-rethrown OperationCanceledException, which instead faults the
		// task. Both must fail the workflow, never propagate out of Execute() to become a poison retry loop.
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromCanceled<string?>(new CancellationToken(canceled: true)));

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(FailureCategory.Canceled, completion.FailureDetails?.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_NonAsyncDefinitionFaultedWithOce_Fails()
	{
		// A non-async WorkflowDefinition.Execute override can return an already-Faulted task wrapping an
		// OperationCanceledException directly, never a bare Canceled task -- the other shape a canceled body can
		// take, and the one the removed rethrow used to let escape uncaught.
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromException<string?>(new OperationCanceledException("canceled by token")));

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(FailureCategory.Canceled, completion.FailureDetails?.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replay_LegacyHistoryWithSameTurnCanceledTimer_StaysDeterministic()
	{
		// Models an instance whose history predates the same-turn-cancellation withdrawal: a genuine
		// TimerCreatedRecord is on record for task id 0, even though CreateTimer today would withdraw the action
		// before ever emitting one for an already-canceled token. HandleTimerCreatedEvent must tolerate the
		// resulting mismatch rather than throwing NonDeterministicWorkflowException.
		WorkflowReplayState state = StartedState(new TimerCreatedRecord { EventId = 0, FireAt = DateTime.UtcNow.AddMinutes(5) });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.CreateTimer(DateTime.UtcNow.AddMinutes(5), "ignored", new CancellationToken(canceled: true)).ConfigureAwait(true);
			}
			catch (OperationCanceledException)
			{
				// Expected: the token was already canceled. Handled here, not left to fail the turn, so this test
				// stays isolated from Execute_NonAsyncDefinitionFaultedWithOce_Fails' own coverage of that path.
			}

			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateTimer_CanceledInSameTurn_EmitsNoTimerAction()
	{
		// The token is already canceled, so CancellationToken.Register invokes the cancel callback synchronously,
		// inline, before CreateTimer ever returns its action to the caller -- the action must never reach
		// PendingActions at all, so it can never be translated into a real durable timer or history row.
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateTimer(DateTime.UtcNow.AddMinutes(5), "ignored", new CancellationToken(canceled: true));

		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateTimer_CanceledInLaterTurn_KeepsRecordedTimer()
	{
		// Once HandleTimerCreatedEvent has already confirmed the action (as a prior turn's checkpoint would have),
		// the action is gone from PendingActions -- a cancellation arriving only after that point has nothing left
		// to withdraw and must not mark the id as a legacy same-turn cancellation. Proven by replaying the same
		// TimerCreatedRecord id a second time afterward: a genuine duplicate must still be reported as
		// non-deterministic, which it would not be if the earlier cancellation had wrongly suppressed it.
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource cts = new();

		_ = context.CreateTimer(DateTime.UtcNow.AddMinutes(5), "ignored", cts.Token);
		context.HandleTimerCreatedEvent(new TimerCreatedRecord { EventId = 0, FireAt = DateTime.UtcNow.AddMinutes(5) });
		Assert.Empty(context.PendingActions);

		cts.Cancel();
		Assert.Empty(context.PendingActions);

		Assert.Throws<NonDeterministicWorkflowException>(
			() => context.HandleTimerCreatedEvent(new TimerCreatedRecord { EventId = 0, FireAt = DateTime.UtcNow.AddMinutes(5) }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HandleTimerCreatedEvent_EventNameDiffersFromThePendingAction_ThrowsNonDeterministic()
	{
		// A previous execution's history recorded a timer racing "A"; the current replay produced one racing "B"
		// at the same sequence -- the same class of bug NonDeterministicWorkflowException exists to catch, here
		// specific to a receive's own timeout timer having been silently repurposed.
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateTimer(DateTime.UtcNow.AddMinutes(5), "ignored", CancellationToken.None);

		Assert.Throws<NonDeterministicWorkflowException>(
			() => context.HandleTimerCreatedEvent(new TimerCreatedRecord { EventId = 0, FireAt = DateTime.UtcNow.AddMinutes(5), EventName = "A" }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsAwaitedWithWhenAll_ScheduleBothInOneTurn()
	{
		// Task.WhenAll must observe both CreateSubWorkflow calls before suspending -- neither await inside
		// Task.WhenAll's argument list may block scheduling the one after it, or a fan-out of sibling sub-workflows
		// would serialize one turn at a time instead of starting together.
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.CreateSubWorkflow<string>("ChildA", null, null, null);
			Task<string> b = context.CreateSubWorkflow<string>("ChildB", null, null, null);
			string[] results = await Task.WhenAll(a, b).ConfigureAwait(true);
			return string.Join(",", results);
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		Assert.Equal(2, actions.Count);
		CreateSubWorkflowAction first = Assert.IsType<CreateSubWorkflowAction>(actions[0]);
		CreateSubWorkflowAction second = Assert.IsType<CreateSubWorkflowAction>(actions[1]);
		Assert.Equal("ChildA", first.Name);
		Assert.Equal("ChildB", second.Name);
		Assert.NotEqual(first.InstanceId, second.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsAwaitedWithWhenAll_JoinsBothResultsInOrderOnceHistoryHasBothCompletions()
	{
		WorkflowReplayState state = StartedState(
			new SubWorkflowCreatedRecord { EventId = 0, Name = "ChildA" },
			new SubWorkflowCreatedRecord { EventId = 1, Name = "ChildB" },
			new SubWorkflowCompletedRecord { EventId = 2, TaskScheduledId = 1, Result = "\"b-result\"" },
			new SubWorkflowCompletedRecord { EventId = 3, TaskScheduledId = 0, Result = "\"a-result\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.CreateSubWorkflow<string>("ChildA", null, null, null);
			Task<string> b = context.CreateSubWorkflow<string>("ChildB", null, null, null);
			string[] results = await Task.WhenAll(a, b).ConfigureAwait(true);
			return string.Join(",", results);
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		// Task.WhenAll preserves the caller's own array order (a, b) regardless of which child's completion the
		// history lists first -- the out-of-order completions above (b's before a's) prove that.
		Assert.Equal("a-result,b-result", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithNoInstanceId_AutoGeneratesFromExecutionId()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.Equal("golden-execution:0", action.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_WithNoInstanceIdAndNoExecutionId_ThrowsInvalidOperationException()
	{
		ReplayWorkflowRunContext context = new(
			new WorkflowInstanceId { InstanceId = "parent" },
			new JsonPayloadSerializer());

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => context.CreateSubWorkflow<string>("Child", null, null, null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_RestoresThePriorSynchronizationContext_EvenWhenTheBodyThrows()
	{
		SynchronizationContext sentinel = new();
		SynchronizationContext.SetSynchronizationContext(sentinel);
		try
		{
			WorkflowReplayState state = StartedState();
			ScriptedWorkflowDefinition definition = new(
				(_, _) => Task.FromException<string?>(new InvalidOperationException("boom")));
			WorkflowReplayExecutor executor = new(state, definition);

			executor.Execute();

			Assert.Same(sentinel, SynchronizationContext.Current);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(null);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_SuspendThenResume_ReplaysBufferedEventsAfterResuming()
	{
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new ExecutionSuspendedRecord { EventId = -1 },
			// Arrives while suspended — must be buffered, not processed, until ExecutionResumed.
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"a\"" },
			new ExecutionResumedRecord { EventId = -1 });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(actions));
		Assert.Equal("B", action.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_EventRaisedWithNoPendingContinueAsNew_DeliversToHandleExternalEvent()
	{
		WorkflowReplayState state = StartedState(new EventRaisedRecord { EventId = -1, Name = "ApprovalGranted", Input = "\"yes\"" });
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("waiting"));

		WorkflowReplayExecutor executor = new(state, definition);
		executor.Execute();

		Assert.Contains(definition.HandledEvents, e => e.Name == "ApprovalGranted" && e.Input == "\"yes\"");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_EventRaisedWithPendingContinueAsNew_BuffersIntoCarryoverEvents()
	{
		WorkflowReplayState state = StartedState(new EventRaisedRecord { EventId = -1, Name = "Late", Input = "\"x\"" });
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.ContinueAsNew("next");
			return Task.FromResult<string?>("done");
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.ContinuedAsNew, completion.Status);
		WorkflowEvent carriedOver = Assert.Single(completion.CarryoverEvents);
		Assert.IsType<EventRaisedRecord>(carriedOver);
		Assert.Empty(definition.HandledEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithoutOptions_AsksForAHiddenInstance()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.True(action.IsHidden);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithOptions_AsksForTheVisibilityTheyState(bool isHidden)
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null, new SubWorkflowOptions { IsHidden = isHidden });

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.Equal(isHidden, action.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsInOneTurn_KeepTheirOwnVisibility()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> visible = context.CreateSubWorkflow<string>("Visible", null, null, null, new SubWorkflowOptions { IsHidden = false });
			Task<string> hidden = context.CreateSubWorkflow<string>("Hidden", null, null, null);
			await Task.WhenAll(visible, hidden).ConfigureAwait(true);
			return "unreached";
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(StartedState(), definition).Execute();

		Assert.Equal(
			[("Visible", false), ("Hidden", true)],
			actions.Cast<CreateSubWorkflowAction>().Select(action => (action.Name, action.IsHidden)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayedSubWorkflowRecordedWithoutTheFlag_Completes()
	{
		// The record says visible, as one written before the flag existed does; the call now asks for hidden.
		WorkflowReplayState state = StartedState(
			new SubWorkflowCreatedRecord { EventId = 0, Name = "Child" },
			new SubWorkflowCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"child-result\"" });
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.CreateSubWorkflow<string>("Child", null, null, null).ConfigureAwait(true));

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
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
		public List<(string Name, string? Input)> HandledEvents { get; } = [];

		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);

		public override void HandleExternalEvent(WorkflowRunContext context, string name, string? input)
			=> HandledEvents.Add((name, input));
	}
}
