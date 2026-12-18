// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>What a channel of <see cref="IDeviceChannelProvider"/> carries. The numbers are fixed.</summary>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public enum DeviceChannelKind
{
	/// <summary>One command; the channel ends with an exit status.</summary>
	Command = 0,

	/// <summary>A named service of the device, which some stacks call a subsystem.</summary>
	Service = 1,

	/// <summary>A TCP connection from the device to another address, tunnelled through the connection to the device.</summary>
	Forward = 2,
}
