// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>What an <see cref="IDeviceChannelProvider"/> can open on its connection.</summary>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed record DeviceChannelCapabilities
{
	/// <summary>Gets whether a <see cref="DeviceChannelKind.Command"/> channel can be opened.</summary>
	/// <value><see langword="true"/> when it can.</value>
	public bool SupportsCommand { get; init; }

	/// <summary>Gets whether a <see cref="DeviceChannelKind.Service"/> channel can be opened.</summary>
	/// <value><see langword="true"/> when it can.</value>
	public bool SupportsService { get; init; }

	/// <summary>Gets whether a <see cref="DeviceChannelKind.Forward"/> channel can be opened.</summary>
	/// <value><see langword="true"/> when it can.</value>
	public bool SupportsForward { get; init; }

	/// <summary>Gets the number of channels the connection accepts at once.</summary>
	/// <value>The number. The provider refuses a channel beyond it with a <see cref="Exceptions.DeviceBusyException"/> before it touches the network.</value>
	public int MaxConcurrentChannels { get; init; }
}
