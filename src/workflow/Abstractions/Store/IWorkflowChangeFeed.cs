// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tells a watcher that instances of the hub changed, so that it can read what changed without polling.
/// </summary>
/// <remarks>
/// An optional facet, like <see cref="IWorkflowLogStore"/>: no dispatch decision depends on it, so a provider without it
/// runs workflows exactly as one with it, and a host reports live updates as unavailable.
/// <para>
/// <strong>What is signalled.</strong> Every commit that changes what an instance shows: its creation, a checkpoint
/// (new history, state or scheduled steps), a step claim, a step completion, a step given back and an accepted
/// approval decision. Not signalled: log entries (their volume would swamp the feed; read them as they are wanted), the
/// removal of instances (purging, cleanup), a lease that ran out (nothing is committed when it does), and a message
/// that waits in an inbox (what it changes is signalled once the instance checkpoints). A watcher that must see those
/// reads on a timer as well.
/// </para>
/// <para>
/// <strong>When a signal is sent.</strong> After the change has committed, so that a watcher woken by it can read what
/// changed. A provider may send it a short time after the commit, and a signal can be lost when the process ends before
/// it is sent. A watcher that must not miss a change therefore also reads on a timer, and does not rely on a signal
/// arriving for every commit.
/// </para>
/// <para>
/// <strong>A signal is a hint, not data.</strong> It names an instance and an execution and carries no history. A
/// watcher reads what it needs after one (the history after the last sequence number it holds is contiguous, so a delta
/// read misses nothing), which is also why signals may be combined: a change that is signalled again before the
/// watcher took the first signal is delivered once.
/// </para>
/// <para>
/// <strong>Nothing is lost silently.</strong> The feed is allowed to drop signals, and says so. The first item of every
/// watch is <see cref="WorkflowChangeKind.ResyncRequired"/>, delivered once the watch is live: every change committed
/// after it is signalled, so a watcher that reads the state when it arrives, and then applies what follows, has no gap.
/// <see cref="WorkflowChangeKind.ResyncRequired"/> comes again whenever a signal may have been dropped: after the
/// provider's source of signals was lost and came back, when a provider failed to send a signal, and when a watcher
/// fell so far behind that its buffer could not hold them. It is never hidden by a <see cref="WorkflowChangeFilter"/>. A watcher that gets it reads again.
/// </para>
/// <para>
/// <strong>A slow watcher costs the others nothing.</strong> Each watch has a bounded buffer of its own; one that
/// overflows is sent <see cref="WorkflowChangeKind.ResyncRequired"/> followed by the newest signals, and never blocks
/// the source or another watcher.
/// </para>
/// </remarks>
public interface IWorkflowChangeFeed
{
	/// <summary>Watches the changes of the hub's instances that a filter selects.</summary>
	/// <param name="filter">Which changes to be told about.</param>
	/// <param name="cancellationToken">A token to observe while the watch runs.</param>
	/// <returns>
	/// A sequence that starts with <see cref="WorkflowChangeKind.ResyncRequired"/> and then yields a signal for each
	/// change as it is committed. It ends when the store stops or is disposed, and otherwise never.
	/// </returns>
	/// <remarks>
	/// The watch starts when enumeration does, not when this method is called. Cancelling the token ends the
	/// enumeration with an <see cref="OperationCanceledException"/>, as any asynchronous sequence does, and releases the
	/// watch. Several watches of one store share one connection to the database.
	/// </remarks>
	IAsyncEnumerable<WorkflowChange> WatchAsync(WorkflowChangeFilter filter, CancellationToken cancellationToken = default);
}
