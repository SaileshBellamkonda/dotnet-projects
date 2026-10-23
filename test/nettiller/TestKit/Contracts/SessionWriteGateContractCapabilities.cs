// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The optional behaviours of a session write gate, stated by its harness. Every flag defaults to the behaviour of a gate that keeps no state and has nothing that can fail, and the harness sets or clears the flags that
/// do not hold.
/// </summary>
/// <remarks>
/// A flag does not excuse a failure: it selects the scenarios that apply. A gate that clears <see cref="DecidesPerWrite"/> is not held to the scenarios that ask it about the same write more than once, push several allowed writes
/// through it, or interleave writes, and expect the same decision every time; the scenarios that ask for refusals only (the denied writes, the failing gate and the cancelled token) still apply. A scenario that a flag rules out is
/// reported as not applicable, never as passed.
/// </remarks>
public sealed class SessionWriteGateContractCapabilities
{
	/// <summary>Gets whether the decision of the gate depends on the write alone.</summary>
	/// <value>
	/// <see langword="true"/> by default: a write that the gate denies is denied every time it is asked, a write that it allows is allowed every time, and the answer to one call never depends on an earlier call or on a call
	/// that runs at the same time. A gate that keeps state (a rate limit, a change window that closes, a budget of writes) clears the flag, and the scenarios that ask about the same write more than once (the session asks
	/// about a line of configuration twice in every send), push several allowed writes through the gate, follow a refusal with another write, or ask from several sessions at once are reported as not applicable.
	/// </value>
	public bool DecidesPerWrite { get; init; } = true;

	/// <summary>Gets whether the harness can make the gate fail.</summary>
	/// <value>
	/// <see langword="false"/> by default. A gate with nothing behind it (a fixed list of patterns) cannot fail. When it is <see langword="true"/>,
	/// <see cref="ISessionWriteGateContractHarness.CreateGateWithFailingDependencyAsync"/> returns a gate of the same implementation whose decision cannot be made, and the scenario of the failing gate runs.
	/// </value>
	public bool CanFail { get; init; }

	/// <summary>Gets the time bound that the composition around the gate puts on one call to it.</summary>
	/// <value>
	/// <see langword="null"/> by default: the harness sets no bound, and the scenario of a gate that never answers is reported as not applicable. When it is set, the container that the scenario builds is given this value as
	/// <c>NetTillerOptions.GovernanceCallTimeout</c>, <see cref="ISessionWriteGateContractHarness.CreateGateWithHangingDependencyAsync"/> returns a gate of the same implementation whose decision never comes, and the scenario holds the
	/// composition to refuse the write when the bound has passed, with the reason code <c>governance.timeout</c>, and not to let it through.
	/// </value>
	public TimeSpan? CallBound { get; init; }
}
