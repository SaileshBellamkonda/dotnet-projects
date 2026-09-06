// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Opens prepared <see cref="DeviceSession"/> instances; the seam that lets tests substitute a fake device.
/// </summary>
/// <remarks>
/// <para>
/// One factory serves one credential domain: the unkeyed registration serves the default domain and a registration for a service key serves that domain. The default implementation opens the transport the
/// session protocol of the credential domain names through the transport factories of the domain (the SSH and Telnet packages register them) and prepares the session on it: prompt detection, paging, and the driver-specific setup.
/// Every call opens a new connection; the caller owns the returned <see cref="DeviceSession"/> and must dispose it.
/// </para>
/// <para>
/// Connection failures surface as <see cref="DeviceConnectionException"/> or one of its derived types, and a cancellation as an <see cref="OperationCanceledException"/>.
/// The registration uses <c>TryAdd</c>, so an application or a test can register its own implementation before <c>AddNetTiller</c> to replace the default; an unkeyed replacement also serves every keyed
/// credential domain that has no factory of its own.
/// </para>
/// <para>
/// <b>A replacement and file transfers.</b> The default implementation can also open a connection without a shell, which the file channel of a transfer to a device that accepts one channel per connection (for
/// example Cisco IOS) rides on: the shell of a second full session would take the only channel and the device would refuse the file channel. That ability is internal to this assembly, so a factory that an
/// application registers in place of the default does not have it. A transfer through such a factory to a device that accepts one channel per connection falls back to a second full session, which can fail on that device; the
/// client says so once, at Warning level, the first time it happens. A transfer to a device that carries further channels on the connection of its shell (Linux) is not affected. To transfer files to the devices
/// of the first kind, keep the default factory.
/// </para>
/// </remarks>
public interface IDeviceSessionFactory
{
	/// <summary>Connects, authenticates, and prepares a session.</summary>
	/// <param name="options">The resolved connection options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>An open session; the caller disposes it.</returns>
	Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default);
}
