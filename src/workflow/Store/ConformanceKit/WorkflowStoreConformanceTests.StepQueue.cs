// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowStepQueueStore"/>: a step reads queued until a worker claims it, running while the lease
/// holds, queued again once the lease is given up or runs out, and is gone once completed; reading claims and changes
/// nothing. Skipped for a store without the facet.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	private const string SCHEDULED_STEP_PAYLOAD = """{"eventType":"StepScheduled"}""";

	/// <summary>A scheduled step reads queued, a claimed one running, and a completed one is no longer there.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueueAsync_FollowsAStepFromQueuedToRunningToGone()
	{
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		(string instanceId, string executionId) = await ScheduleAStepAsync().ConfigureAwait(false);

		WorkflowStepQueueEntry queued = Assert.Single(await ReadStepQueueAsync(stepQueue, instanceId).ConfigureAwait(false));
		Assert.False(queued.IsRunning);
		Assert.Equal(executionId, queued.ExecutionId);
		Assert.Equal(SCHEDULED_STEP_PAYLOAD, queued.Payload);

		// The reads above claimed nothing: the step is still there for a worker to take, for the first time.
		StepClaim claim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.InRange(claim.DequeueCount, 0, 1);
		Assert.True(Assert.Single(await ReadStepQueueAsync(stepQueue, instanceId).ConfigureAwait(false)).IsRunning);

		await Store.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = claim.MessageId,
				LockToken = claim.LockToken,
				Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepCompleted"}""" },
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Empty(await ReadStepQueueAsync(stepQueue, instanceId).ConfigureAwait(false));
	}

	/// <summary>A step whose lease ran out reads queued again, and reading it leaves it to be reclaimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueueAsync_AfterLeaseExpiry_ReadsTheStepQueuedAgain()
	{
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		(string instanceId, _) = await ScheduleAStepAsync().ConfigureAwait(false);
		StepClaim claim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.False(Assert.Single(await ReadStepQueueAsync(stepQueue, instanceId).ConfigureAwait(false)).IsRunning);
		StepClaim? reclaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(reclaim);
		Assert.Equal(claim.MessageId, reclaim.MessageId);
	}

	/// <summary>A step given up for a later attempt reads queued, though the hold keeps it from being claimed.</summary>
	[Theory]
	[InlineData(0)]
	[InlineData(30)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueueAsync_AnAbandonedStep_ReadsQueued(int retryDelaySeconds)
	{
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		(string instanceId, _) = await ScheduleAStepAsync().ConfigureAwait(false);
		StepClaim claim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		if (retryDelaySeconds == 0)
		{
			await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
		else
		{
			await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromSeconds(retryDelaySeconds), TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		Assert.False(Assert.Single(await ReadStepQueueAsync(stepQueue, instanceId).ConfigureAwait(false)).IsRunning);
	}

	/// <summary>Only the asked instance's steps are read, and an instance with none reads empty.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueueAsync_ForAnotherInstance_IsEmpty()
	{
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		_ = await ScheduleAStepAsync().ConfigureAwait(false);

		Assert.Empty(await ReadStepQueueAsync(stepQueue, NewInstanceId()).ConfigureAwait(false));
	}

	/// <summary>Gets the store's step queue facet, or skips the test for a store without one.</summary>
	private IWorkflowStepQueueStore RequireStepQueueStore()
	{
		Assert.SkipWhen(Store is not IWorkflowStepQueueStore, "The store does not implement IWorkflowStepQueueStore.");
		return (IWorkflowStepQueueStore)Store;
	}

	/// <summary>Creates an instance and checkpoints its start claim into one scheduled step.</summary>
	private async Task<(string InstanceId, string ExecutionId)> ScheduleAStepAsync()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				instanceId, executionId, executionCreatedAt, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = SCHEDULED_STEP_PAYLOAD }]),
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (instanceId, executionId);
	}

	/// <summary>Reads an instance's step queue, which a store with the facet always can.</summary>
	private static async Task<IReadOnlyList<WorkflowStepQueueEntry>> ReadStepQueueAsync(IWorkflowStepQueueStore stepQueue, string instanceId)
	{
		IReadOnlyList<WorkflowStepQueueEntry>? entries = await stepQueue.GetStepQueueAsync(instanceId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(entries);
		return entries;
	}
}
