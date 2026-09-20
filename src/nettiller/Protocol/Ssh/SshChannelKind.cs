// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The kind of an SSH channel opened through <see cref="ISshChannelProvider"/>.
/// </summary>
public enum SshChannelKind
{
	/// <summary>A command run on the device; its channel has an output stream, an error stream, and an exit status (SCP uses one).</summary>
	Exec = 0,

	/// <summary>A named subsystem of the SSH server (NETCONF uses <c>netconf</c>); its channel is one duplex byte stream.</summary>
	Subsystem = 1,

	/// <summary>A TCP connection that the device opens to a host and port on its side of the network; its channel is one duplex byte stream.</summary>
	DirectTcpIp = 2,
}
