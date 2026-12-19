// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>What the remote end of a channel does in a scenario; the harness makes a request that asks for it.</summary>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public enum DeviceChannelContractRemote
{
	/// <summary>Sends back every byte it receives, and ends when the client has completed its writing. A command ends with status 0.</summary>
	Echo,

	/// <summary>Writes <c>hello</c> and a line feed, then ends. A command ends with status 0.</summary>
	Greet,

	/// <summary>Sends nothing and does not end.</summary>
	Hold,

	/// <summary>Writes at least 64 KiB.</summary>
	Flood,

	/// <summary>Ends a command with status 7. It is asked of command channels only.</summary>
	Fail,
}
