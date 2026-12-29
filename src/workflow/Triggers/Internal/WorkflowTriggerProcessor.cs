// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Not implemented yet.</summary>
internal sealed class WorkflowTriggerProcessor : IWorkflowTriggerProcessor
{
	/// <inheritdoc/>
	public Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
