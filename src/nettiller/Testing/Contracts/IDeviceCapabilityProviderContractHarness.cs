// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceCapabilityProvider{T}"/> supplies to <see cref="DeviceCapabilityProviderContractScenarios"/>: the provider as the package registers it, and a way
/// to open leases it serves.
/// </summary>
/// <typeparam name="T">The facility the provider offers.</typeparam>
/// <remarks>
/// The scenarios test the provider side of the seam only. Which provider wins, and that the lease caches the first answer and disposes what it owns, belong to the resolution of the lease (the
/// engine), which has its own tests; here a provider is asked directly, the way the lease asks it.
/// </remarks>
public interface IDeviceCapabilityProviderContractHarness<T> : IAsyncDisposable
	where T : class
{
	/// <summary>Gets the optional behaviours of the provider.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	DeviceCapabilityProviderContractCapabilities Capabilities { get; }

	/// <summary>Gets the provider under test, as the package registers it.</summary>
	/// <value>The provider; it is shared by all leases of the scenario.</value>
	IDeviceCapabilityProvider<T> Provider { get; }

	/// <summary>Opens a lease that the provider serves: a connection of the kind the package owns, with its transport.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open lease.</returns>
	ValueTask<IDeviceCapabilityContractLease<T>> OpenLeaseAsync(CancellationToken cancellationToken);
}
