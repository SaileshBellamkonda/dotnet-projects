// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkAvailableSignal"/>'s own contract directly. This does not need a dedicated test
/// for "the poll-only path still makes progress" — every claim in every other file in this kit already runs
/// through whatever mode the factory's store is configured with, so that guarantee is already exhaustively
/// covered by the rest of the suite. What is unique to this file is <see cref="IWorkAvailableSignal.WaitForWorkAsync"/>
/// itself: correctness never depends on a signal actually arriving (see the interface's own remarks), so a
/// conformant implementation must never hang past its timeout and must never throw merely because no work showed
/// up.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Proves <see cref="IWorkAvailableSignal.WaitForWorkAsync"/> returns once its timeout elapses for the
	/// <see cref="WorkflowWorkItemKind.Workflow"/> kind when no work is pending, rather than hanging indefinitely.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForWorkAsync_WithNoWorkPending_ReturnsAtOrBeforeTheTimeout()
	{
		if (Store is not IWorkAvailableSignal signal)
		{
			return;
		}

		TimeSpan timeout = TimeSpan.FromMilliseconds(500);
		DateTime before = DateTime.UtcNow;

		await signal.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, timeout, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(DateTime.UtcNow - before < timeout + TimeSpan.FromSeconds(5), "WaitForWorkAsync must not hang well past its own timeout when no work is pending.");
	}

	/// <summary>
	/// Repeats the no-work timeout guarantee for the <see cref="WorkflowWorkItemKind.Entity"/> kind, confirming
	/// the contract holds independently of which work-item kind is being waited on.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForWorkAsync_ForEntityKind_WithNoWorkPending_ReturnsAtOrBeforeTheTimeout()
	{
		if (Store is not IWorkAvailableSignal signal)
		{
			return;
		}

		TimeSpan timeout = TimeSpan.FromMilliseconds(500);
		DateTime before = DateTime.UtcNow;

		await signal.WaitForWorkAsync(WorkflowWorkItemKind.Entity, timeout, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(DateTime.UtcNow - before < timeout + TimeSpan.FromSeconds(5), "WaitForWorkAsync must not hang well past its own timeout when no work is pending.");
	}

	/// <summary>
	/// Proves a cancellation token passed to <see cref="IWorkAvailableSignal.WaitForWorkAsync"/> is honored: an
	/// already-cancelled token must surface as <see cref="OperationCanceledException"/> rather than being
	/// swallowed or ignored until the timeout.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForWorkAsync_WhenCancelled_ObservesCancellation()
	{
		if (Store is not IWorkAvailableSignal signal)
		{
			return;
		}

		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => signal.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellation.Token)).ConfigureAwait(false);
	}

	/// <summary>
	/// The terminal-instance dead-letter guard: an ordinary message arriving after an instance has already
	/// failed must not resurrect it, so the instance remains unclaimable after the message is checkpointed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ToAFailedInstance_IsNotClaimable()
	{
		// The terminal-instance dead-letter guard: an ordinary message arriving after an instance has already
		// failed must not resurrect it — nobody is listening, and a stray raised event or a late step response
		// silently reviving a failed instance would be a correctness bug, not a feature.
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			status: WorkflowStatus.Failed), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// The one bypass to the dead-letter guard above: a message opting in via <c>RevivesTerminalInstance</c>
	/// must reach the failed instance's inbox and make it claimable again, carrying the reviving payload.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ToAFailedInstance_WithRevivesTerminalInstance_BecomesClaimable()
	{
		// The one bypass to the guard above: a rewind IS the revival, so a message that opts in via
		// RevivesTerminalInstance must reach the failed instance's inbox instead of being dead-lettered.
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			status: WorkflowStatus.Failed), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"ExecutionRewound"}""", RevivesTerminalInstance = true }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? revivedClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(revivedClaim);
		Assert.Equal(instanceId, revivedClaim.InstanceId);
		Assert.Contains(revivedClaim.Messages, m => m.Payload.Contains("ExecutionRewound", StringComparison.Ordinal));
	}

	/// <summary>
	/// Exercises the claim-then-wait-then-retry loop <c>TryClaimWorkflowAsync</c> uses internally: a claim
	/// started before any work exists must still discover work created shortly afterward, regardless of whether
	/// the factory's store is push-notified or degraded to polling.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_StillFindsWorkThatArrivesWhileWaiting()
	{
		// Exercises the exact claim-then-wait-then-retry loop TryClaimWorkflowAsync itself uses internally,
		// proving that whatever WaitForWorkAsync mode the factory configured (push-notified or degraded to
		// polling — the conformance kit doesn't know or care which), a claim started before work exists still
		// discovers it once it's created, rather than needing a fresh claim call.
		Task<WorkflowClaim?> claimTask = Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim? claim = await claimTask.ConfigureAwait(true);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
	}
}
