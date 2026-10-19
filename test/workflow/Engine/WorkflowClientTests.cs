// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowClient"/>'s outbound message shapes and wait semantics.
/// </summary>
/// <remarks>
/// Every method here is one store call plus serialization, so what is worth testing is not the plumbing but the
/// three things a naive version gets wrong: the exact addressing of the messages it sends (a wrong execution id
/// makes a message the dispatcher silently discards), the envelope shape (a bare event is unroutable), and the
/// continue-as-new following inside the wait loop (without it, waiting on a chained workflow always times out).
/// </remarks>
public sealed class WorkflowClientTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullStore_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowClient(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_CreatesTheInstanceAndReturnsBothIds()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store) { TimeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero)) };

		WorkflowInstanceId instance = await client.StartWorkflowAsync("Payroll", "2.0", new { amount = 10 }, ct).ConfigureAwait(true);

		CreateWorkflowRequest request = Assert.Single(store.Created);
		Assert.Equal(instance.InstanceId, request.InstanceId);
		Assert.Equal("Payroll", request.Name);
		Assert.Equal("2.0", request.Version);

		// The execution id must come back to the caller: WaitForCompletionAsync takes it, and a caller that only
		// had the instance id could not distinguish this run from a later one under the same id.
		Assert.False(string.IsNullOrEmpty(instance.ExecutionId));
		Assert.Equal(instance.ExecutionId, request.ExecutionId);

		// Minted from the injected TimeProvider, never DateTime.UtcNow: this value is the store's partition key.
		Assert.Equal(new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc), request.ExecutionCreatedAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_SerializesAWholeMessageEnvelope_NotABareEvent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		WorkflowInstanceId instance = await client.StartWorkflowAsync("Payroll", null, "\"payload\"", ct).ConfigureAwait(true);

		// A bare ExecutionStartedRecord would deserialize to a message with no Instance, which no dispatcher can
		// route. The payload has to be the addressed envelope.
		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(store.Created[0].StartMessagePayload, typeof(WorkflowMessage))!;
		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(message.Event);

		Assert.Equal(instance.InstanceId, message.Instance.InstanceId);
		Assert.Equal(instance.ExecutionId, message.Instance.ExecutionId);
		Assert.Equal("Payroll", started.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_WithAnExplicitInstanceId_UsesItAndDoesNotReplaceAnExistingInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.StartWorkflowAsync("my-instance", "Payroll", null, null, ct).ConfigureAwait(true);

		Assert.Equal("my-instance", store.Created[0].InstanceId);

		// Empty is the permit list, so no existing status is permitted and any existing instance blocks. That is
		// what makes a retried start idempotent rather than clobbering a run already in flight.
		Assert.Empty(store.Created[0].DedupeStatuses);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_WithOptions_PassesTagsScheduledStartAndDedupeStatusThrough()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		Dictionary<string, string> tags = new(StringComparer.Ordinal) { ["env"] = "prod" };
		DateTime startAt = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

		await client.StartWorkflowAsync(
			"my-instance", "Payroll", null, null,
			new StartWorkflowOptions { Tags = tags, StartAt = startAt, ReuseIfStatus = WorkflowStatus.Failed },
			ct).ConfigureAwait(true);

		CreateWorkflowRequest request = Assert.Single(store.Created);
		Assert.Equal(tags, request.Tags);
		Assert.Equal(startAt, request.ScheduledStartTime);
		Assert.Equal([WorkflowStatus.Failed], request.DedupeStatuses);

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(request.StartMessagePayload, typeof(WorkflowMessage))!;
		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(message.Event);
		Assert.Equal(tags, started.Tags);
		Assert.Equal(startAt, started.ScheduledStartTime);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_WithOptions_SaysOnTheRequestAndTheStartRecordWhetherTheInstanceIsHidden(bool isHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.StartWorkflowAsync("my-instance", "Payroll", null, null, new StartWorkflowOptions { IsHidden = isHidden }, ct).ConfigureAwait(true);

		CreateWorkflowRequest request = Assert.Single(store.Created);
		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(request.StartMessagePayload, typeof(WorkflowMessage))!;
		Assert.Equal(isHidden, request.IsHidden);
		Assert.Equal(isHidden, Assert.IsType<ExecutionStartedRecord>(message.Event).IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_ThroughTheOverloadsWithoutOptions_StartsVisibleInstances()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.StartWorkflowAsync("Payroll", null, null, ct).ConfigureAwait(true);
		await client.StartWorkflowAsync("my-instance", "Payroll", null, null, ct).ConfigureAwait(true);

		Assert.Equal(2, store.Created.Count);
		Assert.All(store.Created, request => Assert.False(request.IsHidden));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_WithNullOptions_BehavesLikeTheOverloadWithout()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.StartWorkflowAsync("my-instance", "Payroll", null, null, options: null, ct).ConfigureAwait(true);

		Assert.Null(store.Created[0].Tags);
		Assert.Null(store.Created[0].ScheduledStartTime);
		Assert.Empty(store.Created[0].DedupeStatuses);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_TooManyTags_ThrowsBeforeReachingTheStore()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		Dictionary<string, string> tags = new(StringComparer.Ordinal);
		for (int i = 0; i < 65; i++)
		{
			tags[$"key{i}"] = "value";
		}

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync("my-instance", "Payroll", null, null, new StartWorkflowOptions { Tags = tags }, ct)).ConfigureAwait(true);

		Assert.Empty(store.Created);
	}

	[Theory]
	[InlineData("")]
	[InlineData("has:colon")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInvalidTagKey_ThrowsBeforeReachingTheStore(string key)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		Dictionary<string, string> tags = new(StringComparer.Ordinal) { [key] = "value" };

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync("my-instance", "Payroll", null, null, new StartWorkflowOptions { Tags = tags }, ct)).ConfigureAwait(true);

		Assert.Empty(store.Created);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_ATagValueTooLong_ThrowsBeforeReachingTheStore()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		Dictionary<string, string> tags = new(StringComparer.Ordinal) { ["key"] = new string('a', 1025) };

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync("my-instance", "Payroll", null, null, new StartWorkflowOptions { Tags = tags }, ct)).ConfigureAwait(true);

		Assert.Empty(store.Created);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Suspended)]
	[InlineData(WorkflowStatus.ContinuedAsNew)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_ANonTerminalReuseIfStatus_ThrowsBeforeReachingTheStore(WorkflowStatus status)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync("my-instance", "Payroll", null, null, new StartWorkflowOptions { ReuseIfStatus = status }, ct)).ConfigureAwait(true);

		Assert.Empty(store.Created);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TerminateAsync_AddressesTheInstanceWithNoExecutionId()
	{
		// The sharp one. Reconciliation drops any non-ExecutionStarted message whose non-blank execution id is
		// not the current generation, so stamping the execution id returned by Start makes terminate silently
		// vanish the moment the workflow continues as new — exactly when a caller is most likely to terminate it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.TerminateAsync("inst-1", "operator cancelled", ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal("inst-1", sent.TargetInstanceId);
		Assert.Null(sent.AvailableAt);
		Assert.Null(sent.TargetInstanceBootstrap);

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		ExecutionTerminatedRecord terminated = Assert.IsType<ExecutionTerminatedRecord>(message.Event);

		Assert.Equal("inst-1", message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("operator cancelled", terminated.Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RerunFromAsync_SendsOneUnaddressedRequestThatRevivesTheInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { History = FinishedHistory() };
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store);

		await client.RerunFromAsync("inst-1", "exec-1", 2, "the step wrote bad data", ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		ExecutionRerunRecord rerun = Assert.IsType<ExecutionRerunRecord>(message.Event);

		// The rewind flag stays clear: a store revives completed and terminated instances for the other one only.
		Assert.True(sent.RevivesForRerun);
		Assert.False(sent.RevivesTerminalInstance);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal(2, rerun.FromSequenceNumber);
		Assert.Equal("exec-1", rerun.ExpectedExecutionId);
		Assert.Equal("the step wrote bad data", rerun.Reason);
	}

	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RerunFromAsync_OnAStoreThatCannotReviveForIt_IsRefusedAndSendsNothing(WorkflowStatus status)
	{
		// Such a store would accept the message and never deliver it, or deliver it for failed instances only.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { History = FinishedHistory(), CanReviveForRerun = false };
		store.States.Enqueue(Snapshot("inst-1", "exec-1", status));
		WorkflowClient client = new(store);

		WorkflowRerunRefusedException refused = await Assert.ThrowsAsync<WorkflowRerunRefusedException>(
			() => client.RerunFromAsync("inst-1", "exec-1", 2, "again", ct)).ConfigureAwait(true);

		Assert.Equal(WorkflowRerunRefusal.RerunUnsupported, refused.Refusal);
		Assert.Empty(store.Sent);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running, "exec-1", 2, WorkflowRerunRefusal.NotFinished)]
	[InlineData(WorkflowStatus.Completed, "exec-0", 2, WorkflowRerunRefusal.StaleExecution)]
	[InlineData(WorkflowStatus.Completed, "exec-1", 1, WorkflowRerunRefusal.NotATask)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RerunFromAsync_ARequestThatCannotBeDone_IsRefusedAndSendsNothing(WorkflowStatus status, string expectedExecutionId, long sequenceNumber, WorkflowRerunRefusal refusal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { History = FinishedHistory() };
		store.States.Enqueue(Snapshot("inst-1", "exec-1", status));
		WorkflowClient client = new(store);

		WorkflowRerunRefusedException refused = await Assert.ThrowsAsync<WorkflowRerunRefusedException>(
			() => client.RerunFromAsync("inst-1", expectedExecutionId, sequenceNumber, "again", ct)).ConfigureAwait(true);

		Assert.Equal(refusal, refused.Refusal);
		Assert.Empty(store.Sent);
	}

	/// <summary>The stored history of an execution that ran one step and completed.</summary>
	private static IReadOnlyList<WorkflowHistoryEnvelope> FinishedHistory()
	{
		WorkflowEvent[] history =
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" } },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new TurnStartedRecord { EventId = -1 },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Completed },
		];

		return [.. history.Select(static (recorded, index) => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = _serializer.Serialize(recorded)! })];
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindAsync_SendsOneUnaddressedRewindRecord()
	{
		// Rewind must travel alone: a rewind arriving alongside other messages at a terminal instance makes
		// reconciliation drop the whole batch. And the parent-linkage fields stay unset — those are populated
		// only when the dispatcher fans out to a failed sub-workflow.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.RewindAsync("inst-1", "retry after fixing the downstream", ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		ExecutionRewoundRecord rewound = Assert.IsType<ExecutionRewoundRecord>(message.Event);

		Assert.Equal("inst-1", message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("retry after fixing the downstream", rewound.Reason);
		Assert.True(sent.RevivesTerminalInstance);
		Assert.False(sent.RevivesForRerun);
		Assert.Equal(-1, rewound.EventId);
		Assert.Null(rewound.ParentExecutionId);
		Assert.Null(rewound.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_CarriesTheBootstrapThatCreatesTheEntity()
	{
		// Without the bootstrap a store drops a signal to an entity it has no row for, so the first signal from
		// outside a workflow would be accepted and then silently lost.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "tenant@1");

		await client.SignalEntityAsync(entityId, "add", 5, cancellationToken: ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(entityId, sent.TargetInstanceId);
		Assert.Null(sent.AvailableAt);
		Assert.NotNull(sent.TargetInstanceBootstrap);
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.Equal(string.Empty, sent.TargetInstanceBootstrap.Version);
		Assert.False(string.IsNullOrEmpty(sent.TargetInstanceBootstrap.ExecutionId));

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		EventRaisedRecord signal = Assert.IsType<EventRaisedRecord>(message.Event);

		Assert.Equal(entityId, message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("add", signal.Name);
		Assert.Equal("5", signal.Input);
		Assert.Null(signal.DeliverAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_WithADeliveryTime_HoldsTheMessageUntilThen()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		DateTime deliverAt = new(2027, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);

		await client.SignalEntityAsync(EntityInstanceId.Format("counter", "k"), "add", 1, deliverAt, ct).ConfigureAwait(true);

		// Unspecified is read as UTC, because the store's timestamp column accepts nothing else.
		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(DateTime.SpecifyKind(deliverAt, DateTimeKind.Utc), sent.AvailableAt);
		Assert.Equal(DateTimeKind.Utc, sent.AvailableAt!.Value.Kind);

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		Assert.Equal(sent.AvailableAt, Assert.IsType<EventRaisedRecord>(message.Event).DeliverAt);
	}

	[Theory]
	[InlineData("inst-1")]
	[InlineData("@counter")]
	[InlineData("@@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_ToSomethingThatIsNotAnEntity_IsRefusedAndSendsNothing(string instanceId)
	{
		// A message to a workflow id nobody has created would wait in the store for a later instance of that id.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync(instanceId, "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAnEntity_CarriesTheBootstrapThatCreatesIt()
	{
		// A signal is how an entity is born: there is no separate create call. A store drops a message addressed to an
		// entity it has no row for unless the message says how to create one, so without this the first event raised
		// at an entity from outside a workflow is accepted and then silently lost.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "k");

		await client.RaiseEventAsync(entityId, "add", 1, ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(entityId, sent.TargetInstanceId);
		Assert.NotNull(sent.TargetInstanceBootstrap);
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.Equal(string.Empty, sent.TargetInstanceBootstrap.Version);
		Assert.False(string.IsNullOrEmpty(sent.TargetInstanceBootstrap.ExecutionId));

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		EventRaisedRecord raised = Assert.IsType<EventRaisedRecord>(message.Event);

		Assert.Equal(entityId, message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("add", raised.Name);
		Assert.Equal("1", raised.Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAWorkflow_CarriesNoBootstrap()
	{
		// Only an entity is created by a message. A workflow is started deliberately, so an event raised at an id nobody
		// started must stay what it is, a message to an instance that does not exist, rather than conjure one.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.RaiseEventAsync("inst-1", "go", null, ct).ConfigureAwait(true);

		Assert.Null(Assert.Single(Assert.Single(store.Sent)).TargetInstanceBootstrap);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAnIdWithNoEntityName_IsRefusedAndSendsNothing()
	{
		// "@@k" is an entity id to the schema but names no registration, so nothing could run under it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => client.RaiseEventAsync("@@k", "add", 1, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ControlOperations_ToAnEntity_CarryNoBootstrap()
	{
		// Only a signal creates an entity. Terminating, suspending, resuming, rewinding or releasing the lock of one that
		// does not exist must not bring it into being.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "k");

		await client.TerminateAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.SuspendAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.ResumeAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.RewindAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.ForceReleaseEntityLockAsync(entityId, "@caller@1", "reason", ct).ConfigureAwait(true);

		Assert.Equal(5, store.Sent.Count);
		Assert.All(store.Sent, batch => Assert.Null(Assert.Single(batch).TargetInstanceBootstrap));
	}

	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[InlineData(WorkflowStatus.Canceled)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_ReturnsOnEveryTerminalStatus(WorkflowStatus terminal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", terminal));
		WorkflowClient client = new(store);

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.NotNull(result);
		Assert.Equal(terminal, result.Status);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Suspended)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_KeepsWaitingOnEveryNonTerminalStatus(WorkflowStatus nonTerminal)
	{
		// Suspended in particular is easy to mistake for terminal — it is a pause, and the workflow resumes.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", nonTerminal));
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
		Assert.Equal(2, store.StateReads.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_FollowsAContinueAsNewChain_ByDroppingTheExecutionIdPermanently()
	{
		// The subtlety a rewrite loses. A superseded execution stays ContinuedAsNew forever, so re-reading the
		// caller's original execution id each iteration spins until timeout. Once a generation reports
		// ContinuedAsNew the client must follow the instance, not that generation — and must keep following it,
		// because a chained workflow continues as new more than once.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.ContinuedAsNew));
		store.States.Enqueue(Snapshot("inst-1", "exec-2", WorkflowStatus.ContinuedAsNew));
		store.States.Enqueue(Snapshot("inst-1", "exec-3", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
		Assert.Equal("exec-3", result?.Instance.ExecutionId);

		// First read uses the caller's execution id; every read after the first ContinuedAsNew uses none.
		Assert.Equal(["exec-1", null, null], store.StateReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_ReadsAtLeastOnce_EvenWithAZeroTimeout()
	{
		// The deadline is checked after the read, so a workflow that is already finished is reported rather than
		// timing out on a technicality.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store);

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.NotNull(result);
		Assert.Single(store.StateReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_TimingOut_ReturnsNullRatherThanThrowing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Running));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.Null(result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_AnUnknownInstance_KeepsWaitingRatherThanReturningNullImmediately()
	{
		// A start message that has not been claimed yet reads as no state at all. Treating that as "finished"
		// would make a wait immediately after a start return nothing.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(null);
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStateAsync_AndPurgeAsync_PassStraightThroughToTheStore()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Running));
		WorkflowClient client = new(store);

		WorkflowSnapshot? state = await client.GetStateAsync("inst-1", "exec-1", ct).ConfigureAwait(true);
		Assert.NotNull(state);

		WorkflowPurgeFilter filter = new()
		{
			CreatedTimeFrom = DateTime.UnixEpoch,
			RuntimeStatus = [WorkflowStatus.Completed],
			Limit = 10,
		};
		WorkflowPurgeResult purged = await client.PurgeAsync(filter, ct).ConfigureAwait(true);

		Assert.Same(filter, store.PurgeFilters.Single());
		Assert.Equal(7, purged.DeletedInstanceCount);
	}

	[Theory]
	[InlineData("a/b", false)]
	[InlineData("a.b", false)]
	[InlineData("a b", false)]
	[InlineData("a\tb", false)]
	[InlineData("a/b", true)]
	[InlineData("a.b", true)]
	[InlineData("a b", true)]
	[InlineData("a\tb", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdOutsideTheRule_IsRefusedAndCreatesNothing(string instanceId, bool withOptions)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => withOptions
				? client.StartWorkflowAsync(instanceId, "Payroll", null, null, new StartWorkflowOptions(), ct)
				: client.StartWorkflowAsync(instanceId, "Payroll", null, null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Created);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdOf256Characters_IsRefusedAndCreatesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync(new string('a', 256), "Payroll", null, null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Created);

		await client.StartWorkflowAsync(new string('a', 255), "Payroll", null, null, ct).ConfigureAwait(true);
		Assert.Single(store.Created);
	}

	[Theory]
	[InlineData("order:1_a-b@c")]
	[InlineData("Заказ")]
	[InlineData("@counter@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdInsideTheRule_Starts(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		WorkflowInstanceId started = await client.StartWorkflowAsync(instanceId, "Payroll", null, null, ct).ConfigureAwait(true);

		Assert.Equal(instanceId, started.InstanceId);
		Assert.Equal(instanceId, Assert.Single(store.Created).InstanceId);
	}

	[Theory]
	[InlineData("a/b")]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a\tb")]
	[InlineData("@counter@a/b")]
	[InlineData("@counter@a.b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdOutsideTheRule_IsRefusedAndSendsNothing(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.RaiseEventAsync(instanceId, "Approved", null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdOf256Characters_IsRefusedAndSendsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.RaiseEventAsync(new string('a', 256), "Approved", null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Theory]
	[InlineData("order:1_a-b@c")]
	[InlineData("@counter@order:1_a-b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdInsideTheRule_IsSent(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.RaiseEventAsync(instanceId, "Approved", null, ct).ConfigureAwait(true);

		Assert.Equal(instanceId, Assert.Single(Assert.Single(store.Sent)).TargetInstanceId);
	}

	[Theory]
	[InlineData("@counter@a/b")]
	[InlineData("@counter@a.b")]
	[InlineData("@counter@a b")]
	[InlineData("@counter@a\tb")]
	[InlineData("@a.b@k")]
	[InlineData("@counter@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdOutsideTheRule_IsRefusedNamingTheIdAndSendsNothing(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync(instanceId, "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdOf256Characters_IsRefusedAndSendsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync($"@counter@{new string('k', 248)}", "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdInsideTheRule_IsSent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.SignalEntityAsync("@counter@order:1_a-b@c", "add", 1, cancellationToken: ct).ConfigureAwait(true);

		Assert.Equal("@counter@order:1_a-b@c", Assert.Single(Assert.Single(store.Sent)).TargetInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OperationsOnAnExistingInstance_TakeAnyIdSoOneThatPredatesTheRuleStaysReachable()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.TerminateAsync("a/b", "r", ct).ConfigureAwait(true);
		await client.SuspendAsync("a.b", "r", ct).ConfigureAwait(true);
		await client.ResumeAsync("a b", "r", ct).ConfigureAwait(true);
		_ = await client.GetStateAsync("a/b", cancellationToken: ct).ConfigureAwait(true);

		Assert.Equal(3, store.Sent.Count);
	}

	private static WorkflowSnapshot Snapshot(string instanceId, string executionId, WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
		Name = "Payroll",
		Status = status,
	};

	/// <summary>A clock that never advances — only safe where nothing waits on a deadline.</summary>
	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	/// <summary>A store that records what the client asked of it and serves scripted state reads.</summary>
	private sealed class FakeStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public List<CreateWorkflowRequest> Created { get; } = [];

		public List<IReadOnlyList<WorkflowOutboundMessage>> Sent { get; } = [];

		public List<WorkflowPurgeFilter> PurgeFilters { get; } = [];

		/// <summary>The execution id supplied on each state read, in order — <see langword="null"/> once the client stops pinning one.</summary>
		public List<string?> StateReads { get; } = [];

		public Queue<WorkflowSnapshot?> States { get; } = new();

		/// <summary>The history returned for any execution.</summary>
		public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

		public bool CanReviveForRerun { get; init; } = true;

		public string HubName => "test-hub";

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		{
			Created.Add(request);
			return Task.CompletedTask;
		}

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		{
			Sent.Add(messages);
			return Task.CompletedTask;
		}

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
		{
			StateReads.Add(executionId);
			return Task.FromResult(States.Count > 0 ? States.Dequeue() : null);
		}

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		{
			PurgeFilters.Add(filter);
			return Task.FromResult(new WorkflowPurgeResult(7));
		}

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => Task.FromResult(History);

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
