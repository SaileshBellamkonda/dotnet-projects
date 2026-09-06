// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A connection to a device that carries the file channel of a transfer and no shell.
/// </summary>
/// <remarks>
/// <para>
/// A platform that accepts one channel per connection (<see cref="PlatformDescriptor.SupportsMultipleChannels"/> is <see langword="false"/>) cannot carry the file channel on the connection of its
/// shell. The transfer opens a second connection for it, and that connection must not open a shell of its own: the shell would take the only channel the device offers. This type is that connection,
/// as the transport layer opened it (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>), together with what a capability provider needs to know about it.
/// </para>
/// <para>
/// A session factory that cannot open such a connection (a test double, a replacement registered by the application) hands over a full session instead (<see cref="ForSession"/>): the file channel is then
/// requested on that session, which is what a platform that multiplexes channels does on its only connection.
/// </para>
/// <para>
/// <see cref="DisposeAsync"/> never throws and always returns: the transport is closed within <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>, then abandoned and aborted when it can be.
/// </para>
/// </remarks>
internal sealed class DeviceFileConnection : IAsyncDisposable
{
	private readonly Func<ValueTask> _close;

	private int _closed;

	private DeviceFileConnection(IDeviceTransport transport, string deviceType, TransportDescriptor protocol, Func<ValueTask> close)
	{
		Transport = transport;
		DeviceType = deviceType;
		Protocol = protocol;
		_close = close;
	}

	/// <summary>Gets the transport the connection was opened as.</summary>
	/// <value>The transport; the type is the one the transport package created.</value>
	internal IDeviceTransport Transport { get; }

	/// <summary>Gets the device type of the connection.</summary>
	/// <value>The registered device type, trimmed.</value>
	internal string DeviceType { get; }

	/// <summary>Gets the description of the session protocol that opened the connection.</summary>
	/// <value>The descriptor of the session protocol of the credential domain.</value>
	internal TransportDescriptor Protocol { get; }

	/// <summary>Wraps a transport that the transport layer opened without a shell.</summary>
	/// <param name="transport">The transport; the connection owns it from now on.</param>
	/// <param name="options">The connection options, which hold the close limit, the clock and the logger.</param>
	/// <param name="protocol">The description of the session protocol that opened the transport.</param>
	/// <returns>The connection.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	internal static DeviceFileConnection ForTransport(IDeviceTransport transport, DeviceConnectionOptions options, TransportDescriptor protocol)
	{
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(protocol);

		string deviceType = options.DeviceType.Trim();
		BoundedCloser closer = new(options);
		ILogger logger = options.Logger ?? NullLogger.Instance;
		return new DeviceFileConnection(transport, deviceType, protocol, () => CloseAsync(transport, closer, logger, deviceType));
	}

	/// <summary>Wraps a full session that carries the file channel on its own connection.</summary>
	/// <param name="session">The open session; the connection owns it from now on.</param>
	/// <returns>The connection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
	internal static DeviceFileConnection ForSession(DeviceSession session)
	{
		ArgumentNullException.ThrowIfNull(session);

		return new DeviceFileConnection(session.Transport, session.DeviceType, session.Protocol, session.DisposeAsync);
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a failing close is ignored, the transfer has already ended.")]
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _closed, 1) != 0)
		{
			return;
		}

		try
		{
			await _close().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a failing transport close is logged and ignored.")]
	private static async ValueTask CloseAsync(IDeviceTransport transport, BoundedCloser closer, ILogger logger, string deviceType)
	{
		bool finished = await closer.RunAsync(async () =>
		{
			try
			{
				await transport.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				NetTillerLog.TransportCloseFailed(logger, ex, deviceType);
			}
		}).ConfigureAwait(false);

		if (!finished && transport is IAbortableTransport abortable)
		{
			try
			{
				abortable.Abort();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				NetTillerLog.IgnoredFailure(logger, ex, deviceType);
			}
		}
	}
}
