// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Configuration options for the in-memory workflow store.
/// </summary>
public sealed class InMemoryWorkflowStoreOptions
{
	/// <summary>
	/// Gets or sets the name of the task hub the store instance is bound to. Required.
	/// </summary>
	public required string HubName { get; set; }

	/// <summary>
	/// Gets or sets how long a claimed workflow or step lease lasts before it becomes reclaimable by another worker,
	/// absent a renewal. Defaults to two minutes.
	/// </summary>
	public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

	/// <summary>
	/// Gets or sets how long a worker that has gone silent stays in the worker registry, listed as stale, before
	/// <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> removes it. Defaults to one day.
	/// </summary>
	/// <value>A duration above zero; the store is refused otherwise when it is resolved.</value>
	/// <remarks>A worker is never removed before it is stale, however short this is.</remarks>
	public TimeSpan WorkerRetention { get; set; } = TimeSpan.FromDays(1);
}
