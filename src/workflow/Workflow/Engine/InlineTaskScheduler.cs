// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A <see cref="TaskScheduler"/> that runs every task synchronously, inline, on whichever thread queues it.
/// </summary>
/// <remarks>
/// Determinism-critical: pairs with <see cref="WorkflowReplayExecutor"/>'s private
/// <see cref="SynchronizationContext"/> to guarantee a workflow body's <c>await</c> continuations run
/// single-threaded and in strict resumption order — never hopping to the .NET thread pool, where ordering (and
/// therefore replay determinism) would no longer be guaranteed.
/// </remarks>
internal sealed class InlineTaskScheduler : TaskScheduler
{
	/// <inheritdoc/>
	public override int MaximumConcurrencyLevel => 1;

	/// <inheritdoc/>
	protected override void QueueTask(Task task) => TryExecuteTask(task);

	/// <inheritdoc/>
	protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

	/// <inheritdoc/>
	protected override IEnumerable<Task> GetScheduledTasks() => [];
}
