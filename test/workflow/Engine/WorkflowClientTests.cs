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
public sealed partial class WorkflowClientTests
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

	private static WorkflowSnapshot Snapshot(string instanceId, string executionId, WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
		Name = "Payroll",
		Status = status,
	};
}
