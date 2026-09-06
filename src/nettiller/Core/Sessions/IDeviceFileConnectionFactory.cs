// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Opens the connection that carries the file channel of a transfer and no shell; the session factory that can do it implements this interface next to <see cref="IDeviceSessionFactory"/>.
/// </summary>
/// <remarks>
/// <para>
/// A platform that accepts one channel per connection cannot carry a file channel on the connection of its shell, and a second <em>session</em> would open a shell on the second connection, which takes the
/// only channel it offers. The connection this interface opens is authenticated exactly like a session's (same credentials, host-key decision, jump host and timeouts) and opens no shell. A client whose
/// session factory does not implement the interface opens a full session for the file channel instead.
/// </para>
/// </remarks>
internal interface IDeviceFileConnectionFactory
{
	/// <summary>Connects and authenticates without opening a shell.</summary>
	/// <param name="options">The resolved connection options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open connection; the caller disposes it.</returns>
	/// <exception cref="DeviceUnsupportedException">The transport of the device type cannot open a connection without a shell.</exception>
	/// <exception cref="DeviceConnectionException">The connection failed; the failures of <see cref="IDeviceSessionFactory.ConnectAsync"/> apply.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	Task<DeviceFileConnection> ConnectFileChannelAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default);
}
