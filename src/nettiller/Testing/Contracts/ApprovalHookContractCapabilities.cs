// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of an approval hook, stated by its harness. Every flag defaults to the behaviour of a hook that keeps no state, and the harness clears the flag that does not hold.
/// </summary>
/// <remarks>A flag does not excuse a failure: it selects the scenarios that apply. A scenario that a flag rules out is reported as not applicable, never as passed.</remarks>
public sealed class ApprovalHookContractCapabilities
{
	/// <summary>Gets whether the decision of the hook depends on the operation alone.</summary>
	/// <value>
	/// <see langword="true"/> by default: an operation that the hook refuses is refused every time it is asked, an operation that it allows is allowed every time, and the answer to one call never depends on an earlier call or on a call
	/// that runs at the same time. A hook that keeps state (a change window that closes, a budget of approvals, a four-eyes approval that waits for a second person) clears the flag, and the scenarios that ask about the same
	/// operation more than once or from several callers at once are reported as not applicable.
	/// </value>
	public bool DecidesPerRequest { get; init; } = true;

	/// <summary>Gets the longest time that a scenario waits for the answer of the hook before it fails the hook as one that does not return, because a hook must return at once.</summary>
	/// <value>Thirty seconds by default; a harness lowers it so that a hook that never returns runs into it quickly.</value>
	public TimeSpan AnswerBound { get; init; } = TimeSpan.FromSeconds(30);
}
