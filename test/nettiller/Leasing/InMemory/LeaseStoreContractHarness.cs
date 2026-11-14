// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// A harness for the lease store contract over the in-memory store and its clock, on a fake clock that the scenarios advance or on the real clock.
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

	/// <summary>Creates the harness of the in-memory store.</summary>
	/// <param name="realTime"><see langword="true"/> for the real clock, <see langword="false"/> for a fake clock that the scenarios advance.</param>
	/// <returns>The harness.</returns>
	internal static LeaseStoreContractHarness InMemory(bool realTime)
	{
		TimeProvider clock = realTime ? TimeProvider.System : new ManualTimeProvider();
		return new LeaseStoreContractHarness(new InMemoryLeaseStore(clock), clock, InMemoryCapabilities(realTime));
	}

	/// <summary>Gets what the in-memory store says about itself.</summary>
	/// <param name="realTime">Whether it expires its grants on the real clock.</param>
	/// <returns>The capabilities.</returns>
	internal static LeaseStoreContractCapabilities InMemoryCapabilities(bool realTime) => new()
	{
		IsSharedAcrossProcesses = false,
		ExpiresInRealTime = realTime,
	};

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
