// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStateStoreConformanceTests
{
	/// <summary>
	/// The baseline case: a filter matching a completed instance's creation window and status deletes exactly
	/// that instance, reports one deletion, and the instance is then unreachable by a direct lookup.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithAMatchingFilter_RemovesTheInstanceAndReportsOne()
	{
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddMinutes(-1), CreatedTimeTo = createdAt.AddMinutes(1), RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.Null(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Filtering by <c>InstanceIds</c> targets exactly the named instance, even when a second instance created
	/// at the same instant would otherwise be indistinguishable under every other predicate.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_ByInstanceId_RemovesOnlyThatInstance()
	{
		// THE PREDICATE THAT NAMES AN INSTANCE. Every other predicate describes one, so two instances created at the
		// same instant -- a bulk start, a coarse timestamp, an import -- are indistinguishable to them. Both are
		// seeded here precisely so a store that ignores InstanceIds and falls back to the time window deletes the
		// wrong one, or both, instead of passing.
		(string target, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);
		(string bystander, _, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter
			{
				InstanceIds = [target],
				CreatedTimeFrom = createdAt.AddDays(-1),
				RuntimeStatus = [],
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.Null(await Store.GetWorkflowStateAsync(target, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.NotNull(await Store.GetWorkflowStateAsync(bystander, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>An empty <c>InstanceIds</c> names no instance, so the purge deletes none; only <see langword="null"/> leaves the ids out.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithAnEmptyInstanceIdList_RemovesNothing()
	{
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { InstanceIds = [], CreatedTimeFrom = createdAt.AddDays(-1), RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, result.DeletedInstanceCount);
		Assert.NotNull(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// <c>InstanceIds</c> narrows the purge rather than overriding it: naming an instance that fails the status
	/// filter still leaves it untouched, so the predicates combine with AND, not OR.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_ByInstanceId_IsIntersectedWithTheOtherPredicates()
	{
		// Additive, not overriding. A store that treated InstanceIds as "purge these regardless" would pass the test
		// above and quietly delete a running instance that a status filter was there to protect.
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter
			{
				InstanceIds = [instanceId],
				CreatedTimeFrom = createdAt.AddDays(-1),
				RuntimeStatus = [WorkflowStatus.Running],
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, result.DeletedInstanceCount);
		Assert.NotNull(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// A <see langword="null"/> <c>InstanceIds</c> must not be read as "match nothing" — an existing filtered
	/// purge that never specified instance IDs still deletes by its other predicates as before.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithNoInstanceIds_StillPurgesByTheOtherPredicates()
	{
		// The back-compatibility guard. A store that read a null InstanceIds as "match nothing" would turn every
		// existing filtered purge into a no-op that still reports success.
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { InstanceIds = null, CreatedTimeFrom = createdAt.AddDays(-1), RuntimeStatus = [] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.Null(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// A created-time window that excludes the instance's actual creation time purges nothing, leaving the
	/// instance retrievable afterward.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_OutsideTheCreatedTimeRange_LeavesTheInstanceUntouched()
	{
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddDays(1), CreatedTimeTo = null, RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, result.DeletedInstanceCount);
		Assert.NotNull(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// A completion bound keeps an instance that was created before it and finished after it, which is what retention
	/// relies on. Checked with and without <c>InstanceIds</c>, which a store may serve from different queries.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithACompletionTimeBound_CountsFromWhenTheInstanceFinished(bool byInstanceId)
	{
		(string instanceId, DateTime createdAt, DateTime completedAt) = await SeedCompletedInstanceAsync(createdAt: DateTime.UtcNow.AddHours(-1)).ConfigureAwait(false);
		WorkflowPurgeFilter createdBeforeFinishedAfter = new()
		{
			InstanceIds = byInstanceId ? [instanceId] : null,
			CreatedTimeFrom = createdAt.AddMinutes(-1),
			CompletedTimeTo = createdAt.AddMinutes(30),
			RuntimeStatus = [WorkflowStatus.Completed],
		};

		WorkflowPurgeResult early = await Store.PurgeInstancesAsync(createdBeforeFinishedAfter, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowPurgeResult late = await Store.PurgeInstancesAsync(
			createdBeforeFinishedAfter with { CompletedTimeTo = completedAt.AddMinutes(1) },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, early.DeletedInstanceCount);
		Assert.Equal(1, late.DeletedInstanceCount);
	}

	/// <summary>
	/// An instance whose status is absent from <c>RuntimeStatus</c> survives the purge untouched, even though
	/// its creation window matches.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithAStatusNotInTheFilter_LeavesTheInstanceUntouched()
	{
		(string instanceId, DateTime createdAt, _) = await SeedCompletedInstanceAsync(status: WorkflowStatus.Failed).ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddMinutes(-1), CreatedTimeTo = createdAt.AddMinutes(1), RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, result.DeletedInstanceCount);
		Assert.NotNull(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// <c>Limit</c> caps how many matching instances a single purge call deletes: three eligible instances with
	/// a limit of two yields exactly two deletions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_WithALimit_RemovesNoMoreThanTheLimit()
	{
		DateTime windowStart = DateTime.UtcNow.AddMinutes(-1);
		for (int i = 0; i < 3; i++)
		{
			await SeedCompletedInstanceAsync().ConfigureAwait(false);
		}

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = windowStart, CreatedTimeTo = DateTime.UtcNow.AddMinutes(1), RuntimeStatus = [WorkflowStatus.Completed], Limit = 2 },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(2, result.DeletedInstanceCount);
	}
}
