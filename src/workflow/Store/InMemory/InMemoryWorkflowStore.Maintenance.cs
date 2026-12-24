// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Periodic upkeep.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowStoreMaintenance
{
	/// <inheritdoc />
	/// <remarks>
	/// A round removes the silent workers of every hub of the database, as <see cref="InMemoryWorkflowStoreOptions.WorkerRetention"/>
	/// says. It removes no instance. It is one step under the lock, so no call finds another round running.
	/// </remarks>
	public Task<bool> RunMaintenanceAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync((_, now) =>
		{
			foreach (InMemoryHub hub in _database.Hubs)
			{
				PruneWorkers(hub, now);
			}

			return true;
		}, cancellationToken);

	/// <summary>Removes the workers silent for longer than the retention, and never one that is not stale yet.</summary>
	private void PruneWorkers(InMemoryHub hub, DateTime now)
	{
		string[] silent = [.. hub.Workers
			.Where(entry =>
			{
				TimeSpan stale = entry.Value.HeartbeatInterval * WorkflowWorkerRegistryLimits.STALE_AFTER_INTERVALS;
				return now - entry.Value.LastHeartbeatAt > (stale > options.WorkerRetention ? stale : options.WorkerRetention);
			})
			.Select(entry => entry.Key)];

		foreach (string workerId in silent)
		{
			hub.Workers.Remove(workerId);
		}
	}
}
