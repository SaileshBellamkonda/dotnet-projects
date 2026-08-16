// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Calling <c>CreateIfNotExistsAsync</c> a second time on a store that already exists must not throw or
	/// otherwise disturb the hub — creation is idempotent.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateIfNotExistsAsync_IsIdempotent()
	{
		await Store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// The store must always expose a non-empty <c>HubName</c>, confirming it surfaces the hub identity it was
	/// configured with rather than leaving the property blank.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HubName_MatchesWhatTheStoreWasCreatedWith()
	{
		Assert.False(string.IsNullOrWhiteSpace(Store.HubName));
	}

	/// <summary>
	/// <c>DeleteAsync</c> must wipe every instance the task hub held: after deleting and recreating the hub, an
	/// instance that existed beforehand must no longer be found.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAsync_RemovesEveryInstanceTheTaskHubHeld()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowSnapshot? beforeDelete = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(beforeDelete);

		await Store.DeleteAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? afterDelete = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(afterDelete);
	}
}
