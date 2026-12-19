// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a channel provider, stated by its harness. The kinds it supports are read from <see cref="IDeviceChannelProvider.Capabilities"/>.
/// </summary>
/// <remarks>A flag selects what a scenario can run and does not excuse a failure: a scenario that cannot run is reported as not applicable, never as passed.</remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed class DeviceChannelProviderContractCapabilities
{
	/// <summary>Gets whether a forwarded connection can end its writing direction and keep reading.</summary>
	/// <value><see langword="true"/> by default. Command and service channels always can.</value>
	public bool ForwardSupportsHalfClose { get; init; } = true;

	/// <summary>Gets whether the harness can lose the connection of the provider on demand.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool CanLoseConnection { get; init; } = true;

	/// <summary>Gets the channels of the budget that the connection uses itself, such as a shell.</summary>
	/// <value>0 by default. It counts towards <see cref="DeviceChannelCapabilities.MaxConcurrentChannels"/>.</value>
	public int ReservedChannels { get; init; }
}
