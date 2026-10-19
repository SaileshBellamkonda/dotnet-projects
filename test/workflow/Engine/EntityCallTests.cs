// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the durable-entity call: the caller parks on a reply, and the entity always sends one.
/// </summary>
/// <remarks>
/// <strong>Nearly every test here is about a failure path, and that is the design.</strong> A signal that goes
/// missing costs one operation; a <em>call</em> that goes unanswered leaves the calling workflow <c>Running</c>
/// forever, because its awaiter is parked on a reply and nothing else in the engine can resolve one. So the
/// obligation is total: an operation that fails, an operation that throws, an entity nobody registered, an
/// instance id that does not parse — each still owes an answer, and each is pinned below.
/// </remarks>
public sealed class EntityCallTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_SucceedingOperation_RepliesWithItsResult()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(Call(taskId: 7, "add", "5"));

		EntityCallCompletedRecord reply = Assert.IsType<EntityCallCompletedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(7, reply.TaskScheduledId);
		Assert.Equal("\"ok\"", reply.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_AddressesItsReplyToTheCallingExecution_NotJustTheInstance()
	{
		// The stale-reply guard. Task ids restart at zero in every new execution, so a reply that named only the
		// instance would, after the caller continued as new, resolve whatever the NEXT generation scheduled
		// under the same id. Naming the execution lets the dispatcher drop it as stale instead.
		WorkflowCheckpointRequest request = await DispatchAsync(Call(taskId: 3, "add", "1"));

		WorkflowMessage reply = Assert.Single(request.WorkflowMessages);
		Assert.Equal("caller-instance", reply.Instance.InstanceId);
		Assert.Equal("caller-execution", reply.Instance.ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_FailingOperation_StillReplies()
	{
		// The reply must NOT share the rollback that discards a failed operation's effects. If it did, every
		// failed operation would hang its caller — the single worst outcome this feature can produce.
		WorkflowCheckpointRequest request = await DispatchAsync(Call(taskId: 4, "nonsense", null));

		EntityCallFailedRecord reply = Assert.IsType<EntityCallFailedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(4, reply.TaskScheduledId);
		Assert.NotNull(reply.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_OperationThatThrowsOutOfTheDefinition_StillReplies()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			Call(taskId: 5, "anything", null),
			definition: new ThrowingEntity());

		EntityCallFailedRecord reply = Assert.IsType<EntityCallFailedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(5, reply.TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_ToAnUnregisteredEntity_IsFailedRatherThanSilentlyParked()
	{
		// Parking consumes the batch, so silence here is not "the call failed" — it is a caller that never hears
		// anything again. The park path owes an answer exactly as the apply path does. DequeueCount exceeding
		// MaxDeliveryAttempts (10 by default, so 11 here): at or below that, an unregistered name is retried
		// rather than parked.
		WorkflowWorkItem workItem = WorkItem("@missing@k", Call(taskId: 9, "add", "1"));
		workItem.DequeueCount = 11;

		WorkflowCheckpointRequest request = await RunAsync(new RegisteredInstanceCatalog<EntityDefinition>(), workItem);

		Assert.Null(request.NewExecution);
		EntityCallFailedRecord reply = Assert.IsType<EntityCallFailedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(9, reply.TaskScheduledId);
		Assert.Contains("missing", reply.Reason, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_ToAMalformedEntityId_IsFailedRatherThanSilentlyParked()
	{
		WorkflowCheckpointRequest request = await RunAsync(
			Catalog(new Responder()),
			WorkItem("not-an-entity-id", Call(taskId: 11, "add", "1")));

		EntityCallFailedRecord reply = Assert.IsType<EntityCallFailedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(11, reply.TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_FailingOperation_RepliesButDiscardsTheEffectsItRequested()
	{
		// Both halves at once: the reply survives the failure, the effects do not. Conflating the two in either
		// direction is a defect — one hangs the caller, the other commits work the entity's own record denies.
		WorkflowCheckpointRequest request = await DispatchAsync(
			Call(taskId: 12, "go", null),
			definition: new SignalThenFailEntity());

		WorkflowMessage only = Assert.Single(request.WorkflowMessages);
		Assert.IsType<EntityCallFailedRecord>(only.Event);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_NeverProducesAReply()
	{
		// The other side of the contract: nobody is parked on a signal, so inventing a reply would deliver an
		// unmatched message to an instance that never asked for one.
		WorkflowCheckpointRequest request = await DispatchAsync(
			new WorkflowMessage
			{
				Event = new EventRaisedRecord { EventId = -1, Name = "add", Input = "1" },
				Instance = EntityInstance,
			});

		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CallEntity_ParksAnAwaiter_AndEmitsACallAction()
	{
		ReplayWorkflowRunContext context = NewContext();

		Task<string> pending = context.CallEntity<string>("@counter@k", "add", 5);

		Assert.False(pending.IsCompleted);
		CallEntityAction action = Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions));
		Assert.Equal("@counter@k", action.InstanceId);
		Assert.Equal("add", action.OperationName);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CallEntity_CompletionEvent_ResolvesTheAwaiter()
	{
		ReplayWorkflowRunContext context = NewContext();
		Task<string> pending = context.CallEntity<string>("@counter@k", "add", 5);
		int taskId = Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions)).Id;

		context.HandleEntityCallCompletedEvent(new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = taskId, Result = "\"done\"" });

		Assert.Equal("done", await pending.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CallEntity_FailureEvent_FaultsTheAwaiterWithTheEntityAndOperation()
	{
		// Faulted rather than resolved with a default: a workflow must not proceed on a value the entity never
		// produced, and the exception has to say which entity and which operation to be actionable.
		ReplayWorkflowRunContext context = NewContext();
		Task<string> pending = context.CallEntity<string>("@counter@k", "add", 5);
		int taskId = Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions)).Id;

		context.HandleEntityCallFailedEvent(new EntityCallFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" });

		EntityCallFailedException failure = await Assert.ThrowsAsync<EntityCallFailedException>(
			() => pending.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.Equal("@counter@k", failure.InstanceId);
		Assert.Equal("add", failure.OperationName);
		Assert.Equal(taskId, failure.TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CallEntity_ReplayedAgainstASignalAtTheSameSequence_IsANonDeterminismViolation()
	{
		// The reason a call is its own event type. If a call and a signal shared one, editing SignalEntity into
		// CallEntityAsync would replay CLEAN and then wait forever for a reply the recorded history never asked
		// for — a hang instead of a diagnosable failure.
		ReplayWorkflowRunContext context = NewContext();
		context.SendEvent("@counter@k", "add", 5);
		int taskId = Assert.Single(context.PendingActions).Id;

		Assert.Throws<NonDeterministicWorkflowException>(
			() => context.HandleEntityCallScheduledEvent(new EntityCallScheduledRecord { EventId = taskId, InstanceId = "@counter@k", Name = "add" }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CallEntity_ReplayedAgainstADifferentEntity_IsANonDeterminismViolation()
	{
		ReplayWorkflowRunContext context = NewContext();
		_ = context.CallEntity<string>("@counter@a", "add", 5);
		int taskId = Assert.Single(context.PendingActions).Id;

		Assert.Throws<NonDeterministicWorkflowException>(
			() => context.HandleEntityCallScheduledEvent(new EntityCallScheduledRecord { EventId = taskId, InstanceId = "@counter@b", Name = "add" }));
	}

	private static WorkflowInstanceId EntityInstance => new() { InstanceId = "@counter@k", ExecutionId = "e-1" };

	private static ReplayWorkflowRunContext NewContext()
		=> new(new WorkflowInstanceId { InstanceId = "caller-instance", ExecutionId = "caller-execution" }, new Serializing.JsonPayloadSerializer());

	private static WorkflowMessage Call(int taskId, string operationName, string? input) => new()
	{
		Event = new EntityCallScheduledRecord
		{
			EventId = taskId,
			InstanceId = "@counter@k",
			Name = operationName,
			Input = input,
			ReplyToInstanceId = "caller-instance",
			ReplyToExecutionId = "caller-execution",
		},
		Instance = EntityInstance,
	};

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static RegisteredInstanceCatalog<EntityDefinition> Catalog(EntityDefinition definition)
	{
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => definition));
		return catalog;
	}

	private static WorkflowWorkItem WorkItem(string instanceId, params WorkflowMessage[] messages) => new()
	{
		InstanceId = instanceId,
		ExecutionId = "e-1",
		LockedUntilUtc = DateTime.MaxValue,
		ReplayState = new WorkflowReplayState(),
		NewMessages = [.. messages],
	};

	private static Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowMessage message, EntityDefinition? definition = null)
		=> RunAsync(Catalog(definition ?? new Responder()), WorkItem("@counter@k", message));

	private static async Task<WorkflowCheckpointRequest> RunAsync(RegisteredInstanceCatalog<EntityDefinition> catalog, WorkflowWorkItem workItem)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<WorkflowCheckpointRequest> first = new();
		using EntityDispatcher dispatcher = new(
			"entities",
			FetchOnce(workItem),
			request =>
			{
				first.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await first.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		return request;
	}

	/// <summary>Answers a known operation and reports a failure for anything else.</summary>
	private sealed class Responder : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);

			return Task.FromResult(string.Equals(context.OperationName, "add", StringComparison.Ordinal)
				? new EntityOperationResult { State = "{}", Result = "\"ok\"" }
				: new EntityOperationResult
				{
					State = context.State,
					FailureDetails = new FailureDetails("System.InvalidOperationException", $"Unknown operation '{context.OperationName}'."),
				});
		}
	}

	private sealed class ThrowingEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
			=> throw new InvalidOperationException("raised outside the operation body");
	}

	private sealed class SignalThenFailEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			context.SignalEntity("@other@k", "ping", null);

			return Task.FromResult(new EntityOperationResult
			{
				State = context.State,
				FailureDetails = new FailureDetails("System.InvalidOperationException", "after signalling"),
			});
		}
	}
}
