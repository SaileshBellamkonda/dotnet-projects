// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// An <see cref="SshConnection"/> without a shell as an <see cref="IDeviceTransport"/>: it carries the channels that are opened on it and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A device that accepts one channel per connection serves the exec channel of a file transfer only on a connection whose single channel is that exec, so the transfer opens a second connection and
/// asks for it without a shell (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>). The connection is authenticated like any other; this transport owns it, offers its channels through
/// <see cref="Channels"/>, and tears it down in <see cref="DisposeAsync"/>.
/// </para>
/// <para>
/// There is nothing to read and nothing to write: <see cref="WriteAsync"/> fails with a <see cref="DeviceUnsupportedException"/>, <see cref="ReadAvailable"/> returns the empty string and
/// <see cref="WaitForDataAsync"/> returns <see langword="false"/> at once. A dropped connection tears itself down, as it does for a shell transport, so a channel that is open on it fails instead of waiting.
/// </para>
/// </remarks>
internal sealed class SshChannelOnlyTransport : IDeviceTransport, IAbortableTransport, IDeviceConnectionDetailsSource, ISshConnectionTransport
{
	private readonly SshConnection _connection;

	private SshChannelProvider? _channels;

	private int _disposed;

	private SshChannelOnlyTransport(SshConnection connection)
	{
		_connection = connection;
	}

	/// <inheritdoc/>
	public bool IsAlive => Volatile.Read(ref _disposed) == 0 && _connection.IsConnected;

	/// <summary>Gets the details the server presented when the connection was made.</summary>
	/// <value>The server version string and the host key.</value>
	internal DeviceConnectionDetails Details => _connection.Details;

	/// <inheritdoc/>
	DeviceConnectionDetails IDeviceConnectionDetailsSource.ConnectionDetails => Details;

	/// <inheritdoc/>
	public SshConnection Connection => _connection;

	/// <inheritdoc/>
	public SshChannelProvider Channels
	{
		get
		{
			SshChannelProvider? existing = Volatile.Read(ref _channels);
			if (existing is not null)
			{
				return existing;
			}

			SshChannelProvider created = new(_connection);
			return Interlocked.CompareExchange(ref _channels, created, null) ?? created;
		}
	}

	/// <summary>Starts watching an open connection that has no shell.</summary>
	/// <param name="connection">The open connection; the transport takes ownership.</param>
	/// <returns>The transport.</returns>
	/// <remarks>When this method throws, the caller still owns <paramref name="connection"/>.</remarks>
	internal static SshChannelOnlyTransport Start(SshConnection connection)
	{
		ArgumentNullException.ThrowIfNull(connection);

		SshChannelOnlyTransport transport = new(connection);
		connection.Client.ErrorOccurred += transport.OnError;
		return transport;
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">Always: the connection has no interactive channel.</exception>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();

		throw new DeviceUnsupportedException("This connection carries no interactive channel to write to.");
	}

	/// <inheritdoc/>
	public string ReadAvailable() => string.Empty;

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	/// <remarks>Starts the client-first teardown of the connection; see <see cref="SshConnection"/>.</remarks>
	public void Abort()
	{
		_ = Interlocked.Exchange(ref _disposed, 1);
		_connection.Abort();
	}

	/// <inheritdoc/>
	/// <remarks>Idempotent and never throws. Tears the connection down client first, bounded by the close limit of the request.</remarks>
	public ValueTask DisposeAsync()
	{
		_ = Interlocked.Exchange(ref _disposed, 1);
		return _connection.DisposeAsync();
	}

	// Runs on the message-loop thread of the library: it logs the failure, starts the teardown and never waits.
	private void OnError(object? sender, ExceptionEventArgs e) => _connection.Abort(e.Exception);
}
