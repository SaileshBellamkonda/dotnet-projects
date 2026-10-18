// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also reads its step queue.
/// </summary>
/// <remarks>A type of its own so that the plain fake stays a store that cannot.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeStepQueueWorkflowStore : FakeWorkflowStore, IWorkflowStepQueueStore
{
	/// <summary>Gets or sets what <see cref="GetStepQueueAsync"/> answers: <see langword="null"/> scripts a proxy whose store cannot read its queue.</summary>
	public IReadOnlyList<WorkflowStepQueueEntry>? StepQueue { get; set; } = [];

	/// <summary>Gets the instance whose queue was last read.</summary>
	public string? LastStepQueueInstanceId { get; private set; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowStepQueueEntry>?> GetStepQueueAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		LastStepQueueInstanceId = instanceId;
		return Task.FromResult(StepQueue);
	}
}
