// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A transport of this package that sits on an <see cref="SshConnection"/> and hands out the channels of that connection: the shell transport and the channel-only transport.
/// </summary>
/// <remarks>
/// The capability providers of the package recognize a transport by this interface, so the facilities that ride on the connection (further channels, the file channel) are offered the same way
/// whether the connection carries a shell or not.
/// </remarks>
internal interface ISshConnectionTransport
{
	/// <summary>Gets the connection the transport sits on.</summary>
	/// <value>The connection.</value>
	SshConnection Connection { get; }

	/// <summary>Gets the provider of the channels of the connection (exec, port forwarding).</summary>
	/// <value>The channel provider; the same instance on every call.</value>
	SshChannelProvider Channels { get; }
}
