// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a command policy, stated by its harness. Every flag defaults to the behaviour of a policy that judges each command on its own text, and the harness clears the flag that does not hold.
/// </summary>
/// <remarks>A flag does not excuse a failure: it selects the scenarios that apply. A scenario that a flag rules out is reported as not applicable, never as passed.</remarks>
public sealed class CommandPolicyContractCapabilities
{
	/// <summary>Gets whether the decision of the policy for a call is the decision for each command of it, taken together.</summary>
	/// <value>
	/// <see langword="true"/> by default: a call is allowed when every command of it is allowed and refused when any command of it is refused, wherever the command stands in the list and whatever the commands around it are. A
	/// policy that judges the call as a whole (it limits the number of commands of a call, or refuses a batch of a size) clears the flag, and the scenario that mixes allowed and refused commands in one call is reported as not
	/// applicable.
	/// </value>
	public bool JudgesEachCommandOnItsOwn { get; init; } = true;

	/// <summary>Gets whether the decision of the policy depends on the call alone.</summary>
	/// <value>
	/// <see langword="true"/> by default: a call that the policy refuses is refused every time it is made and a call that it allows is allowed every time, and the answer to one call never depends on an earlier call or on a call that
	/// runs at the same time. A policy that keeps state (a rate limit, a budget of commands) clears the flag, and the scenarios that ask about the same call more than once or from several callers at once are reported as not
	/// applicable.
	/// </value>
	public bool DecidesPerCall { get; init; } = true;
}
