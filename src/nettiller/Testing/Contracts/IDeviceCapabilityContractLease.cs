// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// One lease that a capability provider serves, as the scenarios see it: the context the provider is asked with, and what is needed to see whether the facility it hands out works.
/// </summary>
/// <typeparam name="T">The facility the provider offers.</typeparam>
/// <remarks>Disposing the lease ends it if a scenario did not. It never throws.</remarks>
public interface IDeviceCapabilityContractLease<T> : IAsyncDisposable
	where T : class
{
	/// <summary>Gets the context of the lease.</summary>
	/// <value>The context; <see cref="DeviceCapabilityContext.DeviceTransport"/> is the transport the package opened.</value>
	DeviceCapabilityContext Context { get; }

	/// <summary>Gets whether the connection of the lease is open.</summary>
	/// <value><see langword="true"/> until the lease ended or the connection was lost.</value>
	bool IsAlive { get; }

	/// <summary>Uses the facility once, the way a consumer does, to show that it works on this lease.</summary>
	/// <param name="facility">The facility the provider returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the facility did its work; it throws when the facility does not work.</returns>
	ValueTask ProbeAsync(T facility, CancellationToken cancellationToken);

	/// <summary>Ends the lease: closes its connection.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection was closed.</returns>
	ValueTask EndAsync(CancellationToken cancellationToken);
}
