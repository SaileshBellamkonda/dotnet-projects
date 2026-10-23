// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// A harness for the lease coordinator contract over a coordinator and its clock: the in-process coordinator on a fake or the real clock, or a coordinator that was broken on purpose.
/// </summary>
/// <param name="coordinator">The coordinator under test.</param>
/// <param name="timeProvider">The clock the coordinator measures its wait limits on.</param>
/// <param name="capabilities">What the coordinator says about itself.</param>
internal sealed class LeaseCoordinatorContractHarness(IDeviceLeaseCoordinator coordinator, TimeProvider timeProvider, LeaseCoordinatorContractCapabilities capabilities) : ILeaseCoordinatorContractHarness
{
	/// <inheritdoc/>
	public LeaseCoordinatorContractCapabilities Capabilities { get; } = capabilities;

	/// <inheritdoc/>
	public IDeviceLeaseCoordinator Coordinator { get; } = coordinator;

	/// <inheritdoc/>
	public TimeProvider TimeProvider { get; } = timeProvider;

	/// <summary>Creates the harness of the in-process coordinator, which counts the sessions of one process, ignores the time-to-live and the failure policy and cannot lose a lease.</summary>
	/// <param name="realTime"><see langword="true"/> for the real clock, <see langword="false"/> for a fake clock that the scenarios advance.</param>
	/// <returns>The harness.</returns>
	internal static LeaseCoordinatorContractHarness InProcess(bool realTime)
	{
		TimeProvider clock = realTime ? TimeProvider.System : new ManualTimeProvider();
		return new LeaseCoordinatorContractHarness(new InProcessDeviceLeaseCoordinator(clock), clock, InProcessCapabilities(realTime));
	}

	/// <summary>Creates the harness of the store-backed coordinator over the simple store, which honours the time-to-live and the failure policy and can lose a lease, but counts the sessions of one process.</summary>
	/// <param name="realTime"><see langword="true"/> for the real clock, <see langword="false"/> for a fake clock that the scenarios advance.</param>
	/// <returns>The harness.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the coordinator and disposes it in DisposeAsync.")]
	internal static LeaseCoordinatorContractHarness StoreBacked(bool realTime)
	{
		TimeProvider clock = realTime ? TimeProvider.System : new ManualTimeProvider();
		return new LeaseCoordinatorContractHarness(new StoreBackedDeviceLeaseCoordinator(new SimpleLeaseStore(clock), clock), clock, StoreBackedCapabilities(realTime));
	}

	/// <summary>Creates the harness of the in-process coordinator with one fault added to it, on a fake clock.</summary>
	/// <param name="fault">The fault.</param>
	/// <returns>The harness.</returns>
	internal static LeaseCoordinatorContractHarness Faulty(LeaseFault fault)
	{
		ManualTimeProvider clock = new();
		return new LeaseCoordinatorContractHarness(new FaultyLeaseCoordinator(fault, clock), clock, InProcessCapabilities(realTime: false));
	}

	/// <summary>Gets what the in-process coordinator says about itself.</summary>
	/// <param name="realTime">Whether it waits on the real clock.</param>
	/// <returns>The capabilities.</returns>
	internal static LeaseCoordinatorContractCapabilities InProcessCapabilities(bool realTime) => new()
	{
		HonoursTtl = false,
		HonoursFailurePolicy = false,
		CanLoseLease = false,
		IsSharedAcrossProcesses = false,
		WaitsInRealTime = realTime,
	};

	/// <summary>Gets what the store-backed coordinator over the simple store says about itself.</summary>
	/// <param name="realTime">Whether it waits on the real clock.</param>
	/// <returns>The capabilities.</returns>
	internal static LeaseCoordinatorContractCapabilities StoreBackedCapabilities(bool realTime) => new()
	{
		HonoursTtl = true,
		HonoursFailurePolicy = true,
		CanLoseLease = true,
		IsSharedAcrossProcesses = false,
		WaitsInRealTime = realTime,
	};

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		(Coordinator as IDisposable)?.Dispose();
		return ValueTask.CompletedTask;
	}
}
