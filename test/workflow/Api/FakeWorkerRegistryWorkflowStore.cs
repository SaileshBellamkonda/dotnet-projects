// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also keeps a worker registry, scripted through <see cref="Workers"/>.
/// </summary>
/// <remarks>A type of its own so that the plain fake stays a store that cannot.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeWorkerRegistryWorkflowStore : FakeWorkflowStore, IWorkflowWorkerRegistry
{
	/// <summary>Gets or sets the workers listed, or <see langword="null"/> to script a proxy whose store keeps none.</summary>
	public IReadOnlyList<WorkflowWorkerInfo>? Workers { get; set; } = [];

	/// <summary>Gets or sets the failure a registration ends in, or <see langword="null"/> for one that succeeds.</summary>
	public Exception? RegisterException { get; set; }

	/// <summary>Gets the registration last received.</summary>
	public WorkflowWorkerRegistration? LastRegistration { get; private set; }

	/// <summary>Gets the id last given a heartbeat.</summary>
	public string? LastHeartbeatWorkerId { get; private set; }

	/// <summary>Gets the id last removed.</summary>
	public string? LastRemovedWorkerId { get; private set; }

	/// <inheritdoc/>
	public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
	{
		LastRegistration = registration;
		return RegisterException is not null ? Task.FromException(RegisterException) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		LastHeartbeatWorkerId = workerId;
		return Task.FromResult(Workers?.Any(worker => string.Equals(worker.WorkerId, workerId, StringComparison.Ordinal)) ?? false);
	}

	/// <inheritdoc/>
	public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		LastRemovedWorkerId = workerId;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
		=> Task.FromResult(Workers);

	/// <summary>Builds a listed worker that runs the given definitions.</summary>
	/// <param name="workerId">The worker's id.</param>
	/// <param name="isStale">Whether it has gone silent.</param>
	/// <param name="registeredAt">When it last registered.</param>
	/// <param name="definitions">What it runs.</param>
	/// <returns>The worker.</returns>
	public static WorkflowWorkerInfo Worker(
		string workerId,
		bool isStale = false,
		DateTime? registeredAt = null,
		params WorkflowDefinitionDescriptor[] definitions)
		=> new()
		{
			WorkerId = workerId,
			HeartbeatInterval = TimeSpan.FromSeconds(30),
			RegisteredAt = registeredAt ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			LastHeartbeatAt = new DateTime(2026, 1, 1, 0, 5, 0, DateTimeKind.Utc),
			IsStale = isStale,
			Definitions = definitions,
		};
}
