// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Sends each message as one UDP datagram.
/// </summary>
/// <remarks>
/// <para>
/// The checksum of the operating system stays on. Nothing tells whether a datagram arrived. A name is resolved for the
/// first datagram and again after a failure, and its first address is used.
/// </para>
/// <para>
/// Specification: RFC 5426 sections 3.1 to 3.6.
/// </para>
/// </remarks>
public sealed class SshSyslogUdpTransport : ISshSyslogTransport
{
	// Not disposed: it holds nothing to release, and a late call then still learns that the transport is disposed.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "See the comment.")]
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly string _host;
	private readonly int _port;
	private Socket? _socket;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshSyslogUdpTransport"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogUdpTransport(SshSyslogOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfCollector(options, SshSyslogTransportKind.Udp), nameof(options));

		_host = options.Host;
		_port = options.Port ?? SshSyslogSettings.UDP_PORT;
		Target = IPAddress.TryParse(_host, out IPAddress? address) ? new IPEndPoint(address, _port) : new DnsEndPoint(_host, _port);
	}

	/// <summary>Gets where the datagrams are sent.</summary>
	/// <value>The host and the port of the settings.</value>
	public EndPoint Target { get; }

	/// <inheritdoc/>
	/// <exception cref="SocketException">Thrown when the collector cannot be found or the datagram cannot be sent.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the transport is disposed.</exception>
	public async ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			try
			{
				_socket ??= await OpenAsync(cancellationToken).ConfigureAwait(false);
				_ = await _socket.SendAsync(message, SocketFlags.None, cancellationToken).ConfigureAwait(false);
			}
			catch (SocketException)
			{
				_socket?.Dispose();
				_socket = null;

				throw;
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync().ConfigureAwait(false);

		try
		{
			_disposed = true;
			_socket?.Dispose();
			_socket = null;
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the transport owns it.")]
	private async Task<Socket> OpenAsync(CancellationToken cancellationToken)
	{
		IPAddress address = Target is IPEndPoint known
			? known.Address
			: (await Dns.GetHostAddressesAsync(_host, cancellationToken).ConfigureAwait(false)).FirstOrDefault()
				?? throw new SocketException((int)SocketError.HostNotFound);
		Socket socket = new(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);

		try
		{
			await socket.ConnectAsync(new IPEndPoint(address, _port), cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			socket.Dispose();

			throw;
		}

		return socket;
	}
}
