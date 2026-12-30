// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>A processor that stays in a dispatch, or holds, until the test lets it go, as the real one does while the store is away.</summary>
internal sealed class GatedProcessor : IWorkflowTriggerProcessor
{
	/// <summary>Gets what completes when a dispatch has started.</summary>
	public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets what settles the dispatches.</summary>
	public TaskCompletionSource<WorkflowTriggerResult> Settle { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets or sets what ends the hold; <see langword="null"/> when nothing is held.</summary>
	public TaskCompletionSource? Release { get; set; }

	public Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		_ = Entered.TrySetResult();
		return Settle.Task.WaitAsync(cancellationToken);
	}

	public Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default)
		=> Release?.Task.WaitAsync(cancellationToken) ?? Task.CompletedTask;
}
