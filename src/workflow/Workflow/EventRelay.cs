// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Answers questions about the built-in event relay workflow, <see cref="WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME"/>.
/// </summary>
/// <remarks>
/// Register it on a worker with <c>AddEventRelayWorkflow</c> and start it with an <see cref="EventRelayWorkflowInput"/>,
/// hidden, and only from trusted host code that chose the target.
/// </remarks>
public static class EventRelay
{
	/// <summary>Gets whether a worker of the task hub can run the relay.</summary>
	/// <param name="registry">The hub's worker registry, or <see langword="null"/> when its store keeps none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> when a worker that is not stale lists the relay, or
	/// when there is no registry to ask, and <see langword="false"/> otherwise.
	/// </returns>
	/// <exception cref="Store.Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	public static async Task<bool> IsServedAsync(IWorkflowWorkerRegistry? registry, CancellationToken cancellationToken = default)
	{
		if (registry is null || await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false) is not { } workers)
		{
			return true;
		}

		return workers.Any(static worker => !worker.IsStale && worker.Definitions.Any(static definition =>
			definition is { Kind: WorkflowDefinitionKind.Workflow, Name: WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME, Version: WorkflowConstants.WORKFLOW_EVENT_RELAY_VERSION }));
	}
}
