// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a lease store, stated by its harness. Every flag defaults to the behaviour of a store that is shared between processes and keeps time on its own clock; an implementation clears the flags that do not hold.
/// </summary>
/// <remarks>
/// A flag selects how the scenarios behave and does not excuse a failure. There is no flag for the time-to-live: a store that ignores it is not a store, so every store is held to the scenarios about expiry. A scenario that needs a
/// clock it cannot advance is reported as not applicable, never as passed.
/// </remarks>
public sealed class LeaseStoreContractCapabilities
{
	/// <summary>Gets whether the store is shared with other processes.</summary>
	/// <value><see langword="true"/> by default. The scenarios give a shared store a longer bound for every call, since its calls reach another system; they use a new key in every scenario either way, so what other runs left in the store does not matter.</value>
	public bool IsSharedAcrossProcesses { get; init; } = true;

	/// <summary>Gets whether a grant of the store expires on the real clock.</summary>
	/// <value>
	/// <see langword="true"/> by default: the scenarios then claim with short times to live and let real time pass. A store that keeps time on <see cref="ILeaseStoreContractHarness.TimeProvider"/> and is given a
	/// <see cref="ManualTimeProvider"/> clears the flag, and the scenarios advance that clock instead.
	/// </value>
	public bool ExpiresInRealTime { get; init; } = true;
}
