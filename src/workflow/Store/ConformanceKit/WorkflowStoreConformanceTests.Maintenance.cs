// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// <c>RunMaintenanceAsync</c> must never remove or otherwise disturb a live, non-terminal instance: its state
	/// and execution ID must survive maintenance, and it must remain fully claimable afterward.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_NeverRemovesALiveNonTerminalInstance()
	{
		if (Store is not IWorkflowStoreMaintenance maintenance)
		{
			return;
		}

		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await maintenance.RunMaintenanceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(executionId, state.Instance.ExecutionId);

		// The instance is still fully functional afterward — maintenance touched no dispatch machinery.
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
	}

	/// <summary>
	/// Repeated back-to-back calls to <c>RunMaintenanceAsync</c> must not throw or otherwise misbehave —
	/// maintenance is safe to run idempotently, e.g. from an unattended, periodically scheduled job.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_IsIdempotentAcrossRepeatedCalls()
	{
		if (Store is not IWorkflowStoreMaintenance maintenance)
		{
			return;
		}

		await maintenance.RunMaintenanceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await maintenance.RunMaintenanceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await maintenance.RunMaintenanceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
