// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Provisioning and run-state for a store's backing resources.
/// </summary>
/// <remarks>
/// Owned by the host, not by <c>WorkflowWorker</c>. A worker holds a store it never starts, which is deliberate:
/// one store commonly backs both a worker and a client in the same process, and whichever of them happened to
/// start first would otherwise own a lifetime the other depends on.
/// </remarks>
public interface IWorkflowStoreLifecycle
{
	/// <summary>Gets the name isolating this store's data from every other deployment sharing the same backing system.</summary>
	string HubName { get; }

	/// <summary>Creates the backing resources if they do not already exist.</summary>
	/// <param name="cancellationToken">A token to observe while provisioning.</param>
	/// <returns>A task that completes once the resources exist.</returns>
	/// <remarks>Idempotent: safe to call on every startup, including concurrently from several hosts.</remarks>
	Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default);

	/// <summary>Deletes the backing resources and everything in them.</summary>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task that completes once the resources are gone.</returns>
	/// <remarks>Destructive and unrecoverable — every instance, history and queued message under this hub is lost.</remarks>
	Task DeleteAsync(CancellationToken cancellationToken = default);

	/// <summary>Starts whatever background work the store needs to serve requests.</summary>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task that completes once the store is ready.</returns>
	Task StartAsync(CancellationToken cancellationToken = default);

	/// <summary>Stops the store.</summary>
	/// <param name="isForced"><see langword="true"/> to stop without waiting for in-flight work; otherwise <see langword="false"/>.</param>
	/// <param name="cancellationToken">A token to observe while stopping.</param>
	/// <returns>A task that completes once the store has stopped.</returns>
	Task StopAsync(bool isForced, CancellationToken cancellationToken = default);
}
