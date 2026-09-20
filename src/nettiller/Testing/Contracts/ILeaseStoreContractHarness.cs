// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceLeaseStore"/> supplies to <see cref="LeaseStoreContractScenarios"/>: the store, the clock its grants expire on, and what it says about itself.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the store side of the seam only: how many slots of a device are granted, what a claim that does not fit leaves behind, the fencing tokens, when a grant lapses, and what a renewal and a release do. How a
/// coordinator waits, applies the failure policy and loses a lease belongs to the coordinator, which has its own suite. A scenario uses a new device key every time, so a store that keeps its table in a shared system can run
/// the suite more than once.
/// </para>
/// <para>
/// A fresh harness, and so a fresh store, is created for every scenario. The harness is disposed after the scenario; the scenarios release the grants they take.
/// </para>
/// </remarks>
public interface ILeaseStoreContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the store.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	LeaseStoreContractCapabilities Capabilities { get; }

	/// <summary>Gets the store under test.</summary>
	/// <value>The store; it is shared by all calls of the scenario.</value>
	IDeviceLeaseStore Store { get; }

	/// <summary>Gets the clock the grants of the store expire on.</summary>
	/// <value>
	/// When <see cref="LeaseStoreContractCapabilities.ExpiresInRealTime"/> is <see langword="false"/>, a <see cref="ManualTimeProvider"/> that the store was built with and that the scenarios advance to let a grant lapse; a
	/// scenario that needs the clock and finds another provider is reported as not applicable. Otherwise the scenarios do not read it, and the real clock is the usual value.
	/// </value>
	TimeProvider TimeProvider { get; }
}
