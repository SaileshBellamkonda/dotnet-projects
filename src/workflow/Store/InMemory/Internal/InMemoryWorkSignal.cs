// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Tells the waiters of one task hub that work arrived, apart for the workflow pool and the entity pool.
/// </summary>
/// <remarks>
/// Each pool has one task that every waiter of the moment shares, so a waiter that gives up leaves nothing behind.
/// Raising the signal completes that task and starts the next one. The caller of either member holds
/// <see cref="InMemoryWorkflowDatabase.Gate"/>.
/// </remarks>
internal sealed class InMemoryWorkSignal
{
	private TaskCompletionSource _workflows = NewSource();
	private TaskCompletionSource _entities = NewSource();

	/// <summary>Gets the task that the next raise of a pool completes.</summary>
	/// <param name="kind">The pool.</param>
	/// <returns>The task.</returns>
	internal Task Next(WorkflowWorkItemKind kind) => (kind == WorkflowWorkItemKind.Entity ? _entities : _workflows).Task;

	/// <summary>Wakes everyone who waits on a pool.</summary>
	/// <param name="kind">The pool.</param>
	internal void Raise(WorkflowWorkItemKind kind)
	{
		ref TaskCompletionSource source = ref kind == WorkflowWorkItemKind.Entity ? ref _entities : ref _workflows;
		source.SetResult();
		source = NewSource();
	}

	// A waiter must not resume on the thread that raises the signal, which holds the lock.
	private static TaskCompletionSource NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
