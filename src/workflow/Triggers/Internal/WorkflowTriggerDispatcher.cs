// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Checks and reads a message. The actions of a subscription are not implemented yet.</summary>
/// <param name="options">The options of the subscriptions, by name.</param>
/// <param name="parser">Turns a message into what an action works with.</param>
internal sealed class WorkflowTriggerDispatcher(IOptionsMonitor<WorkflowTriggerOptions> options, WorkflowTriggerMessageParser parser) : IWorkflowTriggerDispatcher
{
	/// <inheritdoc/>
	public Task<WorkflowTriggerResult> DispatchAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subscription);
		ArgumentNullException.ThrowIfNull(message);
		cancellationToken.ThrowIfCancellationRequested();

		return parser.TryParse(subscription, options.Get(subscription), message, out _, out WorkflowTriggerResult? result)
			? throw new NotImplementedException()
			: Task.FromResult(result);
	}
}
