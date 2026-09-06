// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Implemented by a transport that learned something about the device while it connected and can tell the client.
/// </summary>
/// <remarks>
/// <para>
/// The client asks the transport it opened for this interface when it reports a connection probe: the SSH transport answers with the server identification and the host key it presented. A transport
/// that has nothing to tell (Telnet) does not implement it, and the probe leaves those members empty. The details are public information and never a secret.
/// </para>
/// </remarks>
public interface IDeviceConnectionDetailsSource
{
	/// <summary>Gets what the transport learned about the device while it connected.</summary>
	/// <value>The details; members the protocol does not have are <see langword="null"/>.</value>
	DeviceConnectionDetails ConnectionDetails { get; }
}
