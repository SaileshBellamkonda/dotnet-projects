// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Optional push notification that work has arrived, so dispatchers need not poll.
/// </summary>
/// <remarks>
/// Purely an optimisation, and deliberately not part of <see cref="IWorkflowStore"/>: correctness must never
/// depend on a signal arriving. A provider implementing this lets a dispatcher wait instead of polling, but a
/// missed or duplicated signal is harmless, because the claim call that follows is what actually determines
/// whether work exists.
/// </remarks>
public interface IWorkAvailableSignal
{
	/// <summary>Waits until work of the given kind may be available, or the timeout elapses.</summary>
	/// <param name="kind">Which queue to wait on.</param>
	/// <param name="timeout">How long to wait before returning regardless.</param>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns>A task that completes when work may be available or the timeout elapses.</returns>
	/// <remarks>
	/// Completing does not promise work exists — a signal is a hint, so the caller always follows it with a claim
	/// attempt that may legitimately come back empty.
	/// </remarks>
	Task WaitForWorkAsync(WorkflowWorkItemKind kind, TimeSpan timeout, CancellationToken cancellationToken = default);
}
