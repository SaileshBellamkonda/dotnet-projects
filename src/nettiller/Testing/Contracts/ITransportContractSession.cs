// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// One open transport under test together with the device on its other end.
/// </summary>
/// <remarks>
/// Disposing the session disposes the transport (which a scenario may already have done) and releases the device. It never throws.
/// </remarks>
public interface ITransportContractSession : IAsyncDisposable
{
	/// <summary>Gets the transport under test.</summary>
	/// <value>The open transport, as the session engine sees it.</value>
	IDeviceTransport Transport { get; }

	/// <summary>Gets the controllable device on the other end of the transport.</summary>
	/// <value>The peer.</value>
	ITransportContractPeer Peer { get; }

	/// <summary>Gets the clock the transport measures its timeouts with.</summary>
	/// <value>The system clock for a transport on a real connection, or a fake clock that the transport advances itself while it waits.</value>
	TimeProvider TimeProvider { get; }
}
