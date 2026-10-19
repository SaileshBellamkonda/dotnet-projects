// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="ReplayWorkflowRunContext.ReceiveEvent{T}"/>'s per-name buffer/waiter design: FIFO delivery
/// on both sides, the zero/finite/unbounded timeout variants, external cancellation, that
/// <see cref="WorkflowDefinition.HandleExternalEvent"/> always fires independently of any waiter, that suspend/
/// resume and full replay reconstruct the same state, and that an outstanding receive never blocks an otherwise-
/// finished execution from completing.
/// </summary>
public sealed class ReceiveEventTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_EventAlreadyBuffered_ReturnsItImmediately()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"hello\"" }, skipCarryOverEvents: true, new RecordingDefinition());

		Task<string> receive = context.ReceiveEvent<string>("A", null, ct);

		Assert.True(receive.IsCompletedSuccessfully);
		Assert.Equal("hello", await receive.ConfigureAwait(true));
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_TwoEventsBufferedForSameName_ConsumedInFifoOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		RecordingDefinition definition = new();
		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"first\"" }, true, definition);
		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"second\"" }, true, definition);

		Task<string> first = context.ReceiveEvent<string>("A", null, ct);
		Task<string> second = context.ReceiveEvent<string>("A", null, ct);

		Assert.Equal("first", await first.ConfigureAwait(true));
		Assert.Equal("second", await second.ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_NoBufferedEvent_ResolvesOnceTheEventArrives()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Task<string> receive = context.ReceiveEvent<string>("A", null, ct);
		Assert.False(receive.IsCompleted);

		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"hello\"" }, true, new RecordingDefinition());

		Assert.True(receive.IsCompletedSuccessfully);
		Assert.Equal("hello", await receive.ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_TwoWaitersSameName_OldestWaiterConsumesFirst()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Task<string> first = context.ReceiveEvent<string>("A", null, ct);
		Task<string> second = context.ReceiveEvent<string>("A", null, ct);

		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"one\"" }, true, new RecordingDefinition());

		Assert.True(first.IsCompletedSuccessfully);
		Assert.False(second.IsCompleted);
		Assert.Equal("one", await first.ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_NameMatchIsCaseInsensitive()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "MyEvent", Input = "\"x\"" }, true, new RecordingDefinition());

		Task<string> receive = context.ReceiveEvent<string>("myevent", null, ct);

		Assert.True(receive.IsCompletedSuccessfully);
		Assert.Equal("x", await receive.ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_DifferentNames_DoNotInterfere()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		Task<string> waitingForA = context.ReceiveEvent<string>("A", null, TestContext.Current.CancellationToken);

		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "B", Input = "\"b-value\"" }, true, new RecordingDefinition());

		Assert.False(waitingForA.IsCompleted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_NullName_Throws()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Assert.Throws<ArgumentNullException>(() =>
		{
			_ = context.ReceiveEvent<string>(null!, null, TestContext.Current.CancellationToken);
		});
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_WhitespaceName_Throws(string name)
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Assert.Throws<ArgumentException>(() =>
		{
			_ = context.ReceiveEvent<string>(name, null, TestContext.Current.CancellationToken);
		});
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_NegativeTimeout_Throws()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Assert.Throws<ArgumentOutOfRangeException>(() =>
		{
			_ = context.ReceiveEvent<string>("A", TimeSpan.FromSeconds(-1), TestContext.Current.CancellationToken);
		});
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_ZeroTimeoutWithNoBufferedEvent_ThrowsImmediately_AndCreatesNoTimer()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Task<string> receive = context.ReceiveEvent<string>("A", TimeSpan.Zero, TestContext.Current.CancellationToken);

		Assert.True(receive.IsFaulted);
		Assert.IsType<EventReceiveTimeoutException>(receive.Exception!.InnerException);
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEvent_FiniteTimeout_EventArrivesFirst_CancelsTheTimer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Task<string> receive = context.ReceiveEvent<string>("A", TimeSpan.FromMinutes(5), ct);
		Assert.IsType<CreateTimerAction>(Assert.Single(context.PendingActions));

		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"x\"" }, true, new RecordingDefinition());

		Assert.True(receive.IsCompletedSuccessfully);
		Assert.Equal("x", await receive.ConfigureAwait(true));
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_FiniteTimeout_TimerFiresFirst_ThrowsEventReceiveTimeoutException()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		Task<string> receive = context.ReceiveEvent<string>("A", TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
		CreateTimerAction timerAction = Assert.IsType<CreateTimerAction>(Assert.Single(context.PendingActions));
		Assert.Equal("A", timerAction.EventName);

		context.HandleTimerCreatedEvent(new TimerCreatedRecord { EventId = timerAction.Id, FireAt = timerAction.FireAt, EventName = "A" });
		context.HandleTimerFiredEvent(new TimerFiredRecord { EventId = -1, TimerId = timerAction.Id, FireAt = timerAction.FireAt });

		Assert.True(receive.IsFaulted);
		Assert.IsType<EventReceiveTimeoutException>(receive.Exception!.InnerException);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_CancellationTokenCanceled_ThrowsOperationCanceled()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource cts = new();

		Task<string> receive = context.ReceiveEvent<string>("A", null, cts.Token);
		cts.Cancel();

		Assert.True(receive.IsCanceled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReceiveEvent_CancellationTokenCanceled_WithATimeoutPending_AlsoWithdrawsTheTimer()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource cts = new();

		Task<string> receive = context.ReceiveEvent<string>("A", TimeSpan.FromMinutes(5), cts.Token);
		Assert.Single(context.PendingActions);

		cts.Cancel();

		Assert.True(receive.IsCanceled);
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HandleEventRaisedEvent_AlwaysDeliversToHandleExternalEvent_EvenWhenAWaiterConsumesIt()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		RecordingDefinition definition = new();
		Task<string> receive = context.ReceiveEvent<string>("A", null, TestContext.Current.CancellationToken);

		context.HandleEventRaisedEvent(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"x\"" }, true, definition);

		Assert.True(receive.IsCompletedSuccessfully);
		Assert.Contains(definition.HandledEvents, e => e.Name == "A" && e.Input == "\"x\"");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_LosingSideOfAnAuthorLevelWhenAny_DoesNotBlockCompletion()
	{
		// Only "A" ever arrives. Without AbandonOutstandingReceives, "B"'s own internal timeout timer would stay
		// an open task forever and this execution could never checkpoint as Completed.
		WorkflowReplayState state = StartedState(new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"a-value\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> receiveA = context.ReceiveEvent<string>("A", TimeSpan.FromMinutes(5));
			Task<string> receiveB = context.ReceiveEvent<string>("B", TimeSpan.FromMinutes(5));
			Task winner = await Task.WhenAny(receiveA, receiveB).ConfigureAwait(true);
			return winner == receiveA ? await receiveA.ConfigureAwait(true) : await receiveB.ConfigureAwait(true);
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal("a-value", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_EventArrivesWhileSuspended_ReceiveResolvesAfterResuming()
	{
		WorkflowReplayState state = StartedState(
			new ExecutionSuspendedRecord { EventId = -1 },
			// Arrives while suspended -- must be buffered by the suspension queue, not delivered to any receive,
			// until ExecutionResumed replays it.
			new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"a-value\"" },
			new ExecutionResumedRecord { EventId = -1 });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
			await context.ReceiveEvent<string>("A").ConfigureAwait(true));

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal("a-value", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_EventArrivesBeforeReceiveEventIsReached_IsBufferedThenConsumed()
	{
		// "A" arrives while the body is still awaiting an unrelated step -- before it has ever called ReceiveEvent
		// -- proving the buffer, not just direct dispatch to an already-registered waiter, is what makes this
		// deterministic on replay.
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "Setup" },
			new EventRaisedRecord { EventId = -1, Name = "A", Input = "\"buffered-value\"" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"setup-done\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Setup", null).ConfigureAwait(true);
			return await context.ReceiveEvent<string>("A").ConfigureAwait(true);
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal("buffered-value", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewByDefault_DropsBufferedUnreceivedEvents()
	{
		// "Unrelated" arrives while the body awaits Setup -- before ContinueAsNew is ever called -- so it lands in
		// the buffer, not the existing same-turn carryover path. carryUnreceivedEvents defaults to false, so it
		// must not survive into the next generation.
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "Setup" },
			new EventRaisedRecord { EventId = -1, Name = "Unrelated", Input = "\"x\"" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"setup-done\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Setup", null).ConfigureAwait(true);
			context.ContinueAsNew("next");
			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.ContinuedAsNew, completion.Status);
		Assert.Empty(completion.CarryoverEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewWithCarryUnreceivedEvents_CarriesBufferedEventsOver()
	{
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "Setup" },
			new EventRaisedRecord { EventId = -1, Name = "Unrelated", Input = "\"x\"" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"setup-done\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Setup", null).ConfigureAwait(true);
			context.ContinueAsNew("next", carryUnreceivedEvents: true);
			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		EventRaisedRecord carried = Assert.IsType<EventRaisedRecord>(Assert.Single(completion.CarryoverEvents));
		Assert.Equal("Unrelated", carried.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ContinueAsNewWithCarryUnreceivedEventsFalse_AnEventArrivingLaterInTheSameBatchStillCarriesOver()
	{
		// "Unrelated" arrives AFTER the StepCompleted that triggers ContinueAsNew this time (unlike the buffered
		// case above, where it arrives before) -- carryUnreceivedEvents only drains what was already buffered
		// BEFORE ContinueAsNew was called. An event processed later in the same batch always carries over into
		// the next generation regardless of the flag.
		WorkflowReplayState state = StartedState(
			new StepScheduledRecord { EventId = 0, Name = "Setup" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"setup-done\"" },
			new EventRaisedRecord { EventId = -1, Name = "Unrelated", Input = "\"x\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Setup", null).ConfigureAwait(true);
			context.ContinueAsNew("next", carryUnreceivedEvents: false);
			return "done";
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		EventRaisedRecord carried = Assert.IsType<EventRaisedRecord>(Assert.Single(completion.CarryoverEvents));
		Assert.Equal("Unrelated", carried.Name);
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

	private sealed class RecordingDefinition : WorkflowDefinition
	{
		public List<(string Name, string? Input)> HandledEvents { get; } = [];

		public override Task<string?> Execute(WorkflowRunContext context, string? input) => throw new NotSupportedException();

		public override void HandleExternalEvent(WorkflowRunContext context, string name, string? input)
			=> HandledEvents.Add((name, input));
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
