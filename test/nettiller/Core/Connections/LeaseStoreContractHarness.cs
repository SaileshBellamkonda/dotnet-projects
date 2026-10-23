// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// A harness for the lease store contract over a store and its clock: the simple store on a fake or the real clock, or a store that was broken on purpose.
/// </summary>
/// <param name="store">The store under test.</param>
/// <param name="timeProvider">The clock the grants of the store expire on.</param>
/// <param name="capabilities">What the store says about itself.</param>
internal sealed class LeaseStoreContractHarness(IDeviceLeaseStore store, TimeProvider timeProvider, LeaseStoreContractCapabilities capabilities) : ILeaseStoreContractHarness
{
	/// <inheritdoc/>
	public LeaseStoreContractCapabilities Capabilities { get; } = capabilities;

	/// <inheritdoc/>
	public IDeviceLeaseStore Store { get; } = store;

	/// <inheritdoc/>
	public TimeProvider TimeProvider { get; } = timeProvider;

	/// <summary>Creates the harness of the simple store with one fault added to it, on a fake clock.</summary>
	/// <param name="fault">The fault.</param>
	/// <returns>The harness.</returns>
	internal static LeaseStoreContractHarness Faulty(LeaseStoreFault fault)
	{
		ManualTimeProvider clock = new();
		return new LeaseStoreContractHarness(new FaultyLeaseStore(fault, clock), clock, SimpleCapabilities(realTime: false));
	}

	/// <summary>Gets what the simple store says about itself.</summary>
	/// <param name="realTime">Whether it expires its grants on the real clock.</param>
	/// <returns>The capabilities.</returns>
	internal static LeaseStoreContractCapabilities SimpleCapabilities(bool realTime) => new()
	{
		IsSharedAcrossProcesses = false,
		ExpiresInRealTime = realTime,
	};

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
