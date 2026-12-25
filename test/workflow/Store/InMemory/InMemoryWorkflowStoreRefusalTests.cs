// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests how the store refuses a call: through the task it returns, and with nothing of the call applied.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreRefusalTests : IAsyncDisposable
{
	private const string FOREIGN_ID = "not-issued-by-this-store";

	/// <summary>Every member that refuses an argument, each called with one it refuses.</summary>
	private static readonly Dictionary<string, Func<InMemoryWorkflowStore, Task>> _calls = new(StringComparer.Ordinal)
	{
		["create"] = store => store.CreateWorkflowAsync(null!),
		["send"] = store => store.SendMessagesAsync(null!),
		["query"] = store => store.QueryAsync(null!),
		["count"] = store => store.CountAsync(null!),
		["purge"] = store => store.PurgeInstancesAsync(null!),
		["state"] = store => store.GetWorkflowStateAsync(" ", null),
		["executions"] = store => store.GetAllExecutionStatesAsync(" "),
		["history"] = store => store.GetHistoryEventsAsync("one", " "),
		["renew workflow"] = store => store.RenewWorkflowLockAsync(" ", "token"),
		["abandon workflow"] = store => store.AbandonWorkflowAsync("one", " "),
		["abandon workflow with a delay"] = store => store.AbandonWorkflowAsync(" ", "token", TimeSpan.Zero),
		["release workflow"] = store => store.ReleaseWorkflowAsync("one", null!),
		["renew step"] = store => store.RenewStepLockAsync(FOREIGN_ID, "token"),
		["abandon step"] = store => store.AbandonStepAsync(FOREIGN_ID, "token"),
		["abandon step with a delay"] = store => store.AbandonStepAsync("", "token", TimeSpan.Zero),
		["checkpoint"] = store => store.CheckpointWorkflowAsync(null!),
		["checkpoint of a foreign message"] = store => store.CheckpointWorkflowAsync(EmptyCheckpoint("one", "token") with { ConsumedMessageIds = [FOREIGN_ID] }),
		["complete step"] = store => store.CompleteStepAsync(null!),
		["complete a foreign step"] = store => store.CompleteStepAsync(Completion(FOREIGN_ID, "token", "one")),
		["step queue"] = store => store.GetStepQueueAsync(" "),
		["register worker"] = store => store.RegisterWorkerAsync(null!),
		["register a worker without an interval"] = store => store.RegisterWorkerAsync(new() { WorkerId = "worker", HeartbeatInterval = TimeSpan.Zero }),
		["heartbeat"] = store => store.HeartbeatWorkerAsync(" "),
		["remove worker"] = store => store.RemoveWorkerAsync(null!),
		["append logs"] = store => store.AppendLogsAsync(null!),
		["append logs without an instance"] = store => store.AppendLogsAsync(new() { InstanceId = " ", ExecutionId = "first", Entries = [] }),
		["append logs without an entry size"] = store => store.AppendLogsAsync(new() { InstanceId = "one", ExecutionId = "first", Entries = [], MaxEntryBytes = 0 }),
		["get logs"] = store => store.GetLogsAsync(null!),
		["get logs without a page size"] = store => store.GetLogsAsync(new() { InstanceId = "one", ExecutionId = "first", PageSize = 0 }),
		["get entity"] = store => Entities(store).GetEntityAsync(" ", includeState: false),
		["query entities"] = store => Entities(store).QueryEntitiesAsync(null!),
		["entity backlog"] = store => Entities(store).ListEntityBacklogAsync(" ", 1),
		["list for cleanup"] = store => Entities(store).ListEntitiesForCleanupAsync(null!),
		["apply cleanup"] = store => Entities(store).ApplyEntityCleanupAsync(null!),
		["apply cleanup without names"] = store => Entities(store).ApplyEntityCleanupAsync(new() { InstanceIds = null! }),
		["count entities"] = store => Insights(store).CountEntitiesAsync(null!),
		["trend"] = store => Insights(store).GetTrendAsync(null!),
		["trend without an interval"] = store => Insights(store).GetTrendAsync(new() { TimeFrom = DateTime.UtcNow, TimeTo = DateTime.UtcNow, Bucket = TimeSpan.Zero }),
		["history page without an instance"] = store => Insights(store).GetHistoryPageAsync(" ", "first", null, null),
		["history page without an execution"] = store => Insights(store).GetHistoryPageAsync("one", " ", null, null),
		["history page without a size"] = store => Insights(store).GetHistoryPageAsync("one", "first", null, 0),
		["recent runs without a name"] = store => Insights(store).GetRecentRunsAsync(null!, 1),
		["recent runs without a count"] = store => Insights(store).GetRecentRunsAsync("Order", 0, includeHidden: true),
		["children without a parent"] = store => Insights(store).QueryChildWorkflowsAsync(" ", ["first"], 1, null),
		["children without executions"] = store => Insights(store).QueryChildWorkflowsAsync("one", null!, 1, null),
		["children of no execution"] = store => Insights(store).QueryChildWorkflowsAsync("one", [], 1, null),
		["children without a page size"] = store => Insights(store).QueryChildWorkflowsAsync("one", ["first"], 0, null),
		["get approval"] = store => Approvals(store).GetApprovalAsync(" "),
		["query approvals"] = store => Approvals(store).QueryApprovalsAsync(null!),
		["query approvals without a page size"] = store => Approvals(store).QueryApprovalsAsync(new() { PageSize = 0 }),
		["resolve approval"] = store => Approvals(store).ResolveApprovalAsync(null!),
		["acknowledge a foreign notice"] = store => Approvals(store).AcknowledgeApprovalNoticeAsync(FOREIGN_ID, "token"),
		["acknowledge a notice without a token"] = store => Approvals(store).AcknowledgeApprovalNoticeAsync(FOREIGN_ID, " "),
		["abandon a foreign notice"] = store => Approvals(store).AbandonApprovalNoticeAsync(FOREIGN_ID, "token", TimeSpan.Zero),
		["abandon a notice with a negative delay"] = store => Approvals(store).AbandonApprovalNoticeAsync(Guid.Empty.ToString(), "token", TimeSpan.FromTicks(-1)),
		["create schedule"] = store => store.CreateScheduleAsync(null!, null, null),
		["get schedule"] = store => store.GetScheduleAsync(" "),
		["query schedules"] = store => store.QuerySchedulesAsync(null!),
		["query schedules without a page size"] = store => store.QuerySchedulesAsync(new() { PageSize = 0 }),
		["update schedule"] = store => store.UpdateScheduleAsync(null!, 1, null, null),
		["pause schedule"] = store => store.SetSchedulePausedAsync(" ", true, null, null, null),
		["delete schedule"] = store => store.DeleteScheduleAsync(null!, null),
		["claim a schedule without a lease"] = store => store.TryClaimDueScheduleAsync(TimeSpan.Zero),
		["complete schedule round"] = store => store.CompleteScheduleRoundAsync(null!),
		["start scheduled without a schedule"] = store => store.StartScheduledAsync(" ", 1, []),
		["start scheduled without requests"] = store => store.StartScheduledAsync("nightly", 1, null!),
	};

	private readonly InMemoryWorkflowStore _store = new(new() { HubName = "refusals" });

	public static TheoryData<string> Calls => [.. _calls.Keys];

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	// A caller on an error path may only observe the task, so a call that throws instead would pass it by.
	[Theory]
	[MemberData(nameof(Calls))]
	public async Task AMemberGivenAnArgumentItRefuses_FaultsItsTask(string call)
	{
		Task refused = _calls[call](_store);

		await Assert.ThrowsAnyAsync<ArgumentException>(() => refused);
	}

	// The bad message comes last, so that a store that checks as it applies has applied something by then.
	[Theory]
	[InlineData("message")]
	[InlineData("timer")]
	[InlineData("bootstrap")]
	public async Task CheckpointWorkflowAsync_WithAMessageWithoutATarget_ChangesNothing(string kind)
	{
		WorkflowClaim claim = await ClaimNewAsync("one");
		WorkflowOutboundMessage good = Bootstrapping("child");
		WorkflowOutboundMessage bad = kind == "bootstrap" ? Bootstrapping(null!) : Message(null!);
		WorkflowStoreCheckpoint checkpoint = EmptyCheckpoint("one", claim.LockToken) with
		{
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			NewHistoryEvents = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "{}" }],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [good],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = "one", ExecutionId = claim.ExecutionId },
				Name = "Order",
				Status = WorkflowStatus.Running,
			},
		};
		WorkflowStoreCheckpoint refused = kind == "timer"
			? checkpoint with { TimerMessages = [bad] }
			: checkpoint with { WorkflowMessages = [good, bad] };

		await Assert.ThrowsAsync<WorkflowStoreException>(() => _store.CheckpointWorkflowAsync(refused, TestContext.Current.CancellationToken));

		Assert.Empty(await _store.GetHistoryEventsAsync("one", claim.ExecutionId, TestContext.Current.CancellationToken));
		Assert.Equal(WorkflowStatus.Pending, (await ReadAsync("one"))?.Status);
		Assert.Null(await ReadAsync("child"));

		// The lease and the message it claimed are still there.
		await _store.CheckpointWorkflowAsync(checkpoint, TestContext.Current.CancellationToken);
	}

	[Fact]
	public async Task CompleteStepAsync_WithAResponseWithoutATarget_KeepsTheStep()
	{
		WorkflowClaim claim = await ClaimNewAsync("one");
		await _store.CheckpointWorkflowAsync(
			EmptyCheckpoint("one", claim.LockToken) with { ExecutionId = claim.ExecutionId, StepMessages = [Message("one")] },
			TestContext.Current.CancellationToken);
		StepClaim step = Assert.IsType<StepClaim>(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));

		await Assert.ThrowsAsync<WorkflowStoreException>(
			() => _store.CompleteStepAsync(Completion(step.MessageId, step.LockToken, null!), TestContext.Current.CancellationToken));

		await _store.CompleteStepAsync(Completion(step.MessageId, step.LockToken, "one"), TestContext.Current.CancellationToken);
	}

	[Fact]
	public async Task SendMessagesAsync_WithAMessageWithoutATarget_DeliversNone()
	{
		await CreateAsync("one");

		await Assert.ThrowsAsync<WorkflowStoreException>(() => _store.SendMessagesAsync(
			[Message("one"), Bootstrapping("child"), Message(null!)], TestContext.Current.CancellationToken));

		Assert.Null(await ReadAsync("child"));
		Assert.Single((await ClaimAsync())!.Messages);
	}

	private static IWorkflowApprovalStore Approvals(InMemoryWorkflowStore store) => Assert.IsAssignableFrom<IWorkflowApprovalStore>((object)store);

	private static IWorkflowEntityStore Entities(InMemoryWorkflowStore store) => Assert.IsAssignableFrom<IWorkflowEntityStore>((object)store);

	private static IWorkflowInsightsStore Insights(InMemoryWorkflowStore store) => Assert.IsAssignableFrom<IWorkflowInsightsStore>((object)store);

	private static WorkflowOutboundMessage Message(string target) => new() { TargetInstanceId = target, Payload = "{}" };

	private static WorkflowOutboundMessage Bootstrapping(string target) => Message(target) with
	{
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = "first",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
		},
	};

	private static StepCompletion Completion(string messageId, string lockToken, string target)
		=> new() { MessageId = messageId, LockToken = lockToken, Response = Message(target) };

	private static WorkflowStoreCheckpoint EmptyCheckpoint(string instanceId, string lockToken) => new()
	{
		InstanceId = instanceId,
		ExecutionId = "first",
		ExecutionCreatedAt = DateTime.UtcNow,
		LockToken = lockToken,
		NewHistoryEvents = [],
		ConsumedMessageIds = [],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = [],
		State = null,
	};

	private Task CreateAsync(string instanceId)
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> ClaimAsync()
		=> _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimNewAsync(string instanceId)
	{
		await CreateAsync(instanceId).ConfigureAwait(false);
		return Assert.IsType<WorkflowClaim>(await ClaimAsync().ConfigureAwait(false));
	}

	private Task<WorkflowSnapshot?> ReadAsync(string instanceId)
		=> _store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken);
}
