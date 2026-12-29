// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The built-in listener of a server, on TCP.
/// </summary>
/// <remarks>
/// <para>
/// It listens on every address of <see cref="SshServerListenOptions.Addresses"/>, or on every address of the host when
/// there is none, both IPv4 and IPv6 where the host has them. A carrier it hands out has the addresses of its socket.
/// A server uses it unless another listener is selected; it can also be wrapped by one.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public sealed class SshTcpServerListenerFactory : ISshServerListenerFactory
{
	private readonly SshServerListenOptions _options;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshTcpServerListenerFactory"/> class.
	/// </summary>
	/// <param name="options">Where to listen. It is read at each <see cref="ListenAsync"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshTcpServerListenerFactory(SshServerListenOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when an address is not an IP address or the port is out of range.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener owns the sockets; a failure disposes them.")]
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		int port = _options.Port;
		ArgumentOutOfRangeException.ThrowIfLessThan(port, IPEndPoint.MinPort, nameof(SshServerListenOptions.Port));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort, nameof(SshServerListenOptions.Port));
		IPAddress[] addresses = [.. _options.Addresses.Select(static address => IPAddress.Parse(address))];
		List<Socket> sockets = [];

		try
		{
			// Every address of the host is one socket of both families where the system has IPv6.
			if (addresses.Length == 0)
			{
				sockets.Add(Bind(Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any, port, dualMode: Socket.OSSupportsIPv6));
			}

			foreach (IPAddress address in addresses)
			{
				sockets.Add(Bind(address, port, dualMode: false));
			}
		}
		catch
		{
			sockets.ForEach(static socket => socket.Dispose());

			throw;
		}

		return ValueTask.FromResult<ISshServerListener>(new SshTcpServerListener([.. sockets]));
	}

	private static Socket Bind(IPAddress address, int port, bool dualMode)
	{
		Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

		try
		{
			if (dualMode)
			{
				socket.DualMode = true;
			}

			socket.Bind(new IPEndPoint(address, port));
			socket.Listen();

			return socket;
		}
		catch
		{
			socket.Dispose();

			throw;
		}
	}
}
