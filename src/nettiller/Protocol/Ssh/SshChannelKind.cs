// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The kind of an SSH channel opened through <see cref="ISshChannelProvider"/>.
/// </summary>
[SuppressMessage("Design", "CA1027:Mark enums with FlagsAttribute", Justification = "The values are kinds, not flags; value 1 belonged to a removed kind and stays unused so the numbers never change meaning.")]
public enum SshChannelKind
{
	/// <summary>A command run on the device; its channel has an output stream, an error stream, and an exit status (SCP uses one).</summary>
	Exec = 0,

	/// <summary>A TCP connection that the device opens to a host and port on its side of the network; its channel is one duplex byte stream. The value 1 belonged to the removed subsystem kind and is not reused.</summary>
	DirectTcpIp = 2,
}
