// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a lease coordinator, stated by its harness. Every flag defaults to the behaviour of a coordinator that shares its leases through a store; an implementation clears the flags that do not hold.
/// </summary>
/// <remarks>
/// A flag does not excuse a failure: it selects the scenarios that apply. A coordinator that clears <see cref="HonoursTtl"/> is held to the scenario that says its leases outlive any time-to-live, and a scenario that a flag rules
/// out is reported as not applicable, never as passed.
/// </remarks>
public sealed class LeaseCoordinatorContractCapabilities
{
	/// <summary>Gets whether the coordinator ends a lease whose time-to-live ran out without a renewal.</summary>
	/// <value><see langword="true"/> by default. The in-process coordinator clears it: its leases last until they are disposed, and the scenario that checks this runs only when the flag is cleared.</value>
	public bool HonoursTtl { get; init; } = true;

	/// <summary>Gets whether the coordinator acts on <see cref="DeviceLeaseRequest.FailurePolicy"/> when the system behind it is unavailable.</summary>
	/// <value><see langword="true"/> by default. The in-process coordinator clears it: it has nothing to be unavailable, so a request is refused or granted alike under both policies.</value>
	public bool HonoursFailurePolicy { get; init; } = true;

	/// <summary>Gets whether a lease of the coordinator can be lost while it is held, which cancels <see cref="DeviceLease.LostToken"/>.</summary>
	/// <value><see langword="true"/> by default. A coordinator that clears it promises a token that never fires, and the scenario that checks this runs only when the flag is cleared.</value>
	public bool CanLoseLease { get; init; } = true;

	/// <summary>Gets whether the coordinator shares its leases with other processes.</summary>
	/// <value><see langword="true"/> by default. The scenarios give a shared coordinator a longer bound for every call, since its calls reach a store; they use a new key in every scenario either way, so what other runs left in the store does not matter.</value>
	public bool IsSharedAcrossProcesses { get; init; } = true;

	/// <summary>Gets whether a wait limit of the coordinator runs on the real clock.</summary>
	/// <value>
	/// <see langword="true"/> by default: the scenarios then use short wait limits and let real time pass. A coordinator that measures its waits on <see cref="ILeaseCoordinatorContractHarness.TimeProvider"/> and is given a
	/// <see cref="ManualTimeProvider"/> clears the flag, and the scenarios advance that clock instead.
	/// </value>
	public bool WaitsInRealTime { get; init; } = true;
}
