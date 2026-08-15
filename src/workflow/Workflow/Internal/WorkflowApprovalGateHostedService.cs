// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Runs a <see cref="WorkflowApprovalGateDispatcher"/> for the lifetime of the host.
/// </summary>
/// <remarks>
/// The store is neither provisioned nor started here: a worker's own hosted service does that, and a host that only
/// delivers approvals talks to a deployment that already exists.
/// </remarks>
/// <param name="store">The store whose approval notices are delivered; it must implement <see cref="IWorkflowApprovalStore"/>.</param>
/// <param name="createDispatcher">Builds the dispatcher over the store's approval facet.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the DI container via AddWorkflowApprovalGate.")]
internal sealed class WorkflowApprovalGateHostedService(
	IWorkflowStore store,
	Func<IWorkflowApprovalStore, WorkflowApprovalGateDispatcher> createDispatcher) : IHostedService, IDisposable
{
	private WorkflowApprovalGateDispatcher? _dispatcher;

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The store does not implement <see cref="IWorkflowApprovalStore"/>, so there would never be anything to deliver.</exception>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		IWorkflowApprovalStore approvals = store as IWorkflowApprovalStore
			?? throw new WorkflowStoreConfigurationException(
				$"An approval gate is registered, but the workflow store '{store.GetType().Name}' keeps no approvals: it does not implement {nameof(IWorkflowApprovalStore)}.");

		_dispatcher ??= createDispatcher(approvals);
		await _dispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task StopAsync(CancellationToken cancellationToken)
	{
		if (_dispatcher is not null)
		{
			await _dispatcher.StopAsync(forced: false, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _dispatcher?.Dispose();
}
