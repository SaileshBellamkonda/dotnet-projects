// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>One provider under test, with the means to make its remote end behave. A scenario gets a harness of its own.</summary>
/// <remarks>The provider must accept a few channels at once, at least two more than it uses itself; a small number keeps the scenarios of the budget short.</remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public interface IDeviceChannelProviderContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the provider.</summary>
	/// <value>The capabilities.</value>
	DeviceChannelProviderContractCapabilities Capabilities { get; }

	/// <summary>Gets the provider under test.</summary>
	/// <value>The provider.</value>
	IDeviceChannelProvider Provider { get; }

	/// <summary>Gets the number of bytes that reached the network so far.</summary>
	/// <value>A number that only grows.</value>
	long BytesSent { get; }

	/// <summary>Makes a request whose remote end behaves in a given way.</summary>
	/// <param name="kind">A kind that the provider supports.</param>
	/// <param name="remote">What the remote end does.</param>
	/// <returns>The request.</returns>
	DeviceChannelRequest Request(DeviceChannelKind kind, DeviceChannelContractRemote remote);

	/// <summary>Loses the connection of the provider.</summary>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task that completes when the connection is gone.</returns>
	ValueTask LoseConnectionAsync(CancellationToken cancellationToken = default);
}
