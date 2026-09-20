// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceLeaseCoordinator"/> supplies to <see cref="LeaseCoordinatorContractScenarios"/>: the coordinator, the clock its waits run on, and what it says about itself.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the coordinator side of the seam only: how many slots of a device are granted, how a wait ends, what a cancelled or refused request leaves behind, the fencing tokens, and the release of a lease. Which
/// coordinator a container uses, and how the client counts the leases it takes, belong to the registration, which has its own tests. A scenario uses a new device key every time, so a coordinator that keeps its table in a shared
/// store can run the suite more than once.
/// </para>
/// <para>
/// A fresh harness, and so a fresh coordinator, is created for every scenario. The harness is disposed after the scenario; the scenarios dispose the leases they take.
/// </para>
/// </remarks>
public interface ILeaseCoordinatorContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the coordinator.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	LeaseCoordinatorContractCapabilities Capabilities { get; }

	/// <summary>Gets the coordinator under test, as the package registers it.</summary>
	/// <value>The coordinator; it is shared by all calls of the scenario.</value>
	IDeviceLeaseCoordinator Coordinator { get; }

	/// <summary>Gets the clock the wait limits of the coordinator run on.</summary>
	/// <value>
	/// When <see cref="LeaseCoordinatorContractCapabilities.WaitsInRealTime"/> is <see langword="false"/>, a <see cref="ManualTimeProvider"/> that the coordinator was built with and that the scenarios advance to let a wait
	/// limit run out; a scenario that needs the clock and finds another provider is reported as not applicable. Otherwise the scenarios do not read it, and the real clock is the usual value.
	/// </value>
	TimeProvider TimeProvider { get; }
}
