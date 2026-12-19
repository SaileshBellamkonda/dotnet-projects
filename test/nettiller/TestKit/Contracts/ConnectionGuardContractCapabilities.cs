// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The optional behaviours of a connection guard, stated by its harness. Every flag defaults to the behaviour of a guard that refuses a device that was driven to it and judges each device on its own; an implementation
/// clears the flags that do not hold.
/// </summary>
/// <remarks>
/// A flag does not excuse a failure: it selects the scenarios that apply. A guard that cannot be driven to a refusal (it only records) is held to every scenario that does not need a refusal, and a scenario that a flag rules
/// out is reported as not applicable, never as passed.
/// </remarks>
public sealed class ConnectionGuardContractCapabilities
{
	/// <summary>Gets whether the harness can bring the guard to refuse the next attempt for a device.</summary>
	/// <value>
	/// <see langword="true"/> by default. A guard that never refuses (a counter, an audit of the attempts) clears it, and the scenarios that need a refusal (the refusal itself, its reason code and kind, and the judgement of
	/// two devices) are reported as not applicable.
	/// </value>
	public bool CanBeDrivenToRefusal { get; init; } = true;

	/// <summary>Gets why the guard refuses a device that <see cref="IConnectionGuardContractHarness.DriveToRefusalAsync"/> brought to it.</summary>
	/// <value>
	/// <see cref="ConnectionRefusal.Busy"/> by default (a rate limit, a circuit breaker or a quota); <see cref="ConnectionRefusal.LockedOut"/> for a lockout guard. The scenarios hold the guard to it: the refusal it gives must be of
	/// this kind, and the client then raises the exception of that kind.
	/// </value>
	public ConnectionRefusal Refusal { get; init; } = ConnectionRefusal.Busy;

	/// <summary>Gets whether the guard keeps its state for each device apart.</summary>
	/// <value>
	/// <see langword="true"/> by default: what the guard learns about one device (attempts, failures, what it holds for an attempt in flight) never changes its decision for another. A guard with a limit for the whole client, such
	/// as a global rate limit, clears it, and the scenarios that make calls to several devices (judging two devices apart, what the guard is told about calls to three devices, and attempts that are in flight together) are
	/// reported as not applicable.
	/// </value>
	public bool KeepsStatePerDevice { get; init; } = true;

	/// <summary>Gets whether the guard keeps its state for each protocol of a device apart.</summary>
	/// <value>
	/// <see langword="true"/> by default, as for a rate limit and a circuit breaker. A guard that judges the credentials, such as a lockout guard, shares its state across protocols and clears it.
	/// </value>
	public bool KeepsStatePerProtocol { get; init; } = true;

	/// <summary>Gets the time bound that the client of the scenarios puts on one decision of a guard.</summary>
	/// <value>
	/// <see langword="null"/> by default: the harness sets no bound, and the scenario of a guard that never answers is reported as not applicable. When it is set, the client of that scenario is given this value as
	/// <c>NetTillerOptions.GovernanceCallTimeout</c>, and the scenario holds the client to refuse the attempt when the bound has passed, with the reason code <c>governance.timeout</c>, to tell the guard under test that the attempt was never made, and
	/// to release the lease. The clock of the harness is advanced by the bound, so a guard that reads the time sees it pass.
	/// </value>
	public TimeSpan? CallBound { get; init; }
}
