// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowStoreBinding"/>'s translation between the engine's in-memory types and the store SPI.
/// </summary>
/// <remarks>
/// Almost every field this layer produces is <em>derived</em>
/// rather than passed through. Each derivation gets its own test, because a wrong one does not fail loudly — it
/// produces a checkpoint the store accepts and silently mis-applies. The three that fail most quietly are called
/// out where they are tested: the consumed-message set, the lock-expiry write-back, and the fetch/process backoff.
/// </remarks>
public sealed partial class WorkflowStoreBindingTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static readonly DateTime _now = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullStore_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowStoreBinding(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowAsync_WritesTheNewExpiryBackOntoTheWorkItem()
	{
		// Fails quietly if wrong. The renewal loop re-reads LockedUntilUtc every iteration to compute its next
		// delay; without the write-back it recomputes the same delay against a stale expiry forever.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { RenewedUntil = _now.AddMinutes(10) };
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", ["m-1"]);
		await binding.RenewWorkflowAsync(item, ct).ConfigureAwait(true);

		Assert.Equal(_now.AddMinutes(10), item.LockedUntilUtc);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RespondToStepAsync_AddressesTheResponseBackToTheSchedulingInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		StepWorkItem item = new()
		{
			Id = "msg-1",
			LockedUntilUtc = _now.AddMinutes(1),
			LockToken = "tok-1",
			Message = Message(new StepScheduledRecord { EventId = 7, Name = "Charge" }, "inst-1", "exec-1"),
		};

		await binding.RespondToStepAsync(item, new StepCompletedRecord { EventId = -1, TaskScheduledId = 7, Result = "\"ok\"" }, ct).ConfigureAwait(true);

		StepCompletion completion = store.Completions.Single();
		Assert.Equal("msg-1", completion.MessageId);
		Assert.Equal("tok-1", completion.LockToken);
		Assert.Equal("inst-1", completion.Response.TargetInstanceId);

		// The dispatcher hands over a bare event; the addressed envelope is this layer's job to build.
		WorkflowMessage response = (WorkflowMessage)_serializer.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!;
		Assert.IsType<StepCompletedRecord>(response.Event);
		Assert.Equal("inst-1", response.Instance.InstanceId);
	}

	[Theory]
	[InlineData(typeof(WorkflowStoreConfigurationException), 0)]
	[InlineData(typeof(LeaseLostException), 0)]
	[InlineData(typeof(TransientWorkflowStoreException), 5)]
	[InlineData(typeof(InvalidOperationException), 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFetchBackoffSeconds_OnlyStoreExceptionsBackOff(Type exceptionType, int expected)
	{
		// Fails quietly if wrong: the pump's hooks default to no backoff, so an unwired binding hot-loops against
		// a store that is down. Configuration errors do not back off because they will never resolve by waiting,
		// a lost lease does not because another worker already owns the work, and a non-store exception (e.g. one
		// this binding's own deserialize-failure wrap rethrows) does not because it already backs off on its own,
		// per item, via ComputeRetryDelay — throttling the whole loop for it too would be a redundant penalty
		// that also slows down every other, healthy item the same loop is fetching.
		Exception exception = (Exception)Activator.CreateInstance(exceptionType)!;

		Assert.Equal(expected, WorkflowStoreBinding.GetFetchBackoffSeconds(exception));
	}

	[Theory]
	[InlineData(typeof(WorkflowStoreConfigurationException), 0)]
	[InlineData(typeof(LeaseLostException), 0)]
	[InlineData(typeof(TransientWorkflowStoreException), 5)]
	[InlineData(typeof(InvalidOperationException), 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetProcessBackoffSeconds_OnlyStoreExceptionsBackOff(Type exceptionType, int expected)
	{
		Exception exception = (Exception)Activator.CreateInstance(exceptionType)!;

		Assert.Equal(expected, WorkflowStoreBinding.GetProcessBackoffSeconds(exception));
	}

	[Theory]
	[InlineData(0, 1)]
	[InlineData(1, 1)]
	[InlineData(2, 2)]
	[InlineData(3, 4)]
	[InlineData(4, 8)]
	[InlineData(9, 256)]
	[InlineData(10, 300)]
	[InlineData(1_000_000, 300)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeRetryDelay_DoublesPerAttemptAndCapsAtFiveMinutes(int dequeueCount, int expectedSeconds)
	{
		// A dequeue count of 0 or 1 both mean "first attempt" - 0 is what an untracked claim (e.g. one predating
		// this counter) reports, and must not be treated as an already-huge streak.
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), WorkflowStoreBinding.ComputeRetryDelay(dequeueCount));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowWorker_NullStore_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowWorker((IWorkflowStore)null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowWorker_OverAStore_ClaimsThroughTheBindingAndCheckpointsBack()
	{
		// The end-to-end proof that the store constructor wires the binding to both dispatchers: nothing here
		// touches WorkflowStoreBinding directly, yet a claim placed in the store comes back as a checkpoint.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

		// The start record carries its own Instance, exactly as WorkflowClient.StartWorkflowAsync writes it. The
		// replay executor requires it — a start record without one is a malformed history it refuses to execute.
		store.WorkflowClaim = Claim("inst-1", "exec-1", [Envelope(
			new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = instance },
			"inst-1",
			"exec-1")]);

		// The real clock, deliberately: this test drives the pump, whose fetch and drain delays are scheduled on
		// the injected TimeProvider — a fixed one never advances, so those delays never fire and nothing runs.
		CapturingLogger logger = new();
		using WorkflowWorker worker = new(store) { Logger = logger };
		worker.AddWorkflow(new InstanceFactory<WorkflowDefinition>("Payroll", null, _ => new ScriptedWorkflow((_, _) => Task.FromResult<string?>("done"))));

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			await store.Checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			Assert.Fail("No checkpoint arrived. Engine log:\n" + string.Join("\n", logger.Entries));
		}
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints[0];
		Assert.Equal("inst-1", checkpoint.InstanceId);
		Assert.Equal("exec-1", checkpoint.ExecutionId);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Equal(WorkflowStatus.Completed, checkpoint.State?.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowWorker_OverAStore_ClaimedWithAnEventAheadOfTheStart_StartsAndConsumesEveryClaimedMessage()
	{
		// A message queued for the id before its instance existed is claimed ahead of the start. The checkpoint that
		// comes back records the start before that message, and consumes both, so nothing is redelivered.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		store.WorkflowClaim = Claim("inst-1", "exec-1",
		[
			Envelope(new EventRaisedRecord { EventId = -1, Name = "ahead" }, "inst-1", string.Empty),
			Envelope(new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = instance }, "inst-1", "exec-1") with { MessageId = "m-2" },
		]);

		CapturingLogger logger = new();
		using WorkflowWorker worker = new(store) { Logger = logger };
		worker.AddWorkflow(new InstanceFactory<WorkflowDefinition>("Payroll", null, _ => new ScriptedWorkflow((_, _) => Task.FromResult<string?>("done"))));

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			await store.Checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			Assert.Fail("No checkpoint arrived. Engine log:\n" + string.Join("\n", logger.Entries));
		}
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints[0];
		Assert.Equal(["m-1", "m-2"], checkpoint.ConsumedMessageIds);
		Assert.Equal(WorkflowStatus.Completed, checkpoint.State?.Status);
		Assert.Equal(
			[WorkflowEventType.TurnStarted, WorkflowEventType.ExecutionStarted, WorkflowEventType.EventRaised],
			checkpoint.NewHistoryEvents.Take(3).Select(e => ((WorkflowEvent)_serializer.Deserialize(e.Payload, typeof(WorkflowEvent))!).EventType));
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	private static WorkflowStoreBinding NewBinding(FakeStore store)
		=> new(store) { TimeProvider = new FixedTimeProvider(new DateTimeOffset(_now)) };

	[Theory]
	[InlineData(WorkflowWorkItemKind.Workflow)]
	[InlineData(WorkflowWorkItemKind.Entity)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_ClaimsFromTheConfiguredPool(WorkflowWorkItemKind kind)
	{
		// Entity and workflow work are queued separately, so a binding that always asked for one pool could never
		// drive an entity dispatcher — and would silently claim work it has no registration for.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { WorkItemKind = kind };

		await binding.FetchWorkflowAsync(TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.Equal([kind], store.ClaimedKinds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_SignalToAnEntity_CarriesABootstrapSoTheEntityAutoStarts()
	{
		// Without this the message is written against an instance with no row: never claimable, never reported,
		// silently lost. The store applies the bootstrap only when the instance is genuinely absent, so this costs
		// nothing for an entity that already exists.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.NotNull(sent.TargetInstanceBootstrap);

		// The name half of "@name@key" is the registration name the entity dispatcher will resolve.
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.NotEmpty(sent.TargetInstanceBootstrap.ExecutionId);

		// Only a start record can hide an instance, and a signal is not one.
		Assert.False(sent.TargetInstanceBootstrap.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_SignalToAnOrdinaryWorkflow_CarriesNoBootstrap()
	{
		// Auto-start is an entity rule only. Conjuring an ordinary instance from a stray message would turn a
		// misaddressed signal into a running workflow instead of the visible dead letter it should be.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "plain-instance")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Null(sent.TargetInstanceBootstrap);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_DelayedSignal_IsEnqueuedInvisibleUntilItsDeliveryTime()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };
		DateTime deliverAt = _now.AddMinutes(30);

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add", DeliverAt = deliverAt }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Equal(deliverAt, sent.AvailableAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_UndelayedSignal_IsEnqueuedImmediately()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Null(sent.AvailableAt);
	}

	/// <summary>Builds the smallest checkpoint request that carries a set of outbound workflow messages.</summary>
	private static WorkflowCheckpointRequest Request(FakeStore store, IReadOnlyList<WorkflowMessage> workflowMessages)
	{
		store.WorkflowClaim = Claim("inst-1", "exec-1", []);
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Name = "Payroll",
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		});

		return new WorkflowCheckpointRequest
		{
			WorkItem = new WorkflowWorkItem
			{
				InstanceId = "inst-1",
				ExecutionId = "exec-1",
				ExecutionCreatedAt = _now.AddHours(-1),
				LockToken = "tok-1",
				ReplayState = state,
				NewMessages = [],
			},
			ReplayState = state,
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = workflowMessages,
			NewExecution = null,
		};
	}

	private static WorkflowSnapshot Published(WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		Name = "Payroll",
		Status = status,
		CustomStatus = "3 of 7",
		Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["tenant"] = "acme" },
	};

	private static WorkflowClaim Claim(string instanceId, string executionId, IReadOnlyList<WorkflowMessageEnvelope> messages) => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		ExecutionCreatedAt = _now.AddHours(-1),
		LockToken = "tok-1",
		LockedUntil = _now.AddMinutes(1),
		Messages = messages,
	};

	private static WorkflowMessageEnvelope Envelope(WorkflowEvent workflowEvent, string instanceId, string executionId) => new()
	{
		MessageId = "m-1",
		Payload = _serializer.Serialize(Message(workflowEvent, instanceId, executionId))!,
	};

	private static WorkflowMessage Message(WorkflowEvent workflowEvent, string instanceId, string? executionId = null) => new()
	{
		Event = workflowEvent,
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
	};

	private static WorkflowWorkItem WorkItem(string instanceId, string executionId, IReadOnlyList<string> messageIds) => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		ExecutionCreatedAt = _now.AddHours(-1),
		LockToken = "tok-1",
		LockedUntilUtc = _now.AddMinutes(1),
		ConsumedMessageIds = messageIds,
		ReplayState = new WorkflowReplayState(),
		NewMessages = [],
	};

	private static WorkflowReplayState StartedState(string instanceId, string executionId, bool isHidden = false)
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Name = "Payroll",
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Timestamp = _now.AddHours(-1),
			IsHidden = isHidden,
		});

		return state;
	}

	private static WorkflowCheckpointRequest Request(WorkflowWorkItem item, WorkflowReplayState state) => new()
	{
		WorkItem = item,
		ReplayState = state,
		StepMessages = [],
		TimerMessages = [],
		WorkflowMessages = [],
	};
}
