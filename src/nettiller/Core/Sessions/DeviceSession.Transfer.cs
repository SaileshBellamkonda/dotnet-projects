// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>What the file transfer needs to know about the connection of a session.</content>
public sealed partial class DeviceSession
{
	/// <summary>Gets the transport that carries the CLI of the session.</summary>
	/// <value>The transport; the capability providers of the transport package reach the connection through it.</value>
	internal IDeviceTransport Transport => _transport;

	/// <summary>Gets the description of the session protocol of the session.</summary>
	/// <value>The descriptor of the session protocol of the credential domain that opened the session (<see cref="DeviceConnectionOptions.Transport"/>, as the check of the options accepted it).</value>
	internal TransportDescriptor Protocol => _protocol;
}
