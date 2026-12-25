// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The registry of the workers of the hub.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowWorkerRegistry
{
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="registration"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="registration"/> exceeds the limits or is otherwise invalid.</exception>
	public async Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(registration);
		if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
		{
			throw new ArgumentException(problem, nameof(registration));
		}

		// Copies, as the caller keeps its lists.
		WorkflowDefinitionDescriptor[] definitions = [.. registration.Definitions];
		WorkflowStepDescriptor[] steps = [.. registration.Steps];

		await ExecuteAsync((hub, now) => hub.Workers[registration.WorkerId] = new InMemoryWorker
		{
			HeartbeatInterval = registration.HeartbeatInterval,
			Definitions = definitions,
			Steps = steps,
			RegisteredAt = now,
			LastHeartbeatAt = now,
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Workers.TryGetValue(workerId, out InMemoryWorker? worker))
			{
				return false;
			}

			worker.LastHeartbeatAt = now;
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		await ExecuteAsync((hub, _) => hub.Workers.Remove(workerId), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
		=> await ExecuteAsync<IReadOnlyList<WorkflowWorkerInfo>>((hub, now) =>
			[.. hub.Workers
				.OrderBy(entry => entry.Key, StringComparer.Ordinal)
				.Select(entry => new WorkflowWorkerInfo
				{
					WorkerId = entry.Key,
					HeartbeatInterval = entry.Value.HeartbeatInterval,
					RegisteredAt = entry.Value.RegisteredAt,
					LastHeartbeatAt = entry.Value.LastHeartbeatAt,
					IsStale = entry.Value.LastHeartbeatAt < now - (entry.Value.HeartbeatInterval * WorkflowWorkerRegistryLimits.STALE_AFTER_INTERVALS),
					Definitions = [.. entry.Value.Definitions],
					Steps = [.. entry.Value.Steps],
				})], cancellationToken).ConfigureAwait(false);
}
