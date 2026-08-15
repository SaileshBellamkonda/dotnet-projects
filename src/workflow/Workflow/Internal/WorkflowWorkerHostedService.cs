// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Owns the store's and the worker's lifetimes alongside the host's.
/// </summary>
/// <param name="store">The registered storage provider: provisioned, started and stopped here.</param>
/// <param name="worker">The worker built from every accumulated workflow, step and middleware registration.</param>
/// <remarks>
/// <see cref="IWorkflowStoreLifecycle"/> is explicit that the store's run-state belongs to the host rather than
/// to <see cref="WorkflowWorker"/> — one store commonly backs both a worker and a client in the same process, and
/// whichever started first would otherwise own a lifetime the other depends on. This hosted service is that host,
/// so it starts the store as well as the worker. Nothing else does, and a store left unstarted would silently run
/// without whatever background work it needs to serve requests — for the PostgreSQL provider, its LISTEN/NOTIFY
/// loops.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the DI container via AddHostedService<WorkflowWorkerHostedService>().")]
internal sealed class WorkflowWorkerHostedService(IWorkflowStore store, WorkflowWorker worker) : IHostedService
{
	/// <inheritdoc/>
	/// <remarks>
	/// The store is provisioned, then started, then the worker — a dispatcher must never claim work from a store
	/// that is not yet serving requests. Every call observes <paramref name="cancellationToken"/> directly, so a
	/// host shutting down mid-startup is not left waiting on any of them.
	/// </remarks>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await store.StartAsync(cancellationToken).ConfigureAwait(false);
		await worker.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The reverse order, and the store goes last for the same reason it started first: the worker's graceful
	/// drain is still checkpointing through it. The store is stopped even if the worker's stop throws, since
	/// leaving its background loops running would outlive the host.
	/// </remarks>
	public async Task StopAsync(CancellationToken cancellationToken)
	{
		try
		{
			await worker.StopAsync(forced: false, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await store.StopAsync(isForced: false, cancellationToken).ConfigureAwait(false);
		}
	}
}
